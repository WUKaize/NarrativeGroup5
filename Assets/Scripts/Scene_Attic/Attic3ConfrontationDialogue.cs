using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 阶段五：Scene_Attic3 双人揭示对话。
/// 设计原则：不改场景里任何已经搭好的组件布局。脚本在 Scene_Attic3 加载后自动运行，
/// 仅在运行时"按名字"找到玩家搭好的 SpeakerName / SpeakingContent / DialogueBox / 两张立绘并绑定引用。
///
/// 时序：一开始把对峙对话框(DialogueBox)和两张立绘全部隐藏，等待最后一张残页(Page_03)
/// 的独白播完（DialogueManager.CloseAll 里调用 BeginConfrontation）后才显示并开始：
/// 读 5.xlsx；打字机效果；点击推进；打字中点击立即补全；说话人立绘高亮、另一张变暗。
/// </summary>
public class Attic3ConfrontationDialogue : MonoBehaviour
{
    [Header("台词表（Assets/Dialogue/Story/5.xlsx）")]
    public string storyFile = "5";      // 对应 Assets/Dialogue/Story/5.xlsx
    public int startLine = 1;           // 1 = 跳过表头

    [Header("打字机速度（秒/字，与 Keep 一致 = 0.05）")]
    public float typeSpeed = 0.05f;

    [Header("非说话人立绘的淡化透明度")]
    [Range(0f, 1f)] public float dimAlpha = 0.35f;

    [Header("运行时按名字查找的组件（无需在 Scene 里拖拽）")]
    public string speakerNameObj = "SpeakerName";
    public string speakingContentObj = "SpeakingContent";
    public string dialogueBoxObj = "DialogueBox";            // 承载上面两个文本的整个对话面板
    public string heroPortraitObj = "Character1Image";       // 林书予
    public string auntPortraitObj = "Character2Image";       // 林慧宜
    public string exitButtonObj = "ExitButton";              // 对峙期间隐藏，读完再显示
    public string keepButtonObj = "Keep";                    // 最终选择：保留档案
    public string eraseButtonObj = "Erase";                  // 最终选择：抹去记录

    private const string SCENE_NAME = "Scene_Attic3";
    private const string STORY_PATH = "Assets/Dialogue/Story/";
    private const string EXCEL_EXT = ".xlsx";
    private const string SPEAKER_HERO = "林书予";
    private const string SPEAKER_AUNT = "林慧宜";

    private List<ExcelReader.ExcelData> storyData;
    private int currentLine;
    private TMP_Text speakerText;
    private TMP_Text contentText;
    private GameObject dialogueBox;
    private Image heroImage;
    private Image auntImage;
    private GameObject exitButton;
    private Button keepButton;
    private Button eraseButton;

    private Coroutine typeCo;
    private bool typing;
    private bool started;     // 是否已触发开始对峙
    private bool finished;    // 对话是否读完

    // 静态单例：DialogueManager 直接取用，避免 FindObjectOfType 漏掉运行时对象
    private static Attic3ConfrontationDialogue _instance;
    public static Attic3ConfrontationDialogue Instance { get { return _instance; } }

    // 常驻监听每次场景加载。关键：RuntimeInitializeOnLoadMethod(AfterSceneLoad) 只在
    // 游戏启动的第一个场景加载后执行一次，读档 LoadScene 回来时不会重跑。
    // 必须像 GameSettingsAndPause 那样再挂 sceneLoaded，才能在读档回 Scene_Attic3 时重建实例。
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedStatic;
        SceneManager.sceneLoaded += OnSceneLoadedStatic;
        // 首个场景若就是本场景，事件已错过，这里补一次
        OnSceneLoadedStatic(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SCENE_NAME) return;
        // 读档/重进本场景：确保实例存在（旧实例已随上次场景销毁，会重建并走 Initialize 恢复）
        EnsureInstance();
    }

    // 确保实例存在。DialogueManager 触发对峙时调用，作为 AutoBootstrap 未执行的兜底。
    public static Attic3ConfrontationDialogue EnsureInstance()
    {
        if (_instance != null) return _instance;
        // 场景里可能已有（重进/热重载残留），先找回
        GameObject existing = GameObject.Find("__Attic3ConfrontationDialogue__");
        if (existing != null)
        {
            Attic3ConfrontationDialogue c = existing.GetComponent<Attic3ConfrontationDialogue>();
            if (c != null) return c;
        }
        GameObject go = new GameObject("__Attic3ConfrontationDialogue__");
        return go.AddComponent<Attic3ConfrontationDialogue>();
    }

    void Awake()
    {
        _instance = this;
        Initialize();
    }

    // 初始化：按名字找组件、隐藏、读表。放 Awake 里确保 AddComponent 后立即就绪。
    void Initialize()
    {
        // 按名字找玩家搭好的组件，只持有引用，不改任何属性/布局
        speakerText = FindTmp(speakerNameObj);
        contentText = FindTmp(speakingContentObj);
        dialogueBox = FindObjectIncludingInactive(dialogueBoxObj);
        heroImage = FindImage(heroPortraitObj);
        auntImage = FindImage(auntPortraitObj);
        exitButton = FindObjectIncludingInactive(exitButtonObj);
        keepButton = FindButton(keepButtonObj);
        eraseButton = FindButton(eraseButtonObj);

        if (speakerText == null) Debug.LogError("[阶段五] 找不到说话人文本: " + speakerNameObj);
        if (contentText == null) Debug.LogError("[阶段五] 找不到对话文本: " + speakingContentObj);
        if (dialogueBox == null) Debug.LogError("[阶段五] 找不到对话面板: " + dialogueBoxObj);
        if (heroImage == null) Debug.LogWarning("[阶段五] 找不到主角立绘: " + heroPortraitObj);
        if (auntImage == null) Debug.LogWarning("[阶段五] 找不到姑姑立绘: " + auntPortraitObj);

        // 一开始就隐藏：对峙对话框 + 两张立绘，等最后一张残页独白结束后才显示
        if (dialogueBox != null) dialogueBox.SetActive(false);
        if (heroImage != null) heroImage.gameObject.SetActive(false);
        if (auntImage != null) auntImage.gameObject.SetActive(false);

        // 最终选择按钮：对峙对话全部读完后才显示，初始隐藏
        if (keepButton != null) keepButton.gameObject.SetActive(false);
        if (eraseButton != null) eraseButton.gameObject.SetActive(false);

        // 读台词（只读取，不显示）
        string path = STORY_PATH + storyFile + EXCEL_EXT;
        storyData = ExcelReader.ReadExcel(path);
        if (storyData == null || storyData.Count <= startLine)
        {
            Debug.LogError("[阶段五] 台词表读取失败或为空: " + path);
            return;
        }

        // 读档回到本场景：判断"最后一张残页 Page_03 是否已拾取"。
        // 拾取 Page_03 时会先把 id 写进全局存档、再播独白/对峙，所以只要存档里有它，
        // 就说明剧情已走到对峙及之后——读档应直接恢复选择按钮，不再重播残页/独白。
        // 这比"attic3ChoiceReady 标志"可靠：后者只有按钮弹出那一刻才置位，
        // 若玩家在对峙对话途中存档，标志仍是 false 就会漏判。
        bool lastPageCollected = GameProgress.Instance != null && GameProgress.Instance.HasPage("Page_03");
        bool wasAtChoice = GameProgress.Instance != null && GameProgress.Instance.attic3ChoiceReady;
        if (lastPageCollected || wasAtChoice)
        {
            Debug.Log("[阶段五] 读档检测到 Page_03 已收集=" + lastPageCollected
                      + "，选择标志=" + wasAtChoice + " → 恢复选择阶段");
            RestoreChoiceStage();
        }
    }

    // 读档恢复：直接进入最终选择阶段（显示两个按钮，隐藏对话框）
    void RestoreChoiceStage()
    {
        // 找 choice 行（通常最后一行）
        ExcelReader.ExcelData choiceData = default(ExcelReader.ExcelData);
        bool found = false;
        for (int i = storyData.Count - 1; i >= startLine; i--)
        {
            if (string.Equals(storyData[i].speakerName, "choice", System.StringComparison.OrdinalIgnoreCase))
            {
                choiceData = storyData[i];
                found = true;
                break;
            }
        }
        if (!found)
        {
            Debug.LogWarning("[阶段五] 读档恢复：台词表里找不到 choice 行");
            return;
        }

        // 标记为已开始，避免 DialogueManager 的触发协程再调 BeginConfrontation 重播
        started = true;
        // 复刻正常走到选择阶段时的画面：立绘显示、对话框由 ShowChoices 隐藏
        if (heroImage != null) heroImage.gameObject.SetActive(true);
        if (auntImage != null) auntImage.gameObject.SetActive(true);

        ShowChoices(choiceData);
        Debug.Log("[阶段五] 读档恢复：直接进入最终选择阶段");
    }

    void Update()
    {
        // 还没触发 / 已读完 → 不响应点击
        if (!started || finished) return;

        // 与 Keep/Erase 一致：点屏幕任意处都推进/补全对话
        if (Input.GetMouseButtonDown(0))
        {
            OnClick();
        }
    }

    /// <summary>
    /// 由 DialogueManager 在最后一张残页独白播完、面板关闭后调用，开始对峙对话。
    /// </summary>
    public void BeginConfrontation()
    {
        if (started) return;
        if (storyData == null || storyData.Count <= startLine)
        {
            Debug.LogError("[阶段五] 台词表为空，无法开始对峙");
            return;
        }

        started = true;
        // 对峙期间强制隐藏退出按钮，读完后再显示
        if (exitButton != null) exitButton.SetActive(false);
        // 显示对话框与两张立绘
        if (dialogueBox != null) dialogueBox.SetActive(true);
        if (heroImage != null) heroImage.gameObject.SetActive(true);
        if (auntImage != null) auntImage.gameObject.SetActive(true);

        currentLine = startLine;
        ShowCurrentLine();
    }

    // 点击逻辑：打字中 -> 立即补全整句；打完了 -> 下一句
    void OnClick()
    {
        if (typing)
        {
            CompleteLine();
        }
        else
        {
            ShowCurrentLine();
        }
    }

    void ShowCurrentLine()
    {
        // 跳过空行（xlsx 末尾常有隐藏空行）
        while (currentLine < storyData.Count &&
               string.IsNullOrEmpty(storyData[currentLine].speakerName) &&
               string.IsNullOrEmpty(storyData[currentLine].speakingContent))
        {
            currentLine++;
        }

        if (currentLine >= storyData.Count)
        {
            finished = true;
            // 对峙读完：恢复退出按钮，让玩家可离开
            if (exitButton != null) exitButton.SetActive(true);
            return;
        }

        var data = storyData[currentLine];
        currentLine++;

        // choice 行：所有台词读完，弹出最终选择按钮，不再打字
        if (string.Equals(data.speakerName, "choice", System.StringComparison.OrdinalIgnoreCase))
        {
            ShowChoices(data);
            return;
        }

        if (speakerText != null) speakerText.text = data.speakerName;

        // 高亮当前说话人立绘，另一张变暗
        HighlightSpeaker(data.speakerName);

        // 打字机
        if (typeCo != null) StopCoroutine(typeCo);
        typeCo = StartCoroutine(TypeLine(data.speakingContent));
    }

    // ===== 最终选择：对峙读完后显示 Keep / Erase 两个按钮 =====
    // 5.xlsx choice 行列映射（与 ExcelReader 字段对应）：
    //   A列 speakerName = "choice"（标记）
    //   B列 speakingContent  = 按钮1文字（【保留档案】）
    //   C列 backgroundImageFileName = 按钮1目标场景（Keep）
    //   D列 backgroundMusicFileName = 按钮2文字（【抹去记录】）
    //   E列 character1Action = 按钮2目标场景（Erase）
    void ShowChoices(ExcelReader.ExcelData data)
    {
        finished = true;
        // 记住"已到最终选择阶段"：读档回到本场景时直接恢复按钮，不必重播残页/独白/对峙
        if (GameProgress.Instance != null) GameProgress.Instance.attic3ChoiceReady = true;

        // 停止可能的残留打字机
        if (typeCo != null) { StopCoroutine(typeCo); typeCo = null; }
        typing = false;

        // 最终选择阶段：隐藏对话框，只留下两个选择按钮
        if (dialogueBox != null) dialogueBox.SetActive(false);

        SetupChoiceButton(keepButton, data.speakingContent, data.backgroundImageFileName,
                          "保留档案(Keep)");
        SetupChoiceButton(eraseButton, data.backgroundMusicFileName, data.character1Action,
                          "抹去记录(Erase)");

        // 退出按钮保持显示，让玩家在未决定前也能离开
        if (exitButton != null) exitButton.SetActive(true);
    }

    // 配置一个选项按钮：写按钮文字、绑定点击跳场景
    void SetupChoiceButton(Button button, string label, string target, string logTag)
    {
        if (button == null)
        {
            Debug.LogWarning("[阶段五] 选项按钮为空: " + logTag);
            return;
        }

        // 先激活再改文字：按钮初始是隐藏的，inactive 对象下的子文字默认取不到
        button.gameObject.SetActive(true);

        if (!string.IsNullOrEmpty(label))
        {
            TMP_Text labelText = button.GetComponentInChildren<TMP_Text>(true);
            if (labelText != null) labelText.text = label;
            else Debug.LogWarning("[阶段五] 按钮 " + logTag + " 找不到子文字对象");
        }

        button.onClick.RemoveAllListeners();

        if (string.IsNullOrEmpty(target))
        {
            Debug.LogWarning("[阶段五] 选项目标场景为空: " + logTag);
            return;
        }

        // 闭包捕获：用局部副本，避免循环/复用时拿到错值
        string sceneName = target;
        button.onClick.AddListener(() =>
        {
            Debug.Log("[阶段五] 选择 " + logTag + " → 加载场景 " + sceneName);
            SceneManager.LoadScene(sceneName);
        });
    }

    IEnumerator TypeLine(string text)
    {
        typing = true;
        if (contentText != null)
        {
            contentText.text = text;
            contentText.maxVisibleCharacters = 0;
        }
        for (int i = 1; i <= text.Length; i++)
        {
            if (contentText != null) contentText.maxVisibleCharacters = i;
            yield return new WaitForSeconds(typeSpeed);
        }
        typing = false;
    }

    // 打字中点击：立即显示整句（与 Keep/Erase 一致）
    void CompleteLine()
    {
        if (typeCo != null)
        {
            StopCoroutine(typeCo);
            typeCo = null;
        }
        if (contentText != null) contentText.maxVisibleCharacters = contentText.text.Length;
        typing = false;
    }

    void HighlightSpeaker(string speaker)
    {
        SetPortraitAlpha(heroImage, speaker == SPEAKER_HERO ? 1f : dimAlpha);
        SetPortraitAlpha(auntImage, speaker == SPEAKER_AUNT ? 1f : dimAlpha);
    }

    void SetPortraitAlpha(Image img, float alpha)
    {
        if (img == null) return;
        Color c = img.color;
        c.a = alpha;
        img.color = c;
    }

    // ===== 按名字查找组件（运行时绑定，不改场景） =====
    // 注意：GameObject.Find 只能找到 active 对象；这些对象初始被隐藏，必须用
    // Resources.FindObjectsOfTypeAll（含 inactive）查找，再用 scene.IsValid() 排除 prefab 资源。
    GameObject FindObjectIncludingInactive(string name)
    {
        GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == name && all[i].scene.IsValid())
                return all[i];
        }
        return null;
    }

    TMP_Text FindTmp(string name)
    {
        GameObject go = FindObjectIncludingInactive(name);
        return go != null ? go.GetComponent<TMP_Text>() : null;
    }

    Image FindImage(string name)
    {
        GameObject go = FindObjectIncludingInactive(name);
        return go != null ? go.GetComponent<Image>() : null;
    }

    Button FindButton(string name)
    {
        GameObject go = FindObjectIncludingInactive(name);
        return go != null ? go.GetComponent<Button>() : null;
    }
}
