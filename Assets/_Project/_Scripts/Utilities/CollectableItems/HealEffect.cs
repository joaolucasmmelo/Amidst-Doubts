using UnityEngine;

// Gives the user lives back (PlayerHealth works in whole lives): a fixed amount, or all of them
[CreateAssetMenu(fileName = "HealEffect", menuName = "Inventory/Effects/Heal")]
public class HealEffect : ItemEffect
{
    [Tooltip("Restores all missing lives and ignores Amount")]
    [SerializeField] bool healToFull;
    [Tooltip("Lives restored")]
    [SerializeField, Min(1)] int amount = 1;

    public override bool CanApply(GameObject user)
    {
        IHealable healable = Find(user);
        return healable != null && healable.CanHeal;
    }

    // The user may be the player root or one of its children
    static IHealable Find(GameObject user)
    {
        IHealable healable = user.GetComponentInChildren<IHealable>();
        return healable ?? user.GetComponentInParent<IHealable>();
    }

    public override bool Apply(GameObject user)
    {
        IHealable healable = Find(user);
        if (healable == null)
        {
            Debug.LogWarning($"{user.name} não tem nenhum componente que implemente IHealable.");
            return false;
        }

        // Infinity is clamped to the max health by the receiver
        bool healed = healable.TryHeal(healToFull ? float.PositiveInfinity : amount);
        // A sigh of relief. Drinking the serum sighs after the pouring instead (InventoryUI)
        if (healed && !DrinkAnimation.IsPlaying)
        {
            SoundBank.Play(Sounds.PlayerHeal, user.transform.position, 0.9f, 0f, 0.2f);
        }
        return healed;
    }
}
