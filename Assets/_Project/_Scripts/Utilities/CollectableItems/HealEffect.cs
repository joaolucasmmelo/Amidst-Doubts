using UnityEngine;

// Gives the user lives back (PlayerHealth works in whole lives): a fixed amount, or all of them
[CreateAssetMenu(fileName = "HealEffect", menuName = "Inventory/Effects/Heal")]
public class HealEffect : ItemEffect
{
    [Tooltip("Restores all missing lives and ignores Amount")]
    [SerializeField] bool healToFull;
    [Tooltip("Lives restored")]
    [SerializeField, Min(1)] int amount = 1;

    public override bool Apply(GameObject user)
    {
        // The user may be the player root or one of its children
        IHealable healable = user.GetComponentInChildren<IHealable>();
        if (healable == null)
        {
            healable = user.GetComponentInParent<IHealable>();
        }
        if (healable == null)
        {
            Debug.LogWarning($"{user.name} não tem nenhum componente que implemente IHealable.");
            return false;
        }

        // Infinity is clamped to the max health by the receiver
        return healable.TryHeal(healToFull ? float.PositiveInfinity : amount);
    }
}
