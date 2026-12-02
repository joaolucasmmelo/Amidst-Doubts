using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Save point screen. With a diary (DiaryPages on the save point) the diary comes up to the camera and the
// menu is written on its pages: the main options on the left page, the rest (slots, confirmation) on the
// right one. Without a diary the same two columns are shown over a dark screen.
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
    [SerializeField] float selectedOffset = 18f;
    [SerializeField] float slideSpeed = 14f;

    [Header("Ink on the diary pages")]
    [SerializeField] Color inkColor = new Color(0.16f, 0.11f, 0.08f, 0.75f);
    [SerializeField] Color inkSelectedColor = new Color(0.55f, 0.05f, 0.04f, 1f);
    [SerializeField] Color inkSuccessColor = new Color(0.12f, 0.35f, 0.14f, 1f);
    [SerializeField] Color inkErrorColor = new Color(0.62f, 0.06f, 0.05f, 1f);

    [Header("Without a diary (dark screen)")]
    [SerializeField] Color screenColor = new Color(0.88f, 0.85f, 0.8f, 0.55f);
    [SerializeField] Color screenSelectedColor = new Color(0.85f, 0.1f, 0.08f, 1f);
    [SerializeField] Color screenSuccessColor = new Color(0.55f, 1f, 0.55f, 1f);
    [SerializeField] Color screenErrorColor = new Color(1f, 0.45f, 0.45f, 1f);

    [Header("Hints")]
    [SerializeField] string navigateLabel = "W/S";
    [SerializeField] Color hintKeyColor = new Color(0.75f, 0.12f, 0.1f, 1f);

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

    // Opens the menu, creating it the first time. requiredItem: consumed (1 unit) on every save,
    // like the ink for the diary; null = saving is free. diary: the diary to bring up and write on
    public static void Open(ItemData requiredItem = null, DiaryPages diary = null)
    {
        if (instance == null)
        {
            instance = FindFirstObjectByType<SaveMenu>(FindObjectsInactive.Include);
        }
        if (instance == null)
        {
            instance = new GameObject("SaveMenu").AddComponent<SaveMenu>();
        }
        instance.requiredItem = requiredItem;
        instance.Show(diary);
    }

    ItemData requiredItem;

    Inventory FindInventory()
    {
        return FindFirstObjectByType<Inventory>();
    }

    int RequiredItemCount()
    {
        Inventory inventory = FindInventory();
        return requiredItem == null ? int.MaxValue : inventory != null ? inventory.CountOf(requiredItem) : 0;
    }

    // One page of the menu: optional header, a list of options and a line for messages
    class Column
    {
        public RectTransform root;
        public TextMeshProUGUI header;
        public RectTransform list;
        public TextMeshProUGUI note;
        public TextMeshProUGUI status;
        public readonly List<TextMeshProUGUI> labels = new List<TextMeshProUGUI>();
        public readonly List<float> offsets = new List<float>();
        public int count;
        public float rowHeight;
        public float fontSize;
    }

    InputAction navigate;
    InputAction confirm;
    InputAction cancel;

    InventoryStyle style;
    DiaryView diaryView;
    bool onDiary;
    bool closing;

    // Flat screen (no diary)
    GameObject screenCanvas;
    GameObject screenPanel;
    RectTransform screenLeft;
    RectTransform screenRight;
    // Hints at the bottom, both modes
    GameObject hintsCanvas;
    TextMeshProUGUI hintsText;

    Column left;
    Column right;

    Page page;
    int selected;
    int mainSelected;
    int lastDirection;
    int pendingSlot;
    SaveSlotInfo[] slots = new SaveSlotInfo[SaveSystem.SlotCount];
    float timeScaleBeforeOpen = 1f;

    Color Normal => onDiary ? inkColor : screenColor;
    Color Selected => onDiary ? inkSelectedColor : screenSelectedColor;
    Color Success => onDiary ? inkSuccessColor : screenSuccessColor;
    Color Error => onDiary ? inkErrorColor : screenErrorColor;

    void Awake()
    {
        instance = this;
        navigate = Resolve(navigateAction, "Inventory/Navigate");
        confirm = Resolve(confirmAction, "Inventory/Confirm");
        cancel = Resolve(cancelAction, "Inventory/Cancel");
        style = FindFirstObjectByType<InventoryStyle>(FindObjectsInactive.Include);
        diaryView = gameObject.AddComponent<DiaryView>();
        BuildScreen();
        screenCanvas.SetActive(false);
        hintsCanvas.SetActive(false);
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

    void Show(DiaryPages diary)
    {
        if (IsOpen)
        {
            return;
        }
        IsOpen = true;
        closing = false;
        timeScaleBeforeOpen = Time.timeScale;
        Time.timeScale = 0f;
        navigate?.Enable();
        confirm?.Enable();
        cancel?.Enable();

        onDiary = diaryView.Open(diary);
        if (onDiary)
        {
            left = BuildColumn(diaryView.LeftPage, true);
            right = BuildColumn(diaryView.RightPage, false);
        }
        else
        {
            screenCanvas.SetActive(true);
            ClearChildren(screenLeft);
            ClearChildren(screenRight);
            left = BuildColumn(screenLeft, true);
            right = BuildColumn(screenRight, false);
        }
        hintsCanvas.SetActive(true);
        RefreshHints();
        // Consumes a direction already held (e.g. walking) so it doesn't count as a step
        ReadNavStep();
        ShowMain(0);
    }

    void Close()
    {
        if (closing)
        {
            return;
        }
        closing = true;
        hintsCanvas.SetActive(false);
        if (onDiary)
        {
            // The game stays paused until the diary is back on the table
            diaryView.Return(FinishClose);
        }
        else
        {
            FinishClose();
        }
    }

    void FinishClose()
    {
        IsOpen = false;
        closing = false;
        closeFrame = Time.frameCount;
        Time.timeScale = timeScaleBeforeOpen;
        screenCanvas.SetActive(false);
        hintsCanvas.SetActive(false);
    }

    void Update()
    {
        if (!IsOpen || closing || diaryView.IsAnimating)
        {
            return;
        }

        int step = ReadNavStep();
        Column active = ActiveColumn;
        if (step != 0 && active.count > 0)
        {
            Select(Mathf.Clamp(selected + step, 0, active.count - 1));
            SetStatus(null, Normal);
        }
        if (confirm != null && confirm.WasPressedThisFrame())
        {
            OnConfirm();
        }
        else if (cancel != null && cancel.WasPressedThisFrame())
        {
            Back();
        }

        if (IsOpen && !closing)
        {
            Animate(left, page == Page.Main ? selected : -1, Time.unscaledDeltaTime);
            Animate(right, page == Page.Main ? -1 : selected, Time.unscaledDeltaTime);
        }
    }

    Column ActiveColumn => page == Page.Main ? left : right;


    // ---------- Pages ----------

    void ShowMain(int select)
    {
        page = Page.Main;
        mainSelected = select;
        Fill(left, null, select, Loc.T("Save game"), Loc.T("Load game"), Loc.T("Delete save"), Loc.T("Leave"));
        RefreshInk();
        // Nothing chosen yet: the right page stays blank
        Fill(right, null, -1);
        selected = select;
        SetStatus(null, Normal);
        Snap(left, selected);
    }

    // Under the main options: how much ink is left
    void RefreshInk()
    {
        left.note.text = requiredItem == null ? "" : Loc.F("{0}: {1}", requiredItem.ItemName, Mathf.Min(RequiredItemCount(), 999));
    }

    // slotsPage: SaveSlots, LoadSlots or DeleteSlots
    void ShowSlots(Page slotsPage, int select)
    {
        page = slotsPage;
        RefreshInk();
        var labels = new string[SaveSystem.SlotCount];
        for (int i = 0; i < SaveSystem.SlotCount; i++)
        {
            slots[i] = SaveSystem.GetSlotInfo(i);
            labels[i] = SlotLabel(slots[i]);
        }
        string header = Loc.T(slotsPage == Page.SaveSlots ? "Write on which page?"
            : slotsPage == Page.LoadSlots ? "Read which page?"
            : "Tear out which page?");
        Fill(right, header, select, labels);
        selected = Mathf.Clamp(select, 0, labels.Length - 1);
        SetStatus(null, Normal);
        Snap(right, selected);
    }

    void ShowConfirm(Page confirmPage, string question)
    {
        page = confirmPage;
        // "No" selected by default, so a double press never overwrites or loads by accident
        Fill(right, question, 1, Loc.T("Yes"), Loc.T("No"));
        selected = 1;
        SetStatus(null, Normal);
        Snap(right, selected);
    }

    void OnConfirm()
    {
        switch (page)
        {
            case Page.Main:
                if (selected == MainSave)
                {
                    if (RequiredItemCount() <= 0)
                    {
                        SetStatus(Loc.F("You need {0} to write in the diary.", requiredItem.ItemName), Error);
                        break;
                    }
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
                    ShowConfirm(Page.ConfirmOverwrite, Loc.F("Write over page {0}?", selected + 1));
                }
                else
                {
                    DoSave(selected);
                }
                break;

            case Page.LoadSlots:
                if (!slots[selected].exists)
                {
                    SetStatus("This page is blank.", Error);
                }
                else if (slots[selected].unreadable)
                {
                    SetStatus("This page can't be read.", Error);
                }
                else
                {
                    pendingSlot = selected;
                    ShowConfirm(Page.ConfirmLoad, Loc.F("Read page {0}?\n<size=70%>Anything since your last entry will be lost.</size>", selected + 1));
                }
                break;

            case Page.DeleteSlots:
                if (!slots[selected].exists)
                {
                    SetStatus("This page is already blank.", Error);
                }
                else
                {
                    pendingSlot = selected;
                    ShowConfirm(Page.ConfirmDelete, Loc.F("Tear out page {0}?\n<size=70%>It will be gone for good.</size>", selected + 1));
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
            SetStatus(Loc.F("Page {0} torn out.", slot + 1), Success);
        }
        else
        {
            SetStatus(Loc.F("Couldn't delete: {0}", Loc.T(error)), Error);
        }
    }

    void DoSave(int slot)
    {
        // Spent before writing, so the save already has one less; given back if saving fails
        Inventory inventory = FindInventory();
        bool spent = false;
        if (requiredItem != null)
        {
            if (inventory == null || inventory.Consume(requiredItem, 1) < 1)
            {
                SetStatus(Loc.F("You need {0} to write in the diary.", requiredItem.ItemName), Error);
                return;
            }
            spent = true;
        }
        bool saved = SaveSystem.Save(slot, out string error);
        if (!saved && spent && !inventory.TryMergeIntoStacks(new Item(requiredItem, 1)))
        {
            inventory.TryAdd(new Item(requiredItem, 1));
        }
        ShowSlots(Page.SaveSlots, slot);
        if (saved)
        {
            SetStatus(Loc.F("Written on page {0}.", slot + 1), Success);
        }
        else
        {
            SetStatus(Loc.F("Couldn't save: {0}", Loc.T(error)), Error);
        }
    }

    void DoLoad(int slot)
    {
        if (SaveSystem.Load(slot, out string error))
        {
            // The scene is being replaced; this menu goes with it. Load already set the time scale
            IsOpen = false;
            closeFrame = Time.frameCount;
            diaryView.Clear();
            screenCanvas.SetActive(false);
            hintsCanvas.SetActive(false);
            return;
        }
        ShowSlots(Page.LoadSlots, slot);
        SetStatus(Loc.F("Couldn't load: {0}", Loc.T(error)), Error);
    }

    // ---------- Slot text ----------

    // "Page 1  Kitchen" with the date and play time in a smaller second line
    static string SlotLabel(SaveSlotInfo info)
    {
        string label = $"{info.slot + 1}.  ";
        if (!info.exists)
        {
            return label + "<alpha=#80>" + Loc.T("- blank -");
        }
        if (info.unreadable)
        {
            return label + "<alpha=#80>" + Loc.T("smudged, unreadable");
        }
        string date = info.savedAt == DateTime.MinValue ? "-" : info.savedAt.ToString("dd/MM/yyyy HH:mm");
        return $"{label}{info.sceneName}\n<size=76%><alpha=#C0>     {date}   ·   {FormatPlayTime(info.playTime)}</size>";
    }

    static string FormatPlayTime(float seconds)
    {
        TimeSpan time = TimeSpan.FromSeconds(Mathf.Max(0f, seconds));
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }

    // ---------- List rendering ----------

    // Shows the entries in a column (none = empty). select -1 = nothing highlighted
    void Fill(Column column, string header, int select, params string[] entries)
    {
        column.header.text = header ?? "";
        column.header.gameObject.SetActive(!string.IsNullOrEmpty(header));
        column.count = entries.Length;
        // The list starts under the header when there is one
        float top = string.IsNullOrEmpty(header) ? 0f : column.header.preferredHeight + 24f;
        column.list.anchoredPosition = new Vector2(column.list.anchoredPosition.x, -Padding - top);
        while (column.labels.Count < entries.Length)
        {
            TextMeshProUGUI label = CreateText($"Option{column.labels.Count + 1}", column.list, column.fontSize, TextAlignmentOptions.TopLeft);
            column.labels.Add(label);
            column.offsets.Add(0f);
        }
        for (int i = 0; i < column.labels.Count; i++)
        {
            bool used = i < entries.Length;
            column.labels[i].gameObject.SetActive(used);
            if (used)
            {
                column.labels[i].text = entries[i];
                RectTransform rect = column.labels[i].rectTransform;
                Place(rect, new Vector2(0f, 1f), new Vector2(0f, -column.rowHeight * i), new Vector2(column.root.rect.width - Padding * 2f, column.rowHeight));
            }
        }
        Tint(column, select);
        Snap(column, select);
    }

    void Select(int index)
    {
        selected = index;
        if (page == Page.Main)
        {
            mainSelected = index;
        }
        Tint(left, page == Page.Main ? selected : mainSelected);
        if (page != Page.Main)
        {
            Tint(right, selected);
        }
    }

    // The active choice in red; on the left page the option that led to the right page stays marked
    void Tint(Column column, int highlighted)
    {
        bool active = column == ActiveColumn;
        for (int i = 0; i < column.count; i++)
        {
            Color color = Normal;
            if (i == highlighted)
            {
                color = Selected;
                if (!active)
                {
                    color.a *= 0.6f;
                }
            }
            column.labels[i].color = color;
        }
    }

    // Plain texts are translated here; texts with values come already filled by Loc.F
    void SetStatus(string message, Color color)
    {
        message = Loc.T(message, false);
        // Messages go on the page being used
        Column target = ActiveColumn;
        Column other = target == left ? right : left;
        if (other != null) other.status.text = "";
        target.status.text = message ?? "";
        target.status.color = color;
        if (left != null)
        {
            Tint(left, page == Page.Main ? selected : mainSelected);
        }
        if (page != Page.Main && right != null)
        {
            Tint(right, selected);
        }
    }

    // Smoothly pushes the highlighted option to the right, independent of the time scale (the game is frozen)
    void Animate(Column column, int highlighted, float deltaTime)
    {
        if (column == left && page != Page.Main)
        {
            highlighted = mainSelected;
        }
        float t = 1f - Mathf.Exp(-slideSpeed * deltaTime);
        for (int i = 0; i < column.count; i++)
        {
            column.offsets[i] = Mathf.Lerp(column.offsets[i], i == highlighted ? selectedOffset : 0f, t);
            ApplyOffset(column, i);
        }
    }

    void Snap(Column column, int highlighted)
    {
        for (int i = 0; i < column.count; i++)
        {
            column.offsets[i] = i == highlighted ? selectedOffset : 0f;
            ApplyOffset(column, i);
        }
    }

    static void ApplyOffset(Column column, int i)
    {
        Vector4 margin = column.labels[i].margin;
        margin.x = column.offsets[i];
        column.labels[i].margin = margin;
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
        return $"<color=#{ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {Loc.T(description)}";
    }

    // ---------- Layout ----------

    const float Padding = 34f;

    // Fills a page (or a screen column) with header, option list, note and status line.
    // Sizes are in page canvas units (DiaryView.PageCanvasWidth wide)
    Column BuildColumn(RectTransform parent, bool isMain)
    {
        var column = new Column
        {
            root = parent,
            rowHeight = isMain ? 68f : 80f,
            fontSize = isMain ? 50f : 36f,
        };
        float width = parent.rect.width - Padding * 2f;

        column.header = CreateText("Header", parent, 38f, TextAlignmentOptions.TopLeft);
        column.header.textWrappingMode = TextWrappingModes.Normal;
        Place(column.header.rectTransform, new Vector2(0f, 1f), new Vector2(Padding, -Padding), new Vector2(width, 120f));

        column.list = CreateRect("Options", parent);
        Place(column.list, new Vector2(0f, 1f), new Vector2(Padding, -Padding), new Vector2(width, column.rowHeight * 6f));

        // Under the main options: how much ink is left
        column.note = CreateText("Note", parent, 32f, TextAlignmentOptions.TopLeft);
        Place(column.note.rectTransform, new Vector2(0f, 1f), new Vector2(Padding + 4f, -Padding - column.rowHeight * 4f - 30f), new Vector2(width, 50f));

        column.status = CreateText("Status", parent, 32f, TextAlignmentOptions.BottomLeft);
        column.status.textWrappingMode = TextWrappingModes.Normal;
        Place(column.status.rectTransform, new Vector2(0f, 0f), new Vector2(Padding, Padding), new Vector2(width, 120f));

        Color ink = Normal;
        column.header.color = new Color(ink.r, ink.g, ink.b, Mathf.Max(ink.a, 0.9f));
        column.note.color = new Color(ink.r, ink.g, ink.b, ink.a * 0.8f);
        return column;
    }

    // Flat screen for save points without a diary, and the hints canvas (used by both modes)
    void BuildScreen()
    {
        screenCanvas = CreateOverlay("SaveMenuCanvas", 90);
        RectTransform panelRect = CreateRect("Panel", screenCanvas.transform);
        Stretch(panelRect);
        Image background = panelRect.gameObject.AddComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.85f);
        background.raycastTarget = false;
        screenPanel = panelRect.gameObject;

        // Two columns with the same proportions as the diary pages
        float pageHeight = DiaryView.PageCanvasWidth * 1.4f;
        screenLeft = CreateRect("LeftColumn", panelRect);
        screenLeft.anchorMin = screenLeft.anchorMax = new Vector2(0.5f, 0.5f);
        screenLeft.pivot = new Vector2(1f, 0.5f);
        screenLeft.anchoredPosition = new Vector2(-40f, 20f);
        screenLeft.sizeDelta = new Vector2(DiaryView.PageCanvasWidth, pageHeight);
        screenRight = CreateRect("RightColumn", panelRect);
        screenRight.anchorMin = screenRight.anchorMax = new Vector2(0.5f, 0.5f);
        screenRight.pivot = new Vector2(0f, 0.5f);
        screenRight.anchoredPosition = new Vector2(40f, 20f);
        screenRight.sizeDelta = new Vector2(DiaryView.PageCanvasWidth, pageHeight);

        hintsCanvas = CreateOverlay("SaveMenuHints", 91);
        hintsText = CreateText("ControlHints", hintsCanvas.transform, 30f, TextAlignmentOptions.Center);
        if (style != null)
        {
            hintsText.color = style.textColor;
            if (style.shadowedFontMaterial != null) hintsText.fontSharedMaterial = style.shadowedFontMaterial;
        }
        RectTransform hintsRect = hintsText.rectTransform;
        hintsRect.anchorMin = hintsRect.anchorMax = new Vector2(0.5f, 0f);
        hintsRect.pivot = new Vector2(0.5f, 0f);
        hintsRect.anchoredPosition = new Vector2(0f, 26f);
        hintsRect.sizeDelta = new Vector2(1600f, 50f);
    }

    GameObject CreateOverlay(string name, int order)
    {
        GameObject canvasObject = new GameObject(name, typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        return canvasObject;
    }

    static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Destroy(parent.GetChild(i).gameObject);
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
        go.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    TextMeshProUGUI CreateText(string name, Transform parent, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = CreateRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        if (style != null && style.font != null)
        {
            text.font = style.font;
        }
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }
}
