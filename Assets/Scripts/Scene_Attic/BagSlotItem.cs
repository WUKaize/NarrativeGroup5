using UnityEngine;

public class BagSlotItem : MonoBehaviour
{
    private string pageId;
    private string pageText;

    public void SetPage(string id, string text)
    {
        pageId = id;
        pageText = text;
    }

    // 绑定到缩略图 Button 的 OnClick
    public void OnClickSlot()
    {
        InventoryManager.Instance.ViewPage(pageId);
    }
}
