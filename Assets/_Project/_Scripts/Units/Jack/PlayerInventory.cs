using UnityEngine;
using System.Collections.Generic;

public class PlayerInventory : MonoBehaviour
{
    public Grid grid;
    public List<Item> items = new List<Item>();
    void Start()
    {
        grid = new Grid(6, 5, 1f, Vector3.zero);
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
                    return true;
                }
            }
        }
        return false;
    }
}
