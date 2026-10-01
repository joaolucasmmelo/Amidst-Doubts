using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class ItemUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [SerializeField] Image image;
    Item item;
    int previousGridX;
    int previousGridY;

    PlayerInventory inventory;

    void Awake()
    {
        image = GetComponent<Image>();
        inventory = FindFirstObjectByType<PlayerInventory>();
    }

    public void SetItem(Item item)
    {
        this.item = item;
        image.sprite = item.icon;
        RectTransform rectTransform = GetComponent<RectTransform>();

        rectTransform.sizeDelta = new Vector2(item.width * 50 + (item.width - 1) * 2, item.height * 50 + (item.height - 1) * 2);
    }
    public void OnBeginDrag(PointerEventData eventData)
    {
        previousGridX = item.gridX;
        previousGridY = item.gridY;

        inventory.RemoveItemFromGrid(item);
    }
    public void OnDrag(PointerEventData eventData)
    {
        transform.position = eventData.position;
    }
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
    void SetGridPosition(int x, int y)
    {
        item.gridX = x;
        item.gridY = y;

        RectTransform rectTransform = GetComponent<RectTransform>();

        rectTransform.anchoredPosition = new Vector2(x*52, -y * 52);
    }
}
