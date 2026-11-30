using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Save point screen, in the style of the pause menu: dark overlay, text options on the left.
//   Save point  -> Save game / Load game / Delete save / Leave
//   Save game   -> 5 slots -> (occupied) "Overwrite?" Yes/No
//   Load game   -> 5 slots -> "Load?" Yes/No
//   Delete save -> 5 slots -> (occupied) "Delete?" Yes/No
// Built at runtime the first time a save point opens it, so it needs no scene setup
public class SaveMenu : MonoBehaviour
{
    enum Page
    {
        Main,
        SaveSlots,
        LoadSlots,
        DeleteSlots,
        ConfirmOverwrite,
        ConfirmLoad,
        ConfirmDelete
    }

    // Order of the options on the main page
    const int MainSave = 0;
    const int MainLoad = 1;
    const int MainDelete = 2;

    [Header("Input (optional: the project-wide Inventory actions are used if empty)")]
    [SerializeField] InputActionReference navigateAction;
    [SerializeField] InputActionReference confirmAction;
    [SerializeField] InputActionReference cancelAction;

    [Header("Selection feedback")]
    [SerializeField] float selectedOffset = 24f;
    [SerializeField] float slideSpeed = 14f;
    [SerializeField] Color normalColor = new Color(1f, 1f, 1f, 0.55f);
    [SerializeField] Color selectedColor = Color.white;

    [Header("Messages and hints")]
    [SerializeField] Color successColor = new Color(0.55f, 1f, 0.55f, 1f);
    [SerializeField] Color errorColor = new Color(1f, 0.45f, 0.45f, 1f);
    [SerializeField] string navigateLabel = "W/S";
    [SerializeField] Color hintKeyColor = new Color(1f, 0.84f, 0.3f, 1f);

    static SaveMenu instance;

    public static bool IsOpen { get; private set; }
    // Also true on the frame it closes, so the key that closed it isn't read again by the game
    public static bool BlocksInput => IsOpen || Time.frameCount == closeFrame;
    static int closeFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        IsOpen = false;
        closeFrame = -1;
    }

    // Opens the menu, creating it the first time
    public static void Open()
    {
        if (instance == null)
        {
            instance = FindFirstObjectByType<SaveMenu>(FindObjectsInactive.Include);
        }
        if (instance == null)
        {
            instance = new GameObject("SaveMenu").AddComponent<SaveMenu>();
        }
        instance.Show();
    }

    InputAction navigate;
    InputAction confirm;
    InputAction cancel;

    GameObject panel;
    TextMeshProUGUI titleText;
    RectTransform optionsRoot;
    readonly List<TextMeshProUGUI> optionLabels = new List<TextMeshProUGUI>();
    TextMeshProUGUI statusText;
    TextMeshProUGUI descriptionText;
    TextMeshProUGUI hintsText;

    Page page;
    readonly List<string> options = new List<string>();
    readonly List<string> descriptions = new List<string>();
    readonly List<float> offsets = new List<float>();
    int selected;
    int lastDirection;
    int pendingSlot;
    SaveSlotInfo[] slots = new SaveSlotInfo[SaveSystem.SlotCount];
    float timeScaleBeforeOpen = 1f;

    void Awake()
    {
        instance = this;
        navigate = Resolve(navigateAction, "Inventory/Navigate");
        confirm = Resolve(confirmAction, "Inventory/Confirm");
        cancel = Resolve(cancelAction, "Inventory/Cancel");
        Build();
        panel.SetActive(false);
    }

    void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
            IsOpen = false;
        }
    }

    static InputAction Resolve(InputActionReference reference, string path)
    {
        InputAction action = reference != null ? reference.action : InputSystem.actions?.FindAction(path);
        if (action == null)
        {
            Debug.LogWarning($"SaveMenu: input action '{path}' not found.");
        }
        return action;
    }

    // ---------- Open / close ----------

    void Show()
    {
        if (IsOpen)
        {
            return;
        }
        IsOpen = true;
        timeScaleBeforeOpen = Time.timeScale;
        Time.timeScale = 0f;
        navigate?.Enable();
        confirm?.Enable();
        cancel?.Enable();
        panel.SetActive(true);
        RefreshHints();
        // Consumes a direction already held (e.g. walking) so it doesn't count as a step
        ReadNavStep();
        ShowMain(0);
    }

    void Close()
    {
        IsOpen = false;
        closeFrame = Time.frameCount;
        Time.timeScale = timeScaleBeforeOpen;
        panel.SetActive(false);
    }

    void Update()
    {
        if (!IsOpen)
        {
            return;
        }

        int step = ReadNavStep();
        if (step != 0 && options.Count > 0)
        {
            Select(Mathf.Clamp(selected + step, 0, options.Count - 1));
            SetStatus(null, normalColor);
        }
        if (confirm != null && confirm.WasPressedThisFrame())
        {
            OnConfirm();
        }
        else if (cancel != null && cancel.WasPressedThisFrame())
        {
            Back();
        }

        AnimateOptions(Time.unscaledDeltaTime);
    }

    // ---------- Pages ----------

    void ShowMain(int select)
    {
        SetPage(Page.Main, "SAVE POINT", select,
            ("Save game", "Save your progress in one of the slots."),
            ("Load game", "Load a saved game. Progress since your last save will be lost."),
            ("Delete save", "Erase a save and free its slot."),
            ("Leave", "Step away."));
    }

    // slotsPage: SaveSlots, LoadSlots or DeleteSlots
    void ShowSlots(Page slotsPage, int select)
    {
        var entries = new (string, string)[SaveSystem.SlotCount];
        for (int i = 0; i < SaveSystem.SlotCount; i++)
        {
            slots[i] = SaveSystem.GetSlotInfo(i);
            entries[i] = (SlotLabel(slots[i]), SlotDescription(slotsPage, slots[i]));
        }
        string title = slotsPage == Page.SaveSlots ? "SAVE GAME" : slotsPage == Page.LoadSlots ? "LOAD GAME" : "DELETE SAVE";
        SetPage(slotsPage, title, select, entries);
    }

    static string SlotDescription(Page slotsPage, SaveSlotInfo slot)
    {
        switch (slotsPage)
        {
            case Page.SaveSlots:
                return !slot.exists ? "Save in this empty slot."
                    : slot.unreadable ? "This save can't be read. Saving here replaces it."
                    : "Overwrite this save.";
            case Page.LoadSlots:
                return !slot.exists ? "This slot is empty."
                    : slot.unreadable ? "This save can't be read."
                    : "Load this save.";
            default:
                return !slot.exists ? "This slot is already empty."
                    : slot.unreadable ? "This save can't be read. Delete it to free the slot."
                    : "Delete this save.";
        }
    }

    void ShowConfirm(Page confirmPage, string question, string description)
    {
        // "No" selected by default, so a double press never overwrites or loads by accident
        SetPage(confirmPage, question, 1, ("Yes", description), ("No", "Go back to the slots."));
    }

    void OnConfirm()
    {
        switch (page)
        {
            case Page.Main:
                if (selected == MainSave)
                {
                    ShowSlots(Page.SaveSlots, 0);
                }
                else if (selected == MainLoad)
                {
                    ShowSlots(Page.LoadSlots, 0);
                }
                else if (selected == MainDelete)
                {
                    ShowSlots(Page.DeleteSlots, 0);
                }
                else
                {
                    Close();
                }
                break;

            case Page.SaveSlots:
                pendingSlot = selected;
                if (slots[selected].exists)
                {
                    ShowConfirm(Page.ConfirmOverwrite, $"OVERWRITE SLOT {selected + 1}?", "The save in this slot will be replaced.");
                }
                else
                {
                    DoSave(selected);
                }
                break;

            case Page.LoadSlots:
                if (!slots[selected].exists)
                {
                    SetStatus("This slot is empty.", errorColor);
                }
                else if (slots[selected].unreadable)
                {
                    SetStatus("This save can't be read.", errorColor);
                }
                else
                {
                    pendingSlot = selected;
                    ShowConfirm(Page.ConfirmLoad, $"LOAD SLOT {selected + 1}?", "Progress since your last save will be lost.");
                }
                break;

            case Page.DeleteSlots:
                if (!slots[selected].exists)
                {
                    SetStatus("This slot is already empty.", errorColor);
                }
                else
                {
                    pendingSlot = selected;
                    ShowConfirm(Page.ConfirmDelete, $"DELETE SLOT {selected + 1}?", "This save will be erased for good.");
                }
                break;

            case Page.ConfirmOverwrite:
                if (selected == 0)
                {
                    DoSave(pendingSlot);
                }
                else
                {
                    ShowSlots(Page.SaveSlots, pendingSlot);
                }
                break;

            case Page.ConfirmLoad:
                if (selected == 0)
                {
                    DoLoad(pendingSlot);
                }
                else
                {
                    ShowSlots(Page.LoadSlots, pendingSlot);
                }
                break;

            case Page.ConfirmDelete:
                if (selected == 0)
                {
                    DoDelete(pendingSlot);
                }
                else
                {
                    ShowSlots(Page.DeleteSlots, pendingSlot);
                }
                break;
        }
    }

    void Back()
    {
        switch (page)
        {
            case Page.Main:
                Close();
                break;
            case Page.SaveSlots:
                ShowMain(MainSave);
                break;
            case Page.LoadSlots:
                ShowMain(MainLoad);
                break;
            case Page.DeleteSlots:
                ShowMain(MainDelete);
                break;
            case Page.ConfirmOverwrite:
                ShowSlots(Page.SaveSlots, pendingSlot);
                break;
            case Page.ConfirmLoad:
                ShowSlots(Page.LoadSlots, pendingSlot);
                break;
            case Page.ConfirmDelete:
                ShowSlots(Page.DeleteSlots, pendingSlot);
                break;
        }
    }

    void DoDelete(int slot)
    {
        bool deleted = SaveSystem.Delete(slot, out string error);
        ShowSlots(Page.DeleteSlots, slot);
        if (deleted)
        {
            SetStatus($"Slot {slot + 1} deleted.", successColor);
        }
        else
        {
            SetStatus($"Couldn't delete: {error}", errorColor);
        }
    }

    void DoSave(int slot)
    {
        bool saved = SaveSystem.Save(slot, out string error);
        ShowSlots(Page.SaveSlots, slot);
        if (saved)
        {
            SetStatus($"Game saved in slot {slot + 1}.", successColor);
        }
        else
        {
            SetStatus($"Couldn't save: {error}", errorColor);
        }
    }

    void DoLoad(int slot)
    {
        if (SaveSystem.Load(slot, out string error))
        {
            // The scene is being replaced; this menu goes with it. Load already set the time scale
            IsOpen = false;
            closeFrame = Time.frameCount;
            panel.SetActive(false);
            return;
        }
        ShowSlots(Page.LoadSlots, slot);
        SetStatus($"Couldn't load: {error}", errorColor);
    }

    // ---------- Slot text ----------

    // "Slot 1   TestScene   30/11/2026 14:32   00:12:45"
    static string SlotLabel(SaveSlotInfo info)
    {
        string label = $"Slot {info.slot + 1}<pos=12%>";
        if (!info.exists)
        {
            return label + "<alpha=#88>- Empty -";
        }
        if (info.unreadable)
        {
            return label + "<alpha=#88>Damaged save";
        }
        string date = info.savedAt == DateTime.MinValue ? "-" : info.savedAt.ToString("dd/MM/yyyy HH:mm");
        return $"{label}{info.sceneName}<pos=45%>{date}<pos=75%>{FormatPlayTime(info.playTime)}";
    }

    static string FormatPlayTime(float seconds)
    {
        TimeSpan time = TimeSpan.FromSeconds(Mathf.Max(0f, seconds));
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }

    // ---------- List rendering ----------

    void SetPage(Page newPage, string title, int select, params (string label, string description)[] entries)
    {
        page = newPage;
        titleText.text = title;
        options.Clear();
        descriptions.Clear();
        foreach ((string label, string description) in entries)
        {
            options.Add(label);
            descriptions.Add(description);
        }

        EnsureLabels(options.Count);
        offsets.Clear();
        for (int i = 0; i < optionLabels.Count; i++)
        {
            bool used = i < options.Count;
            optionLabels[i].gameObject.SetActive(used);
            if (used)
            {
                optionLabels[i].text = options[i];
            }
            offsets.Add(0f);
        }
        SetStatus(null, normalColor);
        Select(Mathf.Clamp(select, 0, options.Count - 1));
        SnapOptions();
    }

    void Select(int index)
    {
        selected = index;
        for (int i = 0; i < options.Count; i++)
        {
            optionLabels[i].color = i == selected ? selectedColor : normalColor;
        }
        descriptionText.text = descriptions.Count > 0 ? descriptions[selected] : "";
    }

    void SetStatus(string message, Color color)
    {
        statusText.text = message ?? "";
        statusText.color = color;
    }

    // Smoothly pushes the selected option to the right, independent of the time scale (the game is frozen)
    void AnimateOptions(float deltaTime)
    {
        float t = 1f - Mathf.Exp(-slideSpeed * deltaTime);
        for (int i = 0; i < options.Count; i++)
        {
            offsets[i] = Mathf.Lerp(offsets[i], i == selected ? selectedOffset : 0f, t);
            ApplyOffset(i);
        }
    }

    void SnapOptions()
    {
        for (int i = 0; i < options.Count; i++)
        {
            offsets[i] = i == selected ? selectedOffset : 0f;
            ApplyOffset(i);
        }
    }

    void ApplyOffset(int i)
    {
        Vector4 margin = optionLabels[i].margin;
        margin.x = offsets[i];
        optionLabels[i].margin = margin;
    }

    // One step per press: -1 up, 1 down
    int ReadNavStep()
    {
        if (navigate == null)
        {
            return 0;
        }
        float y = navigate.ReadValue<Vector2>().y;
        int direction = y > 0.5f ? -1 : y < -0.5f ? 1 : 0;
        if (direction == lastDirection)
        {
            return 0;
        }
        lastDirection = direction;
        return direction;
    }

    void RefreshHints()
    {
        hintsText.text = string.Join("<space=60>",
            Hint(navigateLabel, "Select"),
            Hint(confirm != null ? InventoryUI.GetKeyLabel(confirm) : "?", "Confirm"),
            Hint(cancel != null ? InventoryUI.GetKeyLabel(cancel) : "?", "Back"));
    }

    string Hint(string key, string description)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {description}";
    }

    // ---------- Layout ----------

    const float RowHeight = 64f;
    const float LeftMargin = 120f;

    void Build()
    {
        // Own overlay canvas, above the HUD and the prompt, below the pause menu (100)
        GameObject canvasObject = new GameObject("SaveMenuCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform panelRect = CreateRect("Panel", canvasObject.transform);
        Stretch(panelRect);
        Image background = panelRect.gameObject.AddComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.85f);
        background.raycastTarget = false;
        panel = panelRect.gameObject;

        titleText = CreateText("Title", panelRect, 56f, TextAlignmentOptions.Left);
        titleText.fontStyle = FontStyles.Bold;
        Place(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(LeftMargin, -110f), new Vector2(1400f, 80f));

        optionsRoot = CreateRect("Options", panelRect);
        Place(optionsRoot, new Vector2(0f, 1f), new Vector2(LeftMargin, -220f), new Vector2(1500f, RowHeight * 6f));

        statusText = CreateText("Status", panelRect, 32f, TextAlignmentOptions.Left);
        Place(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(LeftMargin, 190f), new Vector2(1500f, 50f));

        descriptionText = CreateText("Description", panelRect, 30f, TextAlignmentOptions.Center);
        descriptionText.color = new Color(1f, 1f, 1f, 0.8f);
        RectTransform descriptionRect = descriptionText.rectTransform;
        descriptionRect.anchorMin = descriptionRect.anchorMax = new Vector2(0.5f, 0f);
        descriptionRect.pivot = new Vector2(0.5f, 0f);
        descriptionRect.anchoredPosition = new Vector2(0f, 100f);
        descriptionRect.sizeDelta = new Vector2(1400f, 50f);

        hintsText = CreateText("ControlHints", panelRect, 26f, TextAlignmentOptions.Right);
        RectTransform hintsRect = hintsText.rectTransform;
        hintsRect.anchorMin = hintsRect.anchorMax = new Vector2(1f, 0f);
        hintsRect.pivot = new Vector2(1f, 0f);
        hintsRect.anchoredPosition = new Vector2(-60f, 40f);
        hintsRect.sizeDelta = new Vector2(1200f, 40f);
    }

    // Option rows are created as needed and reused between pages
    void EnsureLabels(int count)
    {
        while (optionLabels.Count < count)
        {
            TextMeshProUGUI label = CreateText($"Option{optionLabels.Count + 1}", optionsRoot, 38f, TextAlignmentOptions.Left);
            Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -RowHeight * optionLabels.Count), new Vector2(1500f, RowHeight));
            optionLabels.Add(label);
        }
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        // Top-anchored grows down, bottom-anchored grows up
        rect.pivot = new Vector2(0f, anchor.y);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    static TextMeshProUGUI CreateText(string name, Transform parent, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = CreateRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }
}
