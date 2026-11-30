using System;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.SceneManagement;

// Pause menu: dark translucent overlay with text-only options on the left, navigated like the inventory menus
public class PauseMenu : MonoBehaviour
{
    enum PauseAction
    {
        Continue, Quit
    }

    [Serializable]
    class PauseOption
    {
        public PauseAction action;
        public TextMeshProUGUI label;
        [TextArea] public string description;
    }

    [Header("Input")]
    [SerializeField] InputActionReference pauseAction;
    [SerializeField] InputActionReference navigateAction;
    [SerializeField] InputActionReference confirmAction;
    [SerializeField] InputActionReference cancelAction;

    [Header("References")]
    [SerializeField] GameObject pausePanel;
    [SerializeField] TextMeshProUGUI descriptionText;
    [SerializeField] TextMeshProUGUI controlHintsText;

    [Header("Options")]
    [SerializeField] PauseOption[] options =
    {
        new PauseOption { action = PauseAction.Continue, description = "Close this menu and return to the game." },
        new PauseOption { action = PauseAction.Quit, description = "Leave the game and return to the main menu." },
    };

    [Header("Selection feedback")]
    [SerializeField] float selectedOffset = 24f;
    [SerializeField] float slideSpeed = 14f;
    [SerializeField] Color normalColor = new Color(1f, 1f, 1f, 0.55f);
    [SerializeField] Color selectedColor = Color.white;

    [Header("Control hints")]
    [SerializeField] string navigateLabel = "W/S";
    [SerializeField] Color hintKeyColor = new Color(1f, 0.84f, 0.3f, 1f);

    // Lets other systems (like the inventory) ignore their input while the game is paused
    public static bool IsPaused { get; private set; }

    // True while paused and also on the frame the game resumes, so the key that closed the pause menu
    // (Confirm on "Continue", Cancel) is not read again by the inventory in that same frame
    public static bool BlocksInput => IsPaused || Time.frameCount == resumeFrame;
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
    int selectedIndex;
    int lastDirection;
    float[] offsets;
    // The puzzle inventory keeps the game frozen, so resuming restores the previous time scale instead of 1
    float timeScaleBeforePause = 1f;

    void OnEnable()
    {
        pauseAction.action.Enable();
        navigateAction.action.Enable();
        confirmAction.action.Enable();
        cancelAction.action.Enable();
    }

    // Only the pause action is disabled here, the others are shared with the inventory
    void OnDisable()
    {
        pauseAction.action.Disable();
        if (IsPaused)
        {
            SetPaused(false);
        }
    }

    void Start()
    {
        inventoryUI = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
        offsets = new float[options.Length];
        RefreshControlHints();
        SetPaused(false);
    }

    void Update()
    {
        if (pauseAction.action.WasPressedThisFrame())
        {
            if (IsPaused)
            {
                SetPaused(false);
                return;
            }
            // Opens from normal gameplay and from a puzzle screen, but not over the regular inventory
            // or the save point screen
            if (!SaveMenu.BlocksInput && (inventoryUI == null || !inventoryUI.IsOpen || inventoryUI.InPuzzleMode))
            {
                SetPaused(true);
            }
        }
        if (!IsPaused)
        {
            return;
        }

        int step = ReadNavStep();
        if (step != 0)
        {
            Select(Mathf.Clamp(selectedIndex + step, 0, options.Length - 1));
        }
        if (confirmAction.action.WasPressedThisFrame())
        {
            Execute(options[selectedIndex].action);
        }
        else if (cancelAction.action.WasPressedThisFrame())
        {
            SetPaused(false);
        }

        AnimateOptions(Time.unscaledDeltaTime);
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
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (paused)
        {
            // Consumes a direction already held (e.g. walking) so it does not count as a menu step
            ReadNavStep();
            Select(0);
            SnapOptions();
        }
        PauseChanged?.Invoke(paused);
    }

    void Execute(PauseAction action)
    {
        switch (action)
        {
            case PauseAction.Continue:
                SetPaused(false);
                break;
            case PauseAction.Quit:
                SceneManager.LoadScene("MainMenu");
                break;
        }
    }

    // Changes the selected option, updating the colors and the description at the bottom of the screen
    void Select(int index)
    {
        selectedIndex = index;
        for (int i = 0; i < options.Length; i++)
        {
            options[i].label.color = i == selectedIndex ? selectedColor : normalColor;
        }
        descriptionText.text = options[selectedIndex].description;
    }

    // Smoothly pushes the selected label to the right and brings the others back, independent of the time scale
    void AnimateOptions(float deltaTime)
    {
        float t = 1f - Mathf.Exp(-slideSpeed * deltaTime);
        for (int i = 0; i < options.Length; i++)
        {
            float target = i == selectedIndex ? selectedOffset : 0f;
            offsets[i] = Mathf.Lerp(offsets[i], target, t);
            ApplyOffset(i);
        }
    }

    // Places every label at its final position, so the menu never opens mid-animation
    void SnapOptions()
    {
        for (int i = 0; i < options.Length; i++)
        {
            offsets[i] = i == selectedIndex ? selectedOffset : 0f;
            ApplyOffset(i);
        }
    }

    // The offset goes into the text margin so it also works when the labels are inside a layout group
    void ApplyOffset(int i)
    {
        Vector4 margin = options[i].label.margin;
        margin.x = offsets[i];
        options[i].label.margin = margin;
    }

    // Reads vertical navigation, returning one step per press (-1 up, 1 down)
    int ReadNavStep()
    {
        float y = navigateAction.action.ReadValue<Vector2>().y;
        int direction = y > 0.5f ? -1 : y < -0.5f ? 1 : 0;

        if (direction == lastDirection)
        {
            return 0;
        }
        lastDirection = direction;
        return direction;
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
