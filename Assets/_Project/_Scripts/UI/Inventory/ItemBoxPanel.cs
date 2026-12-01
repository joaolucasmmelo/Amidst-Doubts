using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The item box's contents as a list (one line per item, quantities added up), shown beside the
// inventory grid while the inventory is opened from an ItemBox. Built at runtime by InventoryUI,
// so the inventory prefab needs no changes. Only draws: InventoryUI decides what the input does
public class ItemBoxPanel : MonoBehaviour
{
    const int VisibleRows = 9;
    // Fractions of the panel's height
    const float TitleHeight = 0.11f;
    const float BottomMargin = 0.02f;

    static readonly Color BackgroundColor = new Color(0.12f, 0.12f, 0.15f, 0.9f);
    static readonly Color FocusedRowColor = new Color(1f, 0.84f, 0.3f, 0.3f);
    static readonly Color UnfocusedRowColor = new Color(1f, 1f, 1f, 0.1f);
    static readonly Color FocusedTitleColor = new Color(1f, 0.84f, 0.3f, 1f);
    static readonly Color UnfocusedTitleColor = new Color(0.75f, 0.75f, 0.75f, 1f);

    class Row
    {
        public GameObject root;
        public Image highlight;
        public Image icon;
        public TextMeshProUGUI name;
        public TextMeshProUGUI quantity;
    }

    readonly List<Row> rows = new List<Row>();
    TextMeshProUGUI title;
    TextMeshProUGUI emptyText;

    IReadOnlyList<ItemBoxEntry> entries;
    int selected;
    // Index of the entry shown in the first row
    int scroll;
    bool focused;

    public RectTransform RectTransform => (RectTransform)transform;
    public bool IsEmpty => entries == null || entries.Count == 0;
    public ItemBoxEntry Selected => !IsEmpty && selected < entries.Count ? entries[selected] : null;

    public static ItemBoxPanel Create(Transform parent)
    {
        GameObject go = new GameObject("ItemBoxPanel", typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        ItemBoxPanel panel = go.AddComponent<ItemBoxPanel>();
        panel.Build();
        go.SetActive(false);
        return panel;
    }

    void Build()
    {
        Image background = gameObject.AddComponent<Image>();
        background.color = BackgroundColor;
        background.raycastTarget = false;

        title = CreateText("Title", transform, new Vector2(0.04f, 1f - TitleHeight), new Vector2(0.96f, 0.99f), TextAlignmentOptions.MidlineLeft, 34f);
        title.fontStyle = FontStyles.Bold;

        emptyText = CreateText("Empty", transform, new Vector2(0.04f, 0.4f), new Vector2(0.96f, 0.6f), TextAlignmentOptions.Center, 28f);
        emptyText.text = "Empty";
        emptyText.color = UnfocusedTitleColor;

        float rowHeight = (1f - TitleHeight - BottomMargin) / VisibleRows;
        for (int i = 0; i < VisibleRows; i++)
        {
            float top = 1f - TitleHeight - i * rowHeight;
            rows.Add(CreateRow(i, new Vector2(0.03f, top - rowHeight), new Vector2(0.97f, top)));
        }
    }

    Row CreateRow(int index, Vector2 anchorMin, Vector2 anchorMax)
    {
        Row row = new Row();
        RectTransform rect = CreateRect($"Row {index}", transform, anchorMin, anchorMax);
        row.root = rect.gameObject;

        row.highlight = rect.gameObject.AddComponent<Image>();
        row.highlight.raycastTarget = false;

        RectTransform iconRect = CreateRect("Icon", rect, new Vector2(0.01f, 0.1f), new Vector2(0.13f, 0.9f));
        row.icon = iconRect.gameObject.AddComponent<Image>();
        row.icon.preserveAspect = true;
        row.icon.raycastTarget = false;

        row.name = CreateText("Name", rect, new Vector2(0.16f, 0f), new Vector2(0.78f, 1f), TextAlignmentOptions.MidlineLeft, 28f);
        row.quantity = CreateText("Quantity", rect, new Vector2(0.78f, 0f), new Vector2(0.97f, 1f), TextAlignmentOptions.MidlineRight, 28f);
        return row;
    }

    static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    static TextMeshProUGUI CreateText(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, TextAlignmentOptions alignment, float maxSize)
    {
        TextMeshProUGUI text = CreateRect(name, parent, anchorMin, anchorMax).gameObject.AddComponent<TextMeshProUGUI>();
        text.alignment = alignment;
        // Shrinks with the panel, so the list reads well at any resolution
        text.enableAutoSizing = true;
        text.fontSizeMin = 12f;
        text.fontSizeMax = maxSize;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }

    // ---------- State ----------

    // Redraws the list from the box contents, keeping the selection in range
    public void Refresh(IReadOnlyList<ItemBoxEntry> boxEntries)
    {
        entries = boxEntries;
        selected = IsEmpty ? 0 : Mathf.Clamp(selected, 0, entries.Count - 1);
        Redraw();
    }

    public void MoveSelection(int delta)
    {
        if (IsEmpty)
        {
            return;
        }
        selected = Mathf.Clamp(selected + delta, 0, entries.Count - 1);
        Redraw();
    }

    // Selects the line of this item, e.g. right after storing it
    public void Select(ItemData data)
    {
        if (IsEmpty)
        {
            return;
        }
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].data == data)
            {
                selected = i;
                break;
            }
        }
        Redraw();
    }

    // The focused panel shows a bright selection; the other one a faint one
    public void SetFocused(bool value)
    {
        focused = value;
        Redraw();
    }

    void Redraw()
    {
        int count = IsEmpty ? 0 : entries.Count;

        // Scrolls just enough to keep the selection visible
        if (selected < scroll)
        {
            scroll = selected;
        }
        else if (selected >= scroll + VisibleRows)
        {
            scroll = selected - VisibleRows + 1;
        }
        scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, count - VisibleRows));

        title.text = count > VisibleRows ? $"ITEM BOX  <size=70%>{selected + 1}/{count}</size>" : "ITEM BOX";
        title.color = focused ? FocusedTitleColor : UnfocusedTitleColor;
        emptyText.gameObject.SetActive(count == 0);

        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            int index = scroll + i;
            bool used = index < count;
            row.root.SetActive(used);
            if (!used)
            {
                continue;
            }
            ItemBoxEntry entry = entries[index];
            row.icon.sprite = entry.data.Icon;
            row.icon.enabled = entry.data.Icon != null;
            row.name.text = entry.data.ItemName;
            row.quantity.text = entry.quantity > 1 ? $"x{entry.quantity}" : string.Empty;

            bool isSelected = index == selected;
            row.highlight.color = isSelected ? (focused ? FocusedRowColor : UnfocusedRowColor) : Color.clear;
        }
    }
}
