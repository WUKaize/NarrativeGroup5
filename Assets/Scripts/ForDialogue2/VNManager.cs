using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class VNManager : MonoBehaviour
{
    public TextMeshProUGUI speakerName;
    public TextMeshProUGUI speakingContent;
    public TypewriterEffect typewriterEffect;
    public Image backgroudImage;
    public AudioSource backgroundMusic;

    private string storyPath = Constants.STORY_PATH;
    private string defaultStoryFileName = Constants.DEFAULT_STORY_FILE_NAME;
    private List<ExcelReader.ExcelData> storyData;
    private int currentLine = Constants.DEFAULT_START_LINE;

    // Start is called before the first frame update
    void Start()
    {
        LoadStoryFromFile(storyPath + defaultStoryFileName);
        DisplayNextLine();
    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            DisplayNextLine();
        }
    }

    void LoadStoryFromFile(string path)
    {
        storyData = ExcelReader.ReadExcel(path);
        if (storyData == null || storyData.Count == 0)
        {
            Debug.LogError(Constants.END_OF_STORY);
        }
    }
    void DisplayNextLine()
    {
        if (currentLine >= storyData.Count)
        {
            Debug.Log(Constants.END_OF_STORY);
            return;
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

            currentLine++;
        }
    }

    bool NotNullNorEmpty(string str)
    {
        return !string.IsNullOrEmpty(str);
    }

    void UpdateBackgroundImage(string imageFileName)
    {
        string imagePath = Constants.BACKGROUND_PATH + imageFileName;
        Sprite sprite = Resources.Load<Sprite>(imagePath);
        if (sprite != null)
        {
            backgroudImage.sprite = sprite;
        }
        else
        {
            Debug.Log(Constants.IMAGE_LOAD_FAILED + imagePath);
        }
    }

    void PlayBackgroundMusic(string musicFileName)
    {
        string musicPath = Constants.MUSIC_PATH + musicFileName;
        AudioClip audioClip = Resources.Load<AudioClip>(musicPath);
        if (audioClip != null)
        {
            backgroundMusic.clip = audioClip;
            backgroundMusic.Play();
            backgroundMusic.loop = true;
        }
        else
        {
            Debug.Log(Constants.MUSIC_LOAD_FAILED + musicPath);
        }
    }
}
