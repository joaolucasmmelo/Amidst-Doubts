using UnityEngine;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class PlayerInventory : MonoBehaviour
{
    public Grid grid;
    public List<Item> items = new List<Item>();
    [SerializeField] InputActionReference inventoryAction;
    public bool inventoryOpen = false;

    [SerializeField] TestMovement playerMovement;
    [SerializeField] GameObject pickupPanel;
    [SerializeField] Image itemPreviewImage;

    public GameObject cellPrefab;
    public Transform inventoryPanel;
    public GameObject itemUIPrefab;
    public Transform gridContainer;

    public Transform itemContainer;
    public Item pendingItem;
    public GameObject pendingWorldObject;
    public ItemUI pendingItemUI;

    void Start()
    {
        // Initialize the grid with 6 columns, 5 rows, cell size of 1f, and origin at (0,0,0) [PENDING INVENTORY SIZE DISCUSSION]
        grid = new Grid(6, 5, 1f, Vector3.zero);

        for(int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                Instantiate(cellPrefab, gridContainer);
                
            }
        }
        inventoryOpen = false;
        inventoryPanel.gameObject.SetActive(false);
        playerMovement.inventoryOpen = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    
    void Update()
    {
        // Check if the inventory action was pressed this frame and toggle the inventory accordingly
        if (inventoryAction.action.WasPressedThisFrame())
        {
            ToggleInventory();
        }
    }
    // Adds an item to the inventory if there is space available, placing it in the grid and creating its UI representation
    public bool AddItem(Item item)
    {
        for (int x = 0; x < 6; x++)
        {
            for (int y = 0; y < 5; y++)
            {
                if (grid.CanPlaceItem(x, y, item.width, item.height))
                {
                    grid.PlaceItem(x, y, item);
                    items.Add(item);

                    item.gridX = x;
                    item.gridY = y;

                    Transform cell = GetCell(item.gridX, item.gridY);

                    GameObject itemUIObject = Instantiate(itemUIPrefab, itemContainer);
                    RectTransform rectTransform = itemUIObject.GetComponent<RectTransform>();

                    rectTransform.anchoredPosition = new Vector2(
                        item.gridX * 52,
                        -item.gridY * 52
                    );
                    ItemUI itemUI = itemUIObject.GetComponent<ItemUI>();
                    itemUI.SetItem(item);
                    
                    return true;
                }
            }
        }
        return false;
    }
    // Retrieves the Transform of the cell at the specified grid coordinates (x, y)
    Transform GetCell(int x, int y)
    {
        int index = y * 6 + x;

        return gridContainer.GetChild(index);
    }
    // Enables the inventory action when the script is enabled
    void OnEnable()
    {
        inventoryAction.action.Enable();
    }
    // Disables the inventory action when the script is disabled
    void OnDisable()
    {
        inventoryAction.action.Disable();
    }
    // Toggles the inventory open/closed state, updates the player movement script, and manages cursor visibility and lock state
    void ToggleInventory()
    {
        inventoryOpen = !inventoryOpen;
        playerMovement.inventoryOpen = inventoryOpen;

        inventoryPanel.gameObject.SetActive(inventoryOpen);

        if (inventoryOpen)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            CancelPendingPickup();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
    // Removes an item from the inventory grid
    public void RemoveItemFromGrid(Item item)
    {
        grid.RemoveItem(item);
    }
    // Converts a screen position to grid coordinates (x, y) based on the inventory grid layout
    public void GetGridPosition(Vector2 screenPosition, out int x, out int y)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            gridContainer as RectTransform,
            screenPosition,
            null,
            out Vector2 localPosition
        );

        x = Mathf.FloorToInt(localPosition.x / 52f);
        y = Mathf.FloorToInt(-localPosition.y / 52f);
    }
    // Checks if an item can be placed at the specified grid coordinates (x, y) based on its dimensions
    public bool CanPlaceItemAt(Item item, int x, int y)
    {
        return grid.CanPlaceItem(x, y, item.width, item.height);
    }
    // Attempts to place an item at the specified grid coordinates (x, y), returning true if successful and false otherwise
    public bool PlaceItem(Item item, int x, int y)
    {
        if (!grid.CanPlaceItem(x, y, item.width, item.height))
        {
            return false;
        }
            

        grid.PlaceItem(x, y, item);

        item.gridX = x;
        item.gridY = y;

        return true;
    }
    // Initiates the item pickup process, creating a pending item UI and opening the inventory if it is not already open
    public void BeginItemPickup(Item item, GameObject worldObject)
    {
        if(pendingItem != null)
        {
            return;
        }
        pendingItem = item;
        pendingWorldObject = worldObject;
        if(!inventoryOpen)
        {
            ToggleInventory();
        }
        pickupPanel.SetActive(true);

        ItemUI previewItemUI = itemPreviewImage.GetComponent<ItemUI>();
        previewItemUI.SetPickupPreview(item);
    }
    // Completes the pending item pickup process, adding the item to the inventory, destroying the world object, and updating the UI accordingly
    public void CompletePendingPickup(Item item)
    {
        if (pendingItem != item)
        {
            return;
        }

        items.Add(item);

        Destroy(pendingWorldObject);
        GameObject newPreview = Instantiate(itemUIPrefab, pickupPanel.transform);

        RectTransform previewRect = newPreview.GetComponent<RectTransform>();

        previewRect.anchorMin = new Vector2(0.5f, 0.5f);
        previewRect.anchorMax = new Vector2(0.5f, 0.5f);
        previewRect.pivot = new Vector2(0.5f, 0.5f);
        previewRect.anchoredPosition = new Vector2(0, 40);

        itemPreviewImage = newPreview.GetComponent<Image>();
        pickupPanel.SetActive(false);
        pendingItem = null;
        pendingWorldObject = null;
        pendingItemUI = null;
    }
    // Cancels the pending item pickup process, clearing the pending state and hiding the pickup panel
    public void CancelPendingPickup()
    {
        if (pendingItem == null)
        {
            return;
        }
            

        pendingItem = null;
        pendingWorldObject = null;
        pendingItemUI = null;

        pickupPanel.SetActive(false);
    }
}
