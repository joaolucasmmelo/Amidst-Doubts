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

    // Static so scene objects (player, camera...) can react without referencing the prefab instance
    public static event Action<bool> PauseChanged;

    // Clears the static state when entering play mode with domain reload disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IsPaused = false;
        PauseChanged = null;
    }

    // Found at runtime, so the prefab works in any scene with an inventory
    InventoryUI inventoryUI;
    bool leaving;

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
        inventoryUI = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
        RefreshControlHints();
        SetPaused(false);
    }

    void Update()
    {
        if (leaving)
        {
            return;
        }
        if (pauseAction.action.WasPressedThisFrame())
        {
            // The inventory already pauses the game, so the pause menu only opens from normal gameplay
            if (IsPaused)
            {
                SetPaused(false);
            }
            else if (inventoryUI == null || !inventoryUI.IsOpen)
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
        IsPaused = paused;
        pausePanel.SetActive(paused);
        Time.timeScale = paused ? 0f : 1f;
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
            case MainMenuId:
                Leave(LoadMainMenu);
                break;
            case QuitId:
                Leave(Quit);
                break;
        }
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
        return $"<color=#{ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {description}";
    }
}
