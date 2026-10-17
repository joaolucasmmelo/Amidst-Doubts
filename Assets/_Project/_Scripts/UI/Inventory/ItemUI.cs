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

    RectTransform RectTransform => (RectTransform)transform;

    // Sets the item shown by this UI element and resizes it to cover the item's cells
    public void Setup(InventoryUI owner, Item item, bool isPickupPreview)
    {
        this.owner = owner;
        Item = item;
        IsPickupPreview = isPickupPreview;

        GetComponent<Image>().sprite = item.icon;
        RectTransform.sizeDelta = owner.GetItemSize(item);
    }

    // Places this UI element at the given anchored position inside the item container
    public void SetGridPosition(RectTransform container, Vector2 anchoredPosition)
    {
        RectTransform.SetParent(container, false);
        RectTransform.anchorMin = new Vector2(0, 1);
        RectTransform.anchorMax = new Vector2(0, 1);
        RectTransform.pivot = new Vector2(0, 1);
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
