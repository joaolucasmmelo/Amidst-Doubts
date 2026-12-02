using UnityEngine;

public enum ItemAction
{
    Move,
    Use,
    Equip,
    Unequip,
    Inspect,
    Combine,
    Discard,
    // Only offered while the inventory is opened from an item box
    Store
}
