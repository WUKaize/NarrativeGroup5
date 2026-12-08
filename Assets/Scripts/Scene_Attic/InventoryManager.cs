using UnityEngine;
using System.Collections.Generic;

public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance;

    [Header("面板引用")]
    public GameObject bagPanel;
    public GameObject dimOverlay;

    [Header("背包入口按钮（点到残页后才显示）")]
    public GameObject bagButton;

    [Header("背包缩略图槽位（按顺序拖入）")]
    public List<GameObject> bagSlots = new List<GameObject>();

    // 已收集残页：pageId → 残页正文
    private Dictionary<string, string> collectedPages = new Dictionary<string, string>();

    void Awake()
    {
        Instance = this;
        if (bagPanel != null) bagPanel.SetActive(false);

        // 背包入口：Inspector 没拖就按名字找，开局先隐藏，等点到残页再显示
        if (bagButton == null)
        {
            var found = GameObject.Find("BagButton");
            if (found != null) bagButton = found;
        }
        if (bagButton != null) bagButton.SetActive(false);
    }

    // 拾取时登记（已收集过不会重复）
    public void AddPage(string id, string text)
    {
        if (!collectedPages.ContainsKey(id))
        {
            collectedPages.Add(id, text);
            RefreshBagUI();
            // 注意：背包入口不在收集时显示，改为独白播完后由 RevealBagButton() 显示
        }
    }

    // 独白播完后调用：此时才让背包入口出现（背包里至少要有一张残页）
    public void RevealBagButton()
    {
        if (collectedPages.Count > 0 && bagButton != null)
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
    }

    // 关闭背包
    public void CloseBag()
    {
        if (bagPanel != null) bagPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
    }

    // 根据已收集数量，显示/隐藏对应缩略图
    void RefreshBagUI()
    {
        // 简单按顺序显示：第 i 个槽位对应第 i 条已收集残页
        int slot = 0;
        foreach (var kv in collectedPages)
        {
            if (slot < bagSlots.Count)
            {
                bagSlots[slot].SetActive(true);
                // 把 id 存到槽位上，点击时取出来
                var slotItem = bagSlots[slot].GetComponent<BagSlotItem>();
                if (slotItem != null) slotItem.SetPage(kv.Key, kv.Value);
            }
            slot++;
        }
        // 多余槽位隐藏
        for (int i = slot; i < bagSlots.Count; i++)
            bagSlots[i].SetActive(false);
    }

    // 背包缩略图点击：把残页正文交给 DialogueManager 打开 PagePanel
    public void ViewPage(string id)
    {
        if (collectedPages.TryGetValue(id, out string text))
        {
            CloseBag(); // 先关背包
            FindObjectOfType<DialogueManager>().OpenPageFromInventory(text);
        }
    }
}
