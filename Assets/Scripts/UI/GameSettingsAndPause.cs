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
            PauseGame();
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
        Center(panel.rectTransform, new Vector2(560f, 440f));
        NewText(panel.transform, "Title", "已 暂 停  /  PAUSED", 36, TextAnchor.MiddleCenter,
            new Vector2(0f, 150f), new Vector2(500f, 54f), new Color(0.93f, 0.85f, 0.7f));

        NewButton(panel.transform, "ResumeBtn", "继续游戏", new Vector2(0f, 60f), new Vector2(360f, 64f),
            new Color(0.55f, 0.42f, 0.26f), ResumeGame);

        NewButton(panel.transform, "SettingsBtn", "设 置", new Vector2(0f, -22f), new Vector2(360f, 64f),
            new Color(0.40f, 0.33f, 0.24f), () => ShowSettings(true));

        NewButton(panel.transform, "MainMenuBtn", "退出到主菜单", new Vector2(0f, -104f), new Vector2(360f, 64f),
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
