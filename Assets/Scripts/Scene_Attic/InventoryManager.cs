using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance;

    [Header("面板引用")]
    public GameObject bagPanel;
    public GameObject dimOverlay;

    [Header("背包入口按钮（点到残页后才显示）")]
    public GameObject bagButton;

    [Header("背包缩略图槽位（按顺序拖入，位置以场景里摆的为准）")]
    public List<GameObject> bagSlots = new List<GameObject>();

    // 没有 GameProgress（比如单独测这个场景）时的兜底数据
    private Dictionary<string, string> localPages = new Dictionary<string, string>();
    private Dictionary<string, Sprite> localThumbs = new Dictionary<string, Sprite>();

    // 唯一数据源：优先用跨场景的 GameProgress
    private Dictionary<string, string> Pages
    {
        get { return GameProgress.Instance != null ? GameProgress.Instance.pages : localPages; }
    }

    void Awake()
    {
        Instance = this;

        // 关掉槽位父物体上的自动布局：它会按"当前有几张"重新洗牌，
        // 让缩略图挤在一起 / 全都堆到中间
        if (bagSlots.Count > 0 && bagSlots[0] != null && bagSlots[0].transform.parent != null)
        {
            LayoutGroup layout = bagSlots[0].transform.parent.GetComponent<LayoutGroup>();
            if (layout != null) layout.enabled = false;
        }

        // 开局：面板关、所有槽位关、入口按钮关
        if (bagPanel != null) bagPanel.SetActive(false);
        for (int i = 0; i < bagSlots.Count; i++)
            if (bagSlots[i] != null) bagSlots[i].SetActive(false);

        if (bagButton == null)
        {
            var found = GameObject.Find("BagButton");
            if (found != null) bagButton = found;
        }
        if (bagButton != null) bagButton.SetActive(false);

        // 从上一个场景带过来的残页，进场景就先铺好
        RefreshBagUI();

        // 已经带着残页进来（跨场景）→ 背包入口直接可用，方便随时查询
        if (Pages.Count > 0 && bagButton != null) bagButton.SetActive(true);
    }

    // 拾取时登记（兼容旧的双参数写法）
    public void AddPage(string id, string text)
    {
        AddPage(id, text, null);
    }

    // 拾取时登记（带缩略图，已收集过不会重复）
    public void AddPage(string id, string text, Sprite thumb)
    {
        if (string.IsNullOrEmpty(id)) return;

        if (GameProgress.Instance != null)
        {
            GameProgress.Instance.AddPage(id, text, thumb);
        }
        else
        {
            localPages[id] = text ?? "";
            if (thumb != null) localThumbs[id] = thumb;
        }

        Debug.Log("[BAG] 登记残页 " + id + "，背包现有 " + Pages.Count + " 张");
        RefreshBagUI();
    }

    // 独白播完后调用：此时才让背包入口出现（背包里至少要有一张残页）
    public void RevealBagButton()
    {
        if (Pages.Count > 0 && bagButton != null)
        {
            bagButton.SetActive(true);
        }
    }

    // 打开背包
    public void OpenBag()
    {
        if (dimOverlay != null) dimOverlay.SetActive(true);
        if (bagPanel != null) bagPanel.SetActive(true);
        RefreshBagUI();
        Debug.Log("[BAG] 打开背包，已收集 " + Pages.Count + " 张，槽位 " + bagSlots.Count + " 个");
    }

    // 关闭背包
    public void CloseBag()
    {
        if (bagPanel != null) bagPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
    }

    // 显示/隐藏槽位：位置不动，只改显示 + 图
    void RefreshBagUI()
    {
        // 先全部藏起来，避免空槽位自带的"残页美术图"被误认为已收集
        for (int i = 0; i < bagSlots.Count; i++)
            if (bagSlots[i] != null) bagSlots[i].SetActive(false);

        bool[] used = new bool[bagSlots.Count];

        foreach (var kv in Pages)
        {
            int index = SlotIndexForPage(kv.Key);
            if (index < 0 || index >= bagSlots.Count || used[index] || bagSlots[index] == null)
                index = FirstFreeSlot(used);

            if (index < 0) break;

            used[index] = true;

            GameObject slotGo = bagSlots[index];
            ApplyThumb(slotGo, PageSprite(kv.Key));

            BagSlotItem slotItem = slotGo.GetComponent<BagSlotItem>();
            if (slotItem != null) slotItem.SetPage(kv.Key, kv.Value);

            slotGo.SetActive(true);
        }
    }

    // Page_01 → 第 0 格，Page_02 → 第 1 格 …（编号对不上就按顺序补空位）
    static int SlotIndexForPage(string pageId)
    {
        if (string.IsNullOrEmpty(pageId)) return -1;

        int digits = 0;
        for (int i = pageId.Length - 1; i >= 0; i--)
        {
            if (char.IsDigit(pageId[i])) digits++;
            else break;
        }
        if (digits == 0) return -1;

        string numStr = pageId.Substring(pageId.Length - digits);
        if (int.TryParse(numStr, out int number)) return number - 1;
        return -1;
    }

    int FirstFreeSlot(bool[] used)
    {
        for (int i = 0; i < bagSlots.Count; i++)
            if (!used[i] && bagSlots[i] != null) return i;
        return -1;
    }

    Sprite PageSprite(string pageId)
    {
        if (GameProgress.Instance != null) return GameProgress.Instance.SpriteFor(pageId);
        return localThumbs.ContainsKey(pageId) ? localThumbs[pageId] : null;
    }

    // 把槽位的图换成这张残页自己的图（不再叠一层，避免"两张图重合"）
    void ApplyThumb(GameObject slotGo, Sprite sprite)
    {
        Transform old = slotGo.transform.Find("Page_Thumb");
        if (old != null) Destroy(old.gameObject);

        if (sprite == null) return;

        Image img = slotGo.GetComponent<Image>();
        if (img == null) return;

        img.sprite = sprite;
        img.preserveAspect = true;
        img.color = Color.white;
    }

    // 背包缩略图点击：把残页正文交给 DialogueManager 打开 PagePanel
    public void ViewPage(string id)
    {
        if (Pages.TryGetValue(id, out string text))
        {
            CloseBag();
            DialogueManager dm = FindObjectOfType<DialogueManager>();
            if (dm != null) dm.OpenPageFromInventory(text);
        }
    }
}
