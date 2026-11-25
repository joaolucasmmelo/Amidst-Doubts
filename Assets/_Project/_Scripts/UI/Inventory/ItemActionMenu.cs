using UnityEngine;
using System.Collections.Generic;
using TMPro;
using Unity.VisualScripting;

public class ItemActionMenu : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI[] rows;
    [SerializeField] Color normalColor = Color.white;
    [SerializeField] Color selectedColor = Color.yellow;

    readonly List<ItemAction> actions = new List<ItemAction>();
    int selectedIndex;

    public ItemAction Selected => actions[selectedIndex];
    public void Open(IReadOnlyList<ItemAction> available)
    {
        actions.Clear();
        actions.AddRange(available);
        if (actions.Count > rows.Length)
        {
            Debug.LogWarning($"ItemActionMenu has {rows.Length} rows but {actions.Count} actions; add more rows to show them all.");
            actions.RemoveRange(rows.Length, actions.Count - rows.Length);
        }
        selectedIndex = 0;
        for(int i = 0; i < rows.Length; i++)
        {
            bool used = i < actions.Count;
            rows[i].gameObject.SetActive(used);
            if (used)
            {
                rows[i].text = GetLabel(actions[i]);
            }
            RefreshColors();
            gameObject.SetActive(true);
        }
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
            case ItemAction.Move: return "Move";
            case ItemAction.Use: return "Use";
            case ItemAction.Equip: return "Equip";
            case ItemAction.Inspect: return "Inspect";
            case ItemAction.Unequip: return "Unequip";
            case ItemAction.Combine: return "Combine";
            default: return action.ToString();
        }
    }
}
