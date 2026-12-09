using System.Collections.Generic;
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

    // 已收集残页（唯一数据源）
    public Dictionary<string, string> pages = new Dictionary<string, string>();

    // 本次运行内的缩略图缓存
    private Dictionary<string, Sprite> thumbs = new Dictionary<string, Sprite>();

    // 存档点（游戏场景名）
    public string checkpointScene = "";

    // 本次运行是否真的进过游戏场景（用来控制主菜单「继续游戏」第一屏不显示）
    public bool enteredGameThisSession = false;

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
        PlayerPrefs.Save();

        pages.Clear();
        thumbs.Clear();
        checkpointScene = "";
        enteredGameThisSession = false;
        Debug.Log("[SAVE] 新游戏：存档已清空");
    }
}
