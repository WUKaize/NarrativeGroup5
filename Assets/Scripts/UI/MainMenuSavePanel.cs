using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// =============================================================
//  主菜单存档面板（运行时生成 UI，不改场景文件）
//  -------------------------------------------------------------
//  · 按「物体名」自动找到主菜单里的按钮并接管点击：
//      读取存档 → 打开这个面板（显示已收集的残页缩略图 + 正文）
//      继续游戏 → 回到存档点（按钮第一次不显示，玩过之后回主菜单才显示）
//  · 注意：场景里按钮的 OnClick 是空的也没关系，运行时用
//    button.onClick.AddListener(...) 挂上就行（不进场景序列化）
// =============================================================
public class MainMenuSavePanel : MonoBehaviour
{
    const string MenuScene = "MainMenu";

    // 主菜单里按钮"物体名"候选（按顺序找）
    static readonly string[] LoadButtonNames = { "读取存档", "LoadButton", "Save" };
    static readonly string[] ContinueButtonNames = { "ContinueGame", "ContinueButton", "继续游戏" };

    static MainMenuSavePanel host;
    static Font cachedFont;

    GameObject panelRoot;
    Transform thumbRow;
    Text bodyText;
    Text savePointText;
    Image screenshotImage;        // 上次游玩画面
    Text screenshotPlaceholder;   // 没有截图时的占位文字
    Sprite loadedScreenshotSprite; // 当前显示的截图（Refresh 时先销毁旧的）
    bool built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (host != null) return;
        var go = new GameObject("MainMenuSavePanel(Auto)");
        DontDestroyOnLoad(go);
        host = go.AddComponent<MainMenuSavePanel>();
    }

    void Awake()
    {
        if (host != null && host != this) { Destroy(gameObject); return; }
        host = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        if (SceneManager.GetActiveScene().name == MenuScene) StartCoroutine(HookNextFrame());
    }

    void OnDestroy()
    {
        if (host == this) SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == MenuScene) StartCoroutine(HookNextFrame());
    }

    // 等主菜单 UI 生成完再接管按钮
    IEnumerator HookNextFrame()
    {
        yield return null;
        yield return null;

        if (SceneManager.GetActiveScene().name != MenuScene) yield break;

        EnsureEventSystem();
        HookMenuButtons();
    }

    // ---------------- 接管主菜单按钮 ----------------
    void HookMenuButtons()
    {
        // 1) 读取存档 → 打开存档面板
        Button loadBtn = FindButtonByLabel("读取存档");
        if (loadBtn == null) loadBtn = FindButtonOn(FindInScene(LoadButtonNames));
        if (loadBtn == null) loadBtn = FindButtonOn(GameObject.Find("Save"));

        if (loadBtn != null)
        {
            loadBtn.onClick.RemoveAllListeners();
            loadBtn.onClick.AddListener(OpenPanel);
            Debug.Log("[SAVE] 已接管「读取存档」按钮：" + loadBtn.gameObject.name);
        }
        else
        {
            Debug.LogWarning("[SAVE] 主菜单里没找到「读取存档」按钮");
        }

        // 2) 继续游戏 → 回存档点；首次启动（没有存档）时隐藏
        Button continueBtn = FindButtonByLabel("继续游戏");
        if (continueBtn == null) continueBtn = FindButtonOn(FindInScene(ContinueButtonNames));

        if (continueBtn != null)
        {
            continueBtn.onClick.RemoveAllListeners();
            continueBtn.onClick.AddListener(ContinueGame);

            GameObject visualRoot = continueBtn.gameObject;

            // 第一屏（刚启动、还没进过游戏）不显示；走进游戏再回主菜单才显示
            bool show = GameProgress.Instance != null
                        && GameProgress.Instance.enteredGameThisSession
                        && GameProgress.Instance.HasSave;
            visualRoot.SetActive(show);
            Debug.Log("[SAVE] 已接管「继续游戏」按钮：" + visualRoot.name + "，显示=" + show);
        }
        else
        {
            Debug.Log("[SAVE] 主菜单里没有「继续游戏」按钮（不影响读取存档）");
        }
    }

    // 按按钮上显示的文字找按钮（最稳：不依赖物体名，空 OnClick 也能接管）
    static Button FindButtonByLabel(string keyword)
    {
        if (string.IsNullOrEmpty(keyword)) return null;

        Button[] all = FindObjectsOfType<Button>(true);
        if (all == null) return null;

        foreach (Button b in all)
        {
            if (b == null) continue;
            if (IsInSavePanel(b.transform)) continue;

            foreach (var t in b.GetComponentsInChildren<TMP_Text>(true))
                if (t.text != null && t.text.Replace(" ", "").Contains(keyword)) return b;

            foreach (var t in b.GetComponentsInChildren<Text>(true))
                if (t.text != null && t.text.Replace(" ", "").Contains(keyword)) return b;
        }
        return null;
    }

    static bool IsInSavePanel(Transform t)
    {
        Transform root = t;
        while (root.parent != null) root = root.parent;
        return root.name == "SavePanelCanvas";
    }

    // 在当前场景里按名字找物体（连"未激活"的物体也能找到，方便给隐藏按钮预先挂事件）
    static GameObject FindInScene(string[] names)
    {
        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
        foreach (string n in names)
        {
            foreach (GameObject root in roots)
            {
                GameObject found = FindDeep(root.transform, n);
                if (found != null) return found;
            }
        }
        return null;
    }

    static GameObject FindDeep(Transform t, string name)
    {
        if (t.name == name) return t.gameObject;
        for (int i = 0; i < t.childCount; i++)
        {
            GameObject found = FindDeep(t.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    // 物体名字可能只是按钮里的文字：自己→父级→子级 依次找带 Button 的那一层
    static Button FindButtonOn(GameObject obj)
    {
        if (obj == null) return null;

        Button btn = obj.GetComponent<Button>();
        if (btn != null) return btn;

        btn = obj.GetComponentInParent<Button>();
        if (btn != null) return btn;

        return obj.GetComponentInChildren<Button>(true);
    }

    // ---------------- 继续游戏 ----------------
    void ContinueGame()
    {
        string sceneName = null;
        if (GameProgress.Instance != null) sceneName = GameProgress.Instance.SnapshotScene;

        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogWarning("[SAVE] 没有存档点，默认从第一个阁楼开始");
            sceneName = "Scene_Attic";
        }

        // 保存的存档点就是把截图存下来时所在的场景，直接回到那里
        Debug.Log("[SAVE] 读取存档 → 回到 " + sceneName);
        LoadSceneSafe(sceneName);
    }

    void LoadSceneSafe(string sceneName)
    {
        if (SceneFader.Instance != null)
        {
            SceneFader.Instance.LoadScene(sceneName);
            return;
        }
        SceneManager.LoadScene(sceneName);
    }

    // ---------------- 供外部调用 ----------------
    // 主菜单「读取存档」按钮可以直接调这个（不需要管有没有宿主）
    public static void OpenSavePanel()
    {
        if (host == null)
        {
            var go = new GameObject("MainMenuSavePanel(Auto)");
            DontDestroyOnLoad(go);
            go.AddComponent<MainMenuSavePanel>();
        }
        if (host != null) host.OpenPanel();
    }

    // ---------------- 面板 ----------------
    void OpenPanel()
    {
        // 面板 Canvas 是随场景销毁的，回到主菜单后要重建
        if (panelRoot == null) built = false;

        if (!built) BuildPanel();
        if (panelRoot == null) return;

        RefreshContent();
        panelRoot.SetActive(true);
    }

    void ClosePanel()
    {
        if (panelRoot != null) panelRoot.SetActive(false);
    }

    void RefreshContent()
    {
        // ---------- 存档地点 + 时间 ----------
        if (savePointText != null)
        {
            string scene = (GameProgress.Instance != null) ? GameProgress.Instance.SnapshotScene : "";
            string time = (GameProgress.Instance != null) ? GameProgress.Instance.SaveTimeText : "";
            string where = string.IsNullOrEmpty(scene) ? "无存档" : SceneDisplayName(scene);
            savePointText.text = "上次游玩：" + where
                + (string.IsNullOrEmpty(time) ? "" : ("    存档时间：" + time));
        }

        // ---------- 上次游玩画面截图 ----------
        if (loadedScreenshotSprite != null)
        {
            Destroy(loadedScreenshotSprite.texture);
            Destroy(loadedScreenshotSprite);
            loadedScreenshotSprite = null;
        }

        Sprite shot = (GameProgress.Instance != null) ? GameProgress.Instance.LoadScreenshotSprite() : null;
        loadedScreenshotSprite = shot;
        if (screenshotImage != null)
        {
            screenshotImage.sprite = shot;
            screenshotImage.preserveAspect = true;
            screenshotImage.color = shot != null ? Color.white : new Color(0.28f, 0.23f, 0.18f, 0.55f);
        }
        if (screenshotPlaceholder != null)
            screenshotPlaceholder.gameObject.SetActive(shot == null);

        // 清空旧的缩略图
        if (thumbRow != null)
        {
            for (int i = thumbRow.childCount - 1; i >= 0; i--)
                Destroy(thumbRow.GetChild(i).gameObject);
        }

        if (GameProgress.Instance == null || GameProgress.Instance.pages.Count == 0)
        {
            if (bodyText != null) bodyText.text = "还没有收集到任何残页。\n\n在阁楼里点击残页，就会记录到这里。";
            return;
        }

        if (bodyText != null)
        {
            bodyText.text = "共收集 " + GameProgress.Instance.pages.Count + " 张残页，点击缩略图查看内容。";
        }

        int index = 0;
        int total = GameProgress.Instance.pages.Count;
        float step = 250f;

        foreach (var kv in GameProgress.Instance.pages)
        {
            float x = (index - (total - 1) * 0.5f) * step;
            CreateThumb(thumbRow, kv.Key, kv.Value, new Vector2(x, 0f));
            index++;
        }
    }

    void CreateThumb(Transform parent, string pageId, string text, Vector2 pos)
    {
        var go = new GameObject("Thumb_" + pageId, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(200f, 260f);
        rt.anchoredPosition = pos;

        var img = go.GetComponent<Image>();
        Sprite sprite = GameProgress.Instance.SpriteFor(pageId);
        img.sprite = sprite;
        img.preserveAspect = true;
        img.color = sprite != null ? Color.white : new Color(0.85f, 0.80f, 0.70f, 0.55f);

        if (sprite == null)
        {
            var label = NewText(go.transform, "Placeholder", "残 页", 26, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(200f, 60f), new Color(0.25f, 0.20f, 0.15f));
            label.raycastTarget = false;
        }

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() =>
        {
            if (bodyText != null) bodyText.text = (text == null || text.Length == 0) ? "（这张残页没有内容）" : text;
        });
    }

    void BuildPanel()
    {
        built = true;

        var canvas = MakeCanvas("SavePanelCanvas", 215);

        var root = NewImage(canvas.transform, "SaveRoot", new Color(0f, 0f, 0f, 0.62f), true);
        Stretch(root.rectTransform);
        panelRoot = root.gameObject;

        var panel = NewImage(root.transform, "Panel", new Color(0.14f, 0.11f, 0.08f, 0.97f), true);
        Center(panel.rectTransform, new Vector2(960f, 820f));

        NewText(panel.transform, "Title", "读 取 存 档 · 上 次 游 玩", 38, TextAnchor.MiddleCenter,
            new Vector2(0f, 380f), new Vector2(820f, 56f), new Color(0.93f, 0.85f, 0.7f));

        savePointText = NewText(panel.transform, "SavePoint", "上次游玩：无存档", 24, TextAnchor.MiddleCenter,
            new Vector2(0f, 330f), new Vector2(860f, 40f), new Color(0.75f, 0.68f, 0.55f));

        // ---------- 上次游玩画面截图 ----------
        var shotGo = new GameObject("Screenshot", typeof(RectTransform), typeof(Image));
        shotGo.transform.SetParent(panel.transform, false);
        var shotRt = shotGo.GetComponent<RectTransform>();
        shotRt.anchorMin = new Vector2(0.5f, 0.5f);
        shotRt.anchorMax = new Vector2(0.5f, 0.5f);
        shotRt.pivot = new Vector2(0.5f, 0.5f);
        shotRt.sizeDelta = new Vector2(820f, 300f);
        shotRt.anchoredPosition = new Vector2(0f, 150f);
        screenshotImage = shotGo.GetComponent<Image>();
        screenshotImage.color = new Color(0.28f, 0.23f, 0.18f, 0.55f);
        screenshotImage.raycastTarget = false;
        screenshotPlaceholder = NewText(shotGo.transform, "NoScreenshot", "暂 无 存 档 画 面\n\n在游戏中按 ESC → 保存游戏",
            26, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(760f, 240f), new Color(0.72f, 0.66f, 0.55f));
        screenshotPlaceholder.gameObject.SetActive(true);

        // ---------- 已收集残页 ----------
        var row = new GameObject("ThumbRow", typeof(RectTransform));
        row.transform.SetParent(panel.transform, false);
        var rowRt = row.GetComponent<RectTransform>();
        rowRt.anchorMin = new Vector2(0.5f, 0.5f);
        rowRt.anchorMax = new Vector2(0.5f, 0.5f);
        rowRt.pivot = new Vector2(0.5f, 0.5f);
        rowRt.sizeDelta = new Vector2(900f, 150f);
        rowRt.anchoredPosition = new Vector2(0f, -75f);
        thumbRow = row.transform;

        var bodyGo = new GameObject("BodyText", typeof(RectTransform), typeof(Text));
        bodyGo.transform.SetParent(panel.transform, false);
        var bodyRt = bodyGo.GetComponent<RectTransform>();
        bodyRt.anchorMin = new Vector2(0.5f, 0.5f);
        bodyRt.anchorMax = new Vector2(0.5f, 0.5f);
        bodyRt.pivot = new Vector2(0.5f, 0.5f);
        bodyRt.sizeDelta = new Vector2(860f, 90f);
        bodyRt.anchoredPosition = new Vector2(0f, -210f);

        bodyText = bodyGo.GetComponent<Text>();
        bodyText.font = GetFont();
        bodyText.fontSize = 24;
        bodyText.color = new Color(0.90f, 0.86f, 0.78f);
        bodyText.alignment = TextAnchor.UpperLeft;
        bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        bodyText.verticalOverflow = VerticalWrapMode.Truncate;
        bodyText.raycastTarget = false;
        bodyText.text = "还没有收集到任何残页。";

        NewButton(panel.transform, "ContinueBtn", "回 到 上 次 游 玩", new Vector2(-180f, -330f), new Vector2(340f, 64f),
            new Color(0.55f, 0.42f, 0.26f), ContinueGame);

        NewButton(panel.transform, "CloseBtn", "关 闭", new Vector2(180f, -330f), new Vector2(300f, 64f),
            new Color(0.32f, 0.24f, 0.18f), ClosePanel);

        panelRoot.SetActive(false);
    }

    // ---------------- 场景中文名 ----------------
    static string SceneDisplayName(string sceneName)
    {
        if (sceneName == "Scene_Attic") return "阁楼 · 第一幕";
        if (sceneName == "Scene_Attic2") return "阁楼 · 第二幕";
        if (sceneName == "Scene_Attic3") return "阁楼 · 第三幕";
        if (sceneName == "corridor") return "走廊";
        if (sceneName == "Keep") return "结局 · 保留";
        if (sceneName == "Erase") return "结局 · 抹去";
        if (sceneName == "DialogScene2") return "对话";
        return sceneName;
    }

    // ---------------- UI 小工具 ----------------
    static void EnsureEventSystem()
    {
        if (FindObjectOfType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(go);
    }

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

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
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
        cachedFont = Font.CreateDynamicFontFromOSFont(
            new[] { "Microsoft YaHei", "微软雅黑", "SimHei", "SimSun", "Noto Sans CJK SC", "PingFang SC", "Arial" }, 28);
        if (cachedFont == null) cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return cachedFont;
    }
}
