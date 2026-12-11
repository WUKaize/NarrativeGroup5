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

    [Header("场景里可拾取的残页实体（打开背包时临时隐藏未拾取的，避免盖住背包）")]
    [Tooltip("不填也会自动查找场景里所有挂了 PageItem 的对象")]
    public List<GameObject> worldPageItems = new List<GameObject>();

    // 打开背包前仍显示、因此被临时隐藏的残页；关闭背包时恢复它们
    private List<GameObject> hiddenByBag = new List<GameObject>();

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

        // 背包面板：改成点面板本身关闭，并去掉左上角的 ×
        SetupBagPanelClickToClose();

        // 从上一个场景带过来的残页，进场景就先铺好
        RefreshBagUI();

        // 已经捡过的残页：场景重载后会恢复成预设的 active 状态，
        // 所以这里按存档再藏一次，避免"捡过又出现"
        HideCollectedWorldPages();

        // 已经带着残页进来（跨场景）→ 自由探索时入口可用。
        // 一旦打开残页/独白/背包，会由 RefreshBagButton 立即隐藏。
        if (Pages.Count > 0 && bagButton != null) bagButton.SetActive(true);
    }

    // 背包面板点本身即可关闭（像打开一样点图标→点面板）；去掉左上角 ×
    void SetupBagPanelClickToClose()
    {
        if (bagPanel == null) return;

        Button panelBtn = bagPanel.GetComponent<Button>();
        if (panelBtn == null) panelBtn = bagPanel.AddComponent<Button>();

        Image panelImg = bagPanel.GetComponent<Image>();
        if (panelImg != null)
        {
            panelImg.raycastTarget = true;
            panelBtn.targetGraphic = panelImg;
        }

        panelBtn.onClick.RemoveAllListeners();
        panelBtn.onClick.AddListener(CloseBag);

        // 隐藏左上角的 ×（递归找，连已隐藏的也算）
        Transform closeT = FindDeep(bagPanel.transform, "BagClose_Btn");
        if (closeT != null) closeT.gameObject.SetActive(false);
    }

    static Transform FindDeep(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == name) return child;
            Transform r = FindDeep(child, name);
            if (r != null) return r;
        }
        return null;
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

    // 独白播完后调用：按统一规则刷新背包入口
    public void RevealBagButton()
    {
        RefreshBagButton();
    }

    // 背包入口的统一显隐规则：
    //   有残页 + 当前没有任何面板打开（残页/独白/背包）→ 显示；否则隐藏。
    // 这样独白、拾取残页、看背包时右上角都不会出现背包图标，避免重叠。
    public void RefreshBagButton()
    {
        if (bagButton == null) return;

        bool anyPanel = false;
        DialogueManager dm = FindObjectOfType<DialogueManager>();
        if (dm != null) anyPanel = dm.IsAnyReadingPanelOpen();

        bool bagOpen = bagPanel != null && bagPanel.activeInHierarchy;

        bagButton.SetActive(Pages.Count > 0 && !anyPanel && !bagOpen);
    }

    // 是否已经收集过某张残页（供场景判断"本关是否已经通关"）
    public bool HasPage(string id)
    {
        return !string.IsNullOrEmpty(id) && Pages.ContainsKey(id);
    }

    // 本场景里所有可拾取残页是否都已收集。
    // 从走廊返回阁楼时用它决定：可以直接给"退出"按钮，不用再播一遍独白动画。
    public bool AllWorldPagesCollected()
    {
        var pages = CollectWorldPages();
        if (pages.Count == 0) return false;   // 场景里没有残页就不算"已通关"

        for (int i = 0; i < pages.Count; i++)
        {
            GameObject go = pages[i];
            if (go == null) continue;

            PageItem item = go.GetComponent<PageItem>();
            if (item == null || !HasPage(item.pageId)) return false;
        }
        return true;
    }

    // 打开背包
    public void OpenBag()
    {
        HideUnpickedWorldPages();   // 先把场景里还没捡的残页藏起来，避免盖住背包
        if (dimOverlay != null) dimOverlay.SetActive(true);
        if (bagPanel != null) bagPanel.SetActive(true);
        RefreshBagUI();

        // 背包面板打开期间：退出按钮、背包图标都属于"外部场景"UI，不该显示
        DialogueManager dm = FindObjectOfType<DialogueManager>();
        if (dm != null) dm.RefreshExitButton();
        RefreshBagButton();

        Debug.Log("[BAG] 打开背包，已收集 " + Pages.Count + " 张，槽位 " + bagSlots.Count
                  + " 个，临时隐藏未拾取残页 " + hiddenByBag.Count + " 个");
    }

    // 关闭背包
    public void CloseBag()
    {
        if (bagPanel != null) bagPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
        RestoreHiddenWorldPages();  // 把刚才临时藏起来的未拾取残页还原

        // 背包关掉后：回到外部场景，恢复退出按钮（若已解锁）和背包图标
        DialogueManager dm = FindObjectOfType<DialogueManager>();
        if (dm != null) dm.RefreshExitButton();
        RefreshBagButton();
    }

    // 自动收集场景里的残页实体：优先用 Inspector 里填的，没填就找所有带 PageItem 的对象
    List<GameObject> CollectWorldPages()
    {
        var list = new List<GameObject>();
        for (int i = 0; i < worldPageItems.Count; i++)
            if (worldPageItems[i] != null) list.Add(worldPageItems[i]);

        if (list.Count == 0)
        {
            PageItem[] found = FindObjectsOfType<PageItem>(true);   // true = 连已隐藏的也找
            for (int i = 0; i < found.Length; i++)
                if (found[i] != null) list.Add(found[i].gameObject);
        }
        return list;
    }

    // 进场景时把"已经收集过"的残页永久藏起来。
    // Unity 每次重新加载场景都会把物体恢复成场景里保存的状态（active），
    // 光靠拾取那一刻的 SetActive(false) 不够，这里要按存档再藏一次。
    void HideCollectedWorldPages()
    {
        var pages = CollectWorldPages();
        for (int i = 0; i < pages.Count; i++)
        {
            GameObject go = pages[i];
            if (go == null) continue;

            PageItem item = go.GetComponent<PageItem>();
            if (item != null && HasPage(item.pageId))
            {
                go.SetActive(false);
            }
        }
    }

    // 隐藏"还没被拾取"的残页（仍在场景里显示的），记录它们以便关闭时还原
    void HideUnpickedWorldPages()
    {
        hiddenByBag.Clear();
        var pages = CollectWorldPages();
        for (int i = 0; i < pages.Count; i++)
        {
            GameObject go = pages[i];
            if (go != null && go.activeInHierarchy)
            {
                hiddenByBag.Add(go);
                go.SetActive(false);
            }
        }
    }

    // 还原被临时隐藏的残页；已拾取的残页本来就是 false，不在这里动
    void RestoreHiddenWorldPages()
    {
        for (int i = 0; i < hiddenByBag.Count; i++)
            if (hiddenByBag[i] != null) hiddenByBag[i].SetActive(true);
        hiddenByBag.Clear();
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
    // 关键：不管拿不拿得到图，都要覆盖场景里预设的"残页美术"，
    // 否则没收集时那个预设图会露出来，看起来像已经收集了
    void ApplyThumb(GameObject slotGo, Sprite sprite)
    {
        Transform old = slotGo.transform.Find("Page_Thumb");
        if (old != null) Destroy(old.gameObject);

        Image img = slotGo.GetComponent<Image>();
        if (img == null) return;

        if (sprite == null)
        {
            // 没有这张残页的缩略图 → 清空 sprite，避免露出场景里预设的残页图
            img.sprite = null;
            img.color = new Color(1f, 1f, 1f, 0f);   // 完全透明，只留槽位本身（如果有的话）
            return;
        }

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
