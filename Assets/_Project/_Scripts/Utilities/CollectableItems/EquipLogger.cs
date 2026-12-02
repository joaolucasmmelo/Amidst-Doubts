using UnityEngine;

public class EquipLogger : MonoBehaviour
{
    [SerializeField] Inventory inventory;

    void OnEnable()
    {
        inventory.EquippedChanged += OnEquippedChanged;
    }

    void OnDisable()
    {
        inventory.EquippedChanged -= OnEquippedChanged;
    }

    void OnEquippedChanged(Item equipped)
    {
        Debug.Log(equipped == null ? "Nada equipado." : $"Equipado: {equipped.ItemData.ItemName}");
    }
}
