using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Rendering;
using static UnityEngine.Rendering.DebugUI.Table;
using System.Collections.Generic;
using Unity.VisualScripting;

enum InventoryState
{
    Browsing, Holding, Menu, Inspecting, Combining
}
// Visual side of the inventory: opening/closing, layout, item UIs and the pending pickup flow
public class InventoryUI : MonoBehaviour
{
    [SerializeField] Inventory inventory;
    [SerializeField] InputActionReference inventoryAction;
    [SerializeField] InputActionReference rotateAction;
    [SerializeField] InputActionReference confirmAction;
    [SerializeField] InputActionReference cancelAction;

    [Header("Held item feedback")]
    [SerializeField] Color validColor = new Color(0.6f, 1f, 0.6f, 1f);
    [SerializeField] Color invalidColor = new Color(1f, 0.45f, 0.45f, 1f);
    [SerializeField] Color mergeColor = new Color(0.5f, 0.8f, 1f, 1f);

    [Header("Layout")]
    [SerializeField] float cellSpacing = 4f;
    [SerializeField] float maxCellSize = 160f;

    [Header("References")]
    [SerializeField] GameObject inventoryPanel;
    [SerializeField] RectTransform gridArea;
    [SerializeField] ItemInspectPanel inspectPanel;
    [SerializeField] RectTransform gridContainer;
    [SerializeField] RectTransform itemContainer;
    [SerializeField] GameObject cellPrefab;
    [SerializeField] ItemUI itemUIPrefab;
    [SerializeField] GameObject itemUser;

    [Header("Input")]
    [SerializeField] InputActionReference navigateAction;
    [SerializeField] InputActionReference examineRotateAction;
    [Tooltip("Seconds a direction must be held before the cursor starts repeating")]
    [SerializeField] float repeatDelay = 0.35f;
    [Tooltip("Seconds between steps while a direction keeps being held")]
    [SerializeField] float repeatRate = 0.1f;

    [Header("Cursor")]
    [SerializeField] RectTransform cursorFrame;

    [Header("Info")]
    [SerializeField] ItemInfoPanel infoPanel;

    [Header("Actions")]
    [SerializeField] ItemActionMenu actionMenu;

    [Header("Control hints")]
    [SerializeField] TextMeshProUGUI controlHintsText;
    [SerializeField] string navigateLabel = "WASD";
    [SerializeField] string lookLabel = "Mouse";
    [SerializeField] Color hintKeyColor = new Color(1f, 0.84f, 0.3f, 1f);

    [Header("Combination")]
    [SerializeField] Color combineSourceColor = new Color(1f, 0.85f, 0.35f, 1f);
    // Optional: if left empty, a message text is created at the top of the inventory panel
    [SerializeField] TextMeshProUGUI messageText;
    [SerializeField] float messageDuration = 2f;
    [SerializeField] float messageFade = 0.4f;

    [Header("Puzzle mode")]
    // Optional: if left empty, one is added with the default puzzle layout
    [SerializeField] InventoryLayout layout;
    [SerializeField] string wrongItemMessage = "That doesn't work here.";

    // Actions offered when the inventory is opened from a puzzle, in this order
    static readonly ItemAction[] PuzzleActions = { ItemAction.Use, ItemAction.Combine, ItemAction.Inspect };

    [Header("Discard")]
    // Optional: found in the scene, or added to the item user, if left empty
    [SerializeField] ItemDropper dropper;

    PuzzleObject activePuzzle;
    public bool InPuzzleMode => activePuzzle != null;

    // Item box mode: the box's list beside the grid. Built at runtime, the first time a box is opened
    ItemBoxPanel boxPanel;
    bool inBoxMode;
    // The selection is on the box's list instead of the grid
    bool boxFocused;
    // The held item came out of the box: cancelling puts it back there
    bool heldFromBox;
    Vector2 normalGridAnchorMin, normalGridAnchorMax;
    Vector2 normalInfoAnchorMin, normalInfoAnchorMax;
    public bool InBoxMode => inBoxMode;

    Item combineSource;
    float messageTimer;

    InventoryState? hintsState;

    Item menuItem;
    ItemData shownData;
    int cursorX;
    int cursorY;

    int pickupFrame =  -1;
    float nextRepeatTime;
    Vector2Int lastDirection;
    bool heldFromWorld;
    

    public bool IsOpen { get; private set; }
    // Text styled with the game's font, copied by HUD texts that want the same look
    public TextMeshProUGUI ControlHintsText => controlHintsText;

    bool originRotated;
    public event Action<bool> OnOpenChanged;
    // The pickup screen of a world item closed (item placed or the pickup cancelled), with that item
    public static event Action<ItemData> PickupScreenClosed;
    ItemData pickupData;

    

    

    public RectTransform ItemContainer => itemContainer;

    Item pendingItem;
    GameObject pendingWorldObject;

    InventoryState state = InventoryState.Browsing;
    Item heldItem;
    ItemUI heldItemUI;
    int heldX, heldY;
    int originX, originY;

    readonly Dictionary<Item, ItemUI> itemsUI = new Dictionary<Item, ItemUI>();

    // Cell size is computed at runtime so the grid fills the grid area at any aspect ratio
    float cellSize;
    Vector2 lastAreaSize;
    GridLayoutGroup gridLayout;


    // Distance between the start of one cell and the start of the next
    float CellPitch => cellSize + cellSpacing;

    // Enables the inventory action when the script is enabled
    void OnEnable()
    {
        inventoryAction.action.Enable();
        rotateAction.action.Enable();
        navigateAction.action.Enable();
        confirmAction.action.Enable();
        cancelAction.action.Enable();
        examineRotateAction.action.Enable();
        inventory.EquippedChanged += OnEquippedChanged;
        inventory.ItemQuantityChanged += OnItemQuantityChanged;
        inventory.ItemRemoved += OnItemRemoved;
    }

    // Disables the inventory action when the script is disabled
    void OnDisable()
    {
        inventoryAction.action.Disable();
        rotateAction.action.Disable();
        navigateAction.action.Disable();
        confirmAction.action.Disable();
        cancelAction.action.Disable();
        examineRotateAction.action.Disable();
        inventory.EquippedChanged -= OnEquippedChanged;
        inventory.ItemQuantityChanged -= OnItemQuantityChanged;
        inventory.ItemRemoved -= OnItemRemoved;
    }

    // Creates the visual cells and starts with the inventory closed
    void Start()
    {
        for (int i = 0; i < inventory.Width * inventory.Height; i++)
        {
            Instantiate(cellPrefab, gridContainer);
        }
        cursorFrame.SetParent(itemContainer, false);
        cursorFrame.anchorMin = new Vector2(0, 1);
        cursorFrame.anchorMax = new Vector2(0, 1);
        cursorFrame.pivot = new Vector2(0, 1);

        gridLayout = gridContainer.GetComponent<GridLayoutGroup>();
        gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayout.constraintCount = inventory.Width;
        RefreshLayout();
        // Coming from another scene: bring back what the player had. First scene: the starting items
        if (GameSession.Player.hasInventory)
        {
            RestoreInventory(GameSession.Player);
        }
        else
        {
            AddStartingItems();
        }

        if (messageText == null)
        {
            messageText = CreateMessageText();
        }
        messageText.gameObject.SetActive(false);

        if (layout == null)
        {
            layout = GetComponent<InventoryLayout>();
        }
        if (layout == null)
        {
            layout = gameObject.AddComponent<InventoryLayout>();
            layout.SetupDefaults(inventoryPanel.transform);
        }

        SetOpen(false);
        actionMenu.Close();
        inspectPanel.Hide();
    }

    // Toggles the inventory when the inventory action is pressed
    void Update()
    {
        // The pause menu and the save screen share the navigation/confirm/cancel actions,
        // so the inventory ignores input while either is open
        if (PauseMenu.BlocksInput || SaveMenu.BlocksInput || ModalScreens.BlocksInput)
        {
            return;
        }
        // Can't be opened while drinking or held by an enemy (closing still works)
        if (inventoryAction.action.WasPressedThisFrame() && (IsOpen || (!DrinkAnimation.IsPlaying && !PlayerGrab.PlayerHeld)))
        {
            SetOpen(!IsOpen);
        }
        if (!IsOpen)
        {
            return;
        }
        if (gridArea.rect.size != lastAreaSize)
        {
            RefreshLayout();
        }

        Vector2Int step = ReadNavStep();
        if(step != Vector2Int.zero)
        {
            switch (state)
            {
                case InventoryState.Holding:
                    MoveHeld(step);
                    break;
                case InventoryState.Menu:
                    if (step.y != 0)
                    {
                        actionMenu.MoveSelection(step.y);
                    }
                    break;
                case InventoryState.Inspecting:
                    break;
                case InventoryState.Browsing when inBoxMode:
                    NavigateBoxMode(step);
                    break;
                default:
                    MoveCursor(step);
                    break;
            }
        }
        if (state == InventoryState.Inspecting)
        {
            Vector2 look = examineRotateAction.action.ReadValue<Vector2>();
            if (look != Vector2.zero)
            {
                inspectPanel.Rotate(look);
            }
        }
        bool justPickedUp = Time.frameCount == pickupFrame;
        if (!justPickedUp && confirmAction.action.WasPressedThisFrame())
        {
            switch (state)
            {
                case InventoryState.Browsing:
                    if (boxFocused)
                    {
                        TakeFromBox();
                    }
                    else
                    {
                        OpenActionMenu();
                    }
                    break;
                case InventoryState.Menu:
                    ExecuteSelectedAction();
                    break;
                case InventoryState.Holding:
                    TryDropHeldItem();
                    break;
                case InventoryState.Inspecting:
                    StopInspecting();
                    break;
                case InventoryState.Combining:
                    TryCombineWith(inventory.GetItemAt(cursorX, cursorY));
                    break;
            }
        }
        if (cancelAction.action.WasPressedThisFrame())
        {
            if (state == InventoryState.Holding)
            {
                CancelHolding();
            }
            else if (state == InventoryState.Menu)
            {
                CloseActionMenu();
            }
            else if (state == InventoryState.Inspecting)
            {
                StopInspecting();
            }
            else if (state == InventoryState.Combining)
            {
                StopCombining();
            }
            else if (InPuzzleMode || inBoxMode)
            {
                // Browsing in puzzle or box mode: cancel leaves the puzzle or the box
                SetOpen(false);
                return;
            }
        }
        if (rotateAction.action.WasPressedThisFrame() && state == InventoryState.Holding)
        {
            RotateHeld();
        }

        UpdateMessage();
        UpdateInfoPanel();
        if (state != hintsState)
        {
            RefreshControlHints();
        }
    }
    // Shows at the bottom of the inventory which buttons can be used in the current state
    void RefreshControlHints()
    {
        hintsState = state;
        string confirm = GetKeyLabel(confirmAction.action);
        string cancel = GetKeyLabel(cancelAction.action);

        switch (state)
        {
            case InventoryState.Holding:
                controlHintsText.text = JoinHints(
                    Hint(navigateLabel, "Move"),
                    Hint(GetKeyLabel(rotateAction.action), "Rotate"),
                    Hint(confirm, "Place"),
                    Hint(cancel, "Cancel"));
                break;
            case InventoryState.Menu:
                controlHintsText.text = JoinHints(
                    Hint(navigateLabel, "Select"),
                    Hint(confirm, "Confirm"),
                    Hint(cancel, "Back"));
                break;
            case InventoryState.Inspecting:
                controlHintsText.text = JoinHints(
                    Hint(lookLabel, "Rotate"),
                    Hint($"{confirm} / {cancel}", "Back"));
                break;
            case InventoryState.Combining:
                controlHintsText.text = JoinHints(
                    Hint(navigateLabel, "Navigate"),
                    Hint(confirm, "Combine with"),
                    Hint(cancel, "Cancel"));
                break;
            default:
                if (boxFocused)
                {
                    controlHintsText.text = JoinHints(
                        Hint(navigateLabel, "Select"),
                        Hint(confirm, "Take"),
                        Hint(cancel, "Close"));
                    break;
                }
                controlHintsText.text = JoinHints(
                    Hint(navigateLabel, "Navigate"),
                    Hint(confirm, "Actions"),
                    InPuzzleMode
                        ? Hint(cancel, "Back")
                        : inBoxMode
                            ? Hint(cancel, "Close")
                            : Hint(GetKeyLabel(inventoryAction.action), "Close"));
                break;
        }
    }
    // Formats a single hint as the highlighted key followed by its description
    string Hint(string key, string description)
    {
        return $"<color=#{UnityEngine.ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {Loc.T(description)}";
    }
    static string JoinHints(params string[] hints)
    {
        return string.Join("<space=60>", hints);
    }
    // Display name of the first keyboard/mouse binding of the action, so the hints follow the input asset.
    // Interactions are left out, so an action with "Hold" still shows just "E"
    public static string GetKeyLabel(InputAction action)
    {
        const InputBinding.DisplayStringOptions options = InputBinding.DisplayStringOptions.DontIncludeInteractions;
        var bindings = action.bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            string path = bindings[i].path;
            if (!bindings[i].isComposite && !bindings[i].isPartOfComposite
                && (path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>")))
            {
                return Readable(action.GetBindingDisplayString(i, options), path);
            }
        }
        return action.GetBindingDisplayString(options);
    }
    // On some keyboard layouts (e.g. Linux) the display string is the character the key types, so Escape
    // comes back as the ESC control char and Space as " ". Those fall back to the control name from the layout
    static string Readable(string label, string path)
    {
        bool printable = !string.IsNullOrWhiteSpace(label);
        foreach (char c in label ?? string.Empty)
        {
            printable &= !char.IsControl(c);
        }
        return printable
            ? label
            : InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
    }

    // Updates the info panel with the held item, the selected line of the box, or the item under the cursor
    void UpdateInfoPanel()
    {
        ItemData target;
        if (state == InventoryState.Holding)
        {
            target = heldItem.ItemData;
        }
        else if (boxFocused)
        {
            ItemBoxEntry entry = boxPanel.Selected;
            target = entry != null ? entry.data : null;
        }
        else
        {
            Item item = inventory.GetItemAt(cursorX, cursorY);
            target = item != null ? item.ItemData : null;
        }

        if (target == shownData)
        {
            return;
        }
        shownData = target;
        infoPanel.SetItem(target);
    }

    // Opens or closes the inventory, pausing the game and freeing the cursor while it is open
    public void SetOpen(bool open)
    {
        IsOpen = open;
        inventoryPanel.SetActive(open);
        if (open)
        {
            RefreshLayout();
        }

        Time.timeScale = open ? 0f : 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (!open)
        {
            if (state == InventoryState.Holding)
            {
                CancelHolding();
            }
            else if(state == InventoryState.Menu)
            {
                CloseActionMenu();
            }
            else if(state == InventoryState.Inspecting)
            {
                StopInspecting();
            }
            else if (state == InventoryState.Combining)
            {
                StopCombining();
            }
            HideMessage();
            EndPuzzleMode();
            EndBoxMode();
        }

        OnOpenChanged?.Invoke(open);
        if (!open && pickupData != null)
        {
            ItemData closed = pickupData;
            pickupData = null;
            PickupScreenClosed?.Invoke(closed);
        }

        inventoryAction.action.Enable();
        navigateAction.action.Enable();
        rotateAction.action.Enable();
        confirmAction.action.Enable();
        cancelAction.action.Enable();
        examineRotateAction.action.Enable();
    }

    // Adds an item directly to the first free spot and creates its UI
    public bool AddItem(Item item)
    {
        if (!inventory.TryAdd(item))
        {
            return false;
        }
        SpawnItemUI(item);
        return true;
    }

    public ItemInspectPanel InspectPanel => inspectPanel;

    // Raised by the pickup screen when it closes
    public static void RaisePickupClosed(ItemData item)
    {
        PickupScreenClosed?.Invoke(item);
    }

    // Picks up a world item (RE4 style): it goes straight into the inventory, on its stacks or the first free spot,
    // and a screen shows what was found; no need to place it. Organising, using and combining happen later in the
    // inventory. Only with no room left does the inventory open to make space, as before
    public void BeginItemPickup(Item item, GameObject worldObject)
    {
        if (IsOpen || PickupNotice.IsOpen)
        {
            return;
        }
        ItemData data = item.ItemData;
        int amount = item.quantity;
        bool taken = inventory.TryMergeIntoStacks(item);
        if (taken)
        {
            RefreshAllQuantities();
        }
        else if (TryAddAnyWay(item))
        {
            SpawnItemUI(item);
            taken = true;
        }
        if (taken)
        {
            Destroy(worldObject);
            PickupNotice.Show(this, data, amount);
            return;
        }

        SetOpen(true);
        pickupData = item.ItemData;
        pendingWorldObject = worldObject;
        heldFromWorld = true;
        pickupFrame = Time.frameCount;

        // Starts on the first free spot; with no room, starts at the corner so the item is still visible in the grid
        if(!inventory.TryFindFreeSpot(item, out int x, out int y))
        {
            x = 0;
            y = 0;
        }
        StartHolding(item, CreateItemUI(item), x, y);
    }
    // First free spot, turned on its side if it only fits that way
    bool TryAddAnyWay(Item item)
    {
        if (inventory.TryAdd(item))
        {
            return true;
        }
        item.Rotate();
        if (inventory.TryAdd(item))
        {
            return true;
        }
        item.Rotate();
        return false;
    }

    // Creates the UI for a new item and registers it in the dictionary
    ItemUI CreateItemUI(Item item)
    {
        ItemUI itemUI = Instantiate(itemUIPrefab, itemContainer);
        itemUI.Setup(this, item);
        itemsUI[item] = itemUI;
        return itemUI;
    }
    // Creates the UI for an item already placed in the grid
    void SpawnItemUI(Item item)
    {
        SnapToGrid(CreateItemUI(item));
    }

    // Moves the item UI to the cell stored in its item
    void SnapToGrid(ItemUI itemUI)
    {
        itemUI.SetGridPosition(itemContainer, CellToAnchoredPosition(itemUI.Item.gridX, itemUI.Item.gridY));
    }
    // Fits the cells inside the grid area, then resizes the containers, cursor and every item UI to match
    void RefreshLayout()
    {
        Vector2 area = gridArea.rect.size;
        lastAreaSize = area;

        float fitWidth = (area.x - cellSpacing * (inventory.Width - 1)) / inventory.Width;
        float fitHeight = (area.y - cellSpacing * (inventory.Height - 1)) / inventory.Height;
        cellSize = Mathf.Max(1f, Mathf.Min(fitWidth, fitHeight, maxCellSize));

        Vector2 gridSize = new Vector2(inventory.Width * CellPitch - cellSpacing, inventory.Height * CellPitch - cellSpacing);
        gridContainer.sizeDelta = gridSize;
        itemContainer.sizeDelta = gridSize;
        gridLayout.cellSize = new Vector2(cellSize, cellSize);
        gridLayout.spacing = new Vector2(cellSpacing, cellSpacing);
        cursorFrame.sizeDelta = new Vector2(cellSize, cellSize);

        foreach (ItemUI itemUI in itemsUI.Values)
        {
            if (itemUI != heldItemUI)
            {
                SnapToGrid(itemUI);
            }
        }
        if (heldItemUI != null)
        {
            RefreshHeld();
        }
        UpdateCursorVisual();
    }
    // Converts grid coordinates (x, y) to the anchored position of the top-left corner of the cell
    public Vector2 CellToAnchoredPosition(int x, int y)
    {
        return new Vector2(x * CellPitch, -y * CellPitch);
    }
    // Size in pixels an item occupies, covering its cells and the spacing between them
    public Vector2 GetItemSize(Item item)
    {
        return new Vector2(item.width * CellPitch - cellSpacing, item.height * CellPitch - cellSpacing);
    }
    // Reads the navigation input and returns a step in grid coordinates, with repeat delay and rate
    Vector2Int ReadNavStep()
    {
        Vector2 navValue = navigateAction.action.ReadValue<Vector2>();
        Vector2Int direction = Vector2Int.zero;

        if(navValue.magnitude > 0.5f)
        {
            if(Mathf.Abs(navValue.x) > Mathf.Abs(navValue.y))
            {
                direction = new Vector2Int(navValue.x > 0 ? 1 : -1, 0);
            }
            else
            {
                direction = new Vector2Int(0, navValue.y > 0 ? -1 : 1);
            }
        }
        if(direction == Vector2Int.zero)
        {
            lastDirection = Vector2Int.zero;
            return Vector2Int.zero;
        }
        if(direction != lastDirection)
        {
            lastDirection = direction;
            nextRepeatTime = Time.unscaledTime + repeatDelay;
            return direction;
        }
        // Same direction held: after the initial delay, keeps stepping at the repeat rate
        if (Time.unscaledTime >= nextRepeatTime)
        {
            nextRepeatTime = Time.unscaledTime + repeatRate;
            return direction;
        }

        return Vector2Int.zero;
    }
    // Moves the cursor by the given step in grid coordinates, clamping it to the grid bounds
    void MoveCursor(Vector2Int step)
    {
        cursorX = Mathf.Clamp(cursorX + step.x, 0, inventory.Width - 1);
        cursorY = Mathf.Clamp(cursorY + step.y, 0, inventory.Height - 1);
        UpdateCursorVisual();
    }
    // Updates the cursor frame position to match the current cursor coordinates
    void UpdateCursorVisual()
    {
        cursorFrame.anchoredPosition = CellToAnchoredPosition(cursorX, cursorY);
        cursorFrame.SetAsLastSibling();
    }
    // Starts the Holding state with the given item, its UI and the starting grid coordinates
    void StartHolding(Item item, ItemUI itemUI, int startX, int startY)
    {
        state = InventoryState.Holding;
        heldItem = item;
        heldItemUI = itemUI;

        originX = item.gridX;
        originY = item.gridY;
        originRotated = heldItem.isRotated;

        heldX = startX;
        heldY = startY;

        cursorFrame.gameObject.SetActive(false);
        RefreshHeld();
    }
    // Opens the action menu for the item under the cursor, if any
    void OpenActionMenu()
    {
        Item item = inventory.GetItemAt(cursorX, cursorY);
        if (item == null)
        {
            return;
        }
        List<ItemAction> actions = InPuzzleMode
            ? new List<ItemAction>(PuzzleActions)
            : item.ItemData.GetActions();
        if (item == inventory.EquippedItem)
        {
            int index = actions.IndexOf(ItemAction.Equip);
            if (index >= 0)
            {
                actions[index] = ItemAction.Unequip;
            }
        }
        if (inBoxMode)
        {
            // First, since storing is why the box was opened
            actions.Insert(0, ItemAction.Store);
        }

        menuItem = item;
        state = InventoryState.Menu;
        // Opens beside the item, like the cursor menus of classic survival horror
        RectTransform target = itemsUI.TryGetValue(item, out ItemUI itemUI) ? itemUI.RectTransform : null;
        actionMenu.Open(actions, target);
    }
    // Closes the action menu and returns to Browsing state
    void CloseActionMenu()
    {
        actionMenu.Close();
        menuItem = null;
        state = InventoryState.Browsing;
    }
    // Executes the currently selected action in the action menu, closing it and returning to Browsing state
    void ExecuteSelectedAction()
    {
        ItemAction action = actionMenu.Selected;
        Item item = menuItem;
        CloseActionMenu();
        switch (action)
        {
            case ItemAction.Move:
                StartMoving(item);
                break;
            case ItemAction.Inspect:
                StartInspecting(item);
                break;
            case ItemAction.Use:
                if (InPuzzleMode)
                {
                    UseOnPuzzle(item);
                }
                else
                {
                    UseItem(item);
                }
                break;
            case ItemAction.Equip:
                inventory.SetEquipped(item);
                break;

            case ItemAction.Unequip:
                inventory.SetEquipped(null);
                break;
            case ItemAction.Combine:
                StartCombining(item);
                break;
            case ItemAction.Discard:
                DiscardItem(item);
                break;
            case ItemAction.Store:
                StoreInBox(item);
                break;
            default:
                Debug.Log($"Action {action} executed on item {item.itemName}");
                break;
        }
    }
    // Starts moving the given item, removing it from the grid and entering the Holding state
    void StartMoving(Item item)
    {
        if (!itemsUI.TryGetValue(item, out ItemUI itemUI))
        {
            return;
        }

        inventory.RemoveFromGrid(item);
        StartHolding(item, itemUI, item.gridX, item.gridY);
    }
    // Moves the held item by one step, keeping it fully inside the grid
    void MoveHeld(Vector2Int step)
    {
        heldX += step.x;
        heldY += step.y;
        ClampHeldToGrid();
        RefreshHeld();
    }
    // Keeps the held item fully inside the grid, adjusting its top-left corner coordinates
    void ClampHeldToGrid()
    {
        heldX = Mathf.Clamp(heldX, 0, Mathf.Max(0, inventory.Width - heldItem.width));
        heldY = Mathf.Clamp(heldY, 0, Mathf.Max(0, inventory.Height - heldItem.height));
    }
    // Draws the held item at its candidate position, green if it fits and red if it does not
    void RefreshHeld()
    {
        heldItemUI.SetGridPosition(itemContainer, CellToAnchoredPosition(heldX, heldY));
        heldItemUI.transform.SetAsLastSibling();
        Color tint;
        if (inventory.FindMergeTarget(heldItem, heldX, heldY) != null)
        {
            tint = mergeColor;
        }
        else
        {
            tint = inventory.CanPlace(heldItem, heldX, heldY) ? validColor : invalidColor;
        }
        heldItemUI.SetTint(tint);
    }
    // Drops the held item at its current position, if it fits
    void TryDropHeldItem()
    {
        Item target = inventory.FindMergeTarget(heldItem, heldX, heldY);
        if (target != null)
        {
            MergeHeldInto(target);
            return;
        }
        if (!inventory.TryPlace(heldItem, heldX, heldY))
        {
            return;
        }
        if (heldFromWorld)
        {
            Destroy(pendingWorldObject);
            pendingWorldObject = null;
            heldFromWorld = false;
        }
        FinishHolding();
    }
    // Leaves the Holding state: resets the item's look and brings the cursor back on top of it
    void FinishHolding()
    {
        heldItemUI.SetGridPosition(itemContainer, CellToAnchoredPosition(heldX, heldY));
        heldItemUI.SetTint(Color.white);

        cursorX = heldX;
        cursorY = heldY;
        cursorFrame.gameObject.SetActive(true);

        heldItem = null;
        heldItemUI = null;
        heldFromBox = false;
        state = InventoryState.Browsing;
    }
    // Leaves the Holding state: resets the item's look and brings the cursor back on top of it
    void CancelHolding()
    {
        // Not placed yet: a world item stays on the floor, a box item goes back into the box
        if (heldFromWorld || heldFromBox)
        {
            bool backToBox = heldFromBox;
            ItemData data = heldItem.ItemData;
            if (backToBox)
            {
                GameSession.ItemBox.Add(data, heldItem.quantity);
            }
            if (heldItem.isRotated)
            {
                heldItem.Rotate();
            }
            itemsUI.Remove(heldItem);
            Destroy(heldItemUI.gameObject);

            pendingWorldObject = null;
            heldFromWorld = false;
            heldFromBox = false;
            heldItem = null;
            heldItemUI = null;

            cursorFrame.gameObject.SetActive(true);
            UpdateCursorVisual();
            state = InventoryState.Browsing;

            if (backToBox && inBoxMode)
            {
                RefreshBox();
                boxPanel.Select(data);
                SetBoxFocus(true);
            }
            return;
        }
        if(heldItem.isRotated != originRotated)
        {
            heldItem.Rotate();
        }
        heldX = originX;
        heldY = originY;
        inventory.TryPlace(heldItem, heldX, heldY);
        FinishHolding();
    }
    // Rotates the held item, keeping it inside the grid and refreshing its visual
    void RotateHeld()
    {
        heldItem.Rotate();
        ClampHeldToGrid();
        RefreshHeld();
    }
    // Starts inspecting the given item, showing its details in the inspect panel and entering the Inspecting state
    void StartInspecting(Item item)
    {
        state = InventoryState.Inspecting;
        inspectPanel.Show(item.ItemData);
    }
    // Stops inspecting the item, hiding the inspect panel and returning to Browsing state
    void StopInspecting()
    {
        inspectPanel.Hide();
        state = InventoryState.Browsing;
    }
    // Applies the use effect of the item, if any, and removes it from the inventory if it was consumed
    void UseItem(Item item)
    {
        ItemEffect effect = item.ItemData.UseEffect;
        if(effect == null)
        {
            Debug.LogWarning($"Item {item.ItemData.ItemName} não tem nenhum efeito de uso.");
            return;
        }
        if (itemUser == null)
        {
            // Fallback when the field is empty: the object that holds the player's health
            PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
            itemUser = player != null ? player.gameObject : null;
        }
        if(itemUser == null)
        {
            Debug.LogWarning($"Item {item.ItemData.ItemName} não tem nenhum usuário de item atribuído.");
            return;
        }
        if (item.ItemData.DrinkOnUse && item.ItemData.InspectModel != null)
        {
            if (!effect.CanApply(itemUser) || DrinkAnimation.IsPlaying)
            {
                ShowMessage(string.IsNullOrEmpty(effect.FailMessage) ? "You can't use that now." : effect.FailMessage);
                return;
            }
            // Spent right away, so closing the inventory mid-animation can't duplicate it
            ConsumeOne(item);
            GameObject user = itemUser;
            SetOpen(false);
            DrinkAnimation.Play(item.ItemData.InspectModel, () =>
            {
                // The player may be gone if the scene changed mid-sip
                // The sigh of relief comes once the pouring is over
                if (user != null && effect.Apply(user))
                {
                    SoundBank.Play(Sounds.PlayerHeal, user.transform.position, 0.9f, 0f, 0.9f);
                }
            });
            return;
        }
        if (effect.Apply(itemUser))
        {
            ConsumeOne(item);
            if (!string.IsNullOrEmpty(effect.SuccessMessage))
            {
                ShowMessage(effect.SuccessMessage);
            }
        }
        else if (!string.IsNullOrEmpty(effect.FailMessage))
        {
            ShowMessage(effect.FailMessage);
        }
    }
    // Removes the item from the inventory (grid and item list) and destroys its UI
    void RemoveItem(Item item)
    {
        // Remove (not RemoveFromGrid), so used-up items do not linger in the item list as empty stacks
        inventory.Remove(item);
        if(itemsUI.TryGetValue(item, out ItemUI itemUI))
        {
            itemsUI.Remove(item);
            Destroy(itemUI.gameObject);
        }
    }
    // Recreates the saved items at the same cells, rotation and quantity, and re-equips the equipped one
    void RestoreInventory(PlayerSave save)
    {
        for (int i = 0; i < save.items.Count; i++)
        {
            SavedItem saved = save.items[i];
            if (saved.data == null)
            {
                continue;
            }
            Item item = new Item(saved.data, saved.quantity);
            if (saved.rotated)
            {
                item.Rotate();
            }
            // Falls back to any free spot, e.g. if this scene's inventory has a different size
            if (!inventory.TryPlace(item, saved.x, saved.y) && !inventory.TryAdd(item))
            {
                Debug.LogWarning($"No space to restore {saved.data.ItemName}.");
                continue;
            }
            SpawnItemUI(item);
            if (i == save.equippedIndex)
            {
                inventory.SetEquipped(item);
            }
        }
    }

    // Fills the inventory with its starting items, splitting large quantities into full stacks
    void AddStartingItems()
    {
        foreach (Inventory.StartingItem entry in inventory.StartingItems)
        {
            if (entry.item == null)
            {
                continue;
            }
            int remaining = entry.quantity;
            while (remaining > 0)
            {
                Item item = new Item(entry.item, remaining);
                remaining -= item.quantity;

                if (inventory.TryMergeIntoStacks(item))
                {
                    RefreshAllQuantities();
                }
                else if (!AddItem(item))
                {
                    Debug.LogWarning($"No space for starting item {entry.item.ItemName} ({remaining + item.quantity} left).");
                    break;
                }
            }
        }
    }

    // A stack changed outside the UI (e.g. ammo taken by a reload)
    void OnItemQuantityChanged(Item item)
    {
        if (itemsUI.TryGetValue(item, out ItemUI itemUI))
        {
            itemUI.RefreshQuantity();
        }
    }

    // A stack was used up outside the UI: its icon is destroyed
    void OnItemRemoved(Item item)
    {
        if (itemsUI.TryGetValue(item, out ItemUI itemUI))
        {
            itemsUI.Remove(item);
            Destroy(itemUI.gameObject);
        }
        // Shown again by the next UpdateInfoPanel if another stack of the same item is still under the cursor
        shownData = null;
        infoPanel.SetItem(null);
    }

    // Updates the equipped badge of all item UIs when the equipped item changes
    void OnEquippedChanged(Item equipped)
    {
        foreach (KeyValuePair<Item, ItemUI> pair in itemsUI)
        {
            pair.Value.SetEquipped(pair.Key == equipped);
        }
    }
    // Uses up one unit of the item; the item is removed when none are left
    void ConsumeOne(Item item)
    {
        item.quantity--;

        if (item.quantity <= 0)
        {
            RemoveItem(item);
        }
        else if (itemsUI.TryGetValue(item, out ItemUI itemUI))
        {
            itemUI.RefreshQuantity();
        }
    }
    // Refreshes the quantity display of all item UIs, useful when the quantity of an item changes outside of this class
    void RefreshAllQuantities()
    {
        foreach (ItemUI itemUI in itemsUI.Values)
        {
            itemUI.RefreshQuantity();
        }
    }
    // Merges the held item into the target stack, updating the UI and discarding the held item if it was fully merged
    void MergeHeldInto(Item target)
    {
        inventory.MergeInto(target, heldItem);
        itemsUI[target].RefreshQuantity();

        if (heldItem.quantity > 0)
        {
            heldItemUI.RefreshQuantity();
            RefreshHeld();
            return;
        }
        DiscardHeldItem();
        cursorX = target.gridX;
        cursorY = target.gridY;
        UpdateCursorVisual();
    }
    // Discards the held item, removing it from the inventory and destroying its UI
    void DiscardHeldItem()
    {
        inventory.Remove(heldItem);
        itemsUI.Remove(heldItem);
        Destroy(heldItemUI.gameObject);

        if(heldFromWorld)
        {
            Destroy(pendingWorldObject);
            pendingWorldObject = null;
            heldFromWorld = false;
        }
        heldItem = null;
        heldItemUI = null;
        heldFromBox = false;
        cursorFrame.gameObject.SetActive(true);
        state = InventoryState.Browsing;
    }

    // ---------- Discard ----------

    // Takes the whole stack out of the inventory and throws it into the world
    void DiscardItem(Item item)
    {
        ItemDropper itemDropper = GetDropper();
        if (itemDropper == null)
        {
            Debug.LogWarning("No ItemDropper available to discard items.");
            return;
        }
        RemoveItem(item);
        itemDropper.Drop(item);
        ShowMessage(Loc.F("Discarded {0}.", item.ItemData.ItemName));
    }

    // Uses the assigned dropper, one in the scene, or adds one to the player so discarding needs no setup
    ItemDropper GetDropper()
    {
        if (dropper == null)
        {
            dropper = FindFirstObjectByType<ItemDropper>();
        }
        if (dropper == null)
        {
            GameObject owner = itemUser;
            if (owner == null)
            {
                PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
                owner = player != null ? player.gameObject : null;
            }
            if (owner != null)
            {
                dropper = owner.AddComponent<ItemDropper>();
            }
        }
        return dropper;
    }

    // ---------- Puzzle mode ----------

    // Opens the inventory beside a puzzle object: puzzle layout, puzzle camera and only Use/Combine/Inspect
    public void OpenForPuzzle(PuzzleObject puzzle)
    {
        if (IsOpen || puzzle == null)
        {
            return;
        }
        activePuzzle = puzzle;
        layout.Apply(true);
        ShowLockCard(puzzle);
        PuzzleCameraRig.Instance.Focus(puzzle.CameraPoint);
        hintsState = null;
        SetOpen(true);
    }

    // ---------- Lock card ----------

    // What each kind of key lock looks like, shown beside the zoomed lock (by the key's asset name)
    static readonly (string key, string text)[] LockDescriptions =
    {
        ("BrassKey", "The lock has a dull golden sheen, worn by countless hands. It looks like brass... perhaps a key of the same metal would open it."),
        ("IronKey", "A heavy iron lock, stained with rust. Only a sturdy key, forged from the same iron, could turn this mechanism."),
        ("PadlockKey", "A thick padlock holds the door shut. Its keyhole is small and short... a key made just for it must be somewhere in this house."),
    };

    GameObject lockCard;
    TextMeshProUGUI lockCardText;

    // A small card in the top left corner (free in the puzzle layout: grid and info sit on the right, the lock in
    // the middle) describing the lock, when the puzzle is a key lock
    void ShowLockCard(PuzzleObject puzzle)
    {
        string text = null;
        foreach (ItemData required in puzzle.RequiredItems)
        {
            foreach ((string key, string description) in LockDescriptions)
            {
                if (required != null && required.name == key)
                {
                    text = description;
                }
            }
        }
        if (text == null)
        {
            if (lockCard != null) lockCard.SetActive(false);
            return;
        }
        if (lockCard == null)
        {
            BuildLockCard();
        }
        lockCardText.text = Loc.T(text);
        lockCard.SetActive(true);
        lockCard.transform.SetAsLastSibling();
    }

    void BuildLockCard()
    {
        InventoryStyle style = GetComponentInParent<InventoryStyle>(true);
        Transform parent = inventoryPanel.transform;
        lockCard = new GameObject("LockCard", typeof(RectTransform));
        RectTransform rect = (RectTransform)lockCard.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(60f, -60f);
        rect.sizeDelta = new Vector2(560f, 190f);

        Image background = lockCard.AddComponent<Image>();
        background.raycastTarget = false;
        if (style != null && style.panelSprite != null)
        {
            background.sprite = style.panelSprite;
            background.type = style.panelSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            background.color = Color.white;
        }
        else
        {
            background.color = new Color(0.06f, 0.05f, 0.05f, 0.88f);
        }

        lockCardText = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        RectTransform textRect = lockCardText.rectTransform;
        textRect.SetParent(rect, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(28f, 22f);
        textRect.offsetMax = new Vector2(-28f, -22f);
        if (style != null && style.font != null)
        {
            lockCardText.font = style.font;
        }
        lockCardText.fontSize = 30f;
        lockCardText.enableAutoSizing = true;
        lockCardText.fontSizeMin = 20f;
        lockCardText.fontSizeMax = 30f;
        lockCardText.color = style != null ? style.textColor : new Color(0.88f, 0.85f, 0.8f);
        lockCardText.alignment = TextAlignmentOptions.MidlineLeft;
        lockCardText.textWrappingMode = TextWrappingModes.Normal;
        lockCardText.raycastTarget = false;
    }

    // Restores the normal layout and sends the camera back to the player; called whenever the inventory closes
    void EndPuzzleMode()
    {
        if (activePuzzle == null)
        {
            return;
        }
        activePuzzle = null;
        layout.Apply(false);
        if (lockCard != null)
        {
            lockCard.SetActive(false);
        }
        PuzzleCameraRig.Instance.Release();
        hintsState = null;
    }

    // Use in puzzle mode: offers the item to the puzzle instead of applying its own effect
    void UseOnPuzzle(Item item)
    {
        string itemName = item.ItemData.ItemName;
        PuzzleUseResult result = activePuzzle.TryUseItem(item.ItemData, out bool consume);

        if (result == PuzzleUseResult.Rejected)
        {
            ShowMessage(wrongItemMessage);
            return;
        }
        if (consume)
        {
            ConsumeOne(item);
        }
        if (result == PuzzleUseResult.Solved)
        {
            SetOpen(false);
            return;
        }
        ShowMessage(Loc.F("Used {0}.", itemName));
    }

    // ---------- Item box mode ----------

    // Opens the inventory beside the item box list. Every box shows the same contents (GameSession.ItemBox)
    public void OpenForItemBox()
    {
        if (IsOpen)
        {
            return;
        }
        if (boxPanel == null)
        {
            boxPanel = ItemBoxPanel.Create(inventoryPanel.transform);
            // Right after the grid, so the inspect panel, the action menu and messages stay on top of it
            boxPanel.transform.SetSiblingIndex(gridArea.GetSiblingIndex() + 1);
        }
        inBoxMode = true;
        ApplyBoxLayout(true);
        boxPanel.gameObject.SetActive(true);
        RefreshBox();
        SetBoxFocus(false);
        hintsState = null;
        SetOpen(true);
    }

    // Called whenever the inventory closes
    void EndBoxMode()
    {
        if (!inBoxMode)
        {
            return;
        }
        inBoxMode = false;
        boxFocused = false;
        boxPanel.gameObject.SetActive(false);
        ApplyBoxLayout(false);
        cursorFrame.gameObject.SetActive(true);
        hintsState = null;
    }

    // Box mode: grid on the left, box list on the right with the item info under it.
    // Leaving restores the anchors the prefab was authored with
    void ApplyBoxLayout(bool box)
    {
        RectTransform info = (RectTransform)infoPanel.transform;
        if (!box)
        {
            gridArea.anchorMin = normalGridAnchorMin;
            gridArea.anchorMax = normalGridAnchorMax;
            info.anchorMin = normalInfoAnchorMin;
            info.anchorMax = normalInfoAnchorMax;
            return;
        }
        normalGridAnchorMin = gridArea.anchorMin;
        normalGridAnchorMax = gridArea.anchorMax;
        normalInfoAnchorMin = info.anchorMin;
        normalInfoAnchorMax = info.anchorMax;

        gridArea.anchorMin = new Vector2(0.03f, 0.1f);
        gridArea.anchorMax = new Vector2(0.55f, 0.95f);
        boxPanel.RectTransform.anchorMin = new Vector2(0.58f, 0.40f);
        boxPanel.RectTransform.anchorMax = new Vector2(0.97f, 0.95f);
        boxPanel.RectTransform.offsetMin = Vector2.zero;
        boxPanel.RectTransform.offsetMax = Vector2.zero;
        info.anchorMin = new Vector2(0.58f, 0.1f);
        info.anchorMax = new Vector2(0.97f, 0.37f);
    }

    void RefreshBox()
    {
        if (boxPanel != null)
        {
            boxPanel.Refresh(GameSession.ItemBox.Entries);
        }
    }

    // Moves the selection between the grid and the box list
    void SetBoxFocus(bool focused)
    {
        boxFocused = focused;
        boxPanel.SetFocused(focused);
        cursorFrame.gameObject.SetActive(!focused);
        if (!focused)
        {
            UpdateCursorVisual();
        }
        hintsState = null;
    }

    // Browsing in box mode: right from the grid's last column goes to the list, left from the list comes back
    void NavigateBoxMode(Vector2Int step)
    {
        if (boxFocused)
        {
            if (step.x < 0)
            {
                SetBoxFocus(false);
            }
            else if (step.y != 0)
            {
                boxPanel.MoveSelection(step.y);
            }
            return;
        }
        if (step.x > 0 && cursorX >= inventory.Width - 1)
        {
            SetBoxFocus(true);
            return;
        }
        MoveCursor(step);
    }

    // Moves the whole stack into the box (an equipped weapon is unequipped)
    void StoreInBox(Item item)
    {
        ItemData data = item.ItemData;
        int quantity = item.quantity;
        RemoveItem(item);
        GameSession.ItemBox.Add(data, quantity);
        RefreshBox();
        boxPanel.Select(data);
        ShowMessage(Loc.F("Stored {0}.", data.ItemName));
    }

    // Takes one stack (at most a full stack) out of the selected line. It joins the stacks already carried
    // when it fits in them; otherwise it is held in the grid to be placed, like an item picked up from the floor
    void TakeFromBox()
    {
        ItemBoxEntry entry = boxPanel.Selected;
        if (entry == null)
        {
            return;
        }
        ItemData data = entry.data;
        // The constructor caps the quantity at the item's max stack
        Item item = new Item(data, entry.quantity);
        GameSession.ItemBox.Remove(data, item.quantity);

        if (inventory.TryMergeIntoStacks(item))
        {
            RefreshAllQuantities();
            RefreshBox();
            ShowMessage(Loc.F("Took {0}.", data.ItemName));
            return;
        }
        RefreshBox();

        SetBoxFocus(false);
        heldFromBox = true;
        if (!inventory.TryFindFreeSpot(item, out int x, out int y))
        {
            x = 0;
            y = 0;
        }
        StartHolding(item, CreateItemUI(item), x, y);
    }

    // ---------- Combination ----------

    // Highlights the chosen item and waits for the player to pick the second one with the cursor
    void StartCombining(Item item)
    {
        state = InventoryState.Combining;
        combineSource = item;
        if (itemsUI.TryGetValue(item, out ItemUI itemUI))
        {
            itemUI.SetTint(combineSourceColor);
        }
        ShowMessage(Loc.F("Select an item to combine with {0}.", item.ItemData.ItemName));
    }

    // Removes the highlight and goes back to Browsing
    void StopCombining()
    {
        if (combineSource != null && itemsUI.TryGetValue(combineSource, out ItemUI itemUI))
        {
            itemUI.SetTint(Color.white);
        }
        combineSource = null;
        state = InventoryState.Browsing;
    }

    // Combines the highlighted item with the one under the cursor, warning the player when there is no recipe
    void TryCombineWith(Item target)
    {
        if (target == null)
        {
            return;
        }
        if (target == combineSource)
        {
            ShowMessage("Select another item to combine with.");
            return;
        }

        Item source = combineSource;
        StopCombining();

        if (!ItemData.TryGetCombination(source.ItemData, target.ItemData, out ItemCombination combination))
        {
            ShowMessage(Loc.F("{0} and {1} can't be combined.", source.ItemData.ItemName, target.ItemData.ItemName));
            return;
        }
        if (!TryCraft(source, target, combination))
        {
            ShowMessage("Not enough space for the combined item.");
            return;
        }
        ShowMessage(Loc.F("Created {0}.", combination.Result.ItemName));
    }

    // Consumes one of each ingredient and creates the result where the second (target) item was
    bool TryCraft(Item source, Item target, ItemCombination combination)
    {
        int x = target.gridX;
        int y = target.gridY;
        bool sourceUsedUp = source.quantity <= 1;
        bool targetUsedUp = target.quantity <= 1;

        // Frees the cells of the ingredients that will disappear, so the result can take their place
        if (sourceUsedUp)
        {
            inventory.RemoveFromGrid(source);
        }
        if (targetUsedUp)
        {
            inventory.RemoveFromGrid(target);
        }

        Item result = new Item(combination.Result, combination.ResultQuantity);
        if (!TryPlaceResult(result, x, y))
        {
            // No room anywhere: put the ingredients back as they were
            if (sourceUsedUp)
            {
                inventory.TryPlace(source, source.gridX, source.gridY);
            }
            if (targetUsedUp)
            {
                inventory.TryPlace(target, x, y);
            }
            return false;
        }

        ConsumeOne(source);
        ConsumeOne(target);
        return true;
    }

    // Tries the target's spot (also rotated), then existing stacks, then any free spot
    bool TryPlaceResult(Item result, int x, int y)
    {
        if (inventory.TryPlace(result, x, y))
        {
            SpawnResult(result);
            return true;
        }
        result.Rotate();
        if (inventory.TryPlace(result, x, y))
        {
            SpawnResult(result);
            return true;
        }
        result.Rotate();

        if (inventory.TryMergeIntoStacks(result))
        {
            RefreshAllQuantities();
            return true;
        }
        if (inventory.TryAdd(result))
        {
            SpawnResult(result);
            return true;
        }
        return false;
    }

    // Creates the UI of the crafted item and moves the cursor onto it
    void SpawnResult(Item result)
    {
        SpawnItemUI(result);
        cursorX = result.gridX;
        cursorY = result.gridY;
        UpdateCursorVisual();
    }

    // ---------- Messages ----------

    // Shows a short message at the top of the inventory that fades out after a while
    // Plain texts are translated here; texts with values come already filled by Loc.F
    void ShowMessage(string text)
    {
        messageText.text = Loc.T(text, false);
        messageText.alpha = 1f;
        messageText.gameObject.SetActive(true);
        messageText.transform.SetAsLastSibling();
        messageTimer = messageDuration;
    }

    // Counts down with unscaled time, since the game is paused while the inventory is open
    void UpdateMessage()
    {
        if (messageTimer <= 0f)
        {
            return;
        }
        messageTimer -= Time.unscaledDeltaTime;
        if (messageTimer <= 0f)
        {
            HideMessage();
            return;
        }
        messageText.alpha = Mathf.Clamp01(messageTimer / messageFade);
    }

    void HideMessage()
    {
        messageTimer = 0f;
        if (messageText != null)
        {
            messageText.gameObject.SetActive(false);
        }
    }

    // Fallback message text, used when none is assigned in the Inspector
    TextMeshProUGUI CreateMessageText()
    {
        GameObject go = new GameObject("InventoryMessage", typeof(RectTransform));
        go.layer = inventoryPanel.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(inventoryPanel.transform, false);
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -40f);
        rect.sizeDelta = new Vector2(1000f, 60f);

        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        text.fontSize = 32f;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }
}
