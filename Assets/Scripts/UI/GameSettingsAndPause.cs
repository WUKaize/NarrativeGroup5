using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// =============================================================
//  运行时可用的「设置面板 + ESC 暂停菜单」
//  -------------------------------------------------------------
//  设计原则：
//   1. 全部 UI 在运行时用代码生成，不写进场景文件
//   2. 用 RuntimeInitializeOnLoadMethod + SceneManager.sceneLoaded，
//      每个场景加载后自动生成一次，不需要往场景里挂任何物体
//   3. 主菜单里的「设置」按钮按对象名 "Settings" 自动找到并接管点击
//   4. 设置值用 PlayerPrefs 保存，下次进入自动读回
//  依赖：只用到 UnityEngine / uGUI（项目已有的 EventSystem 会复用）
// =============================================================
public class GameSettingsAndPause : MonoBehaviour
{
    const string MenuSceneName = "MainMenu";

    // PlayerPrefs 键名
    const string KeyVolume = "gs_master_volume";
    const string KeyBrightness = "gs_brightness";

    static Font cachedFont;

    // 运行时生成的 UI
    Image brightnessDim;      // 全屏压暗层（显示亮度）
    GameObject settingsRoot;  // 设置面板根
    GameObject pauseRoot;     // 暂停面板根
    Slider volumeSlider;
    Slider brightnessSlider;
    Text volumeValueText;
    Text brightnessValueText;
    bool settingsFromPause;   // 设置面板是不是从暂停面板打开的
    bool built;

    // 截图存档：按 ESC 的那一刻先抓下"没有暂停 UI 的游玩画面"，
    // 玩家在点「保存游戏」时把这张图写进存档
    byte[] pendingScreenshotBytes;
    Text saveHintText;        // 「已保存」短暂提示（暂停面板上）
    GameObject settingsSaveBtn;  // 设置面板里的「保存游戏」按钮（主菜单下隐藏）

    // ---------------- 启动入口：每个场景加载后自动跑一次 ----------------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        // 第一个场景的 sceneLoaded 事件已经错过，这里补建一次
        CreateHost();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 从暂停状态切场景时，务必把时间、音频恢复正常
        Time.timeScale = 1f;
        AudioListener.pause = false;

        CreateHost();
    }

    static void CreateHost()
    {
        // 每个场景新建一个宿主（随场景销毁，不会重复累积）
        var hostObj = new GameObject("GameUI_SettingsAndPause");
        hostObj.AddComponent<GameSettingsAndPause>();
    }

    void Awake()
    {
        if (built) return;
        built = true;

        EnsureEventSystem();
        BuildBrightnessLayer();
        BuildSaveHint();
        BuildSettingsPanel();
        BuildPausePanel();

        ApplySavedValues();
        BindMainMenuSettingsButton();
    }

    // ---------------- 每帧：ESC 开关面板 ----------------
    void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;

        // 设置面板开着 → 先关设置
        if (settingsRoot != null && settingsRoot.activeSelf)
        {
            HideSettings();
            return;
        }

        // 主菜单里 ESC 不做暂停
        if (IsMenuScene()) return;

        if (pauseRoot != null && pauseRoot.activeSelf)
            ResumeGame();
        else
        {
            // 先抓一张"没有暂停 UI 遮罩"的干净游玩画面，抓完再弹暂停面板。
            // CaptureScreenshotAsTexture 必须在帧末（WaitForEndOfFrame）调用：
            // 直接在 Update 里抓，Unity 往往返回空/全黑纹理，导致存档里没有截图。
            StartCoroutine(CaptureThenPause());
        }
    }

    // 先抓图（此时暂停面板还没显示），再暂停
    System.Collections.IEnumerator CaptureThenPause()
    {
        pendingScreenshotBytes = null;
        yield return new WaitForEndOfFrame();

        try
        {
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null)
            {
                Debug.LogWarning("[SAVE] 截图纹理为空，本次存档将没有画面");
            }
            else
            {
                pendingScreenshotBytes = tex.EncodeToPNG();
                Debug.Log("[SAVE] 抓取游玩画面 " + tex.width + "x" + tex.height
                          + "，" + pendingScreenshotBytes.Length + " 字节");
                Destroy(tex);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SAVE] 抓取游玩画面失败: " + e.Message);
        }

        PauseGame();
    }

    // 兜底：直接从设置面板点保存时现场抓一张（同步，可能带 UI，但至少有图）
    void CaptureGameplayScreenshot()
    {
        pendingScreenshotBytes = null;
        try
        {
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) return;
            pendingScreenshotBytes = tex.EncodeToPNG();
            Destroy(tex);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SAVE] 抓取游玩画面失败: " + e.Message);
        }
    }

    // 「保存游戏」按钮：把缓存的游玩画面 + 当前场景名写进存档
    void SaveGame()
    {
        if (GameProgress.Instance == null)
        {
            ShowSaveHint("存档组件未就绪");
            return;
        }

        // 若缓存为空（例如直接从设置面板点保存），现场再抓一张
        if (pendingScreenshotBytes == null || pendingScreenshotBytes.Length == 0)
            CaptureGameplayScreenshot();

        string sceneName = SceneManager.GetActiveScene().name;
        GameProgress.Instance.SaveSnapshot(pendingScreenshotBytes, sceneName);

        // 直接检查截图文件是否真的写进去了，把结果告诉玩家
        bool shotOk = GameProgress.Instance.HasScreenshotSave;
        ShowSaveHint(shotOk ? "已保存游玩画面" : "已存档，但截图失败（看 Console）");
    }

    // 短暂显示保存提示（用未缩放时间，暂停时也能走）
    void ShowSaveHint(string msg)
    {
        if (saveHintText == null) return;
        saveHintText.text = msg;
        saveHintText.gameObject.SetActive(true);
        StopCoroutine("HideSaveHintLater");
        StartCoroutine(HideSaveHintLater());
    }

    System.Collections.IEnumerator HideSaveHintLater()
    {
        yield return new WaitForSecondsRealtime(2f);
        if (saveHintText != null) saveHintText.gameObject.SetActive(false);
    }

    bool IsMenuScene()
    {
        return SceneManager.GetActiveScene().name == MenuSceneName;
    }

    // ---------------- 面板开关 ----------------
    public void OpenSettingsFromMenu()
    {
        ShowSettings(false);
    }

    void ShowSettings(bool fromPause)
    {
        settingsFromPause = fromPause;
        // 设置面板里也放一个「保存游戏」：只在游戏场景中显示（主菜单下没有游玩画面可存）
        if (settingsSaveBtn != null) settingsSaveBtn.SetActive(!IsMenuScene());
        if (settingsRoot != null) settingsRoot.SetActive(true);
    }

    void HideSettings()
    {
        if (settingsRoot != null) settingsRoot.SetActive(false);
        settingsFromPause = false;
        PlayerPrefs.Save();
    }

    void PauseGame()
    {
        if (pauseRoot != null) pauseRoot.SetActive(true);
        Time.timeScale = 0f;
        AudioListener.pause = true;   // 暂停时把音乐/音效一起停住
    }

    void ResumeGame()
    {
        if (pauseRoot != null) pauseRoot.SetActive(false);
        if (settingsRoot != null) settingsRoot.SetActive(false);
        Time.timeScale = 1f;
        AudioListener.pause = false;
        PlayerPrefs.Save();
    }

    void QuitToMainMenu()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        if (settingsRoot != null) settingsRoot.SetActive(false);
        if (pauseRoot != null) pauseRoot.SetActive(false);

        // 优先用项目已有的淡入淡出跳转
        if (SceneFader.Instance != null)
            SceneFader.Instance.LoadScene(MenuSceneName);
        else
            SceneManager.LoadScene(MenuSceneName);
    }

    // ---------------- 数值应用 / 保存 ----------------
    void ApplySavedValues()
    {
        float volume = PlayerPrefs.GetFloat(KeyVolume, 1f);
        float brightness = PlayerPrefs.GetFloat(KeyBrightness, 1f);

        if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(volume);
        if (brightnessSlider != null) brightnessSlider.SetValueWithoutNotify(brightness);
        if (volumeValueText != null) volumeValueText.text = Mathf.RoundToInt(volume * 100f) + "%";
        if (brightnessValueText != null) brightnessValueText.text = Mathf.RoundToInt(brightness * 100f) + "%";

        ApplyVolume(volume);
        ApplyBrightness(brightness);
    }

    void ApplyVolume(float v)
    {
        AudioListener.volume = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyVolume, Mathf.Clamp01(v));
    }

    void ApplyBrightness(float v)
    {
        v = Mathf.Clamp01(v);
        // 亮度 100% → 无压暗；亮度 0% → 最多压暗 70%
        float alpha = (1f - v) * 0.7f;
        if (brightnessDim != null)
            brightnessDim.color = new Color(0f, 0f, 0f, alpha);

        PlayerPrefs.SetFloat(KeyBrightness, v);
    }

    // ---------------- 主菜单「设置」按钮自动接管 ----------------
    void BindMainMenuSettingsButton()
    {
        var go = GameObject.Find("Settings");
        if (go == null) return;

        var btn = go.GetComponent<Button>();
        if (btn == null) return;

        btn.onClick.RemoveListener(OpenSettingsFromMenu);
        btn.onClick.AddListener(OpenSettingsFromMenu);
    }

    // =============================================================
    //  UI 构建
    // =============================================================
    void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null) return;

        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        go.transform.SetParent(null);
    }

    void BuildBrightnessLayer()
    {
        var canvas = MakeCanvas("BrightnessCanvas", 20);
        var img = NewImage(canvas.transform, "Dim", Color.clear, false);
        Stretch(img.rectTransform);
        brightnessDim = img;
    }

    // 「已保存」提示放在最高层画布：无论从暂停面板还是设置面板点保存都能看见
    void BuildSaveHint()
    {
        var canvas = MakeCanvas("SaveHintCanvas", 230);
        var go = new GameObject("SaveHintText", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(canvas.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(600f, 60f);
        rt.anchoredPosition = new Vector2(0f, 120f);
        saveHintText = go.GetComponent<Text>();
        saveHintText.font = GetFont();
        saveHintText.fontSize = 28;
        saveHintText.alignment = TextAnchor.MiddleCenter;
        saveHintText.color = new Color(0.62f, 0.86f, 0.58f);
        saveHintText.raycastTarget = false;
        saveHintText.text = "";
        go.SetActive(false);
    }

    void BuildSettingsPanel()
    {
        var canvas = MakeCanvas("SettingsCanvas", 220);

        // 全屏半透明底（挡住后面的点击）
        var root = NewImage(canvas.transform, "SettingsRoot", new Color(0f, 0f, 0f, 0.65f), true);
        Stretch(root.rectTransform);
        settingsRoot = root.gameObject;

        // 面板本体
        var panel = NewImage(root.transform, "Panel", new Color(0.12f, 0.10f, 0.08f, 0.96f), true);
        Center(panel.rectTransform, new Vector2(760f, 430f));
        NewText(panel.transform, "Title", "设 置  /  SETTINGS", 38, TextAnchor.MiddleCenter,
            new Vector2(0f, 152f), new Vector2(700f, 56f), new Color(0.93f, 0.85f, 0.7f));

        // 行1：主音量
        NewText(panel.transform, "VolumeLabel", "主音量", 30, TextAnchor.MiddleLeft,
            new Vector2(-245f, 60f), new Vector2(210f, 44f), new Color(0.92f, 0.9f, 0.86f));
        volumeSlider = NewSlider(panel.transform, new Vector2(30f, 60f), new Vector2(300f, 26f));
        volumeValueText = NewText(panel.transform, "VolumeValue", "100%", 26, TextAnchor.MiddleLeft,
            new Vector2(235f, 60f), new Vector2(90f, 40f), new Color(0.85f, 0.7f, 0.42f));
        volumeSlider.onValueChanged.AddListener(v =>
        {
            if (volumeValueText != null) volumeValueText.text = Mathf.RoundToInt(v * 100f) + "%";
            ApplyVolume(v);
        });

        // 行2：显示亮度
        NewText(panel.transform, "BrightLabel", "显示亮度", 30, TextAnchor.MiddleLeft,
            new Vector2(-245f, -20f), new Vector2(210f, 44f), new Color(0.92f, 0.9f, 0.86f));
        brightnessSlider = NewSlider(panel.transform, new Vector2(30f, -20f), new Vector2(300f, 26f));
        brightnessValueText = NewText(panel.transform, "BrightValue", "100%", 26, TextAnchor.MiddleLeft,
            new Vector2(235f, -20f), new Vector2(90f, 40f), new Color(0.85f, 0.7f, 0.42f));
        brightnessSlider.onValueChanged.AddListener(v =>
        {
            if (brightnessValueText != null) brightnessValueText.text = Mathf.RoundToInt(v * 100f) + "%";
            ApplyBrightness(v);
        });

        // 保存游戏按钮（游戏场景才显示，主菜单下由 ShowSettings 隐藏）
        var saveBtn = NewButton(panel.transform, "SaveBtn", "保 存 游 戏", new Vector2(0f, -85f), new Vector2(300f, 60f),
            new Color(0.34f, 0.44f, 0.32f), SaveGame);
        settingsSaveBtn = saveBtn.gameObject;

        // 返回按钮
        NewButton(panel.transform, "BackBtn", "返 回", new Vector2(0f, -150f), new Vector2(220f, 62f),
            new Color(0.55f, 0.42f, 0.26f), () =>
            {
                PlayerPrefs.Save();
                HideSettings();
            });

        settingsRoot.SetActive(false);
    }

    void BuildPausePanel()
    {
        var canvas = MakeCanvas("PauseCanvas", 210);

        var root = NewImage(canvas.transform, "PauseRoot", new Color(0f, 0f, 0f, 0.6f), true);
        Stretch(root.rectTransform);
        pauseRoot = root.gameObject;

        var panel = NewImage(root.transform, "Panel", new Color(0.12f, 0.10f, 0.08f, 0.96f), true);
        Center(panel.rectTransform, new Vector2(560f, 540f));
        NewText(panel.transform, "Title", "已 暂 停  /  PAUSED", 36, TextAnchor.MiddleCenter,
            new Vector2(0f, 200f), new Vector2(500f, 54f), new Color(0.93f, 0.85f, 0.7f));

        NewButton(panel.transform, "ResumeBtn", "继续游戏", new Vector2(0f, 112f), new Vector2(360f, 64f),
            new Color(0.55f, 0.42f, 0.26f), ResumeGame);

        NewButton(panel.transform, "SaveBtn", "保 存 游 戏", new Vector2(0f, 30f), new Vector2(360f, 64f),
            new Color(0.34f, 0.44f, 0.32f), SaveGame);

        NewButton(panel.transform, "SettingsBtn", "设 置", new Vector2(0f, -52f), new Vector2(360f, 64f),
            new Color(0.40f, 0.33f, 0.24f), () => ShowSettings(true));

        NewButton(panel.transform, "MainMenuBtn", "退出到主菜单", new Vector2(0f, -134f), new Vector2(360f, 64f),
            new Color(0.32f, 0.24f, 0.18f), QuitToMainMenu);

        pauseRoot.SetActive(false);
    }

    // ---------------- 通用小工具 ----------------
    Canvas MakeCanvas(string name, int sortingOrder)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(null, false);

        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    Image NewImage(Transform parent, string name, Color color, bool raycast)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    Text NewText(Transform parent, string name, string content, int size, TextAnchor anchor,
        Vector2 pos, Vector2 sizeDelta, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        var t = go.GetComponent<Text>();
        t.font = GetFont();
        t.text = content;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = sizeDelta;
        rt.anchoredPosition = pos;
        return t;
    }

    Button NewButton(Transform parent, string name, string label, Vector2 pos, Vector2 sizeDelta, Color bg, Action onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = sizeDelta;
        rt.anchoredPosition = pos;

        var img = go.GetComponent<Image>();
        img.color = bg;

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null) btn.onClick.AddListener(() => onClick());

        NewText(go.transform, "Label", label, 30, TextAnchor.MiddleCenter,
            Vector2.zero, sizeDelta, new Color(0.98f, 0.95f, 0.88f));

        return btn;
    }

    Slider NewSlider(Transform parent, Vector2 pos, Vector2 sizeDelta)
    {
        var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = sizeDelta;
        rt.anchoredPosition = pos;

        // 背景条
        var bg = NewImage(rt, "Background", new Color(0.18f, 0.15f, 0.12f, 0.9f), true);
        Stretch(bg.rectTransform);

        // 填充区
        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(rt, false);
        var fillAreaRt = fillArea.GetComponent<RectTransform>();
        Stretch(fillAreaRt, 0f, -4f, 0f, 4f);
        fillAreaRt.offsetMin = new Vector2(6f, 3f);
        fillAreaRt.offsetMax = new Vector2(-6f, -3f);

        var fill = NewImage(fillAreaRt, "Fill", new Color(0.85f, 0.70f, 0.42f, 1f), false);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = Vector2.zero;
        fill.rectTransform.offsetMax = Vector2.zero;

        var slider = go.GetComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.targetGraphic = bg;
        slider.transition = Selectable.Transition.None;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;

        return slider;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    static void Center(RectTransform rt, Vector2 sizeDelta)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = sizeDelta;
        rt.anchoredPosition = Vector2.zero;
    }

    static Font GetFont()
    {
        if (cachedFont != null) return cachedFont;

        // 用系统中文字体（Windows 上优先微软雅黑），保证中文不会显示成方块
        cachedFont = Font.CreateDynamicFontFromOSFont(
            new[] { "Microsoft YaHei", "微软雅黑", "SimHei", "SimSun", "Noto Sans CJK SC", "PingFang SC", "Arial" }, 28);

        if (cachedFont == null)
            cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        return cachedFont;
    }
}
