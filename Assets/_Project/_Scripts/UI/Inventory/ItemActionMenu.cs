using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using TMPro;

// Context menu of an item: opens beside the selected item, like the item menus of classic survival horror
public class ItemActionMenu : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI[] rows;
    [SerializeField] Color normalColor = Color.white;
    [SerializeField] Color selectedColor = Color.yellow;

    [Header("Placement")]
    [SerializeField] float menuWidth = 240f;
    [Tooltip("Space between the item and the menu")]
    [SerializeField] float gap = 12f;
    [Tooltip("Minimum distance from the edges of the screen")]
    [SerializeField] float screenMargin = 16f;

    readonly List<ItemAction> actions = new List<ItemAction>();
    readonly Vector3[] corners = new Vector3[4];
    int selectedIndex;

    RectTransform MenuRect => (RectTransform)transform;

    public ItemAction Selected => actions[selectedIndex];

    // Shows the actions; when a target is given, the menu opens to its right (or left, near the screen edge)
    public void Open(IReadOnlyList<ItemAction> available, RectTransform target = null)
    {
        actions.Clear();
        actions.AddRange(available);
        EnsureRows(actions.Count);
        selectedIndex = 0;
        for(int i = 0; i < rows.Length; i++)
        {
            bool used = i < actions.Count;
            rows[i].gameObject.SetActive(used);
            if (used)
            {
                rows[i].text = GetLabel(actions[i]);
            }
        }
        RefreshColors();
        gameObject.SetActive(true);

        if (target != null)
        {
            PlaceNextTo(target);
        }
    }

    // Sizes the menu to its rows and puts its top-left corner beside the target's top-right corner
    void PlaceNextTo(RectTransform target)
    {
        RectTransform parent = (RectTransform)MenuRect.parent;

        // A fixed point anchor (instead of the stretched anchors of the prefab) lets the menu move freely
        MenuRect.anchorMin = new Vector2(0.5f, 0.5f);
        MenuRect.anchorMax = new Vector2(0.5f, 0.5f);
        MenuRect.pivot = new Vector2(0f, 1f);
        MenuRect.sizeDelta = new Vector2(menuWidth, MenuRect.sizeDelta.y);

        // The vertical layout group gives the height needed by the visible rows
        LayoutRebuilder.ForceRebuildLayoutImmediate(MenuRect);
        float height = Mathf.Max(LayoutUtility.GetPreferredHeight(MenuRect), 1f);
        MenuRect.sizeDelta = new Vector2(menuWidth, height);

        // Bounding box of the target in the parent's space (works for rotated items too)
        target.GetWorldCorners(corners);
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector3 corner in corners)
        {
            Vector2 local = parent.InverseTransformPoint(corner);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }

        Rect bounds = parent.rect;
        float x = max.x + gap;
        if (x + menuWidth > bounds.xMax - screenMargin)
        {
            // No room on the right: open on the left side of the item
            x = min.x - gap - menuWidth;
        }
        x = Mathf.Clamp(x, bounds.xMin + screenMargin, bounds.xMax - screenMargin - menuWidth);
        // Top aligned with the item, pushed up if it would go below the screen
        float y = Mathf.Clamp(max.y, bounds.yMin + screenMargin + height, bounds.yMax - screenMargin);

        // anchoredPosition is measured from the anchor point, which is the parent's center
        MenuRect.anchoredPosition = new Vector2(x, y) - bounds.center;
        MenuRect.SetAsLastSibling();
    }

    // Clones the last row when an item has more actions than the rows set up in the prefab
    void EnsureRows(int count)
    {
        if (rows.Length == 0 || rows.Length >= count)
        {
            return;
        }
        TextMeshProUGUI template = rows[rows.Length - 1];
        TextMeshProUGUI[] expanded = new TextMeshProUGUI[count];
        rows.CopyTo(expanded, 0);
        for (int i = rows.Length; i < count; i++)
        {
            expanded[i] = Instantiate(template, template.transform.parent);
            expanded[i].name = $"{template.name} ({i})";
        }
        rows = expanded;
    }
    public void Close()
    {
        gameObject.SetActive(false);
    }
    public void MoveSelection(int delta)
    {
        selectedIndex = Mathf.Clamp(selectedIndex + delta, 0, actions.Count - 1);
        RefreshColors();
    }
    void RefreshColors()
    {
        for(int i = 0; i < rows.Length && i < actions.Count; i++)
        {
            rows[i].color = i == selectedIndex ? selectedColor : normalColor;
        }
    }
    static string GetLabel(ItemAction action)
    {
        switch (action)
        {
            case ItemAction.Move: return Loc.T("Move");
            case ItemAction.Use: return Loc.T("Use");
            case ItemAction.Equip: return Loc.T("Equip");
            case ItemAction.Inspect: return Loc.T("Inspect");
            case ItemAction.Unequip: return Loc.T("Unequip");
            case ItemAction.Combine: return Loc.T("Combine");
            case ItemAction.Discard: return Loc.T("Discard");
            case ItemAction.Store: return Loc.T("Store");
            default: return action.ToString();
        }
    }
}
