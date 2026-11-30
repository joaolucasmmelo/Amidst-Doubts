using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Main menu: title screen with New Game / Select Scene / Quit, plus a page listing every scene in the build (for testing)
public class MainMenuController : MonoBehaviour
{
    public const string NewGameId = "new_game";
    public const string SelectSceneId = "select_scene";
    public const string QuitId = "quit";
    const string BackId = "back";

    [Header("Scenes")]
    [Tooltip("Scene loaded by New Game. Must be in the build profile scene list")]
    [SerializeField] string gameSceneName = "_Sandbox";

    [Header("Pages")]
    [SerializeField] GameObject mainPage;
    [SerializeField] TextMenu mainMenu;
    [SerializeField] GameObject scenesPage;
    [SerializeField] TextMenu scenesMenu;
    // Labels for the scene list are cloned from this one (kept inactive)
    [SerializeField] TextMeshProUGUI sceneLabelTemplate;

    [Header("Input")]
    [SerializeField] InputActionReference cancelAction;
    [SerializeField] InputActionReference pauseAction;
    [SerializeField] InputActionReference confirmAction;

    [Header("References")]
    [SerializeField] ScreenFader fader;
    [SerializeField] TextMeshProUGUI controlHintsText;
    [SerializeField] Color hintKeyColor = new Color(0.75f, 0.12f, 0.1f, 1f);

    bool scenesBuilt;

    void Awake()
    {
        // Coming back from a paused game: make sure time runs and the mouse is usable
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void OnEnable()
    {
        cancelAction.action.Enable();
        pauseAction.action.Enable();
        mainMenu.Confirmed += OnMainConfirmed;
        scenesMenu.Confirmed += OnSceneConfirmed;
    }

    void OnDisable()
    {
        mainMenu.Confirmed -= OnMainConfirmed;
        scenesMenu.Confirmed -= OnSceneConfirmed;
    }

    void Start()
    {
        // Again in Start, in case something from the previous scene locked the cursor while unloading
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        ShowPage(scenes: false);
    }

    void Update()
    {
        if (scenesPage.activeSelf && (cancelAction.action.WasPressedThisFrame() || pauseAction.action.WasPressedThisFrame()))
        {
            ShowPage(scenes: false);
        }
    }

    void OnMainConfirmed(string id)
    {
        switch (id)
        {
            case NewGameId:
                // Forgets inventory/lives from a game left through the pause menu
                GameSession.ClearOnNextLoad();
                Load(() => fader.FadeOutAndLoad(gameSceneName));
                break;
            case SelectSceneId:
                ShowPage(scenes: true);
                break;
            case QuitId:
                Load(Quit);
                break;
        }
    }

    void OnSceneConfirmed(string id)
    {
        if (id == BackId)
        {
            ShowPage(scenes: false);
        }
        else if (int.TryParse(id, out int buildIndex))
        {
            Load(() => fader.FadeOutAndLoad(buildIndex));
        }
    }

    // Locks the menus so a second press does not start another load while fading out
    void Load(System.Action action)
    {
        mainMenu.Interactable = false;
        scenesMenu.Interactable = false;
        action();
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void ShowPage(bool scenes)
    {
        if (scenes)
        {
            BuildSceneList();
        }
        mainPage.SetActive(!scenes);
        scenesPage.SetActive(scenes);
        RefreshControlHints(scenes);
    }

    // One label per scene in the build profile (except this menu), plus Back
    void BuildSceneList()
    {
        if (scenesBuilt)
        {
            return;
        }
        scenesBuilt = true;
        int current = SceneManager.GetActiveScene().buildIndex;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            if (i == current)
            {
                continue;
            }
            string sceneName = System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
            AddSceneLabel(i.ToString(), sceneName.TrimStart('_'), $"Load the scene \"{sceneName}\".");
        }
        AddSceneLabel(BackId, "Back", "Return to the main menu.");
        scenesMenu.ResetSelection();
    }

    void AddSceneLabel(string id, string text, string description)
    {
        TextMeshProUGUI label = Instantiate(sceneLabelTemplate, sceneLabelTemplate.transform.parent);
        label.name = text;
        label.text = text;
        label.gameObject.SetActive(true);
        scenesMenu.AddOption(id, label, description);
    }

    void RefreshControlHints(bool scenes)
    {
        string select = Hint("W/S", "Select");
        string confirm = Hint(InventoryUI.GetKeyLabel(confirmAction.action), "Confirm");
        controlHintsText.text = scenes
            ? string.Join("<space=50>", select, confirm, Hint(InventoryUI.GetKeyLabel(pauseAction.action), "Back"))
            : string.Join("<space=50>", select, confirm);
    }

    string Hint(string key, string description)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {description}";
    }
}
