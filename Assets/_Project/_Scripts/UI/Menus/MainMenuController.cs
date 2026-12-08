using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Main menu: title screen with New Game / Select Scene / Options / Quit. The second page lists every scene in the
// build (for testing) or, for Options, the settings (the game's language)
public class MainMenuController : MonoBehaviour
{
    public const string NewGameId = "new_game";
    public const string SelectSceneId = "select_scene";
    public const string QuitId = "quit";
    const string BackId = "back";
    public const string OptionsId = "options";
    public const string ControlsId = "controls";
    const string LanguageId = "language";

    [Header("Scenes")]
    [Tooltip("Scene loaded by New Game. Must be in the build profile scene list")]
    [SerializeField] string gameSceneName = "House";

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

    // What the second page shows
    enum SubPage { None, Scenes, Options }
    SubPage subPage;
    TextMeshProUGUI subHeader;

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
        AddOptionsEntry();
        // The scene list was for testing: the demo starts from New Game only
        mainMenu.RemoveOption(SelectSceneId);
        AddEntryBefore(OptionsId, ControlsId, "Controls", "How to play: the controls and a few tips.");
        mainMenu.ResetSelection();
        Transform header = scenesPage.transform.Find("Header");
        subHeader = header != null ? header.GetComponent<TextMeshProUGUI>() : null;
        Loc.Changed += OnLanguageChanged;
        ShowPage(SubPage.None);
    }

    void OnDestroy()
    {
        Loc.Changed -= OnLanguageChanged;
    }

    void Update()
    {
        if (scenesPage.activeSelf && (cancelAction.action.WasPressedThisFrame() || pauseAction.action.WasPressedThisFrame()))
        {
            ShowPage(SubPage.None);
        }
    }

    // A new entry right above another one, cloned from it (same look, same column)
    void AddEntryBefore(string beforeId, string id, string text, string description)
    {
        int before = mainMenu.IndexOf(beforeId);
        if (before < 0 || mainMenu.IndexOf(id) >= 0)
        {
            return;
        }
        TextMeshProUGUI beforeLabel = mainMenu.Options[before].label;
        TextMeshProUGUI label = Instantiate(beforeLabel, beforeLabel.transform.parent);
        label.name = text;
        label.text = Loc.T(text);
        label.transform.SetSiblingIndex(beforeLabel.transform.GetSiblingIndex());
        mainMenu.InsertOption(before, id, label, description);
    }

    // "Options" goes right above Quit, cloned from it (same look, same column)
    void AddOptionsEntry()
    {
        int quit = mainMenu.IndexOf(QuitId);
        if (quit < 0 || mainMenu.IndexOf(OptionsId) >= 0)
        {
            return;
        }
        TextMeshProUGUI quitLabel = mainMenu.Options[quit].label;
        TextMeshProUGUI label = Instantiate(quitLabel, quitLabel.transform.parent);
        label.name = "Options";
        label.text = Loc.T("Options");
        label.transform.SetSiblingIndex(quitLabel.transform.GetSiblingIndex());
        mainMenu.InsertOption(quit, OptionsId, label, "Change the language of the game.");
        mainMenu.ResetSelection();
    }

    void OnMainConfirmed(string id)
    {
        switch (id)
        {
            case NewGameId:
                // Forgets inventory/lives from a game left through the pause menu
                GameSession.ClearOnNextLoad();
                SaveSystem.ForgetLastSlot();
                IntroCutscene.PlayOnNextLoad();
                Load(() => fader.FadeOutAndLoad(gameSceneName));
                break;
            case SelectSceneId:
                ShowPage(SubPage.Scenes);
                break;
            case OptionsId:
                ShowPage(SubPage.Options);
                break;
            case ControlsId:
                mainMenu.Interactable = false;
                ControlsGuide.Open(transform, () => mainMenu.Interactable = true);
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
            ShowPage(SubPage.None);
        }
        else if (id == LanguageId)
        {
            // Cycles through the languages; every text on screen follows
            Loc.Set(Loc.Current == Language.English ? Language.PortugueseBR : Language.English);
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

    void ShowPage(SubPage page)
    {
        subPage = page;
        bool sub = page != SubPage.None;
        if (sub)
        {
            scenesMenu.ClearOptions();
            if (page == SubPage.Scenes)
            {
                BuildSceneList();
            }
            else
            {
                BuildOptionsList();
            }
            if (subHeader != null)
            {
                subHeader.text = Loc.T(page == SubPage.Scenes ? "Select Scene" : "Options");
            }
        }
        mainPage.SetActive(!sub);
        scenesPage.SetActive(sub);
        RefreshControlHints(sub);
    }

    void BuildOptionsList()
    {
        AddSceneLabel(LanguageId, Loc.F("Language: {0}", Loc.LanguageName(Loc.Current)), "Choose the language of menus, notes and messages.");
        AddSceneLabel(BackId, Loc.T("Back"), "Return to the main menu.");
        scenesMenu.ResetSelection();
    }

    // Everything built by this script is rebuilt in the new language (fixed texts follow by themselves)
    void OnLanguageChanged()
    {
        if (subPage == SubPage.Options)
        {
            scenesMenu.ClearOptions();
            BuildOptionsList();
            if (subHeader != null)
            {
                subHeader.text = Loc.T("Options");
            }
        }
        int options = mainMenu.IndexOf(OptionsId);
        if (options >= 0)
        {
            mainMenu.Options[options].label.text = Loc.T("Options");
        }
        int controls = mainMenu.IndexOf(ControlsId);
        if (controls >= 0)
        {
            mainMenu.Options[controls].label.text = Loc.T("Controls");
        }
        mainMenu.RefreshDescription();
        RefreshControlHints(subPage != SubPage.None);
    }

    // One label per scene in the build profile (except this menu), plus Back
    void BuildSceneList()
    {
        int current = SceneManager.GetActiveScene().buildIndex;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            if (i == current)
            {
                continue;
            }
            string sceneName = System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
            AddSceneLabel(i.ToString(), sceneName.TrimStart('_'), Loc.F("Load the scene \"{0}\".", sceneName));
        }
        AddSceneLabel(BackId, Loc.T("Back"), "Return to the main menu.");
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
        return $"<color=#{ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {Loc.T(description)}";
    }
}
