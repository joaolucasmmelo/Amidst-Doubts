using Unity.Properties;
using UnityEngine;
[CreateAssetMenu(fileName = "HealEffect", menuName = "Inventory/Effects/Heal")]
public class HealEffect : ItemEffect
{
    [SerializeField, Min(1)] int amount = 25;

    public override bool Apply(GameObject user)
    {
        IHealable healable = user.GetComponentInChildren<IHealable>();
        if (healable == null)
        {
            Debug.LogWarning($"{user.name} não tem nenhum componente que implemente IHealable.");
            return false;
        }

        return healable.TryHeal(amount);
    }
}
