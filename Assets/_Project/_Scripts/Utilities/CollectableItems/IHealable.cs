using UnityEngine;

// Anything that can recover health. Returns false when nothing was healed (full health or dead),
// so the item is not consumed
public interface IHealable
{
    bool TryHeal(float amount);
}
