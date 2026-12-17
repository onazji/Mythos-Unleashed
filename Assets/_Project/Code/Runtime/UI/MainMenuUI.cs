using UnityEngine;
using Mythos.Unleashed.Runtime.UI;
using Mythos.Unleashed.Runtime.SceneFlow; // ✅ Access SceneLoader

public class MainMenuUI : MonoBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string nextSceneName = "Oasis";
    [SerializeField] private string nextSpawnPointName = "OasisArrival";

    [Header("Museum Destination")]
    [SerializeField] private string museumSceneName = "MuseumHub_WindWard";
    [SerializeField] private string museumSpawnPointName = "";

    [Header("Fade Reference (Optional)")]
    [SerializeField] private SceneFadeController fadeController;

    private bool _isLoading;
    private string _pendingSceneName;
    private string _pendingSpawnPointName;

    private void Awake()
    {
        // Automatically find the FadePanel in the persistent Bootstrap
        if (fadeController == null)
            fadeController = FindObjectOfType<SceneFadeController>(true);
    }

    public void StartGame()
    {
        LoadDestination(nextSceneName, nextSpawnPointName);
    }

    public void StartAtMuseum()
    {
        LoadDestination(museumSceneName, museumSpawnPointName);
    }

    private void LoadDestination(string sceneName, string spawnPointName)
    {
        if (_isLoading) return;
        _isLoading = true;
        _pendingSceneName = sceneName;
        _pendingSpawnPointName = spawnPointName;

        if (fadeController != null)
        {
            fadeController.BeginFadeOut();
            Invoke(nameof(LoadPendingDestination), 1.0f); // Wait for fade to complete
        }
        else
        {
            Debug.LogWarning("[MainMenuUI] No FadeController found — loading immediately.");
            LoadPendingDestination();
        }
    }

    private void LoadPendingDestination()
    {
        SceneTransit.SetNextSpawn(_pendingSpawnPointName);

        if (SceneLoader.Instance != null)
        {
            SceneLoader.Instance.Load(_pendingSceneName);
            Debug.Log($"[MainMenuUI] Loading '{_pendingSceneName}' via SceneLoader.");
        }
        else
        {
            Debug.LogWarning("[MainMenuUI] SceneLoader instance not found — using direct load fallback.");
            UnityEngine.SceneManagement.SceneManager.LoadScene(_pendingSceneName);
        }
    }
}
