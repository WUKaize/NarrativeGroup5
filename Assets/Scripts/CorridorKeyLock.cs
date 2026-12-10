using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

// =============================================================
//  走廊 · 阁楼（三）上锁 + 钥匙拾取 + 拖拽开锁
//  -------------------------------------------------------------
//  · 不改任何 .unity 场景文件：进入 corridor 场景时自动创建本组件，
//    接管 Door3（从左往右第三扇门）的点击
//  · 前两个阁楼的残页（Page_01 / Page_02）没收齐：
//        点第三扇门 → 门上出现铜锁 + 「需要钥匙打开」，不跳场景
//  · 收齐之后：走廊里出现一把会呼吸浮动的钥匙，点一下捡进背包
//        （GameProgress.hasKey，存档持久化）
//  · 点门 → 铜锁 + 钥匙可拖动，把钥匙拖到锁孔上 → 开门进入 Scene_Attic3
//  · 开过一次之后（GameProgress.attic3Unlocked）再点门直接进
// =============================================================
public class CorridorKeyLock : MonoBehaviour
{
    const string CorridorSceneName = "corridor";
    const string TargetSceneName = "Scene_Attic3";
    const string KeySpritePath = "Images/ItemKey/key";
    const string LockSpritePath = "Images/ItemKey/lock";
    const string DoorSoundPath = "Audio/Vocal/openWoodenDoor";

    // 判定「前两个场景的残页已收集完」用的编号（Scene_Attic / Scene_Attic2）
    static readonly string[] RequiredPages = { "Page_01", "Page_02" };

    Canvas canvas;
    RectTransform canvasRT;
    TMP_FontAsset font;
    Sprite keySprite;
    Sprite lockSprite;
    AudioSource audioSource;

    GameObject doorObj;
    RectTransform doorRT;
    Button doorBtn;

    GameObject worldKey;      // 走廊里待拾取的钥匙
    GameObject cornerKey;     // 拾取后停留在右下角的钥匙（表示在背包里）

    GameObject lockPanel;     // 点门后弹出的铜锁面板
    RectTransform lockHole;   // 锁孔判定区域
    TextMeshProUGUI lockHint;
    GameObject keyInPanel;    // 面板里可拖动的钥匙

    GameObject toastGo;
    Coroutine toastCo;
    bool entering;
    float refreshTimer;

    bool HasKey { get { return GameProgress.Instance != null && GameProgress.Instance.hasKey; } }
    bool Unlocked { get { return GameProgress.Instance != null && GameProgress.Instance.attic3Unlocked; } }

    // ---------------- 自动创建（不改场景） ----------------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TrySpawn(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { TrySpawn(scene); }

    static void TrySpawn(Scene scene)
    {
        if (scene.name != CorridorSceneName) return;
        if (FindObjectOfType<CorridorKeyLock>() != null) return;
        var go = new GameObject("CorridorKeyLock(Auto)");
        go.AddComponent<CorridorKeyLock>();
        Debug.Log("[KEYLOCK] 走廊钥匙锁已启动");
    }

    void Awake()
    {
        font = LoadFont();
        keySprite = Resources.Load<Sprite>(KeySpritePath);
        lockSprite = Resources.Load<Sprite>(LockSpritePath);
        if (keySprite == null) Debug.LogWarning("[KEYLOCK] 找不到钥匙图 Resources/" + KeySpritePath);
        if (lockSprite == null) Debug.LogWarning("[KEYLOCK] 找不到铜锁图 Resources/" + LockSpritePath);

        BuildCanvas();
        BindDoor();
        RefreshWorldKey();
    }

    void Update()
    {
        refreshTimer += Time.unscaledDeltaTime;
        if (refreshTimer < 0.4f) return;
        refreshTimer = 0f;
        RefreshWorldKey();
    }

    // ---------------- 画布 ----------------
    void BuildCanvas()
    {
        // 先拿场景里原有的 Canvas（走廊那一个），后面要和它用同一套缩放，
        // 这样 Door3 的坐标才能直接拿来当铜锁/钥匙的位置
        Canvas sceneCanvas = null;
        foreach (var c in FindObjectsOfType<Canvas>())
        {
            if (c != null && c.renderMode == RenderMode.ScreenSpaceOverlay) { sceneCanvas = c; break; }
        }

        var go = new GameObject("KeyLockCanvas(Auto)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 400;

        var scaler = go.GetComponent<CanvasScaler>();
        var srcScaler = sceneCanvas != null ? sceneCanvas.GetComponent<CanvasScaler>() : null;
        if (srcScaler != null)
        {
            scaler.uiScaleMode = srcScaler.uiScaleMode;
            scaler.referenceResolution = srcScaler.referenceResolution;
            scaler.screenMatchMode = srcScaler.screenMatchMode;
            scaler.matchWidthOrHeight = srcScaler.matchWidthOrHeight;
            scaler.scaleFactor = srcScaler.scaleFactor;
            scaler.referencePixelsPerUnit = srcScaler.referencePixelsPerUnit;
        }
        else
        {
            // 走廊的 Canvas 实测是 ConstantPixelSize，1 单位 = 1 像素
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;
        }

        canvasRT = (RectTransform)go.transform;
    }

    // ---------------- 接管第三扇门 ----------------
    void BindDoor()
    {
        doorObj = FindDoorObject("Door3");
        if (doorObj == null)
        {
            Debug.LogWarning("[KEYLOCK] 没找到 Door3，锁逻辑未生效");
            return;
        }

        doorRT = doorObj.GetComponent<RectTransform>();
        doorBtn = doorObj.GetComponent<Button>();
        if (doorBtn == null) doorBtn = doorObj.GetComponentInChildren<Button>(true);
        if (doorBtn == null) doorBtn = doorObj.AddComponent<Button>();

        doorBtn.onClick.RemoveAllListeners();
        doorBtn.onClick.AddListener(OnDoorClick);

        // 关掉原来 DoorButton 的「点一下直接跳场景 / 悬停提示」，改由本脚本接管
        var legacy = doorObj.GetComponent<DoorButton>();
        if (legacy != null) legacy.enabled = false;

        Debug.Log("[KEYLOCK] 已接管 Door3（目标场景 " + TargetSceneName + "）");
    }

    static GameObject FindDoorObject(string name)
    {
        var direct = GameObject.Find(name);
        if (direct != null) return direct;

        foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
        {
            if (t == null || t.name != name) continue;
            if (!t.gameObject.scene.IsValid()) continue;
            return t.gameObject;
        }
        return null;
    }

    Vector2 DoorLocalPos()
    {
        if (doorRT == null || canvasRT == null) return Vector2.zero;
        Vector3 world = doorRT.TransformPoint(doorRT.rect.center);
        Vector3 local = canvasRT.InverseTransformPoint(world);
        return new Vector2(local.x, local.y);
    }

    // ---------------- 残页是否收齐 ----------------
    static bool PageCollected(GameProgress gp, string id)
    {
        if (gp == null) return false;
        if (gp.HasPage(id)) return true;
        string norm = Normalize(id);
        foreach (var k in gp.pages.Keys)
            if (Normalize(k) == norm) return true;
        return false;
    }

    static string Normalize(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        return id.Replace("_", "").Replace("-", "").ToLowerInvariant();
    }

    bool PagesDone()
    {
        var gp = GameProgress.Instance;
        if (gp == null) return false;
        for (int i = 0; i < RequiredPages.Length; i++)
            if (!PageCollected(gp, RequiredPages[i])) return false;
        return true;
    }

    // ---------------- 走廊里的钥匙 ----------------
    void RefreshWorldKey()
    {
        var gp = GameProgress.Instance;
        if (gp == null) return;

        if (gp.attic3Unlocked)
        {
            if (worldKey != null) { Destroy(worldKey); worldKey = null; }
            if (cornerKey != null) { Destroy(cornerKey); cornerKey = null; }
            return;
        }

        if (gp.hasKey)
        {
            if (worldKey != null) { Destroy(worldKey); worldKey = null; }
            if (cornerKey == null) ShowCornerKey();
            return;
        }

        if (cornerKey != null) { Destroy(cornerKey); cornerKey = null; }

        bool ready = PagesDone();
        if (ready && worldKey == null) CreateWorldKey();
        if (!ready && worldKey != null) { Destroy(worldKey); worldKey = null; }
    }

    void CreateWorldKey()
    {
        worldKey = new GameObject("Key_Attic3_World", typeof(RectTransform), typeof(Image), typeof(Button));
        worldKey.transform.SetParent(canvas.transform, false);

        var rt = (RectTransform)worldKey.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        Vector2 pos = DoorLocalPos() + new Vector2(-30f, -335f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(150f, 150f);

        var img = worldKey.GetComponent<Image>();
        img.sprite = keySprite;
        img.preserveAspect = true;
        img.raycastTarget = true;
        img.color = Color.white;

        var btn = worldKey.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(OnPickKey);

        var tip = NewText(worldKey.transform, "Tip", "拾取钥匙", 24, new Color(1f, 0.92f, 0.65f, 1f));
        var tipRT = (RectTransform)tip.transform;
        tipRT.anchorMin = tipRT.anchorMax = new Vector2(0.5f, 0f);
        tipRT.pivot = new Vector2(0.5f, 1f);
        tipRT.anchoredPosition = new Vector2(0f, -6f);
        tipRT.sizeDelta = new Vector2(220f, 40f);

        StartCoroutine(FloatKey(worldKey, pos));
        Debug.Log("[KEYLOCK] 残页已收齐，走廊里出现了钥匙");
    }

    IEnumerator FloatKey(GameObject go, Vector2 basePos)
    {
        var rt = (RectTransform)go.transform;
        float t = 0f;
        while (go != null)
        {
            t += Time.unscaledDeltaTime;
            if (rt != null) rt.anchoredPosition = basePos + new Vector2(0f, Mathf.Sin(t * 2.2f) * 10f);
            yield return null;
        }
    }

    void OnPickKey()
    {
        var gp = GameProgress.Instance;
        if (gp != null)
        {
            gp.hasKey = true;
            gp.Save();
        }
        if (worldKey != null) { Destroy(worldKey); worldKey = null; }
        ShowCornerKey();
        Toast("获得「铜钥匙」，已放进背包");
        Debug.Log("[KEYLOCK] 已拾取钥匙");
    }

    void ShowCornerKey()
    {
        if (cornerKey != null || keySprite == null) return;

        cornerKey = new GameObject("Key_Attic3_Bag", typeof(RectTransform), typeof(Image), typeof(Button));
        cornerKey.transform.SetParent(canvas.transform, false);
        var rt = (RectTransform)cornerKey.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-30f, 30f);
        rt.sizeDelta = new Vector2(110f, 110f);

        var img = cornerKey.GetComponent<Image>();
        img.sprite = keySprite;
        img.preserveAspect = true;
        img.raycastTarget = true;

        var btn = cornerKey.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(delegate { Toast("铜钥匙：也许能打开第三扇门"); });

        Toast("钥匙已放进背包");
    }

    // ---------------- 点门 ----------------
    void OnDoorClick()
    {
        if (entering) return;
        if (Unlocked) { EnterAttic3(); return; }
        OpenLockPanel();
    }

    void OpenLockPanel()
    {
        if (lockPanel == null) BuildLockPanel();
        RefreshLockPanel();
        lockPanel.SetActive(true);
        lockPanel.transform.SetAsLastSibling();

        if (toastGo != null) Destroy(toastGo);
    }

    void BuildLockPanel()
    {
        lockPanel = new GameObject("LockPanel", typeof(RectTransform));
        lockPanel.transform.SetParent(canvas.transform, false);
        var rootRT = (RectTransform)lockPanel.transform;
        rootRT.anchorMin = Vector2.zero;
        rootRT.anchorMax = Vector2.one;
        rootRT.offsetMin = Vector2.zero;
        rootRT.offsetMax = Vector2.zero;
        rootRT.pivot = new Vector2(0.5f, 0.5f);

        // 半透明遮罩（点空白处关闭）
        var dim = NewImage(lockPanel.transform, "Dim", null, new Color(0f, 0f, 0f, 0.55f));
        Stretch(dim);
        var dimBtn = dim.AddComponent<Button>();
        dimBtn.transition = Selectable.Transition.None;
        dimBtn.onClick.AddListener(CloseLockPanel);

        Vector2 doorPos = DoorLocalPos();

        // 铜锁（贴在第三扇门上）
        var lockGo = NewImage(lockPanel.transform, "LockIcon", lockSprite, Color.white);
        var lockRT = (RectTransform)lockGo.transform;
        lockRT.anchorMin = lockRT.anchorMax = new Vector2(0.5f, 0.5f);
        lockRT.pivot = new Vector2(0.5f, 0.5f);
        lockRT.sizeDelta = new Vector2(150f, 190f);
        lockRT.anchoredPosition = doorPos + new Vector2(0f, 40f);
        lockGo.GetComponent<Image>().preserveAspect = true;
        lockGo.GetComponent<Image>().raycastTarget = false;

        // 锁孔判定区域
        var hole = new GameObject("LockHole", typeof(RectTransform));
        hole.transform.SetParent(lockPanel.transform, false);
        lockHole = (RectTransform)hole.transform;
        lockHole.anchorMin = lockHole.anchorMax = new Vector2(0.5f, 0.5f);
        lockHole.pivot = new Vector2(0.5f, 0.5f);
        lockHole.sizeDelta = new Vector2(140f, 160f);
        lockHole.anchoredPosition = lockRT.anchoredPosition;

        // 提示文字
        var hint = NewText(lockPanel.transform, "Hint", "", 30, new Color(1f, 0.95f, 0.82f, 1f));
        lockHint = hint;
        var hintRT = (RectTransform)hint.transform;
        hintRT.anchorMin = hintRT.anchorMax = new Vector2(0.5f, 0.5f);
        hintRT.pivot = new Vector2(0.5f, 1f);
        hintRT.sizeDelta = new Vector2(760f, 90f);
        hintRT.anchoredPosition = doorPos + new Vector2(0f, -160f);

        // 关闭按钮
        var close = NewButton(lockPanel.transform, "CloseBtn", "关闭", 26, new Vector2(150f, 60f));
        var closeRT = (RectTransform)close.transform;
        closeRT.anchorMin = closeRT.anchorMax = new Vector2(0.5f, 0.5f);
        closeRT.pivot = new Vector2(0.5f, 0.5f);
        closeRT.anchoredPosition = doorPos + new Vector2(0f, -300f);
        close.GetComponent<Button>().onClick.AddListener(CloseLockPanel);

        // 面板里可拖动的钥匙（只在背包里已经有钥匙时出现）
        var keyGo = new GameObject("KeyDrag", typeof(RectTransform), typeof(Image));
        keyGo.transform.SetParent(lockPanel.transform, false);
        var keyRT = (RectTransform)keyGo.transform;
        keyRT.anchorMin = keyRT.anchorMax = new Vector2(0.5f, 0.5f);
        keyRT.pivot = new Vector2(0.5f, 0.5f);
        keyRT.sizeDelta = new Vector2(130f, 130f);
        keyRT.anchoredPosition = doorPos + new Vector2(-330f, -300f);

        var keyImg = keyGo.GetComponent<Image>();
        keyImg.sprite = keySprite;
        keyImg.preserveAspect = true;
        keyImg.raycastTarget = true;

        var drag = keyGo.AddComponent<CorridorKeyDrag>();
        drag.Setup(canvas, rootRT, lockHole, OnKeyDroppedOnLock);
        keyInPanel = keyGo;

        lockPanel.SetActive(false);
    }

    void RefreshLockPanel()
    {
        if (lockPanel == null) return;

        bool pagesDone = PagesDone();
        bool hasKey = HasKey;

        if (lockHint != null)
        {
            if (!pagesDone)
                lockHint.text = "铜锁紧锁着，需要一把钥匙才能打开";
            else if (!hasKey)
                lockHint.text = "铜锁紧锁着，需要钥匙打开\n（阁下似乎还漏了走廊里的某样东西）";
            else
                lockHint.text = "把钥匙拖到锁孔上";
        }

        if (keyInPanel != null) keyInPanel.SetActive(hasKey);
    }

    void CloseLockPanel()
    {
        if (lockPanel != null) lockPanel.SetActive(false);
    }

    // ---------------- 拖动钥匙开锁 ----------------
    void OnKeyDroppedOnLock()
    {
        if (entering) return;
        var gp = GameProgress.Instance;
        if (gp != null)
        {
            gp.attic3Unlocked = true;
            gp.Save();
        }
        Debug.Log("[KEYLOCK] 钥匙对上锁孔，门开了");
        StartCoroutine(UnlockAndEnter());
    }

    IEnumerator UnlockAndEnter()
    {
        entering = true;
        PlayDoorSound();
        if (lockHint != null) lockHint.text = "「咔哒」——门开了";
        if (keyInPanel != null) keyInPanel.SetActive(false);

        yield return new WaitForSeconds(0.9f);

        // 淡出
        var fade = NewImage(lockPanel.transform, "Fade", null, new Color(0f, 0f, 0f, 0f));
        Stretch(fade);
        var fadeImg = fade.GetComponent<Image>();
        fadeImg.raycastTarget = false;
        float t = 0f;
        while (t < 0.45f)
        {
            t += Time.unscaledDeltaTime;
            fadeImg.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t / 0.45f));
            yield return null;
        }

        EnterAttic3();
    }

    void EnterAttic3()
    {
        if (entering && !Unlocked) return;
        entering = true;

        if (!SceneInBuild(TargetSceneName))
        {
            Debug.LogWarning("[KEYLOCK] 场景不在 Build Settings，无法跳转: " + TargetSceneName);
            Toast("场景 " + TargetSceneName + " 还没加进 Build Settings");
            entering = false;
            return;
        }
        SceneManager.LoadScene(TargetSceneName);
    }

    void PlayDoorSound()
    {
        if (audioSource == null)
        {
            audioSource = gameObject.GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
        }
        var clip = Resources.Load<AudioClip>(DoorSoundPath);
        if (clip != null) audioSource.PlayOneShot(clip);
    }

    bool SceneInBuild(string name)
    {
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == name) return true;
        }
        return false;
    }

    // ---------------- 小提示 ----------------
    void Toast(string msg)
    {
        if (toastCo != null) StopCoroutine(toastCo);
        if (toastGo != null) Destroy(toastGo);

        toastGo = new GameObject("Toast", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        toastGo.transform.SetParent(canvas.transform, false);
        var rt = (RectTransform)toastGo.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(620f, 84f);
        rt.anchoredPosition = new Vector2(0f, -340f);

        var img = toastGo.GetComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.78f);
        img.raycastTarget = false;

        var txt = NewText(toastGo.transform, "Msg", msg, 28, new Color(1f, 0.95f, 0.85f, 1f));
        Stretch(txt.gameObject);

        toastCo = StartCoroutine(ToastRoutine(toastGo, img, txt));
    }

    IEnumerator ToastRoutine(GameObject go, Image img, TextMeshProUGUI txt)
    {
        float t = 0f;
        while (t < 1.8f)
        {
            t += Time.unscaledDeltaTime;
            float a = t < 1.4f ? 1f : Mathf.Clamp01(1f - (t - 1.4f) / 0.4f);
            if (img != null) img.color = new Color(0f, 0f, 0f, 0.78f * a);
            if (txt != null) txt.color = new Color(1f, 0.95f, 0.85f, a);
            yield return null;
        }
        if (go != null) Destroy(go);
        toastGo = null;
    }

    // ---------------- 通用 UI 小工具 ----------------
    TMP_FontAsset LoadFont()
    {
        // 走廊三扇门的 DoorButton 上已经指定了中文字体（FZSTK SDF 2），
        // 直接借用它的引用，最稳（Resources 里没有这个字体，不能 Resources.Load）
        foreach (var name in new string[] { "Door3", "Door2", "Door1" })
        {
            var d = FindDoorObject(name);
            if (d == null) continue;
            var db = d.GetComponent<DoorButton>();
            if (db != null && db.hintFont != null) return db.hintFont;
        }

        // 兜底 1：Resources 下（万一以后放进去）
        var f = Resources.Load<TMP_FontAsset>("Fonts & Materials/FZSTK SDF 2");
        if (f == null) f = Resources.Load<TMP_FontAsset>("Fonts & Materials/FZSTK SDF");
        if (f != null) return f;

        // 兜底 2：场景里已经加载过的 FZSTK 字体资产
        foreach (var fa in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (fa == null) continue;
            string n = fa.name.ToLowerInvariant();
            if (n.Contains("fzstk") || n.Contains("simfang") || n.Contains("思源")) return fa;
        }

        // 兜底 3：TMP 默认字体（中文会缺字，仅保证不报空引用）
        Debug.LogWarning("[KEYLOCK] 没找到中文字体 FZSTK，中文可能显示为方块");
        return TMP_Settings.defaultFontAsset;
    }

    static void Stretch(GameObject go)
    {
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    GameObject NewImage(Transform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return go;
    }

    TextMeshProUGUI NewText(Transform parent, string name, string content, float size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var txt = go.GetComponent<TextMeshProUGUI>();
        if (font != null) txt.font = font;
        txt.text = content;
        txt.fontSize = size;
        txt.color = color;
        txt.alignment = TextAlignmentOptions.Center;
        txt.enableWordWrapping = true;
        txt.raycastTarget = false;
        return txt;
    }

    GameObject NewButton(Transform parent, string name, string label, float size, Vector2 rect)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = rect;

        var img = go.GetComponent<Image>();
        img.sprite = Resources.GetBuiltinResource<Sprite>("UI/Skin/UISprite.psd");
        img.type = Image.Type.Sliced;
        img.color = new Color(0.16f, 0.13f, 0.10f, 0.92f);

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;

        var txt = NewText(go.transform, "Label", label, size, new Color(1f, 0.95f, 0.85f, 1f));
        Stretch(txt.gameObject);
        return go;
    }
}

// =============================================================
//  面板里那把可以被拖动的钥匙
// =============================================================
public class CorridorKeyDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    RectTransform rt;
    RectTransform root;
    Canvas canvas;
    RectTransform target;
    System.Action onUnlocked;
    Vector2 home;
    bool dragging;

    public void Setup(Canvas c, RectTransform parentRoot, RectTransform targetRect, System.Action callback)
    {
        canvas = c;
        root = parentRoot;
        target = targetRect;
        onUnlocked = callback;
        rt = (RectTransform)transform;
        home = rt.anchoredPosition;
    }

    void Awake()
    {
        if (rt == null) rt = (RectTransform)transform;
        if (home == Vector2.zero) home = rt.anchoredPosition;
    }

    Camera Cam
    {
        get { return (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null; }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        dragging = true;
        transform.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!dragging) return;
        Vector2 local;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root, eventData.position, Cam, out local))
            rt.anchoredPosition = local;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!dragging) return;
        dragging = false;

        bool onTarget = target != null &&
                        RectTransformUtility.RectangleContainsScreenPoint(target, eventData.position, Cam);

        if (onTarget)
        {
            rt.anchoredPosition = target.anchoredPosition;
            if (onUnlocked != null) onUnlocked();
        }
        else
        {
            StartCoroutine(BackHome());
        }
    }

    IEnumerator BackHome()
    {
        Vector2 from = rt.anchoredPosition;
        float t = 0f;
        while (t < 0.18f)
        {
            t += Time.unscaledDeltaTime;
            if (rt != null) rt.anchoredPosition = Vector2.Lerp(from, home, t / 0.18f);
            yield return null;
        }
        if (rt != null) rt.anchoredPosition = home;
    }
}
