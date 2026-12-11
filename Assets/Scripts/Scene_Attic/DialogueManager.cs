using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;

public class DialogueManager : MonoBehaviour
{
    [Header("残页面板")]
    public GameObject pagePanel;
    public TMP_Text paperText;

    [Header("对话面板")]
    public GameObject dialogPanel;
    public TMP_Text dialogText;

    [Header("通用")]
    public GameObject dimOverlay;
    public GameObject btnNext;

    [Header("退出按钮（最后一句独白输出完后出现，点击返回上一场景）")]
    public GameObject exitButton;                       // 场景里的 ExitButton，没拖会自动按名字找
    public string exitReturnScene = "corridor";         // 点击后跳转到的场景名（不带 .unity）

    [Header("立绘（独白时一起出现）")]
    public Image character1Image;                  // 场景里的立绘 Image，没拖会自动找
    public string characterSpriteName = "lsy2";    // Resources/Images/Character/ 下的图片名

    [Header("打字机")]
    public float typeSpeed = 0.06f;
    public SceneTypewriter typewriter;             // 独立的打字机组件

    [Header("打字音效（独白逐字时响）")]
    public AudioClip typeSoundClip;                // 留空自动加载下面的默认音效
    public string typeSoundClipPath = "Audio/Vocal/keyboardTyping";
    [Range(0f, 1f)] public float typeSoundVolume = 0.35f;
    public bool typeSoundLoopWhileTyping = true;   // true=打字期间持续响一次；false=按间隔短响

    [Header("场景环境音（钟表滴答：只在自由探索时响）")]
    public AudioClip ambienceClip;                 // 留空自动加载下面的默认音效
    public string ambienceClipPath = "Audio/Vocal/virtual_vibes-clock-ticking-sound-hd-379471";
    [Range(0f, 1f)] public float ambienceVolume = 0.25f;
    public float ambienceFadeOutSeconds = 0.35f;   // 打开残页/对话时淡出的时长
    public float ambienceFadeInSeconds = 0.8f;     // 关掉残页/对话后淡入的时长

    private AudioSource ambienceSource;
    private float ambienceCurrentVolume;

    private List<string> lines;
    private int index;
    private bool waitingForPage = true;

    // ===== 背包用：当前是不是在"重看背包残页"模式 =====
    private bool viewingFromInventory = false;

    // 退出按钮的"基准"状态：外部场景（没开任何面板）时是否该显示。
    // 实际显示 = exitAllowedInWorld && 当前没有任何面板打开（残页/独白/背包）。
    private bool exitAllowedInWorld = false;


    void Awake()
    {
        // 自动拿到打字机组件：Inspector 没拖也没关系，这里会补上
        if (typewriter == null)
        {
            typewriter = GetComponent<SceneTypewriter>();
            if (typewriter == null)
            {
                typewriter = gameObject.AddComponent<SceneTypewriter>();
            }
        }

        // 把 Inspector 上填的打字音效参数，转交给打字机组件
        ApplyTypeSoundSettings();

        InitAmbience();

        // 自动找立绘：Inspector 没拖时，按名字在场景里找 character1Image
        if (character1Image == null)
        {
            var found = GameObject.Find("character1Image");
            if (found != null)
            {
                character1Image = found.GetComponent<Image>();
            }
        }

        // 加载立绘图片（透明底 PNG 放在 Resources/Images/Character/ 下）
        if (character1Image != null && !string.IsNullOrEmpty(characterSpriteName))
        {
            Sprite sprite = Resources.Load<Sprite>("Images/Character/" + characterSpriteName);
            if (sprite != null)
            {
                character1Image.sprite = sprite;
                character1Image.preserveAspect = true;   // 保持人物比例，不拉伸
            }
            else
            {
                Debug.LogWarning("未找到立绘图片: Images/Character/" + characterSpriteName);
            }
        }

        // 图层顺序：把立绘挪到对话面板之前（同级里排在前面的先渲染=显示在文字后面）
        // 这样独白文字会盖在立绘上，而不是被立绘挡住
        if (character1Image != null && dialogPanel != null)
        {
            character1Image.transform.SetSiblingIndex(dialogPanel.transform.GetSiblingIndex());
        }

        // 自动找退出按钮：Inspector 没拖时，按名字在场景里找
        if (exitButton == null)
        {
            var found = GameObject.Find("ExitButton");
            if (found != null) exitButton = found;
        }
    }

    // 把 Inspector 上填好的打字音效参数交给打字机（打字机是运行时自动加的，Inspector 里看不到它）
    void ApplyTypeSoundSettings()
    {
        if (typewriter == null) return;

        if (typeSoundClip == null && !string.IsNullOrEmpty(typeSoundClipPath))
        {
            typeSoundClip = Resources.Load<AudioClip>(typeSoundClipPath);
        }

        typewriter.typeSfx = typeSoundClip;
        typewriter.sfxVolume = typeSoundVolume;
        typewriter.loopWhileTyping = typeSoundLoopWhileTyping;
    }

    // 初始化环境音：单独一个 AudioSource，循环播放，音量从 0 淡入
    void InitAmbience()
    {
        if (ambienceClip == null && !string.IsNullOrEmpty(ambienceClipPath))
        {
            ambienceClip = Resources.Load<AudioClip>(ambienceClipPath);
        }

        if (ambienceClip == null)
        {
            Debug.LogWarning("未找到环境音: Resources/" + ambienceClipPath);
            return;
        }

        ambienceSource = gameObject.AddComponent<AudioSource>();
        ambienceSource.clip = ambienceClip;
        ambienceSource.loop = true;
        ambienceSource.playOnAwake = false;
        ambienceSource.spatialBlend = 0f;   // 2D
        ambienceSource.volume = 0f;
        ambienceSource.Play();

        ambienceCurrentVolume = 0f;
    }

    void Update()
    {
        UpdateAmbienceVolume();
    }

    // 残页 / 独白 / 背包，任意一个开着 → 环境音淡出到 0；都关着 → 淡回正常音量
    void UpdateAmbienceVolume()
    {
        if (ambienceSource == null) return;

        float target = IsReadingPanelOpen() ? 0f : ambienceVolume;

        float seconds = target > ambienceCurrentVolume ? ambienceFadeInSeconds : ambienceFadeOutSeconds;
        if (seconds < 0.01f) seconds = 0.01f;

        float step = (ambienceVolume / seconds) * Time.unscaledDeltaTime;
        ambienceCurrentVolume = Mathf.MoveTowards(ambienceCurrentVolume, target, step);
        ambienceSource.volume = ambienceCurrentVolume;
    }

    bool IsReadingPanelOpen()
    {
        if (pagePanel != null && pagePanel.activeInHierarchy) return true;
        if (dialogPanel != null && dialogPanel.activeInHierarchy) return true;
        if (InventoryManager.Instance != null &&
            InventoryManager.Instance.bagPanel != null &&
            InventoryManager.Instance.bagPanel.activeInHierarchy) return true;
        return false;
    }

    // 供 InventoryManager 判断"当前是否正在看残页/独白/背包"，决定背包图标该不该显示
    public bool IsAnyReadingPanelOpen()
    {
        return IsReadingPanelOpen();
    }

    // 直接显示/隐藏背包图标（面板打开瞬间用，此时 ShowCurrentLine 还没设 active）
    void SetBagButtonVisible(bool visible)
    {
        if (InventoryManager.Instance == null) return;
        GameObject btn = InventoryManager.Instance.bagButton;
        if (btn != null) btn.SetActive(visible);
    }

    // 退出按钮只在"外部场景"显示：打开背包、看残页、看独白时一律隐藏，
    // 关掉面板后再恢复。供 InventoryManager 打开/关闭背包时调用。
    public void RefreshExitButton()
    {
        if (exitButton == null) return;
        exitButton.SetActive(exitAllowedInWorld && !IsReadingPanelOpen());
    }

    void Start()
    {
        if (pagePanel != null) pagePanel.SetActive(false);
        if (dialogPanel != null) dialogPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
        if (btnNext != null) btnNext.SetActive(false);
        if (character1Image != null) character1Image.gameObject.SetActive(false);

        // 从走廊返回、且本场景残页都已经捡过 → 允许"退出阁楼"按钮（外部场景可见），
        // 不用让玩家再点残页、重看一遍独白动画才能出去
        InventoryManager inv = InventoryManager.Instance;
        exitAllowedInWorld = inv != null && inv.AllWorldPagesCollected();
        RefreshExitButton();

        // 有存档残页时按统一规则判定背包入口：
        // 从走廊回来、本场景残页已捡完 → 无面板打开 → 显示；
        // 本场景还有残页要捡 → 也显示（自由探索状态，玩家可随时查已收集的残页）。
        // 关键：只要随后触发拾取残页/独白，OpenPageSequence 会立刻把它隐藏。
        if (inv != null) inv.RefreshBagButton();
    }

    // 场景里点小残页：完整序列（残页 + 独白）
    public void OpenPageSequence(List<string> contentLines)
    {
        viewingFromInventory = false;
        lines = contentLines;
        index = 0;
        if (exitButton != null) exitButton.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(true);
        // 拾取残页对话期间：背包图标属于"外部场景"UI，强制隐藏，避免和独白/继续重叠
        SetBagButtonVisible(false);
        ShowCurrentLine();
    }

    // 背包里点缩略图：只看残页文字，不跑独白序列
    // 关键：背包里看残页也属于"面板打开"，必须把退出按钮藏起来，
    // 否则它会和底部"继续"按钮重合（尤其从走廊回来后退出按钮已常驻）
    public void OpenPageFromInventory(string pageText)
    {
        viewingFromInventory = true;
        lines = new List<string> { "[PAGE] " + pageText };
        index = 0;
        if (exitButton != null) exitButton.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(true);
        // 看背包残页期间也强制隐藏背包图标
        SetBagButtonVisible(false);
        ShowCurrentLine();
    }

    void ShowCurrentLine()
    {
        if (index >= lines.Count)
        {
            CloseAll();
            return;
        }

        string raw = lines[index];
        paperText.text = "";
        dialogText.text = "";

        // 先隐藏按钮，再由 ShowText 决定什么时候显示：
        //   不打字机 → ShowText 当场打开
        //   打字机   → 打完字后回调打开
        if (btnNext != null) btnNext.SetActive(false);

        if (raw.StartsWith("[PAGE]"))
        {
            // 残页文字：不用打字机，立绘隐藏
            ShowText(paperText, raw.Replace("[PAGE]", "").Trim(), false);
            if (pagePanel != null) pagePanel.SetActive(true);
            if (dialogPanel != null) dialogPanel.SetActive(false);
            if (character1Image != null) character1Image.gameObject.SetActive(false);
            waitingForPage = true;
        }
        else if (raw.StartsWith("[DIALOG]"))
        {
            // 独白：用打字机，立绘和独白一起出现
            ShowText(dialogText, raw.Replace("[DIALOG]", "").Trim(), true);
            if (dialogPanel != null) dialogPanel.SetActive(true);
            if (pagePanel != null) pagePanel.SetActive(false);
            if (character1Image != null) character1Image.gameObject.SetActive(true);
            waitingForPage = false;
        }
        else
        {
            // 兜底：忘记写 [DIALOG] 前缀的独白，一律当作独白处理
            // （以前这里不关残页面板，导致"空的大残页 + 底部独白"同时出现）
            ShowText(dialogText, raw.Trim(), true);
            if (dialogPanel != null) dialogPanel.SetActive(true);
            if (pagePanel != null) pagePanel.SetActive(false);
            if (character1Image != null) character1Image.gameObject.SetActive(true);
            waitingForPage = false;
        }
    }

    // ===== 统一的显示入口：一行文字"要不要打字机"在这里决定 =====
    //   target      : 要显示的文字框
    //   content     : 完整文字内容
    //   useTypewriter : true=逐字显示；false=一次性显示
    void ShowText(TMP_Text target, string content, bool useTypewriter)
    {
        if (useTypewriter && typewriter != null)
        {
            // 用打字机：打完后由回调显示"下一句"按钮
            typewriter.StartTyping(target, content, typeSpeed, () =>
            {
                if (btnNext != null) btnNext.SetActive(true);
            });
        }
        else
        {
            // 不用打字机：立刻整段显示，按钮也马上出现
            typewriter.Stop();
            target.text = content;
            if (btnNext != null) btnNext.SetActive(true);
        }
    }

    // 绑定到 Btn_Next 的 OnClick
    public void OnClickNext()
    {
        // 第一击：还在打字 → 立刻补全整段，不再逐字
        if (typewriter != null && typewriter.IsTyping())
        {
            typewriter.Complete();
            if (btnNext != null) btnNext.SetActive(true);
            return;
        }

        // 第二击：进入下一条
        index++;
        ShowCurrentLine();
    }

    public void CloseAll()
    {
        if (typewriter != null) typewriter.Stop();
        if (pagePanel != null) pagePanel.SetActive(false);
        if (dialogPanel != null) dialogPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
        if (btnNext != null) btnNext.SetActive(false);
        if (character1Image != null) character1Image.gameObject.SetActive(false);
        paperText.text = "";
        dialogText.text = "";

        // ===== 背包里看残页：点"继续"→ 关掉当前残页内容，回到背包界面 =====
        // 让玩家可以接着看已收取的其它残页，而不是直接跳回场景外
        if (viewingFromInventory)
        {
            viewingFromInventory = false;
            if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.OpenBag();   // 内部会刷新槽位 + 隐藏退出按钮
            }
            return;
        }

        // 场景里点残页：整段序列（残页+独白）播完 → 解锁退出按钮（外部场景可见）
        exitAllowedInWorld = true;

        // 面板已全部关闭 → 按基准状态恢复退出按钮
        RefreshExitButton();

        // 整段对话（残页+独白）播完，才让背包入口图标出现
        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.RevealBagButton();
        }

        // ===== 阶段五：最后一张残页(Page_03)的独白播完后，启动双人揭示对峙 =====
        // 只在 Scene_Attic3、且本场景所有残页都已捡完时触发（背包回看不触发）。
        // 对峙管理器是运行时自动创建的，可能比本脚本 Start 晚一帧，故用协程等一帧再找。
        if (gameObject.scene.name == "Scene_Attic3")
        {
            InventoryManager inv = InventoryManager.Instance;
            bool allCollected = inv != null && inv.AllWorldPagesCollected();
            if (allCollected)
            {
                // 对峙马上开始，先把刚显示的退出按钮按回去，避免闪一帧
                if (exitButton != null) exitButton.SetActive(false);
                StartCoroutine(TriggerConfrontationNextFrame());
            }
        }
    }

    // 等一帧再找对峙管理器并触发，避免运行时对象还没创建好的时序问题
    IEnumerator TriggerConfrontationNextFrame()
    {
        yield return null;
        // 用静态引用取实例（EnsureInstance 兜底创建），不用 FindObjectOfType——
        // 后者只找 active 对象，运行时对象在某些时序下会漏掉。
        Attic3ConfrontationDialogue confrontation = Attic3ConfrontationDialogue.EnsureInstance();
        if (confrontation != null)
        {
            confrontation.BeginConfrontation();
        }
        else
        {
            Debug.LogWarning("[阶段五] 无法创建 Attic3ConfrontationDialogue，对峙未开始");
        }
    }

    // 绑定到 ExitButton 的 OnClick：返回上一场景
    public void OnClickExit()
    {
        if (string.IsNullOrEmpty(exitReturnScene))
        {
            Debug.LogWarning("未设置退出目标场景 exitReturnScene");
            return;
        }
        SceneManager.LoadScene(exitReturnScene);
    }
}
