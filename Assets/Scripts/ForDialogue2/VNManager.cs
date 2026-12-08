using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using DG.Tweening;

public class VNManager : MonoBehaviour
{
    [Header("起始故事文件（留空=用默认1；Keep场景填3）")]
    public string initialStoryFile = "";

    [Header("结局残页（读到指定台词后弹出）")]
    public EndingPageManager endingPageManager;
    // 读到这句台词后弹结局残页（留空则不弹）。用台词前几个字匹配即可，避免全字匹配
    public string endingTriggerKeyword = "记住不是为了继续憎恨";
    [TextArea(3, 10)]
    public string endingPageText = "档案被妥善封存，没有销毁。林家的秘密被保留下来，等待愿意读懂它的后人。\n痛苦不会消失，但记忆，是留给逝者最后的尊重。";

    public TextMeshProUGUI speakerName;
    public TextMeshProUGUI speakingContent;
    public TypewriterEffect typewriterEffect;
    public AudioSource vocalAudio;
    public Image backgroudImage;
    public AudioSource backgroundMusic;
    public Image characterImage1;
    public Image characterImage2;
    public GameObject choicePanel;
    public Button choiceButtion1;
    public Button choiceButtion2;

    private string storyPath = Constants.STORY_PATH;
    private string defaultStoryFileName = Constants.DEFAULT_STORY_FILE_NAME;
    private string excelFileExtension = Constants.EXCEL_FILE_EXTENSION;
    private List<ExcelReader.ExcelData> storyData;
    private int currentLine = Constants.DEFAULT_START_LINE;
    private bool pendingEnding = false;   // 触发句已显示，等打字完且玩家点击后再弹结局残页

    // Start is called before the first frame update
    void Start()
    {
        // 场景单独指定了文件就用它（如 Keep 填 "3"），否则用默认 "1"
        string startFile = string.IsNullOrEmpty(initialStoryFile) ? defaultStoryFileName : initialStoryFile;

        // 音乐从对话一开始就循环播放，贯穿对话、结局文字和内心独白
        if (endingPageManager != null)
        {
            endingPageManager.PlayMusic();
        }

        InitializeAndLoadStory(startFile);
    }

    // Update is called once per frame
    void Update()
    {
        // 结局残页显示时，点击交给 EndingPageManager 关闭，这里不推进对话
        if (endingPageManager != null && endingPageManager.IsShowing())
        {
            return;
        }

        // 选项面板打开时，不响应鼠标点击，避免误触把对话往下推
        if (choicePanel != null && choicePanel.activeSelf)
        {
            return;
        }
        if (Input.GetMouseButtonDown(0))
        {
            DisplayNextLine();
        }
    }

    void ShowEndingPage()
    {
        if (endingPageManager == null)
        {
            Debug.LogWarning("VNManager: 未绑定 EndingPageManager，结局残页无法显示");
            return;
        }
        endingPageManager.Show(endingPageText);
    }

    void InitializeAndLoadStory(string fileName)
    {
        Initialize();
        LoadStoryFromFile(fileName);
        DisplayNextLine();
    }
    void Initialize()
    {
        currentLine = Constants.DEFAULT_START_LINE;
        if (backgroudImage != null) backgroudImage.gameObject.SetActive(false);
        if (characterImage1 != null) characterImage1.gameObject.SetActive(false);
        if (characterImage2 != null) characterImage2.gameObject.SetActive(false);
        if (choicePanel != null) choicePanel.SetActive(false);
        if (choiceButtion1 != null) choiceButtion1.gameObject.SetActive(false);
        if (choiceButtion2 != null) choiceButtion2.gameObject.SetActive(false);
    }
    void LoadStoryFromFile(string fileName)
    {
        var path = storyPath + fileName + excelFileExtension;
        storyData = ExcelReader.ReadExcel(path);
        if (storyData == null || storyData.Count == 0)
        {
            Debug.LogError(Constants.END_OF_STORY);
        }
    }
    void DisplayNextLine()
    {
        // 0. 结局触发句已显示：打字中这一下先补全文字，打完后这一下才弹结局残页。
        //    必须放在最前面，否则会被后面的空行/END_OF_STORY 检查提前 return。
        if (pendingEnding)
        {
            if (typewriterEffect != null && typewriterEffect.IsTyping())
            {
                typewriterEffect.CompleteLine();
            }
            else
            {
                pendingEnding = false;
                ShowEndingPage();
            }
            return;
        }

        // 1. 先判断当前行是不是“指令行”。
        //    关键修复：不再要求当前行必须是最后一行。
        //    因为 Excel 末尾常常有多余空行，choice 行并不一定是最后一行。
        if (currentLine < storyData.Count)
        {
            var currentData = storyData[currentLine];

            if (currentData.speakerName == Constants.END_OF_STORY)
            {
                Debug.Log(Constants.END_OF_STORY);
                return;
            }

            // Excel 末尾的空行（名字和内容都为空）视为对话结束，不再显示空白行
            if (string.IsNullOrEmpty(currentData.speakerName) &&
                string.IsNullOrEmpty(currentData.speakingContent))
            {
                Debug.Log(Constants.END_OF_STORY);
                return;
            }

            if (currentData.speakerName == Constants.CHOICE && !typewriterEffect.IsTyping())
            {
                ShowChoices();
                return; // 停在这里，等玩家点选项按钮，不要 currentLine++
            }
        }

        // 2. 打字机还在打字：这一下点击只负责把整行文字显示完
        if (typewriterEffect.IsTyping())
        {
            typewriterEffect.CompleteLine();
            return;
        }

        // 3. 越界保护：行已经读完了，直接结束
        if (currentLine >= storyData.Count)
        {
            Debug.Log(Constants.END_OF_STORY);
            return;
        }

        // 4. 正常显示一行对话
        var data = storyData[currentLine];
        speakerName.text = data.speakerName;
        speakingContent.text = data.speakingContent;
        typewriterEffect.StartTyping(speakingContent.text);

        // 这句话是结局触发句 → 标记一下，打字完后再点一下才弹结局残页（仅在绑了管理器时）
        if (endingPageManager != null &&
            !string.IsNullOrEmpty(endingTriggerKeyword) &&
            data.speakingContent.Contains(endingTriggerKeyword))
        {
            pendingEnding = true;
        }
        if (NotNullNorEmpty(data.backgroundImageFileName))
        {
            UpdateBackgroundImage(data.backgroundImageFileName);
        }
        if (NotNullNorEmpty(data.backgroundMusicFileName))
        {
            PlayBackgroundMusic(data.backgroundMusicFileName); 
        }
        if (NotNullNorEmpty(data.vocalAudioFileName))
        {
            PlayVocalAudio(data.vocalAudioFileName);
        }
        if (NotNullNorEmpty(data.character1Action))
        {
            UpdateCharacterImage(data.character1Action, data.character1ImageFileName, 
                characterImage1, data.coordinateX1);
        }
        if (NotNullNorEmpty(data.character2Action))
        {
            UpdateCharacterImage(data.character2Action, data.character2ImageFileName, 
                characterImage2, data.coordinateX2);
        }
        currentLine++;
    }

    private void ShowChoices()
    {
        var data = storyData[currentLine];

        // 先解绑旧事件、隐藏两个按钮，避免上一次选择的按钮残留
        choiceButtion1.onClick.RemoveAllListeners();
        choiceButtion2.onClick.RemoveAllListeners();
        choiceButtion1.gameObject.SetActive(false);
        choiceButtion2.gameObject.SetActive(false);

        // 按钮1：B列=按钮文字，按钮目标=C列(Bglmg)
        SetupChoiceButton(choiceButtion1, data.speakingContent, data.backgroundImageFileName);

        // 按钮2：只有 D列(Action1) 填了文字才显示，目标=E列(x1)
        // 这样 1.xlsx 只填 B/C 时，只出现一个按钮；需要两个选项时才填 D/E
        SetupChoiceButton(choiceButtion2, data.character1Action, data.coordinateX1);

        choicePanel.SetActive(true);
    }

    // 配置一个选项按钮：有文字就显示并绑定跳转，没文字就保持隐藏
    void SetupChoiceButton(Button button, string label, string target)
    {
        if (string.IsNullOrEmpty(label))
        {
            button.gameObject.SetActive(false);
            return;
        }

        button.gameObject.SetActive(true);
        button.GetComponentInChildren<TextMeshProUGUI>().text = label;
        button.onClick.RemoveAllListeners();

        // 目标如果是 Build Settings 里的场景名 → 跳场景；否则当作 Excel 文件名加载
        if (IsSceneInBuildSettings(target))
        {
            button.onClick.AddListener(() => SceneManager.LoadScene(target));
        }
        else if (!string.IsNullOrEmpty(target))
        {
            button.onClick.AddListener(() => InitializeAndLoadStory(target));
        }
    }

    // 判断一个名字是不是有效的场景（放在 Build Settings 里的场景才能 LoadScene）
    bool IsSceneInBuildSettings(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            return false;
        }
        int count = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < count; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name == sceneName)
            {
                return true;
            }
        }
        return false;
    }

    bool NotNullNorEmpty(string str)
    {
        return !string.IsNullOrEmpty(str);
    }

    void UpdateBackgroundImage(string imageFileName)
    {
        string imagePath = Constants.BACKGROUND_PATH + imageFileName;
        UpdateImage(imagePath, backgroudImage);
    }

    void UpdateCharacterImage(string action, string imageFileName, Image characterImage, string x)
    {
        //根据action执行对应的动画或操作
        if (action.StartsWith(Constants.APPEAR_AT)) //解析appearAt在(x, y)处的动作并显示立绘
        {
            string imagePath = Constants.CHARACTER_PATH + imageFileName;
            if (NotNullNorEmpty(x))
            {
                UpdateImage(imagePath, characterImage);
                var newPosition = new Vector2(float.Parse(x), characterImage.rectTransform.anchoredPosition.y);
                characterImage.rectTransform.anchoredPosition = newPosition;
                characterImage.DOFade(1, Constants.DURATION_TIME).From(0);
            }
            else
            {
                Debug.LogError(Constants.COORDINATE_MISSING);
            }
        }
        else if(action == Constants.DISAPPEAR)
        {
            characterImage.DOFade(0, Constants.DURATION_TIME).OnComplete(() => characterImage.gameObject.SetActive(false));
        }
        else if (action.StartsWith(Constants.characterActionMoveTo))
        {
            if (NotNullNorEmpty(x))
            {
                characterImage.rectTransform.DOAnchorPosX(float.Parse(x), Constants.DURATION_TIME);
            }
            else
            {
                Debug.LogError(Constants.COORDINATE_MISSING);
            }
        }
    }

    void PlayBackgroundMusic(string musicFileName)
    {
        string musicPath = Constants.MUSIC_PATH + musicFileName;
        PlayAudio(musicPath, backgroundMusic, true);
    }

    void PlayVocalAudio(string audioFileName)
    {
        string audioPath = Constants.VOCAL_PATH + audioFileName;
        PlayAudio(audioPath, vocalAudio, false);
    }

    void UpdateImage(string imagePath, Image image)
    {
        Sprite sprite = Resources.Load<Sprite>(imagePath);
        if (sprite != null)
        {
            image.sprite = sprite;
            image.gameObject.SetActive(true);
        }
        else
        {
            Debug.Log(Constants.AUDIO_LOAD_FAILED + imagePath);
        }
    }

    void PlayAudio(string audioPath, AudioSource audioSource, bool isLoop) 
    {
        // 没绑音频源（如 Keep 场景只有纯对话）就跳过，避免空引用崩溃
        if (audioSource == null)
        {
            return;
        }
        AudioClip audioClip = Resources.Load<AudioClip>(audioPath);
        if (audioClip != null) 
        {
            audioSource.clip = audioClip;
            audioSource.Play();
            audioSource.loop = isLoop;
        }
        else
        {
            if(audioSource == vocalAudio)
            {
                Debug.LogError(Constants.VOCAL_LOAD_FAILED +  audioPath);
            }
            if(audioSource == backgroundMusic)
            {
                Debug.LogError(Constants.AUDIO_LOAD_FAILED + audioPath);
            }
        }

    }
}
