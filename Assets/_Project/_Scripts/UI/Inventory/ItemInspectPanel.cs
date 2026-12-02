using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System;
using Unity.VisualScripting;
using System.ComponentModel.Design.Serialization;

public class ItemInspectPanel : MonoBehaviour
{
    [SerializeField] Image iconImage;
    [SerializeField] TextMeshProUGUI nameText;
    [SerializeField] TextMeshProUGUI descriptionText;
    [SerializeField] ItemInspector inspector;
    [SerializeField] RawImage modelView;
    
    public void Show(ItemData data)
    {
        bool has3D = inspector.Show(data);
        modelView.gameObject.SetActive(has3D);
        iconImage.gameObject.SetActive(!has3D);
        iconImage.sprite = data.Icon;
        nameText.text = data.ItemName;
        descriptionText.text = data.Description;
        ItemTextFit.Apply(nameText, descriptionText);
        gameObject.SetActive(true);
    }
    public void Hide()
    {
        inspector.Hide();
        gameObject.SetActive(false);
    }
    // Shared with the pickup screen, which shows the same turning model
    public ItemInspector Inspector => inspector;
    public Texture ModelTexture => modelView != null ? modelView.texture : null;

    public void Rotate(Vector2 delta)
    {
        inspector.Rotate(delta);
    }
}
