using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

// 结局序列管理器（两段式，都在当前场景内切换，不做 SceneManager.LoadScene）：
//   第 1 段：结局残页——记忆回响遮罩 + 羊皮纸文本框 + 结局文字（打字机，不可跳过）
//   第 2 段：最终画面——12.jpg 全屏背景 + lsyPeace 立绘 + 内心独白（打字机，不可跳过，打完停住）
// 挂在场景任意对象上即可（Keep 场景挂在 VNManager 对象上）。
// 交互：打字中点击一律忽略；第 1 段打完后点击进入第 2 段；第 2 段打完后点击无反应（结尾定格）。
public class EndingPageManager : MonoBehaviour
{
    [Header("场景内预置的结局文字 UI（推荐：可在 Scene 视图直接拖拽布局）")]
    public GameObject endingPageRoot;                    // 场景里搭好的结局页根对象；编辑时可见可拖，运行时自动隐藏
    public TextMeshProUGUI endingPageText;               // 场景里搭好的结局正文 TMP（拖它/它的父节点改布局）

    [Header("场景内预置的最终画面 UI（推荐：可在 Scene 视图直接拖拽布局）")]
    public GameObject finalSceneRoot;                    // 第2段最终画面根对象；编辑时可见可拖，运行时自动隐藏
    public Image finalCharacterImage;                    // 场景里的 lsyPeace 立绘（拖它改布局/大小）
    public TextMeshProUGUI finalMonologueTextMesh;       // 场景里的独白 TMP（字号/颜色由你在 Inspector 里改，代码不覆盖）

    [Header("字体（决定中文是否正常显示，动态创建回退时用）")]
    public TMP_FontAsset endingFont;                     // 拖入中文字体，如 FZSTK SDF 2

    [Header("第1段：结局残页（Resources/Images/Background/ 下）")]
    public string maskSpriteName = "EndingMask";        // 记忆回响遮罩
    public string textBoxSpriteName = "EndingTextBox";  // 结局文本框（羊皮纸框）
    [TextArea(3, 10)]
    public string endingText = "";                       // 结局残页正文（可由 VNManager 传入覆盖）
    public float textFontSize = 44f;
    public Color textColor = new Color(0.18f, 0.14f, 0.10f, 1f); // 深褐色，配羊皮纸

    [Header("第1段布局：羊皮纸框（实时可调）")]
    public float boxWidth = 2000f;                       // 文本框宽度（高度按图片比例自动算）
    public Vector2 boxPosition = Vector2.zero;           // 整框偏移：x 右正左负，y 上正下负
    public Vector2 textPaddingMin = new Vector2(20, 20);  // 文字离框「左下」边的距离
    public Vector2 textPaddingMax = new Vector2(-20, -20); // 文字离框「右上」边的距离（用负数）

    [Header("第2段：最终画面（Resources/Images/ 下，注意路径）")]
    public string finalBackgroundSpriteName = "12";      // Background/12.jpg
    public string finalCharacterSpriteName = "lsyPeace"; // Character/lsyPeace.png
    [TextArea(3, 6)]
    public string finalMonologueText = "我合上档案。故事没有被擦掉，它会安静躺在纸页之间，等待下一个翻开它的人。";
    public float monologueFontSize = 40f;
    public Color monologueColor = new Color(1f, 0.96f, 0.88f, 1f); // 米白，配暗色阁楼背景

    [Header("第2段布局：立绘（锚点 0~1，实时可调）")]
    public Vector2 characterAnchorMin = new Vector2(0.30f, 0.02f); // 立绘区域左下角
    public Vector2 characterAnchorMax = new Vector2(0.70f, 0.92f); // 立绘区域右上角

    [Header("第2段布局：独白字幕（锚点 0~1，实时可调）")]
    public Vector2 monologueAnchorMin = new Vector2(0.10f, 0.04f); // 字幕区域左下角
    public Vector2 monologueAnchorMax = new Vector2(0.90f, 0.24f); // 字幕区域右上角

    [Header("打字机")]
    public float typeSpeed = 0.04f;                      // 每个字间隔秒数

    [Header("全程音乐（Resources/Audio/ 下，不带扩展名）")]
    public string endingMusicName = "Audio/Music/夏日晚上背景音乐"; // 对话开始就循环播放，贯穿对话和结局
    [Range(0f, 1f)] public float endingMusicVolume = 1f;             // 音量
    public bool stopSceneAudioOnStart = false;                       // 开始播放时停掉 VNManager 原有背景音乐/语音
    public bool stopMusicWhenFinishes = false;                       // 独白打完后是否停止（默认继续循环，作为结尾氛围）

    [Header("游戏结束收尾（独白打完→点击显示提示→再点击回主菜单）")]
    public string gameOverMessage = "游戏结束";                      // 提示文字
    public string mainMenuSceneName = "MainMenu";                    // 再点击回到的场景
    public TMP_FontAsset gameOverFont;                               // 提示字体（留空则用 endingFont）

    // ===== 状态 =====
    private enum Phase { None, EndingPage, FinalScene, GameOver }
    private Phase phase = Phase.None;
    private bool isTyping = false;
    private Coroutine typingCoroutine;

    private GameObject endingRoot;    // 第1段 UI 根
    private GameObject finalRoot;     // 第2段 UI 根
    private TextMeshProUGUI endingTmp;
    private TextMeshProUGUI monologueTmp;
    private AudioSource endingAudioSource; // 结局音乐（挂在自己身上，两段共用）
    private bool useScenePage = false;     // 第1段是否使用场景里预置的 UI
    private bool useSceneFinal = false;    // 第2段是否使用场景里预置的 UI
    private GameObject gameOverRoot;       // 第3段：游戏结束提示（动态创建）

    void Awake()
    {
        // 场景预置的 UI 在编辑时可见（方便拖布局），运行一开始先隐藏
        if (endingPageRoot != null) endingPageRoot.SetActive(false);
        if (finalSceneRoot != null) finalSceneRoot.SetActive(false);
    }

    // 由 VNManager 在触发句打完后调用：开始第 1 段
    public void Show(string content = null)
    {
        if (phase != Phase.None) return;

        string text = string.IsNullOrEmpty(content) ? endingText : content;
        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("EndingPageManager: 场景里找不到 Canvas，无法显示结局序列");
            return;
        }

        phase = Phase.EndingPage;
        PlayMusic();                       // 兜底：若音乐尚未开始（如直接调 Show）则在此启动；已在播则不重头

        if (endingPageRoot != null && endingPageText != null)
        {
            // 优先：使用场景里搭好的 UI，布局完全由你在 Scene 视图里拖出来的 RectTransform 决定
            useScenePage = true;
            endingTmp = endingPageText;
            endingPageRoot.SetActive(true);
            SetupTmp(endingTmp, textFontSize, textColor); // 仅字体/字号/颜色/对齐，不动 RectTransform
        }
        else
        {
            // 回退：没有预置 UI 时，仍按旧逻辑动态创建
            useScenePage = false;
            BuildEndingPage(canvas.transform, text);
        }
        StartTyping(endingTmp, text);
        Debug.Log("结局序列：第1段结局残页（打字中，不可跳过，布局来自场景预置 UI）");
    }

    // 播放全程音乐：由 VNManager.Start() 在对话一开始调用，Show() 里再兜底调一次。
    // 已在播放时直接返回，所以对话→结局→独白不会重头播。
    public void PlayMusic()
    {
        if (endingAudioSource != null && endingAudioSource.isPlaying) return;

        // 可选：停掉 VNManager 原有的背景音乐/语音，避免两段音乐叠加
        if (stopSceneAudioOnStart)
        {
            VNManager vn = FindObjectOfType<VNManager>();
            if (vn != null)
            {
                if (vn.backgroundMusic != null) vn.backgroundMusic.Stop();
                if (vn.vocalAudio != null) vn.vocalAudio.Stop();
            }
        }

        if (string.IsNullOrEmpty(endingMusicName)) return;

        AudioClip clip = Resources.Load<AudioClip>(endingMusicName);
        if (clip == null)
        {
            Debug.LogWarning("EndingPageManager: 未找到结局音乐 Resources/" + endingMusicName);
            return;
        }

        if (endingAudioSource == null)
        {
            // 始终新建专用音源：结局管理器和 VNManager 挂在同一个对象上，
            // 用 GetComponent 可能拿到对话的背景音乐/语音 AudioSource 并把它覆盖掉
            endingAudioSource = gameObject.AddComponent<AudioSource>();
        }
        endingAudioSource.clip = clip;
        endingAudioSource.loop = true;
        endingAudioSource.volume = endingMusicVolume;
        endingAudioSource.playOnAwake = false;
        endingAudioSource.Play();
    }

    void StopEndingMusic()
    {
        if (endingAudioSource != null) endingAudioSource.Stop();
    }

    // ---------- 构建第 1 段：结局残页 ----------
    void BuildEndingPage(Transform parent, string text)
    {
        // 根节点：铺满全屏，放在最上层盖住对话 UI
        endingRoot = new GameObject("EndingOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        endingRoot.transform.SetParent(parent, false);
        RectTransform rootRt = endingRoot.GetComponent<RectTransform>();
        StretchFull(rootRt);
        Image rootImage = endingRoot.GetComponent<Image>();
        rootImage.color = new Color(0, 0, 0, 0.01f); // 几乎透明，用于接收点击
        endingRoot.transform.SetAsLastSibling();

        // 1. 记忆回响遮罩（全屏）
        GameObject maskGo = new GameObject("EndingMask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        maskGo.transform.SetParent(endingRoot.transform, false);
        RectTransform maskRt = maskGo.GetComponent<RectTransform>();
        StretchFull(maskRt);
        Image maskImg = maskGo.GetComponent<Image>();
        Sprite maskSprite = Resources.Load<Sprite>("Images/Background/" + maskSpriteName);
        if (maskSprite != null) maskImg.sprite = maskSprite;
        maskImg.preserveAspect = false;

        // 2. 结局文本框（羊皮纸框，居中，按图片比例缩放）
        GameObject boxGo = new GameObject("EndingTextBox", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        boxGo.transform.SetParent(endingRoot.transform, false);
        RectTransform boxRt = boxGo.GetComponent<RectTransform>();
        boxRt.anchorMin = boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.pivot = new Vector2(0.5f, 0.5f);
        boxRt.anchoredPosition = boxPosition;
        boxRt.localScale = Vector3.one;
        Image boxImg = boxGo.GetComponent<Image>();
        Sprite boxSprite = Resources.Load<Sprite>("Images/Background/" + textBoxSpriteName);
        if (boxSprite != null) boxImg.sprite = boxSprite;
        boxImg.preserveAspect = true;

        boxRt.sizeDelta = boxSprite != null
            ? new Vector2(boxWidth, boxWidth * (float)boxSprite.rect.height / boxSprite.rect.width)
            : new Vector2(boxWidth, 700f);

        // 3. 结局文字（框内，四边留边距）
        GameObject textGo = new GameObject("EndingText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(boxGo.transform, false);
        RectTransform textRt = textGo.GetComponent<RectTransform>();
        StretchFull(textRt);
        textRt.offsetMin = textPaddingMin;
        textRt.offsetMax = textPaddingMax;
        endingTmp = textGo.GetComponent<TextMeshProUGUI>();
        SetupTmp(endingTmp, textFontSize, textColor);
    }

    // ---------- 构建第 2 段：最终画面 ----------
    void BuildFinalScene(Transform parent)
    {
        finalRoot = new GameObject("FinalSceneOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        finalRoot.transform.SetParent(parent, false);
        RectTransform rootRt = finalRoot.GetComponent<RectTransform>();
        StretchFull(rootRt);
        Image rootImage = finalRoot.GetComponent<Image>();
        rootImage.color = new Color(0, 0, 0, 0.01f);
        finalRoot.transform.SetAsLastSibling();

        // 1. 12.jpg 全屏背景（铺满，与场景原有背景图一致）
        GameObject bgGo = new GameObject("FinalBackground", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(finalRoot.transform, false);
        StretchFull(bgGo.GetComponent<RectTransform>());
        Image bgImg = bgGo.GetComponent<Image>();
        Sprite bgSprite = Resources.Load<Sprite>("Images/Background/" + finalBackgroundSpriteName);
        if (bgSprite != null)
        {
            bgImg.sprite = bgSprite;
            bgImg.preserveAspect = false;
        }
        else
        {
            Debug.LogWarning("EndingPageManager: 未找到背景 Images/Background/" + finalBackgroundSpriteName);
        }

        // 2. lsyPeace 立绘（居中偏下，按比例缩放，不拉伸）
        GameObject charGo = new GameObject("FinalCharacter", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        charGo.transform.SetParent(finalRoot.transform, false);
        RectTransform charRt = charGo.GetComponent<RectTransform>();
        charRt.anchorMin = characterAnchorMin;
        charRt.anchorMax = characterAnchorMax;
        charRt.pivot = new Vector2(0.5f, 0.5f);
        charRt.anchoredPosition = Vector2.zero;
        charRt.offsetMin = Vector2.zero;
        charRt.offsetMax = Vector2.zero;
        charRt.localScale = Vector3.one;
        Image charImg = charGo.GetComponent<Image>();
        Sprite charSprite = Resources.Load<Sprite>("Images/Character/" + finalCharacterSpriteName);
        if (charSprite != null) charImg.sprite = charSprite;
        charImg.preserveAspect = true;
        if (charSprite == null) Debug.LogWarning("EndingPageManager: 未找到立绘 Images/Character/" + finalCharacterSpriteName);

        // 3. 内心独白文字（底部字幕区，居上层，米白+描边保证暗背景可读）
        GameObject textGo = new GameObject("FinalMonologue", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(finalRoot.transform, false);
        RectTransform textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = monologueAnchorMin;
        textRt.anchorMax = monologueAnchorMax;
        textRt.offsetMin = Vector2.zero;
        textRt.offsetMax = Vector2.zero;
        monologueTmp = textGo.GetComponent<TextMeshProUGUI>();
        SetupTmp(monologueTmp, monologueFontSize, monologueColor);
        // 深色描边，提升在暗背景上的可读性
        Outline outline = textGo.AddComponent<Outline>();
        outline.effectColor = new Color(0, 0, 0, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
    }

    // 统一配置 TMP（字体 / 字号 / 颜色 / 居中 / 换行）
    void SetupTmp(TextMeshProUGUI tmp, float size, Color color)
    {
        if (endingFont != null) tmp.font = endingFont; // 关键：指定中文字体，否则默认字体无中文字形会乱码
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = true;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
    }

    // 打字机：用 maxVisibleCharacters 逐字显示，不可跳过
    IEnumerator TypeText(TextMeshProUGUI tmp, string text)
    {
        isTyping = true;
        if (tmp == null) { isTyping = false; yield break; }
        tmp.text = text;
        tmp.maxVisibleCharacters = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            tmp.maxVisibleCharacters = i;
            yield return new WaitForSeconds(typeSpeed);
        }
        isTyping = false;
    }

    void StartTyping(TextMeshProUGUI tmp, string text)
    {
        if (typingCoroutine != null) StopCoroutine(typingCoroutine);
        typingCoroutine = StartCoroutine(TypeText(tmp, text));
    }

    void Update()
    {
        if (phase == Phase.None) return;
        if (isTyping) return;                       // 打字中：点击一律忽略（不可跳过）
        if (!Input.GetMouseButtonDown(0)) return;

        if (phase == Phase.EndingPage)
        {
            // 第1段打完 → 点击进入第2段最终画面
            // 场景预置 UI 只隐藏不销毁（销毁会丢掉场景里的对象和布局）
            if (useScenePage)
            {
                if (endingPageRoot != null) endingPageRoot.SetActive(false);
            }
            else if (endingRoot != null) { Destroy(endingRoot); endingRoot = null; }
            Canvas canvas = FindObjectOfType<Canvas>();
            if (canvas == null) { Debug.LogError("EndingPageManager: 找不到 Canvas，无法显示最终画面"); return; }
            phase = Phase.FinalScene;
            if (finalSceneRoot != null && finalMonologueTextMesh != null)
            {
                // 优先：使用场景里搭好的最终画面，立绘/独白布局都由你在 Scene 视图里拖出来
                useSceneFinal = true;
                monologueTmp = finalMonologueTextMesh;
                finalSceneRoot.SetActive(true);
                // 注意：这里不调用 SetupTmp，字体/字号/颜色/对齐完全保留你在 Inspector 里的设置
            }
            else
            {
                // 回退：没有预置 UI 时按旧逻辑动态创建
                useSceneFinal = false;
                BuildFinalScene(canvas.transform);
            }
            StartTyping(monologueTmp, finalMonologueText);
            Debug.Log("结局序列：第2段最终画面（独白打字中，不可跳过）");
        }
        else if (phase == Phase.FinalScene)
        {
            // 独白打完后，玩家再点一下 → 显示"游戏结束"提示
            ShowGameOver();
        }
        else if (phase == Phase.GameOver)
        {
            // 游戏结束提示显示后，再点一下 → 回主菜单
            ReturnToMainMenu();
        }
    }

    // ---------- 第3段：游戏结束提示（独白打完→点击后出现） ----------
    void ShowGameOver()
    {
        phase = Phase.GameOver;

        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("EndingPageManager: 找不到 Canvas，无法显示游戏结束提示");
            return;
        }

        // 全屏半透明遮罩 + 居中的"游戏结束"文字，盖在最上层
        gameOverRoot = new GameObject("GameOverOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        gameOverRoot.transform.SetParent(canvas.transform, false);
        StretchFull(gameOverRoot.GetComponent<RectTransform>());
        Image overlay = gameOverRoot.GetComponent<Image>();
        overlay.color = new Color(0f, 0f, 0f, 0.82f);   // 深色遮罩，压住最终画面
        gameOverRoot.transform.SetAsLastSibling();

        GameObject textGo = new GameObject("GameOverText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(gameOverRoot.transform, false);
        StretchFull(textGo.GetComponent<RectTransform>());
        TextMeshProUGUI tmp = textGo.GetComponent<TextMeshProUGUI>();
        TMP_FontAsset font = gameOverFont != null ? gameOverFont : endingFont;
        if (font != null) tmp.font = font;              // 关键：中文字体，否则"游戏结束"乱码
        tmp.text = gameOverMessage;
        tmp.fontSize = 96f;
        tmp.color = new Color(1f, 1f, 1f, 1f);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        // 进入游戏结束阶段时按配置停音乐（默认继续循环）
        if (stopMusicWhenFinishes) StopEndingMusic();
        Debug.Log("结局序列：游戏结束提示（再点击回主菜单）");
    }

    void ReturnToMainMenu()
    {
        StopEndingMusic();                              // 离开场景前停掉专用音乐
        if (string.IsNullOrEmpty(mainMenuSceneName))
        {
            Debug.LogWarning("EndingPageManager: 主菜单场景名为空，无法返回");
            return;
        }
        Debug.Log("结局序列：返回主菜单 " + mainMenuSceneName);
        SceneManager.LoadScene(mainMenuSceneName);
    }

    // 把 RectTransform 铺满父节点
    void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;
    }

    // VNManager 用它判断：结局序列期间屏蔽对话推进（两段都算“正在显示”）
    public bool IsShowing()
    {
        return phase != Phase.None;
    }

    // 保险：外部若要强制结束整个序列
    public void Close()
    {
        StopEndingMusic();
        if (typingCoroutine != null) { StopCoroutine(typingCoroutine); typingCoroutine = null; }
        if (useScenePage)
        {
            if (endingPageRoot != null) endingPageRoot.SetActive(false);
        }
        else if (endingRoot != null) { Destroy(endingRoot); endingRoot = null; }
        if (useSceneFinal)
        {
            if (finalSceneRoot != null) finalSceneRoot.SetActive(false);
        }
        else if (finalRoot != null) { Destroy(finalRoot); finalRoot = null; }
        if (gameOverRoot != null) { Destroy(gameOverRoot); gameOverRoot = null; }
        endingTmp = null;
        monologueTmp = null;
        isTyping = false;
        phase = Phase.None;
    }
}
