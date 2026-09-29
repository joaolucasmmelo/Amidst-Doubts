using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class ItemUI : MonoBehaviour
{
    [SerializeField] Image image;
    Item item;

    void Awake()
    {
        image = GetComponent<Image>();
    }

    public void SetItem(Item item)
    {
        this.item = item;
        image.sprite = item.icon;
        RectTransform rectTransform = GetComponent<RectTransform>();

        rectTransform.sizeDelta = new Vector2(item.width * 50 + (item.width - 1) * 2, item.height * 50 + (item.height - 1) * 2);
    }
    
}
