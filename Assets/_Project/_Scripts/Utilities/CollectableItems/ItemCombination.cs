using System;
using UnityEngine;

// One recipe: combining the owner ItemData with 'with' produces 'result'. The order of the two items does not matter
[Serializable]
public class ItemCombination
{
    [SerializeField] ItemData with;
    [SerializeField] ItemData result;
    [SerializeField, Min(1)] int resultQuantity = 1;

    public ItemData With => with;
    public ItemData Result => result;
    public int ResultQuantity => resultQuantity;
}
