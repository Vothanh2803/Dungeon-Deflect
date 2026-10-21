using DG.Tweening;
using UnityEngine;
using UnityEngine.SceneManagement;

// Restart / quit used by the pause menu and the result screen.
public static class CombatSceneUtility
{
    public static void Restart()
    {
        DOTween.KillAll();
        Time.timeScale = 1f;

        Scene scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0)
        {
            SceneManager.LoadScene(scene.buildIndex);
            return;
        }

#if UNITY_EDITOR
        // Scene not in Build Settings: load it by path (Play mode in the Editor only).
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(scene.name);
#endif
    }

    public const string MenuScene = "MainMenu";

    // Pause / result "MENU": the main menu (scene MainMenu in the Build Settings), or quit when there is none.
    public static void BackToMenu()
    {
        if (!Application.CanStreamedLevelBeLoaded(MenuScene))
        {
            Quit();
            return;
        }
        if (SceneController.Instance != null)
        {
            SceneController.Instance.ChangeScene(MenuScene);   // behind the flash; resets timeScale
            return;
        }
        DOTween.KillAll();
        Time.timeScale = 1f;
        SceneManager.LoadScene(MenuScene);
    }

    public static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
