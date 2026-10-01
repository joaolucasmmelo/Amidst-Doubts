using UnityEngine;
using System.Collections.Generic;
using UnityEngine.InputSystem;

public class PlayerInventory : MonoBehaviour
{
    public Grid grid;
    public List<Item> items = new List<Item>();
    [SerializeField] InputActionReference inventoryAction;
    bool inventoryOpen = false;

    [SerializeField] TestMovement playerMovement;

    public GameObject cellPrefab;
    public Transform inventoryPanel;
    public GameObject itemUIPrefab;
    public Transform gridContainer;

    public Transform itemContainer;
    void Start()
    {
        
        grid = new Grid(6, 5, 1f, Vector3.zero);

        for(int y = 0; y < 6; y++)
        {
            for (int x = 0; x < 5; x++)
            {
                Instantiate(cellPrefab, gridContainer);
                
            }
        }
        inventoryOpen = true;
        playerMovement.inventoryOpen = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    
    void Update()
    {
        if (inventoryAction.action.WasPressedThisFrame())
        {
            ToggleInventory();
        }
    }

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
    Transform GetCell(int x, int y)
    {
        int index = y * 6 + x;

        return gridContainer.GetChild(index);
    }
    void OnEnable()
    {
        inventoryAction.action.Enable();
    }

    void OnDisable()
    {
        inventoryAction.action.Disable();
    }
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
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
    public void RemoveItemFromGrid(Item item)
    {
        grid.RemoveItem(item);
    }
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
    public bool CanPlaceItemAt(Item item, int x, int y)
    {
        return grid.CanPlaceItem(x, y, item.width, item.height);
    }
    public bool PlaceItem(Item item, int x, int y)
    {
        if (!grid.CanPlaceItem(x, y, item.width, item.height))
            return false;

        grid.PlaceItem(x, y, item);

        item.gridX = x;
        item.gridY = y;

        return true;
    }
}
