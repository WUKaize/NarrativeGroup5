using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// =============================================================
//  跨场景存档 / 背包数据（全局唯一，DontDestroyOnLoad）
//  -------------------------------------------------------------
//  · pages      : pageId → 残页正文（所有场景共享同一份）
//  · checkpoint : 存档点（最近一次所在的游戏场景名）
//  · 自动存档   : 每次收集残页、每次进入新场景都会写进 PlayerPrefs
//  · 缩略图     : 运行时缓存，重开游戏后从 Resources/Images/PageItems/<pageId> 读回
//  说明：不往任何场景挂物体，启动时自动创建
// =============================================================
public class GameProgress : MonoBehaviour
{
    public static GameProgress Instance;

    const string KeyScene = "gp_scene";
    const string KeyIds = "gp_ids";
    const string KeyTextPrefix = "gp_text_";
    const string KeySaveTime = "gp_save_time";   // 上次手动存档的时间文字
    const string KeySnapScene = "gp_snap_scene"; // 截图存档所在场景（独立于自动检查点）
    const string KeyHasKey = "gp_has_key";       // 是否已拾取走廊里的钥匙（进背包）
    const string KeyAttic3Open = "gp_attic3_open"; // 阁楼（三）的门是否已被钥匙打开过
    const string KeyAttic3Choice = "gp_attic3_choice"; // 阁楼（三）对峙是否已完成、停在最终选择阶段

    // 存档截图：写到持久化目录（各平台可写），文件名固定
    const string ScreenshotFileName = "gp_save_screenshot.png";
    public string ScreenshotPath
    {
        get { return Path.Combine(Application.persistentDataPath, ScreenshotFileName); }
    }

    // 已收集残页（唯一数据源）
    public Dictionary<string, string> pages = new Dictionary<string, string>();

    // 本次运行内的缩略图缓存
    private Dictionary<string, Sprite> thumbs = new Dictionary<string, Sprite>();

    // 存档点（游戏场景名）
    public string checkpointScene = "";

    // 本次运行是否真的进过游戏场景（用来控制主菜单「继续游戏」第一屏不显示）
    public bool enteredGameThisSession = false;

    // ---------- 走廊钥匙 / 阁楼（三）的门 ----------
    // hasKey        : 是否已经把走廊里的钥匙捡进背包
    // attic3Unlocked: 阁楼（三）的门是否已经被钥匙打开过（之后点门就能直接进）
    public bool hasKey
    {
        get { return PlayerPrefs.GetInt(KeyHasKey, 0) == 1; }
        set { PlayerPrefs.SetInt(KeyHasKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public bool attic3Unlocked
    {
        get { return PlayerPrefs.GetInt(KeyAttic3Open, 0) == 1; }
        set { PlayerPrefs.SetInt(KeyAttic3Open, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    // 阁楼（三）对峙剧情是否已读完、停在"保留/抹去"最终选择阶段。
    // 读档回到 Scene_Attic3 时用它决定是否直接显示两个选择按钮，而不是从头重播残页/独白。
    public bool attic3ChoiceReady
    {
        get { return PlayerPrefs.GetInt(KeyAttic3Choice, 0) == 1; }
        set { PlayerPrefs.SetInt(KeyAttic3Choice, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public bool HasSave
    {
        get { return pages.Count > 0 || !string.IsNullOrEmpty(SavedScene); }
    }

    public string SavedScene
    {
        get { return PlayerPrefs.GetString(KeyScene, ""); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        if (Instance != null) return;
        var go = new GameObject("GameProgress(Auto)");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<GameProgress>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        LoadFromPrefs();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance == this) SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // 进新场景 = 更新存档点（回主菜单不覆盖，保证"继续游戏"能回到离开的地方）
    // 只把"阁楼类玩法场景"当可继续的存档点，结局场景不覆盖（避免继续游戏直接掉进结局）
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu") return;
        if (!scene.name.StartsWith("Scene_Attic")) return;

        enteredGameThisSession = true;
        checkpointScene = scene.name;
        Save();
    }

    // ---------------- 收集 ----------------
    public void AddPage(string id, string text, Sprite thumb)
    {
        if (string.IsNullOrEmpty(id)) return;
        pages[id] = text ?? "";
        if (thumb != null) thumbs[id] = thumb;
        Save();
    }

    public bool HasPage(string id)
    {
        return !string.IsNullOrEmpty(id) && pages.ContainsKey(id);
    }

    // ---------------- 缩略图 ----------------
    public Sprite SpriteFor(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;

        if (thumbs.TryGetValue(id, out Sprite cached) && cached != null) return cached;

        // 重开游戏后内存里没有图 → 从 Resources 读回
        Sprite fromRes = Resources.Load<Sprite>("Images/PageItems/" + id);
        if (fromRes != null) thumbs[id] = fromRes;
        return fromRes;
    }

    // ---------------- 截图存档 ----------------

    // ESC 菜单「保存游戏」调用：把当前游玩画面截图存下来，并记录存档点/时间。
    // pngBytes 由 ScreenCapture.CaptureScreenshotAsTexture() 编码而来。
    public void SaveSnapshot(byte[] pngBytes, string sceneName)
    {
        if (pngBytes != null && pngBytes.Length > 0)
        {
            try
            {
                File.WriteAllBytes(ScreenshotPath, pngBytes);
                Debug.Log("[SAVE] 截图已写入 " + pngBytes.Length + " 字节 → " + ScreenshotPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SAVE] 截图写入失败: " + e.Message);
            }
        }
        else
        {
            Debug.LogWarning("[SAVE] 没有截图数据（pngBytes 为空），本次只存档点、不存画面");
        }

        // 截图存档的地点单独记一份，不受 OnSceneLoaded 自动检查点覆盖
        if (!string.IsNullOrEmpty(sceneName))
        {
            checkpointScene = sceneName;
            PlayerPrefs.SetString(KeySnapScene, sceneName);
        }
        PlayerPrefs.SetString(KeySaveTime, DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        Save();
        Debug.Log("[SAVE] 已保存游玩画面 → " + sceneName);
    }

    // 读取存档截图为 Sprite（读取存档面板显示用）；没有截图返回 null
    public Sprite LoadScreenshotSprite()
    {
        string path = ScreenshotPath;
        if (!File.Exists(path))
        {
            Debug.LogWarning("[SAVE] 读取截图：文件不存在 → " + path);
            return null;
        }

        try
        {
            byte[] data = File.ReadAllBytes(path);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(data))
            {
                Debug.LogWarning("[SAVE] 读取截图：LoadImage 失败，" + data.Length + " 字节");
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            Debug.Log("[SAVE] 读取截图成功 " + tex.width + "x" + tex.height + "（" + data.Length + " 字节）");
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            return sprite;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SAVE] 截图读取失败: " + e.Message);
            return null;
        }
    }

    public bool HasScreenshotSave
    {
        get { return File.Exists(ScreenshotPath); }
    }

    public string SaveTimeText
    {
        get { return PlayerPrefs.GetString(KeySaveTime, ""); }
    }

    // 截图存档记录的场景（读取存档时回到这里）；没有则回退到自动检查点
    public string SnapshotScene
    {
        get
        {
            string snap = PlayerPrefs.GetString(KeySnapScene, "");
            return string.IsNullOrEmpty(snap) ? SavedScene : snap;
        }
    }

    // ---------------- 存 / 读 ----------------
    public void Save()
    {
        PlayerPrefs.SetString(KeyScene, checkpointScene);

        var sb = new System.Text.StringBuilder();
        foreach (var kv in pages)
        {
            if (sb.Length > 0) sb.Append('|');
            sb.Append(kv.Key);
            PlayerPrefs.SetString(KeyTextPrefix + kv.Key, kv.Value ?? "");
        }
        PlayerPrefs.SetString(KeyIds, sb.ToString());
        PlayerPrefs.Save();
    }

    void LoadFromPrefs()
    {
        pages.Clear();
        thumbs.Clear();

        checkpointScene = PlayerPrefs.GetString(KeyScene, "");

        string ids = PlayerPrefs.GetString(KeyIds, "");
        if (!string.IsNullOrEmpty(ids))
        {
            foreach (string id in ids.Split('|'))
            {
                if (string.IsNullOrEmpty(id)) continue;
                pages[id] = PlayerPrefs.GetString(KeyTextPrefix + id, "");
            }
        }

        Debug.Log("[SAVE] 读到存档：存档点=" + checkpointScene + "，残页 " + pages.Count + " 张");
    }

    // 新游戏：清空存档
    public void ResetAll()
    {
        foreach (string id in new List<string>(pages.Keys))
            PlayerPrefs.DeleteKey(KeyTextPrefix + id);

        PlayerPrefs.DeleteKey(KeyIds);
        PlayerPrefs.DeleteKey(KeyScene);
        PlayerPrefs.DeleteKey(KeySaveTime);
        PlayerPrefs.DeleteKey(KeySnapScene);
        PlayerPrefs.DeleteKey(KeyHasKey);
        PlayerPrefs.DeleteKey(KeyAttic3Open);
        PlayerPrefs.DeleteKey(KeyAttic3Choice);
        PlayerPrefs.Save();

        // 删除旧的存档截图
        try
        {
            if (File.Exists(ScreenshotPath)) File.Delete(ScreenshotPath);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SAVE] 删除旧截图失败: " + e.Message);
        }

        pages.Clear();
        thumbs.Clear();
        checkpointScene = "";
        enteredGameThisSession = false;
        Debug.Log("[SAVE] 新游戏：存档已清空");
    }
}
