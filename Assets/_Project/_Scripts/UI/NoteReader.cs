using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Full screen view of a ReadableNote: the world darkens and the sheet is held up with its text written on it.
// The game is paused while it's open (like the code screen); interact, confirm, cancel or pause closes it.
// Builds its own overlay canvas the first time a note is read
public class NoteReader : MonoBehaviour
{
    const float ReferenceHeight = 1080f;
    const float SheetHeight = 940f;
    const float FadeTime = 0.18f;
    const float MinFontSize = 18f;
    static readonly Vector2 ShadowOffset = new Vector2(12f, -16f);

    static NoteReader instance;
    static int closedFrame = -1;

    public static bool IsOpen { get; private set; }

    // Input belongs to the note while it's open (and on the frame it closed, so the closing press doesn't
    // also reopen it, pause the game or open the inventory)
    public static bool BlocksInput => IsOpen || Time.frameCount == closedFrame;

    InputAction[] closeActions;
    InputAction interactAction;
    CanvasGroup group;
    RectTransform sheet;
    RawImage sheetImage;
    RawImage shadow;
    RectTransform textArea;
    TextMeshProUGUI body;
    TextMeshProUGUI hints;
    int openedFrame;
    float openedAt;
    float timeScaleBefore = 1f;

    public static void Open(ReadableNote note)
    {
        if (IsOpen || note == null)
        {
            return;
        }
        if (instance == null)
        {
            instance = Create();
        }
        instance.Show(note);
    }

    static NoteReader Create()
    {
        NoteReader reader = new GameObject("NoteReader").AddComponent<NoteReader>();
        reader.Build();
        return reader;
    }

    void Show(ReadableNote note)
    {
        interactAction = InputSystem.actions?.FindAction("Player/Interact");
        closeActions = new[]
        {
            interactAction,
            InputSystem.actions?.FindAction("Inventory/Confirm"),
            InputSystem.actions?.FindAction("Inventory/Cancel"),
            InputSystem.actions?.FindAction("Inventory/Pause"),
        };
        foreach (InputAction action in closeActions)
        {
            action?.Enable();
        }

        // Sheet keeps the paper's proportions
        Texture2D paper = note.Paper;
        float aspect = paper != null && paper.height > 0 ? (float)paper.width / paper.height : 0.75f;
        sheet.sizeDelta = new Vector2(SheetHeight * aspect, SheetHeight);
        sheet.localRotation = Quaternion.Euler(0f, 0f, note.Tilt);
        sheetImage.texture = paper;
        sheetImage.color = paper != null ? Color.white : new Color(0.9f, 0.86f, 0.76f);
        shadow.texture = paper;
        shadow.rectTransform.sizeDelta = sheet.sizeDelta;
        shadow.rectTransform.localRotation = sheet.localRotation;

        Vector4 m = note.Margins;
        textArea.anchorMin = new Vector2(m.x, m.w);
        textArea.anchorMax = new Vector2(1f - m.z, 1f - m.y);
        textArea.offsetMin = Vector2.zero;
        textArea.offsetMax = Vector2.zero;

        string content = Loc.T(note.Text);
        if (!string.IsNullOrEmpty(note.Signature))
        {
            content += $"\n\n<align=right>— {note.Signature}</align>";
        }
        body.text = content;
        body.color = note.Ink;
        body.fontSizeMax = note.FontSize;
        body.fontSizeMin = Mathf.Min(MinFontSize, note.FontSize);

        string key = interactAction != null ? InventoryUI.GetKeyLabel(interactAction) : "E";
        hints.text = $"<color=#BF1F1A>[{key}]</color> {Loc.T("Close")}";

        IsOpen = true;
        openedFrame = Time.frameCount;
        openedAt = Time.unscaledTime;
        timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        group.alpha = 0f;
        group.gameObject.SetActive(true);
    }

    void Close()
    {
        IsOpen = false;
        closedFrame = Time.frameCount;
        group.gameObject.SetActive(false);
        Time.timeScale = timeScaleBefore;
    }

    void Update()
    {
        if (!IsOpen)
        {
            return;
        }
        // Unscaled: the game is paused. The sheet rises a little as it fades in
        float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / FadeTime);
        group.alpha = t;
        sheet.anchoredPosition = new Vector2(0f, Mathf.Lerp(-30f, 10f, 1f - (1f - t) * (1f - t)));
        shadow.rectTransform.anchoredPosition = sheet.anchoredPosition + ShadowOffset;

        // The press that opened it must not also close it
        if (Time.frameCount == openedFrame)
        {
            return;
        }
        foreach (InputAction action in closeActions)
        {
            if (action != null && action.WasPressedThisFrame())
            {
                Close();
                return;
            }
        }
    }

    void OnDestroy()
    {
        if (instance != this)
        {
            return;
        }
        instance = null;
        // Scene unloaded while reading
        if (IsOpen)
        {
            IsOpen = false;
            Time.timeScale = timeScaleBefore;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        IsOpen = false;
        closedFrame = -1;
    }

    // ========================================================
    // SCREEN
    // ========================================================

    void Build()
    {
        GameObject root = new GameObject("Screen");
        root.transform.SetParent(transform, false);
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Over the HUD and the world messages, under the pause menu's fader
        canvas.sortingOrder = 60;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, ReferenceHeight);
        scaler.matchWidthOrHeight = 1f;
        group = root.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // The world fades into the dark behind the sheet
        Image dark = new GameObject("Dark").AddComponent<Image>();
        dark.transform.SetParent(root.transform, false);
        dark.color = new Color(0f, 0f, 0f, 0.86f);
        dark.raycastTarget = false;
        Stretch(dark.rectTransform);

        // Shadow under the sheet: the same paper in black, so it follows the torn edges
        shadow = new GameObject("Shadow").AddComponent<RawImage>();
        shadow.transform.SetParent(root.transform, false);
        shadow.color = new Color(0f, 0f, 0f, 0.6f);
        shadow.raycastTarget = false;

        sheetImage = new GameObject("Sheet").AddComponent<RawImage>();
        sheetImage.transform.SetParent(root.transform, false);
        sheetImage.raycastTarget = false;
        sheet = sheetImage.rectTransform;

        body = new GameObject("Text").AddComponent<TextMeshProUGUI>();
        body.transform.SetParent(sheet, false);
        textArea = body.rectTransform;
        ApplyFont(body);
        body.enableAutoSizing = true;
        body.alignment = TextAlignmentOptions.TopLeft;
        body.textWrappingMode = TextWrappingModes.Normal;
        body.overflowMode = TextOverflowModes.Truncate;
        body.lineSpacing = 8f;
        body.paragraphSpacing = 10f;
        body.raycastTarget = false;

        hints = new GameObject("Hints").AddComponent<TextMeshProUGUI>();
        hints.transform.SetParent(root.transform, false);
        GameFont.Apply(hints);
        hints.fontSize = 28f;
        hints.color = new Color(0.8f, 0.8f, 0.8f);
        hints.alignment = TextAlignmentOptions.Bottom;
        hints.textWrappingMode = TextWrappingModes.NoWrap;
        hints.raycastTarget = false;
        RectTransform hintsRect = hints.rectTransform;
        hintsRect.anchorMin = new Vector2(0f, 0f);
        hintsRect.anchorMax = new Vector2(1f, 0f);
        hintsRect.pivot = new Vector2(0.5f, 0f);
        hintsRect.anchoredPosition = new Vector2(0f, 24f);
        hintsRect.sizeDelta = new Vector2(0f, 50f);

        group.gameObject.SetActive(false);
    }

    // The game font, but plain ink: its default material, without the outline/shadow of the HUD texts
    static void ApplyFont(TMP_Text text)
    {
        GameFont.Apply(text);
        if (text.font != null && text.font.material != null)
        {
            text.fontSharedMaterial = text.font.material;
        }
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
