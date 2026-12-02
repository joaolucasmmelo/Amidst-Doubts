using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Object locked by a number code (drawer, safe). Interacting moves the puzzle camera to it and shows one dial
// per digit: left/right picks a dial, up/down turns it, confirm tries the code, cancel leaves.
// The game is paused while it's open, like the inventory. Progress is saved like the PuzzleObject's
[RequireComponent(typeof(UniqueId))]
public class CombinationLock : MonoBehaviour, IInteractable, IInteractionPrompt
{
    const float RepeatDelay = 0.35f;
    const float RepeatRate = 0.1f;
    const float FlashTime = 0.35f;

    [Tooltip("Digits only. Its length is the number of dials")]
    [SerializeField] string code = "000";

    [Tooltip("Where the puzzle camera goes. If empty, a point in front of the object is used")]
    [SerializeField] Transform cameraPoint;

    [Header("Interaction prompt")]
    [Tooltip("Optional: where the prompt's arrowhead points. If empty, just above the top of the object")]
    [SerializeField] Transform promptPoint;
    [SerializeField] float promptHeight = 0.15f;

    [Header("Events")]
    [Tooltip("Called once when the right code is entered")]
    [SerializeField] UnityEvent onSolved;
    [Tooltip("Called when the scene loads with this lock already solved. Only put the scene in its final state")]
    [SerializeField] UnityEvent onRestoredSolved;

    // The lock open right now (only one at a time)
    static CombinationLock active;
    static int closedFrame = -1;

    // Input belongs to the code screen while it's open (and on the frame it closed)
    public static bool BlocksInput => active != null || Time.frameCount == closedFrame;

    InputAction navigateAction;
    InputAction confirmAction;
    InputAction cancelAction;

    int[] digits;
    int selected;
    int openedFrame;
    Vector2 heldDirection;
    float nextRepeat;
    float flashUntil;
    Color flashColor;
    string saveKey;

    // Screen built on first open
    GameObject screen;
    TextMeshProUGUI[] dialTexts;
    // Bars above and below the selected dial (shapes, not glyphs: the game font may lack arrows)
    Image arrowsUp;
    Image arrowsDown;

    public bool IsSolved { get; private set; }

    public string PromptLabel => null;
    public Vector3 PromptAnchor => promptPoint != null ? promptPoint.position : PromptAnchors.Above(this, promptHeight);
    public bool PromptVisible => !IsSolved;

    void Awake()
    {
        digits = new int[Mathf.Max(1, code.Length)];
        if (cameraPoint == null)
        {
            cameraPoint = new GameObject("CameraPoint (auto)").transform;
            cameraPoint.SetParent(transform, false);
            Vector3 position = transform.position + transform.forward * 1.2f + Vector3.up * 0.4f;
            cameraPoint.SetPositionAndRotation(position, Quaternion.LookRotation(transform.position - position));
        }

        saveKey = UniqueId.KeyOf(this);
        if (GameSession.TryGetPuzzleProgress(saveKey, out bool[] saved) && saved.Length == 1 && saved[0])
        {
            IsSolved = true;
        }
    }

    // In Start, so the objects the event points to have already run their own Awake
    void Start()
    {
        if (IsSolved)
        {
            onRestoredSolved.Invoke();
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        UniqueId.EnsureOn(this);
    }
#endif

    public void Interact()
    {
        if (IsSolved || active != null)
        {
            return;
        }
        navigateAction = InputSystem.actions?.FindAction("Inventory/Navigate");
        confirmAction = InputSystem.actions?.FindAction("Inventory/Confirm");
        cancelAction = InputSystem.actions?.FindAction("Inventory/Cancel");
        if (navigateAction == null || confirmAction == null || cancelAction == null)
        {
            Debug.LogWarning("CombinationLock: Inventory/Navigate, Confirm or Cancel action not found");
            return;
        }
        navigateAction.Enable();
        confirmAction.Enable();
        cancelAction.Enable();

        active = this;
        openedFrame = Time.frameCount;
        selected = 0;
        heldDirection = Vector2.zero;
        if (screen == null)
        {
            BuildScreen();
        }
        screen.SetActive(true);
        Time.timeScale = 0f;
        PuzzleCameraRig.Instance.Focus(cameraPoint);
        Refresh();
    }

    void Update()
    {
        if (active != this)
        {
            return;
        }
        // The press that opened it must not also confirm
        if (Time.frameCount == openedFrame)
        {
            return;
        }

        if (cancelAction.WasPressedThisFrame())
        {
            Close();
            return;
        }
        if (confirmAction.WasPressedThisFrame())
        {
            TryCode();
            return;
        }

        Vector2 direction = ReadDirection();
        if (direction != Vector2.zero)
        {
            bool fresh = direction != heldDirection;
            if (fresh || Time.unscaledTime >= nextRepeat)
            {
                Step(direction);
                nextRepeat = Time.unscaledTime + (fresh ? RepeatDelay : RepeatRate);
            }
        }
        heldDirection = direction;
        Refresh();
    }

    // Strongest axis of the navigate input, as a unit step
    Vector2 ReadDirection()
    {
        Vector2 value = navigateAction.ReadValue<Vector2>();
        if (value.magnitude < 0.5f)
        {
            return Vector2.zero;
        }
        return Mathf.Abs(value.x) > Mathf.Abs(value.y) ? new Vector2(Mathf.Sign(value.x), 0f) : new Vector2(0f, Mathf.Sign(value.y));
    }

    void Step(Vector2 direction)
    {
        if (direction.x != 0f)
        {
            selected = (selected + (int)direction.x + digits.Length) % digits.Length;
        }
        else
        {
            digits[selected] = (digits[selected] + (int)direction.y + 10) % 10;
        }
    }

    void TryCode()
    {
        string entered = string.Concat(System.Array.ConvertAll(digits, d => d.ToString()));
        if (entered != code)
        {
            flashColor = new Color(1f, 0.35f, 0.3f);
            flashUntil = Time.unscaledTime + FlashTime;
            Refresh();
            return;
        }

        IsSolved = true;
        GameSession.SetPuzzleProgress(saveKey, new[] { true });
        Close();
        onSolved.Invoke();
    }

    void Close()
    {
        if (active == this)
        {
            active = null;
        }
        closedFrame = Time.frameCount;
        if (screen != null)
        {
            screen.SetActive(false);
        }
        Time.timeScale = 1f;
        PuzzleCameraRig.Instance.Release();
    }

    void OnDisable()
    {
        if (active == this)
        {
            Close();
        }
    }

    // ========================================================
    // SCREEN
    // ========================================================

    void Refresh()
    {
        bool flashing = Time.unscaledTime < flashUntil;
        for (int i = 0; i < dialTexts.Length; i++)
        {
            dialTexts[i].text = digits[i].ToString();
            dialTexts[i].color = flashing ? flashColor : i == selected ? new Color(1f, 0.85f, 0.4f) : new Color(0.85f, 0.85f, 0.85f);
        }
        float x = dialTexts[selected].rectTransform.anchoredPosition.x;
        arrowsUp.rectTransform.anchoredPosition = new Vector2(x, arrowsUp.rectTransform.anchoredPosition.y);
        arrowsDown.rectTransform.anchoredPosition = new Vector2(x, arrowsDown.rectTransform.anchoredPosition.y);
    }

    void BuildScreen()
    {
        screen = new GameObject($"{name} Code Screen");
        Canvas canvas = screen.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        CanvasScaler scaler = screen.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Dark plate behind the dials
        const float Spacing = 110f;
        float width = digits.Length * Spacing + 80f;
        Image plate = new GameObject("Plate").AddComponent<Image>();
        plate.transform.SetParent(screen.transform, false);
        plate.color = new Color(0f, 0f, 0f, 0.6f);
        plate.raycastTarget = false;
        Place(plate.rectTransform, new Vector2(0f, 230f), new Vector2(width, 230f));

        dialTexts = new TextMeshProUGUI[digits.Length];
        float start = -(digits.Length - 1) * Spacing / 2f;
        for (int i = 0; i < digits.Length; i++)
        {
            dialTexts[i] = Label($"Dial{i}", 96f, new Vector2(start + i * Spacing, 230f));
        }
        arrowsUp = Bar("Up", new Vector2(start, 300f));
        arrowsDown = Bar("Down", new Vector2(start, 160f));

        TextMeshProUGUI hints = Label("Hints", 26f, new Vector2(0f, 80f));
        hints.rectTransform.sizeDelta = new Vector2(1400f, 50f);
        hints.color = new Color(0.8f, 0.8f, 0.8f);
        // Same look as the other screens' hints. The navigate action is a composite (WASD + arrows): its
        // binding text was a long run of keys that overlapped itself, so it's written by hand
        hints.textWrappingMode = TextWrappingModes.NoWrap;
        hints.text = string.Join("<space=60>",
            Hint("WASD", "Choose / Turn"),
            Hint(InventoryUI.GetKeyLabel(confirmAction), "Try"),
            Hint(InventoryUI.GetKeyLabel(cancelAction), "Back"));
    }

    static string Hint(string key, string description)
    {
        return $"<color=#BF1F1A>[{key}]</color> {Loc.T(description)}";
    }

    TextMeshProUGUI Label(string objectName, float size, Vector2 position)
    {
        TextMeshProUGUI text = new GameObject(objectName).AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(screen.transform, false);
        GameFont.Apply(text);
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        Place(text.rectTransform, position, new Vector2(120f, 120f));
        return text;
    }

    Image Bar(string objectName, Vector2 position)
    {
        Image bar = new GameObject(objectName).AddComponent<Image>();
        bar.transform.SetParent(screen.transform, false);
        bar.color = new Color(1f, 0.85f, 0.4f);
        bar.raycastTarget = false;
        Place(bar.rectTransform, position, new Vector2(60f, 5f));
        return bar;
    }

    // Anchored to the bottom center of the screen
    static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
