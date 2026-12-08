using System;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

// Pause menu: dark translucent overlay with text-only options on the left (Continue / Main Menu / Quit Game).
// Navigation, mouse and selection feedback are handled by the TextMenu on the options list.
public class PauseMenu : MonoBehaviour
{
    public const string ContinueId = "continue";
    public const string MainMenuId = "main_menu";
    public const string QuitId = "quit";
    public const string ControlsId = "controls";

    [Header("Input")]
    [SerializeField] InputActionReference pauseAction;
    [SerializeField] InputActionReference navigateAction;
    [SerializeField] InputActionReference confirmAction;
    [SerializeField] InputActionReference cancelAction;

    [Header("References")]
    [SerializeField] GameObject pausePanel;
    [SerializeField] TextMenu menu;
    [SerializeField] TextMeshProUGUI controlHintsText;
    // Optional: fades to black before going back to the main menu
    [SerializeField] ScreenFader fader;

    [Header("Scenes")]
    [SerializeField] string mainMenuSceneName = "MainMenu";

    [Header("Control hints")]
    [SerializeField] string navigateLabel = "W/S";
    [SerializeField] Color hintKeyColor = new Color(0.75f, 0.12f, 0.1f, 1f);

    // Lets other systems (like the inventory) ignore their input while the game is paused
    public static bool IsPaused { get; private set; }

    // True while paused and also on the frame the game resumes, so the key that closed the pause menu
    // (Confirm on "Continue", Cancel) is not read again by the inventory in that same frame
    // Also true after the player dies, while the game over screen owns the input
    public static bool BlocksInput => IsPaused || Time.frameCount == resumeFrame || PlayerHealth.PlayerIsDead;
    static int resumeFrame = -1;

    // Static so scene objects (player, camera...) can react without referencing the prefab instance
    public static event Action<bool> PauseChanged;

    // Clears the static state when entering play mode with domain reload disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IsPaused = false;
        PauseChanged = null;
        resumeFrame = -1;
    }

    // Found at runtime, so the prefab works in any scene with an inventory
    InventoryUI inventoryUI;
    bool leaving;
    // The puzzle inventory keeps the game frozen, so resuming restores the previous time scale instead of 1
    float timeScaleBeforePause = 1f;

    void OnEnable()
    {
        pauseAction.action.Enable();
        navigateAction.action.Enable();
        confirmAction.action.Enable();
        cancelAction.action.Enable();
        if (menu == null)
        {
            Debug.LogError("PauseMenu: the TextMenu is not assigned. Run Tools > Amidst Doubts > Menus > Upgrade Pause Menu Prefab.", this);
            return;
        }
        menu.Confirmed += OnConfirmed;
    }

    // Only the pause action is disabled here, the others are shared with the inventory
    void OnDisable()
    {
        if (menu != null)
        {
            menu.Confirmed -= OnConfirmed;
        }
        pauseAction.action.Disable();
        if (IsPaused)
        {
            SetPaused(false);
        }
    }

    void Start()
    {
        AddControlsEntry();
        inventoryUI = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
        RefreshControlHints();
        SetPaused(false);
    }

    void Update()
    {
        // The game over screen takes over once the player is dead
        // Code screen and escape screen handle their own input (unpausing would restart time under them)
        if (leaving || PlayerHealth.PlayerIsDead || ModalScreens.BlocksInput)
        {
            return;
        }
        if (pauseAction.action.WasPressedThisFrame())
        {
            if (IsPaused)
            {
                SetPaused(false);
            }
            // Opens from normal gameplay and from a puzzle screen, but not over the regular inventory
            // or the save point screen
            else if (!SaveMenu.BlocksInput && (inventoryUI == null || !inventoryUI.IsOpen || inventoryUI.InPuzzleMode))
            {
                SetPaused(true);
            }
            return;
        }
        if (IsPaused && cancelAction.action.WasPressedThisFrame())
        {
            SetPaused(false);
        }
    }

    // Opens or closes the pause menu and freezes the game; player behaviours react through PauseChanged
    public void SetPaused(bool paused)
    {
        if (paused && !IsPaused)
        {
            timeScaleBeforePause = Time.timeScale;
        }
        else if (!paused && IsPaused)
        {
            resumeFrame = Time.frameCount;
        }
        IsPaused = paused;
        pausePanel.SetActive(paused);
        Time.timeScale = paused ? 0f : timeScaleBeforePause;
        // Free cursor while paused so the options can be clicked
        Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = paused;

        if (paused && menu != null)
        {
            menu.ResetSelection();
        }
        PauseChanged?.Invoke(paused);
    }

    void OnConfirmed(string id)
    {
        switch (id)
        {
            case ContinueId:
                SetPaused(false);
                break;
            case ControlsId:
                menu.Interactable = false;
                ControlsGuide.Open(pausePanel.transform, () => menu.Interactable = true);
                break;
            case MainMenuId:
                Leave(LoadMainMenu);
                break;
            case QuitId:
                Leave(Quit);
                break;
        }
    }

    // "Controls" right below Continue, cloned from the Main Menu entry (same look, same column)
    void AddControlsEntry()
    {
        if (menu == null || menu.IndexOf(ControlsId) >= 0)
        {
            return;
        }
        int mainMenu = menu.IndexOf(MainMenuId);
        if (mainMenu < 0)
        {
            return;
        }
        TextMeshProUGUI source = menu.Options[mainMenu].label;
        TextMeshProUGUI label = Instantiate(source, source.transform.parent);
        label.name = "Controls";
        label.text = Loc.T("Controls");
        label.transform.SetSiblingIndex(source.transform.GetSiblingIndex());
        menu.InsertOption(mainMenu, ControlsId, label, "How to play: the controls and a few tips.");
    }

    // Keeps the game frozen while fading out, then runs the action
    void Leave(Action action)
    {
        leaving = true;
        menu.Interactable = false;
        if (fader != null)
        {
            fader.FadeOut(action);
        }
        else
        {
            action();
        }
    }

    void LoadMainMenu()
    {
        // Leaves the static state clean for the next time a game scene is loaded
        IsPaused = false;
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene(mainMenuSceneName);
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void RefreshControlHints()
    {
        controlHintsText.text = string.Join("<space=60>",
            Hint(navigateLabel, "Select"),
            Hint(InventoryUI.GetKeyLabel(confirmAction.action), "Confirm"),
            Hint(InventoryUI.GetKeyLabel(pauseAction.action), "Resume"));
    }

    string Hint(string key, string description)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {Loc.T(description)}";
    }
}
