using UnityEngine;
using System.Collections.Generic;

public class PlayerInventory : MonoBehaviour
{
    public Grid grid;
    public List<Item> items = new List<Item>();

    public GameObject cellPrefab;
    public Transform inventoryPanel;
    public GameObject itemUIPrefab;
    public Transform gridContainer;

    public Transform itemContainer;
    void Start()
    {
        grid = new Grid(6, 5, 1f, Vector3.zero);

        for(int y = 0; y < 6; y++)
        {
            for (int x = 0; x < 5; x++)
            {
                Instantiate(cellPrefab, gridContainer);
                
            }
        }
    }

    
    void Update()
    {
        
    }

    public bool AddItem(Item item)
    {
        for (int x = 0; x < 6; x++)
        {
            for (int y = 0; y < 5; y++)
            {
                if (grid.CanPlaceItem(x, y, item.width, item.height))
                {
                    grid.PlaceItem(x, y, item);
                    items.Add(item);

                    item.gridX = x;
                    item.gridY = y;

                    Transform cell = GetCell(item.gridX, item.gridY);

                    GameObject itemUIObject = Instantiate(itemUIPrefab, itemContainer);
                    RectTransform rectTransform = itemUIObject.GetComponent<RectTransform>();

                    rectTransform.anchoredPosition = new Vector2(
                        item.gridX * 52,
                        -item.gridY * 52
                    );
                    ItemUI itemUI = itemUIObject.GetComponent<ItemUI>();
                    itemUI.SetItem(item);
                    
                    return true;
                }
            }
        }
        return false;
    }
    Transform GetCell(int x, int y)
    {
        int index = y * 6 + x;

        return gridContainer.GetChild(index);
    }
}
