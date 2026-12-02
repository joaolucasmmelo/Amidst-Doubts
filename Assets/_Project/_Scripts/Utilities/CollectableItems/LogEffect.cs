using UnityEngine;

[CreateAssetMenu(fileName = "LogEffect", menuName = "Inventory/Effects/Log (test)")]
public class LogEffect : ItemEffect
{
    public override bool Apply(GameObject user)
    {
        Debug.Log($"Item usado por {user.name}.");
        return true; // sempre consome
    }
}
