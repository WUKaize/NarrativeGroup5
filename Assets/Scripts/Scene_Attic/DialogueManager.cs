using UnityEngine;
using System.Collections.Generic;
using TMPro;
using UnityEngine.UI;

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

    [Header("立绘（独白时一起出现）")]
    public Image character1Image;                  // 场景里的立绘 Image，没拖会自动找
    public string characterSpriteName = "lsy2";    // Resources/Images/Character/ 下的图片名

    [Header("打字机")]
    public float typeSpeed = 0.06f;
    public SceneTypewriter typewriter;   // 独立的打字机组件

    private List<string> lines;
    private int index;
    private bool waitingForPage = true;

    // ===== 背包用：当前是不是在"重看背包残页"模式 =====
    private bool viewingFromInventory = false;

    void Awake()
    {
        // 自动拿到打字机组件：Inspector 没拖也没关系，这里会补上
        if (typewriter == null)
        {
            typewriter = GetComponent<SceneTypewriter>();
            if (typewriter == null)
            {
                typewriter = gameObject.AddComponent<SceneTypewriter>();
            }
        }

        // 自动找立绘：Inspector 没拖时，按名字在场景里找 character1Image
        if (character1Image == null)
        {
            var found = GameObject.Find("character1Image");
            if (found != null)
            {
                character1Image = found.GetComponent<Image>();
            }
        }

        // 加载立绘图片（透明底 PNG 放在 Resources/Images/Character/ 下）
        if (character1Image != null && !string.IsNullOrEmpty(characterSpriteName))
        {
            Sprite sprite = Resources.Load<Sprite>("Images/Character/" + characterSpriteName);
            if (sprite != null)
            {
                character1Image.sprite = sprite;
                character1Image.preserveAspect = true;   // 保持人物比例，不拉伸
            }
            else
            {
                Debug.LogWarning("未找到立绘图片: Images/Character/" + characterSpriteName);
            }
        }

        // 图层顺序：把立绘挪到对话面板之前（同级里排在前面的先渲染=显示在文字后面）
        // 这样独白文字会盖在立绘上，而不是被立绘挡住
        if (character1Image != null && dialogPanel != null)
        {
            character1Image.transform.SetSiblingIndex(dialogPanel.transform.GetSiblingIndex());
        }
    }

    void Start()
    {
        if (pagePanel != null) pagePanel.SetActive(false);
        if (dialogPanel != null) dialogPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
        if (btnNext != null) btnNext.SetActive(false);
        if (character1Image != null) character1Image.gameObject.SetActive(false);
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

        // 先隐藏按钮，再由 ShowText 决定什么时候显示：
        //   不打字机 → ShowText 当场打开
        //   打字机   → 打完字后回调打开
        if (btnNext != null) btnNext.SetActive(false);

        if (raw.StartsWith("[PAGE]"))
        {
            // 残页文字：不用打字机，立绘隐藏
            ShowText(paperText, raw.Replace("[PAGE]", "").Trim(), false);
            if (pagePanel != null) pagePanel.SetActive(true);
            if (dialogPanel != null) dialogPanel.SetActive(false);
            if (character1Image != null) character1Image.gameObject.SetActive(false);
            waitingForPage = true;
        }
        else if (raw.StartsWith("[DIALOG]"))
        {
            // 独白：用打字机，立绘和独白一起出现
            ShowText(dialogText, raw.Replace("[DIALOG]", "").Trim(), true);
            if (dialogPanel != null) dialogPanel.SetActive(true);
            if (pagePanel != null) pagePanel.SetActive(false);
            if (character1Image != null) character1Image.gameObject.SetActive(true);
            waitingForPage = false;
        }
        else
        {
            // 默认：不用打字机，一次性显示，立绘隐藏
            ShowText(dialogText, raw.Trim(), false);
            if (dialogPanel != null) dialogPanel.SetActive(true);
            if (character1Image != null) character1Image.gameObject.SetActive(false);
            waitingForPage = false;
        }
    }

    // ===== 统一的显示入口：一行文字"要不要打字机"在这里决定 =====
    //   target      : 要显示的文字框
    //   content     : 完整文字内容
    //   useTypewriter : true=逐字显示；false=一次性显示
    void ShowText(TMP_Text target, string content, bool useTypewriter)
    {
        if (useTypewriter && typewriter != null)
        {
            // 用打字机：打完后由回调显示"下一句"按钮
            typewriter.StartTyping(target, content, typeSpeed, () =>
            {
                if (btnNext != null) btnNext.SetActive(true);
            });
        }
        else
        {
            // 不用打字机：立刻整段显示，按钮也马上出现
            typewriter.Stop();
            target.text = content;
            if (btnNext != null) btnNext.SetActive(true);
        }
    }

    // 绑定到 Btn_Next 的 OnClick
    public void OnClickNext()
    {
        // 第一击：还在打字 → 立刻补全整段，不再逐字
        if (typewriter != null && typewriter.IsTyping())
        {
            typewriter.Complete();
            if (btnNext != null) btnNext.SetActive(true);
            return;
        }

        // 第二击：进入下一条
        index++;
        ShowCurrentLine();
    }

    public void CloseAll()
    {
        if (typewriter != null) typewriter.Stop();
        if (pagePanel != null) pagePanel.SetActive(false);
        if (dialogPanel != null) dialogPanel.SetActive(false);
        if (dimOverlay != null) dimOverlay.SetActive(false);
        if (btnNext != null) btnNext.SetActive(false);
        if (character1Image != null) character1Image.gameObject.SetActive(false);
        paperText.text = "";
        dialogText.text = "";

        // 整段对话（残页+独白）播完，才让背包入口图标出现
        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.RevealBagButton();
        }
    }
}
