using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// One item of the inventory, as it was when the scene was left
[Serializable]
public class SavedItem
{
    public ItemData data;
    public int quantity;
    public int x;
    public int y;
    public bool rotated;
}

// Everything the player carries from one scene to the next
[Serializable]
public class PlayerSave
{
    public bool hasInventory;
    public List<SavedItem> items = new List<SavedItem>();
    // Index in 'items' of the equipped item, -1 for none
    public int equippedIndex = -1;

    public bool hasHealth;
    public float health;

    public bool hasMagazine;
    public int magazineAmmo;
}

// An item discarded in a scene, so it is still on the floor when the player comes back
[Serializable]
public class DroppedItemSave
{
    public ItemData data;
    public int quantity;
    // Prefab it was spawned from (null = the fallback cube)
    public GameObject prefab;
    public Vector3 position;
    public Quaternion rotation;
}

// State kept in memory while the game runs, so it survives scene changes.
// Each system writes its part when its scene unloads and reads it back when the next scene starts
public static class GameSession
{
    public static PlayerSave Player { get; private set; } = new PlayerSave();

    static readonly Dictionary<string, List<DroppedItemSave>> droppedItems = new Dictionary<string, List<DroppedItemSave>>();

    // Fresh state on every play session, also with domain reload disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        Clear();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Forgets everything, e.g. when starting a new game
    public static void Clear()
    {
        Player = new PlayerSave();
        droppedItems.Clear();
    }

    // True inside OnDestroy when the object is going away because its scene is unloading,
    // and not because it was destroyed during play (e.g. an item being picked up)
    public static bool IsSceneUnloading(GameObject gameObject)
    {
        return !gameObject.scene.isLoaded;
    }

    // ---------- Dropped items ----------

    public static void RecordDrop(string sceneName, DroppedItemSave drop)
    {
        if (!droppedItems.TryGetValue(sceneName, out List<DroppedItemSave> list))
        {
            list = new List<DroppedItemSave>();
            droppedItems[sceneName] = list;
        }
        list.Add(drop);
    }

    // Respawns the items discarded in this scene. They save themselves again when the scene unloads
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!droppedItems.TryGetValue(scene.name, out List<DroppedItemSave> list))
        {
            return;
        }
        droppedItems.Remove(scene.name);

        foreach (DroppedItemSave drop in list)
        {
            if (drop.data == null)
            {
                continue;
            }
            GameObject worldObject = ItemDropper.CreateWorldItem(new Item(drop.data, drop.quantity), drop.prefab, drop.position, drop.rotation);
            SceneManager.MoveGameObjectToScene(worldObject, scene);
        }
    }
}
