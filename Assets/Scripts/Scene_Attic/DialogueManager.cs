using UnityEngine;
using System.Collections.Generic;
using TMPro;
using System.Collections;

public class DialogueManager : MonoBehaviour
{
    [Header("残页面板")]
    public GameObject pagePanel;
    public TMP_Text paperText;

    [Header("对话面板")]
    public GameObject dialogPanel;
    public TMP_Text dialogText;

    [Header("通用")]
    public GameObject dimOverlay;
    public GameObject btnNext;

    [Header("打字机速度")]
    public float typeSpeed = 0.06f;

    private List<string> lines;
    private int index;
    private bool isTyping;
    private string fullText;
    private bool waitingForPage = true;

    // ===== 背包用：当前是不是在"重看背包残页"模式 =====
    private bool viewingFromInventory = false;

    void Start()
    {
        if (pagePanel != null) pagePanel.SetActive(false);
        if (dialogPanel != null) dialogPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
        if (btnNext != null) btnNext.SetActive(false);
    }

    // 场景里点小残页：完整序列（残页 + 独白）
    public void OpenPageSequence(List<string> contentLines)
    {
        viewingFromInventory = false;
        lines = contentLines;
        index = 0;
        if (dimOverlay != null) dimOverlay.SetActive(true);
        ShowCurrentLine();
    }

    // 背包里点缩略图：只看残页文字，不跑独白序列
    public void OpenPageFromInventory(string pageText)
    {
        viewingFromInventory = true;
        lines = new List<string> { "[PAGE] " + pageText };
        index = 0;
        if (dimOverlay != null) dimOverlay.SetActive(true);
        ShowCurrentLine();
    }

    void ShowCurrentLine()
    {
        if (index >= lines.Count)
        {
            CloseAll();
            return;
        }

        string raw = lines[index];
        paperText.text = "";
        dialogText.text = "";

        if (raw.StartsWith("[PAGE]"))
        {
            fullText = raw.Replace("[PAGE]", "").Trim();
            if (pagePanel != null) pagePanel.SetActive(true);
            if (dialogPanel != null) dialogPanel.SetActive(false);
            StartCoroutine(TypeText(paperText));
            waitingForPage = true;
        }
        else if (raw.StartsWith("[DIALOG]"))
        {
            fullText = raw.Replace("[DIALOG]", "").Trim();
            if (dialogPanel != null) dialogPanel.SetActive(true);
            if (pagePanel != null) pagePanel.SetActive(false);
            StartCoroutine(TypeText(dialogText));
            waitingForPage = false;
        }
        else
        {
            fullText = raw.Trim();
            if (dialogPanel != null) dialogPanel.SetActive(true);
            StartCoroutine(TypeText(dialogText));
            waitingForPage = false;
        }

        if (btnNext != null) btnNext.SetActive(false);
    }

    IEnumerator TypeText(TMP_Text target)
    {
        isTyping = true;
        target.text = "";
        foreach (char c in fullText)
        {
            target.text += c;
            yield return new WaitForSeconds(typeSpeed);
        }
        isTyping = false;
        if (btnNext != null) btnNext.SetActive(true);
    }

    // 绑定到 Btn_Next 的 OnClick
    public void OnClickNext()
    {
        // 第一击：还在打字 → 立刻补全整段，不再逐字
        if (isTyping)
        {
            StopAllCoroutines();
            if (waitingForPage) paperText.text = fullText;
            else dialogText.text = fullText;
            isTyping = false;
            if (btnNext != null) btnNext.SetActive(true);
            return;
        }

        // 第二击：进入下一条
        index++;
        ShowCurrentLine();
    }

    public void CloseAll()
    {
        if (pagePanel != null) pagePanel.SetActive(false);
        if (dialogPanel != null) dialogPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
        if (btnNext != null) btnNext.SetActive(false);
        paperText.text = "";
        dialogText.text = "";
    }
}
