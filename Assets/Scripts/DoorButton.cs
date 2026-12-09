using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 走廊里的门按钮：
/// 1. 鼠标悬停 → 在鼠标旁显示一句提示（跟随鼠标的 Tooltip）
/// 2. 点击门 → 播放开门音效，音效播完再跳转到目标场景
/// 所有参数都暴露在 Inspector，可直接改。
/// </summary>
public class DoorButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("跳转")]
    [Tooltip("目标场景名，必须在 Build Settings 里")]
    public string targetScene = "Scene_Attic";

    [Header("悬停提示")]
    [TextArea] public string hoverHint = "进入阁楼";
    [Tooltip("提示文字用的中文字体，不填则尝试自动找项目里的 FZSTK")]
    public TMP_FontAsset hintFont;
    public float hintFontSize = 28f;
    public Color hintTextColor = new Color(1f, 0.95f, 0.8f, 1f);
    public Color hintBgColor = new Color(0f, 0f, 0f, 0.75f);
    public Vector2 hintSize = new Vector2(320f, 70f);   // 提示框尺寸
    public Vector2 hintOffset = new Vector2(0f, 50f);   // 相对鼠标的位置偏移
    [Tooltip("提示框是否需要圆角/描边等更多样式，可在 Scene 里选中 DoorHintRoot 手调")]
    public Sprite hintBackgroundSprite;                 // 可选：提示框背景图

    [Header("音效")]
    [Tooltip("Resources/Audio/Vocal/ 下的文件名，不带扩展名")]
    public string openSoundName = "Audio/Vocal/openWoodenDoor";
    [Range(0f, 1f)] public float openSoundVolume = 1f;
    [Tooltip("true = 等开门音效播完再跳场景（能听完整开门声）；false = 立刻跳")]
    public bool waitSoundBeforeLoad = true;

    // ===== 内部状态 =====
    private GameObject hintRoot;
    private TextMeshProUGUI hintText;
    private Canvas canvas;
    private AudioSource audioSource;
    private bool isEntering = false;   // 防止连点重复跳场景
    private Vector2 hintSizeHalf;

    void Awake()
    {
        hintSizeHalf = hintSize * 0.5f;
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;

        // 自动监听自身 Button 的点击，无需在 Inspector 里拖事件
        Button btn = GetComponent<Button>();
        if (btn != null) btn.onClick.AddListener(OnClick);

        canvas = GetComponentInParent<Canvas>();
        BuildHint();
    }

    void OnDisable()
    {
        if (hintRoot != null) hintRoot.SetActive(false);
    }

    // ---------- 悬停提示 ----------
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (isEntering) return;
        ShowHint();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        HideHint();
    }

    void ShowHint()
    {
        if (hintRoot == null) BuildHint();
        if (hintRoot == null) return;

        if (hintText != null) hintText.text = hoverHint;
        hintRoot.SetActive(true);
        hintRoot.transform.SetAsLastSibling();   // 提示在最上层
        MoveHintToMouse();
    }

    void HideHint()
    {
        if (hintRoot != null) hintRoot.SetActive(false);
    }

    void Update()
    {
        if (hintRoot != null && hintRoot.activeSelf)
            MoveHintToMouse();
    }

    void MoveHintToMouse()
    {
        if (hintRoot == null) return;
        RectTransform rt = hintRoot.GetComponent<RectTransform>();

        Vector2 local;
        Camera cam = (canvas != null && canvas.renderMode == RenderMode.ScreenSpaceCamera) ? canvas.worldCamera : null;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)canvas.transform, Input.mousePosition, cam, out local);

        // 限制在屏幕内，避免贴边被裁掉
        Rect canvasRect = ((RectTransform)canvas.transform).rect;
        float x = Mathf.Clamp(local.x + hintOffset.x,
            canvasRect.xMin + hintSizeHalf.x, canvasRect.xMax - hintSizeHalf.x);
        float y = Mathf.Clamp(local.y + hintOffset.y,
            canvasRect.yMin + hintSizeHalf.y, canvasRect.yMax - hintSizeHalf.y);
        rt.anchoredPosition = new Vector2(x, y);
    }

    // ---------- 点击开门 ----------
    public void OnClick()
    {
        if (isEntering) return;
        StartCoroutine(OpenDoorAndLoad());
    }

    IEnumerator OpenDoorAndLoad()
    {
        isEntering = true;
        HideHint();
        Button btn = GetComponent<Button>();
        if (btn != null) btn.interactable = false;

        // 播放开门音效
        AudioClip clip = Resources.Load<AudioClip>(openSoundName);
        if (clip != null)
        {
            audioSource.clip = clip;
            audioSource.volume = openSoundVolume;
            audioSource.Play();
            Debug.Log("[DoorButton] 播放开门音效: " + openSoundName);
        }
        else
        {
            Debug.LogWarning("[DoorButton] 找不到音效 Resources/" + openSoundName);
        }

        // 等音效播完再跳（能听完整开门声）
        if (waitSoundBeforeLoad && clip != null)
            yield return new WaitForSeconds(clip.length);

        // 检查场景是否在 Build Settings
        bool inBuild = false;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name == targetScene) { inBuild = true; break; }
        }
        if (!inBuild)
        {
            Debug.LogWarning("[DoorButton] 场景不在 Build Settings，无法跳转: " + targetScene);
            isEntering = false;
            if (btn != null) btn.interactable = true;
            yield break;
        }

        SceneManager.LoadScene(targetScene);
    }

    // ---------- 动态搭提示框 ----------
    void BuildHint()
    {
        if (canvas == null) canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[DoorButton] 找不到 Canvas，无法显示悬停提示");
            return;
        }

        hintRoot = new GameObject("DoorHintRoot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        hintRoot.transform.SetParent(canvas.transform, false);
        RectTransform rt = hintRoot.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = hintSize;

        Image bg = hintRoot.GetComponent<Image>();
        if (hintBackgroundSprite != null) bg.sprite = hintBackgroundSprite;
        bg.color = hintBgColor;
        bg.raycastTarget = false;   // 不挡鼠标事件

        GameObject textGo = new GameObject("HintText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(hintRoot.transform, false);
        RectTransform trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(10f, 6f);
        trt.offsetMax = new Vector2(-10f, -6f);

        hintText = textGo.GetComponent<TextMeshProUGUI>();
        if (hintFont == null)
            hintFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/FZSTK SDF 2");
        if (hintFont != null) hintText.font = hintFont;
        hintText.fontSize = hintFontSize;
        hintText.color = hintTextColor;
        hintText.alignment = TextAlignmentOptions.Center;
        hintText.enableWordWrapping = true;
        hintText.raycastTarget = false;

        hintRoot.SetActive(false);
    }
}
