using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;

public class VNManager : MonoBehaviour
{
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

    private string storyPath = Constants.STORY_PATH;
    private string defaultStoryFileName = Constants.DEFAULT_STORY_FILE_NAME;
    private string excelFileExtension = Constants.EXCEL_FILE_EXTENSION;
    private List<ExcelReader.ExcelData> storyData;
    private int currentLine = Constants.DEFAULT_START_LINE;

    // Start is called before the first frame update
    void Start()
    {
        InitializeAndLoadStory(defaultStoryFileName);
    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            DisplayNextLine();
        }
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
        backgroudImage.gameObject.SetActive(false);
        characterImage1.gameObject.SetActive(false);
        characterImage2.gameObject.SetActive(false);
        choicePanel.SetActive(false);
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
        if (currentLine == storyData.Count - 1)
        {
            if (storyData[currentLine].speakerName == Constants.END_OF_STORY)
            {
                Debug.Log(Constants.END_OF_STORY);
                return;
            }
            if (storyData[currentLine].speakerName == Constants.CHOICE)
            {
                ShowChoices();
                return;
            }
        }
        if (typewriterEffect.IsTyping())
        {
            typewriterEffect.CompleteLine();
        }
        else
        {
            var data = storyData[currentLine];
            speakerName.text = data.speakerName;
            speakingContent.text = data.speakingContent;
            typewriterEffect.StartTyping(speakingContent.text);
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
    }

    private void ShowChoices()
    {
        var data = storyData[currentLine];
        choiceButtion1.onClick.RemoveAllListeners();
        choicePanel.SetActive(true);
        choiceButtion1.GetComponentInChildren<TextMeshProUGUI>().text = data.speakingContent;
        choiceButtion1.onClick.AddListener(() => InitializeAndLoadStory(data.backgroundImageFileName));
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
        AudioClip audioClip = Resources.Load<AudioClip>(audioPath);
        if (audioClip != null) 
        {
            backgroundMusic.clip = audioClip;
            backgroundMusic.Play();
            backgroundMusic.loop = isLoop;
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
