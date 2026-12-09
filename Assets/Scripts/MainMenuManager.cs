using UnityEngine;
using UnityEngine.SceneManagement;

// 统一管理主菜单所有按钮逻辑
public class MainMenuManager : MonoBehaviour
{
    [Header("跳转设置")]
    [SerializeField] private string gameSceneName = "Scene_Attic";

    // 点击"翻开档案"：新游戏（清空上一次的收集/存档点）
    public void StartGame()
    {
        if (GameProgress.Instance != null) GameProgress.Instance.ResetAll();

        // 调用淡入淡出工具，跳转游戏场景
        SceneFader.Instance.LoadScene(gameSceneName);
    }

    // 点击"读取存档"：打开存档面板（看已收集的残页 / 继续游戏）
    public void LoadGame()
    {
        MainMenuSavePanel.OpenSavePanel();
    }

    // 点击"设置"（占位）
    public void OpenSettings()
    {
        Debug.Log("设置面板开发中");
    }

    // 点击"退出游戏"
    public void QuitGame()
    {
        Application.Quit();
        #if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
        #endif
    }
}
