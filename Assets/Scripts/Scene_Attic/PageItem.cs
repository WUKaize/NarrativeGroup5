using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

[System.Serializable]
public class DialogueLine
{
    [TextArea(2, 6)]
    public string content;
}

public class PageItem : MonoBehaviour
{
    [Header("残页标识（每张唯一，如 Page_01）")]
    public string pageId;

    public DialogueManager dialogueManager;
    public List<DialogueLine> dialogueLines;

    // 场景里点击：打开完整序列，并登记进背包
    public void OnClickPage()
    {
        if (dialogueManager == null) return;

        var list = new List<string>();
        foreach (var line in dialogueLines)
            list.Add(line.content);

        // 登记进背包（把这条残页的 [PAGE] 文本 + 它自己的图片一起存下来）
        string pageText = ExtractPageText();

        var inv = InventoryManager.Instance;
        if (inv == null) inv = FindObjectOfType<InventoryManager>();

        if (inv != null)
        {
            // 缩略图直接用这枚残页身上那张图：捡到什么，背包里就显示什么
            Image selfImage = GetComponent<Image>();
            Sprite thumb = (selfImage != null) ? selfImage.sprite : null;
            inv.AddPage(pageId, pageText, thumb);
        }
        else
        {
            Debug.LogWarning("[BAG] 场景里找不到 InventoryManager，残页没能登记进背包");
        }

        dialogueManager.OpenPageSequence(list);
        gameObject.SetActive(false);
    }

    // 从对话列表里抽出残页正文（[PAGE] 那条）
    string ExtractPageText()
    {
        foreach (var line in dialogueLines)
        {
            if (line.content.StartsWith("[PAGE]"))
                return line.content.Replace("[PAGE]", "").Trim();
        }
        return "";
    }
}
