using System;
using System.Xml;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;

public class ItemInfoPanel : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI nameText;
    [SerializeField] TextMeshProUGUI descriptionText;

    // Sets the item information in the UI panel based on the provided Item object
    public void SetItem(ItemData data)
    {
        nameText.text = data != null ? data.ItemName : string.Empty;
        descriptionText.text = data != null ? data.Description : string.Empty;
        ItemTextFit.Apply(nameText, descriptionText);
    }
}
