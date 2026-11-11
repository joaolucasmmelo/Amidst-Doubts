using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using static UnityEngine.Rendering.DebugUI.Table;
using System.Collections.Generic;

enum InventoryState
{
    Browsing, Holding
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

    [Header("Layout")]
    [SerializeField] float cellSize = 50f;
    [SerializeField] float cellSpacing = 2f;

    [Header("References")]
    [SerializeField] GameObject inventoryPanel;
    [SerializeField] RectTransform gridContainer;
    [SerializeField] RectTransform itemContainer;
    [SerializeField] GameObject cellPrefab;
    [SerializeField] ItemUI itemUIPrefab;

    [Header("Pickup")]
    [SerializeField] GameObject pickupPanel;
    [SerializeField] ItemUI pickupPreview;

    [Header("Input")]
    [SerializeField] InputActionReference navigateAction;
    [SerializeField] float repeatDelay = 0.35f;
    [SerializeField] float repeatRate = 0.1f;

    [Header("Cursor")]
    [SerializeField] RectTransform cursorFrame;
    int cursorX;
    int cursorY;

    int pickupFrame =  -1;
    float nextRepeatTime;
    Vector2Int lastDirection;
    bool heldFromWorld;
    

    public bool IsOpen { get; private set; }

    bool originRotated;
    public event Action<bool> OnOpenChanged;

    readonly Vector3[] cornersBuffer = new Vector3[4];

    ItemUI draggedItemUI;
    bool dragStartRotated;

    public RectTransform ItemContainer => itemContainer;

    Item pendingItem;
    GameObject pendingWorldObject;

    InventoryState state = InventoryState.Browsing;
    Item heldItem;
    ItemUI heldItemUI;
    int heldX, heldY;
    int originX, originY;

    readonly Dictionary<Item, ItemUI> itemsUI = new Dictionary<Item, ItemUI>();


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
    }

    // Disables the inventory action when the script is disabled
    void OnDisable()
    {
        inventoryAction.action.Disable();
        rotateAction.action.Disable();
        navigateAction.action.Disable();
        confirmAction.action.Disable();
        cancelAction.action.Disable();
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
        cursorFrame.sizeDelta = new Vector2(cellSize, cellSize);
        SetOpen(false);
    }

    // Toggles the inventory when the inventory action is pressed
    void Update()
    {
        if (inventoryAction.action.WasPressedThisFrame())
        {
            SetOpen(!IsOpen);
        }
        if (!IsOpen)
        {
            return;
        }

        Vector2Int step = ReadNavStep();
        if(step != Vector2Int.zero)
        {
            if(state == InventoryState.Holding)
            {
                MoveHeld(step);
            }
            else
            {
                MoveCursor(step);
            }
        }
        bool justPickedUp = Time.frameCount == pickupFrame;
        if (!justPickedUp && confirmAction.action.WasPressedThisFrame())
        {
            if (state == InventoryState.Browsing)
            {
                TryGrabItemUnderCursor();
            }
            else
            {
                TryDropHeldItem();
            }
        }
        if(cancelAction.action.WasPressedThisFrame() && state == InventoryState.Holding)
        {
            CancelHolding();
        }
        if(rotateAction.action.WasPressedThisFrame() && state == InventoryState.Holding)
        {
            RotateHeld();
        }
    }

    // Opens or closes the inventory, pausing the game and freeing the cursor while it is open
    public void SetOpen(bool open)
    {
        IsOpen = open;
        inventoryPanel.SetActive(open);

        Time.timeScale = open ? 0f : 1f;
        Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = open;

        if (!open)
        {
            if (state == InventoryState.Holding)
            {
                CancelHolding();
            }
        }

        OnOpenChanged?.Invoke(open);

        inventoryAction.action.Enable();
        navigateAction.action.Enable();
        rotateAction.action.Enable();
        confirmAction.action.Enable();
        cancelAction.action.Enable();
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

    // Starts the pickup of a world item, showing it in the pickup panel until the player drags it into the grid
    public void BeginItemPickup(Item item, GameObject worldObject)
    {
        if (IsOpen)
        {
            return;
        }
        SetOpen(true);
        pendingWorldObject = worldObject;
        heldFromWorld = true;
        pickupFrame = Time.frameCount;

        if(inventory.TryFindFreeSpot(item, out int x, out int y))
        {
            x = 0;
            y = 0;
        }
        StartHolding(item, CreateItemUI(item), x, y);
    }

    // Cancels the pending pickup, leaving the world item where it is
    public void CancelPendingPickup()
    {
        if (pendingItem == null)
        {
            return;
        }
        pendingItem = null;
        pendingWorldObject = null;
        pickupPanel.SetActive(false);
    }

    // Called by ItemUI when a drag starts; frees the item's cells so it can be dropped elsewhere
    public void BeginItemDrag(ItemUI itemUI)
    {
        draggedItemUI = itemUI;
        dragStartRotated = itemUI.Item.isRotated;
        if (!itemUI.IsPickupPreview)
        {
            inventory.RemoveFromGrid(itemUI.Item);
        }
    }

    // Called by ItemUI when a drag ends; places the item under the cursor or sends it back
    public void EndItemDrag(ItemUI itemUI, Vector2 screenPosition)
    {
        draggedItemUI = null;
        ItemTopLeftToCell(itemUI, out int x, out int y);
        ScreenToCell(screenPosition, out int cursorX, out int cursorY);
        Vector3 pivotLocal = itemContainer.InverseTransformPoint(itemUI.RectTransform.position);
        
        
        bool placed = inventory.TryPlace(itemUI.Item, x, y);

        // If the item is a pickup preview, it will be placed in the grid and the pending pickup will be completed
        if (itemUI.IsPickupPreview)
        {
            itemUI.ReturnToOrigin();
            if (placed)
            {
                CompletePendingPickup();
            }
            return;
        }
        // If the item was not placed, it will be returned to its original position and orientation
        if (!placed)
        {
            if(itemUI.Item.isRotated != dragStartRotated)
            {
                itemUI.Item.Rotate();
            }
            // Item position was not changed, so it goes back to where it was
            inventory.TryPlace(itemUI.Item, itemUI.Item.gridX, itemUI.Item.gridY);
            
        }
        SnapToGrid(itemUI);
    }

    // Finishes the pending pickup after the item was placed in the grid
    void CompletePendingPickup()
    {
        SpawnItemUI(pendingItem);
        Destroy(pendingWorldObject);

        pendingItem = null;
        pendingWorldObject = null;
        pickupPanel.SetActive(false);
        
    }
    ItemUI CreateItemUI(Item item)
    {
        ItemUI itemUI = Instantiate(itemUIPrefab, itemContainer);
        itemUI.Setup(this, item, false);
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

    // Converts a screen position to grid coordinates (x, y)
    public void ScreenToCell(Vector2 screenPosition, out int x, out int y)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(gridContainer, screenPosition, null, out Vector2 localPosition);

        x = Mathf.FloorToInt(localPosition.x / CellPitch);
        y = Mathf.FloorToInt(-localPosition.y / CellPitch);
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
    // Converts the world position of the top-left corner of an item UI to grid coordinates (x, y)
    void ItemTopLeftToCell(ItemUI itemUI, out int x, out int y)
    {
        itemUI.RectTransform.GetWorldCorners(cornersBuffer);

        float left = float.MaxValue;
        float top = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector3 local = itemContainer.InverseTransformPoint(cornersBuffer[i]);
            left = Mathf.Min(left, local.x);
            top = Mathf.Max(top, local.y);
        }

        Rect rect = itemContainer.rect;
        x = Mathf.RoundToInt((left - rect.xMin) / CellPitch);
        y = Mathf.RoundToInt((rect.yMax - top) / CellPitch);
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

    // Picks up the item under the cursor: frees its cells and starts moving it
    void TryGrabItemUnderCursor()
    {
        Item item = inventory.GetItemAt(cursorX, cursorY);
        if(item == null || !itemsUI.TryGetValue(item, out ItemUI itemUI))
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
        heldItemUI.SetTint(inventory.CanPlace(heldItem, heldX, heldY) ? validColor : invalidColor);
    }
    // Drops the held item at its current position, if it fits
    void TryDropHeldItem()
    {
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
        state = InventoryState.Browsing;
    }
    // Leaves the Holding state: resets the item's look and brings the cursor back on top of it
    void CancelHolding()
    {
        if (heldFromWorld)
        {
            itemsUI.Remove(heldItem);
            Destroy(heldItemUI.gameObject);

            pendingWorldObject = null;
            heldFromWorld = false;
            heldItem = null;
            heldItemUI = null;
            
            cursorFrame.gameObject.SetActive(true);
            UpdateCursorVisual();
            state = InventoryState.Browsing;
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
}
