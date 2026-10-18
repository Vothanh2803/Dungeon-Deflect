using UnityEngine;
using UnityEngine.SceneManagement;

// Scene changes behind the SceneTransition flash (ported from GMTK-Game-Jam-2026). Lives on CanvasInAllScene.
// Buttons can call ChangeScene("name") / PlayGame() / QuitGame() from their OnClick.
public class SceneController : MonoBehaviour
{
    public static SceneController Instance { get; private set; }

    [Tooltip("Scene loaded by PlayGame().")]
    [SerializeField] private string gameplayScene = "CombatDemo";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (transform.parent == null) DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;   // Domain Reload is off
    }

    public void ChangeScene(string sceneName) => LoadBehindFlash(sceneName);

    public void PlayGame() => LoadBehindFlash(gameplayScene);

    public void ReloadScene() => LoadBehindFlash(SceneManager.GetActiveScene().name);

    public void QuitGame()
    {
        RunBehindFlash(() =>
        {
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        });
    }

    private void LoadBehindFlash(string sceneName)
    {
        // timeScale back to normal: a scene can be left during slow motion (never 0 in this project).
        RunBehindFlash(() =>
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(sceneName);
        });
    }

    private static void RunBehindFlash(System.Action action)
    {
        if (SceneTransition.Instance != null) SceneTransition.Instance.PlayTransition(action);
        else action();
    }
}
