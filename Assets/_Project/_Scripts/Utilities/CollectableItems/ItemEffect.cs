using UnityEngine;

// Base of every "Use" effect. Each effect is an asset, so items share and tweak effects in the Inspector
public abstract class ItemEffect : ScriptableObject
{
    [Header("Feedback")]
    [Tooltip("Shown in the inventory when the effect is applied. Leave empty for no message")]
    [SerializeField] string successMessage;
    [Tooltip("Shown in the inventory when the effect can't be applied (the item is not consumed)")]
    [SerializeField] string failMessage = "You can't use that now.";

    public string SuccessMessage => Loc.T(successMessage);
    public string FailMessage => Loc.T(failMessage);

    // Returns true if the effect was applied, which consumes one unit of the item
    public abstract bool Apply(GameObject user);

    // Whether Apply would succeed right now, checked before an item's use animation starts
    public virtual bool CanApply(GameObject user) => true;
}
