using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using CodeMonkey;

public class ItemUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [SerializeField] Image image;
    Item item;
    int previousGridX;
    int previousGridY;

    PlayerInventory inventory;

    // Initializes the ItemUI component, retrieving the Image component and finding the PlayerInventory in the scene
    void Awake()
    {
        image = GetComponent<Image>();
        inventory = FindFirstObjectByType<PlayerInventory>();
    }
    // Sets the item for this UI element and updates the image and size accordingly
    public void SetItem(Item item)
    {
        this.item = item;
        image = GetComponent<Image>();
        image.sprite = item.icon;
        RectTransform rectTransform = GetComponent<RectTransform>();
        rectTransform.sizeDelta = new Vector2(item.width * 50 + (item.width - 1) * 2, item.height * 50 + (item.height - 1) * 2);
        
    }
    // Handles the beginning of a drag operation, storing the previous grid position and removing the item from the inventory grid
    public void OnBeginDrag(PointerEventData eventData)
    {
        previousGridX = item.gridX;
        previousGridY = item.gridY;
        inventory.RemoveItemFromGrid(item);
    }
    // Updates the position of the item UI element as it is being dragged on the inventory grid
    public void OnDrag(PointerEventData eventData)
    {
        transform.position = eventData.position;
    }
    // Handles the end of a drag operation, attempting to place the item in the new grid position or reverting to the previous position if placement fails
    public void OnEndDrag(PointerEventData eventData)
    {
        inventory.GetGridPosition(eventData.position, out int x, out int y);

        bool canPlace = inventory.PlaceItem(item, x, y);

        if (canPlace)
        {
            SetGridPosition(x, y);
        }
        else
        {
            inventory.PlaceItem(item, previousGridX, previousGridY);
            SetGridPosition(previousGridX, previousGridY);
        }
    }
    // Sets the grid position of the item and updates the UI element's position accordingly
    void SetGridPosition(int x, int y)
    {
        item.gridX = x;
        item.gridY = y;
        RectTransform rectTransform = GetComponent<RectTransform>();
        rectTransform.anchoredPosition = new Vector2(x*52, -y * 52);
    }
}
