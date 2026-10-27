using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// Visual representation of an item that can be dragged; placement decisions are made by InventoryUI
public class ItemUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public Item Item { get; private set; }
    public bool IsPickupPreview { get; private set; }

    InventoryUI owner;
    
    Transform originalParent;
    Vector2 originalAnchoredPosition;

    Image image;

    public RectTransform RectTransform => (RectTransform)transform;

    // Sets the item shown by this UI element and resizes it to cover the item's cells
    public void Setup(InventoryUI owner, Item item, bool isPickupPreview)
    {
        this.owner = owner;
        Item = item;
        IsPickupPreview = isPickupPreview;

        image = GetComponent<Image>();
        RectTransform.sizeDelta = owner.GetItemSize(item);
    }
    // Colors the item (used to show whether the held item fits); white means no tint
    public void SetTint(Color color)
    {
        image.color = color;
    }
    // Updates the pivot, rotation, and size of the RectTransform based on whether the item is rotated
    void ApplyOrientation()
    {
        Vector2 itemSize = owner.GetItemSize(Item);
        // Adjusts the pivot, rotation, and size of the RectTransform based on whether the item is rotated
        if (Item.isRotated)
        {
            RectTransform.pivot = new Vector2(1, 1);
            RectTransform.localRotation = Quaternion.Euler(0, 0, 90f);
            RectTransform.sizeDelta = new Vector2(itemSize.y, itemSize.x);
        }
        else
        {
            RectTransform.pivot = new Vector2(0, 1);
            RectTransform.localRotation = Quaternion.identity;
            RectTransform.sizeDelta = itemSize;
        }
    }
    public void Rotate()
    {
        Item.Rotate();
        ApplyOrientation();
    }
    // Places this UI element at the given anchored position inside the item container
    public void SetGridPosition(RectTransform container, Vector2 anchoredPosition)
    {
        RectTransform.SetParent(container, false);
        RectTransform.anchorMin = new Vector2(0, 1);
        RectTransform.anchorMax = new Vector2(0, 1);
        RectTransform.pivot = new Vector2(0, 1);
        ApplyOrientation();
        RectTransform.anchoredPosition = anchoredPosition;
    }

    // Moves this UI element back to where it was before the drag started
    public void ReturnToOrigin()
    {
        transform.SetParent(originalParent, false);
        RectTransform.anchoredPosition = originalAnchoredPosition;
    }

    // Remembers the original position and moves the element to the item container so it draws over the grid
    public void OnBeginDrag(PointerEventData eventData)
    {
        originalParent = transform.parent;
        originalAnchoredPosition = RectTransform.anchoredPosition;

        transform.SetParent(owner.ItemContainer, true);
        owner.BeginItemDrag(this);
    }

    // Follows the cursor while dragging
    public void OnDrag(PointerEventData eventData)
    {
        transform.position = eventData.position;
    }

    // Lets the inventory decide where the item ends up
    public void OnEndDrag(PointerEventData eventData)
    {
        owner.EndItemDrag(this, eventData.position);
        
    }
}
