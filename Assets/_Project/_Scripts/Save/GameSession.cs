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

    // Whole lives (see PlayerHealth)
    public bool hasLives;
    public int lives;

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

    // The item box shared by every safe room. Always live (no scene owns it), so nothing has to
    // write it back when a scene unloads
    public static ItemBoxContents ItemBox { get; } = new ItemBoxContents();

    static readonly Dictionary<string, List<DroppedItemSave>> droppedItems = new Dictionary<string, List<DroppedItemSave>>();

    static bool clearOnNextLoad;

    // Keyed by UniqueId.KeyOf ("SceneName/id") of objects placed in the scenes
    static readonly HashSet<string> collectedItems = new HashSet<string>();
    // Units left in a world stack the player only took part of
    static readonly Dictionary<string, int> remainingQuantities = new Dictionary<string, int>();
    // Which requirements of each puzzle were already fulfilled (all true = solved)
    static readonly Dictionary<string, bool[]> puzzleProgress = new Dictionary<string, bool[]>();
    // Enemies placed in the scenes: killed ones never come back, living ones keep wounds and position
    static readonly HashSet<string> deadEnemies = new HashSet<string>();
    static readonly Dictionary<string, SavedEnemy> enemyStates = new Dictionary<string, SavedEnemy>();

    // Fresh state on every play session, also with domain reload disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        Clear();
        clearOnNextLoad = false;
        startingFresh = false;
        loadingSave = false;
        pendingPlacement = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Play time = what a loaded save had + game time since then. Time.time is scaled,
    // so paused time (menus, inventory) doesn't count, and it keeps running across scene loads
    static float playTimeBase;
    static float playTimeStart;
    public static float PlayTime => playTimeBase + Time.time - playTimeStart;

    // True from the moment a save is loaded until its scene has loaded: the scene being left
    // must not write its state over the one just read from the file
    static bool loadingSave;
    // Where to put the player once the loaded scene is ready
    static SaveFile pendingPlacement;
    // True from a new game / retry from the start until the next scene has loaded: the session was already
    // wiped, and the scene being left must not write its state back into it
    static bool startingFresh;

    // Forgets everything, e.g. when starting a new game
    public static void Clear()
    {
        playTimeBase = 0f;
        playTimeStart = Time.time;
        Player = new PlayerSave();
        ItemBox.Clear();
        droppedItems.Clear();
        collectedItems.Clear();
        remainingQuantities.Clear();
        puzzleProgress.Clear();
        deadEnemies.Clear();
        enemyStates.Clear();
    }

    // ---------- World items placed in the scenes ----------

    public static bool IsItemCollected(string key)
    {
        return key != null && collectedItems.Contains(key);
    }

    public static void MarkItemCollected(string key)
    {
        if (key == null)
        {
            return;
        }
        collectedItems.Add(key);
        remainingQuantities.Remove(key);
    }

    public static bool TryGetRemainingQuantity(string key, out int quantity)
    {
        quantity = 0;
        return key != null && remainingQuantities.TryGetValue(key, out quantity);
    }

    public static void SetRemainingQuantity(string key, int quantity)
    {
        if (key != null)
        {
            remainingQuantities[key] = quantity;
        }
    }

    // ---------- Puzzles ----------

    // Copies, so the puzzle and the session never share the same array
    public static bool TryGetPuzzleProgress(string key, out bool[] fulfilled)
    {
        fulfilled = null;
        if (key == null || !puzzleProgress.TryGetValue(key, out bool[] saved))
        {
            return false;
        }
        fulfilled = (bool[])saved.Clone();
        return true;
    }

    public static void SetPuzzleProgress(string key, bool[] fulfilled)
    {
        if (key != null)
        {
            puzzleProgress[key] = (bool[])fulfilled.Clone();
        }
    }

    // ---------- Enemies ----------

    public static bool IsEnemyDead(string key)
    {
        return key != null && deadEnemies.Contains(key);
    }

    // Called the moment it dies, so it stays dead even if the scene is left right after
    public static void MarkEnemyDead(string key)
    {
        if (key == null)
        {
            return;
        }
        deadEnemies.Add(key);
        enemyStates.Remove(key);
    }

    public static bool TryGetEnemyState(string key, out SavedEnemy state)
    {
        state = null;
        return key != null && enemyStates.TryGetValue(key, out state);
    }

    public static void SetEnemyState(SavedEnemy state)
    {
        if (state != null && state.key != null)
        {
            enemyStates[state.key] = state;
        }
    }

    // Starts fresh in the next scene (new game, retry after game over). The session is wiped right away, because
    // the next scene reads it in Awake (enemies, items, puzzles), before sceneLoaded runs. Until that scene has
    // loaded, the scene being left doesn't write its state back (enemy positions, dropped items, inventory, lives).
    // It's wiped once more on load, so nothing written in between (while the screen fades) survives either
    public static void ClearOnNextLoad()
    {
        Clear();
        clearOnNextLoad = true;
        startingFresh = true;
    }

    // True inside OnDestroy when the object is going away because its scene is unloading,
    // and not because it was destroyed during play (e.g. an item being picked up)
    public static bool IsSceneUnloading(GameObject gameObject)
    {
        return !gameObject.scene.isLoaded;
    }

    // Used by the systems that write their state in OnDestroy: true when leaving the scene normally,
    // false while a save is being loaded (the file already has the state to use)
    public static bool SavesOnUnload(GameObject gameObject)
    {
        return !DiscardsLeavingScene && IsSceneUnloading(gameObject);
    }

    // True while a save is being loaded or a fresh start is pending: the state of the scene being left is thrown
    // away (the save file, or nothing at all, takes its place)
    public static bool DiscardsLeavingScene => loadingSave || startingFresh;

    // ---------- Save file conversion ----------

    // Everything the session knows, as plain data. The live scene is added on top by SaveSystem
    public static SaveFile ToSaveFile(string sceneName)
    {
        SaveFile file = new SaveFile
        {
            sceneName = sceneName,
            savedAt = DateTime.Now.ToString("o"),
            playTime = PlayTime
        };

        SavedPlayer player = file.player;
        player.hasInventory = Player.hasInventory;
        player.equippedIndex = -1;
        for (int i = 0; i < Player.items.Count; i++)
        {
            SavedItem item = Player.items[i];
            if (item.data == null || string.IsNullOrEmpty(item.data.Id))
            {
                continue;
            }
            if (i == Player.equippedIndex)
            {
                player.equippedIndex = player.items.Count;
            }
            player.items.Add(new SavedItemEntry { itemId = item.data.Id, quantity = item.quantity, x = item.x, y = item.y, rotated = item.rotated });
        }
        player.hasLives = Player.hasLives;
        player.lives = Player.lives;
        player.hasMagazine = Player.hasMagazine;
        player.magazineAmmo = Player.magazineAmmo;

        foreach (ItemBoxEntry entry in ItemBox.Entries)
        {
            if (entry.data != null && !string.IsNullOrEmpty(entry.data.Id))
            {
                file.itemBox.Add(new SavedBoxEntry { itemId = entry.data.Id, quantity = entry.quantity });
            }
        }

        foreach (KeyValuePair<string, List<DroppedItemSave>> scene in droppedItems)
        {
            foreach (DroppedItemSave drop in scene.Value)
            {
                AddDrop(file, scene.Key, drop);
            }
        }
        file.collectedItems.AddRange(collectedItems);
        foreach (KeyValuePair<string, int> entry in remainingQuantities)
        {
            file.remainingQuantities.Add(new SavedQuantity { key = entry.Key, quantity = entry.Value });
        }
        foreach (KeyValuePair<string, bool[]> entry in puzzleProgress)
        {
            file.puzzles.Add(new SavedPuzzle { key = entry.Key, fulfilled = (bool[])entry.Value.Clone() });
        }
        file.deadEnemies.AddRange(deadEnemies);
        // Enemies of the live scene are written over these by SaveSystem
        file.enemies.AddRange(enemyStates.Values);
        return file;
    }

    public static void AddDrop(SaveFile file, string sceneName, DroppedItemSave drop)
    {
        if (drop.data == null || string.IsNullOrEmpty(drop.data.Id))
        {
            return;
        }
        file.droppedItems.Add(new SavedDrop
        {
            sceneName = sceneName,
            itemId = drop.data.Id,
            quantity = drop.quantity,
            position = drop.position,
            rotation = drop.rotation
        });
    }

    // Replaces the whole session with the file's content. The scene is loaded by SaveSystem right after
    public static void ApplySaveFile(SaveFile file)
    {
        Clear();
        // A pending new game/retry reset would wipe the save being loaded
        clearOnNextLoad = false;
        startingFresh = false;
        playTimeBase = file.playTime;
        ItemDatabase database = ItemDatabase.Instance;

        SavedPlayer player = file.player;
        Player.hasInventory = player.hasInventory;
        for (int i = 0; i < player.items.Count; i++)
        {
            SavedItemEntry entry = player.items[i];
            ItemData data = Lookup(database, entry.itemId);
            if (data == null)
            {
                continue;
            }
            if (i == player.equippedIndex)
            {
                Player.equippedIndex = Player.items.Count;
            }
            Player.items.Add(new SavedItem { data = data, quantity = entry.quantity, x = entry.x, y = entry.y, rotated = entry.rotated });
        }
        Player.hasLives = player.hasLives;
        Player.lives = player.lives;
        Player.hasMagazine = player.hasMagazine;
        Player.magazineAmmo = player.magazineAmmo;

        // Files saved before the item box existed have no list: the box just starts empty
        if (file.itemBox != null)
        {
            foreach (SavedBoxEntry entry in file.itemBox)
            {
                ItemData data = Lookup(database, entry.itemId);
                if (data != null)
                {
                    ItemBox.Add(data, entry.quantity);
                }
            }
        }

        foreach (SavedDrop drop in file.droppedItems)
        {
            ItemData data = Lookup(database, drop.itemId);
            if (data != null)
            {
                // The prefab is found again from the item (see OnSceneLoaded)
                RecordDrop(drop.sceneName, new DroppedItemSave { data = data, quantity = drop.quantity, position = drop.position, rotation = drop.rotation });
            }
        }
        foreach (string key in file.collectedItems)
        {
            collectedItems.Add(key);
        }
        foreach (SavedQuantity entry in file.remainingQuantities)
        {
            remainingQuantities[entry.key] = entry.quantity;
        }
        foreach (SavedPuzzle entry in file.puzzles)
        {
            if (entry.fulfilled != null)
            {
                puzzleProgress[entry.key] = (bool[])entry.fulfilled.Clone();
            }
        }
        // Null in files saved before enemies were saved: every enemy starts fresh
        if (file.deadEnemies != null)
        {
            foreach (string key in file.deadEnemies)
            {
                deadEnemies.Add(key);
            }
        }
        if (file.enemies != null)
        {
            foreach (SavedEnemy enemy in file.enemies)
            {
                SetEnemyState(enemy);
            }
        }

        loadingSave = true;
        pendingPlacement = file;
    }

    static ItemData Lookup(ItemDatabase database, string id)
    {
        ItemData data = database != null ? database.Find(id) : null;
        if (data == null)
        {
            Debug.LogWarning($"Save file: no item with id '{id}' (deleted, or the ItemDatabase is outdated). It was skipped.");
        }
        return data;
    }

    // Puts the player where the save was made, before their Start runs
    static void PlacePlayer(SaveFile file)
    {
        PlayerController player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogWarning($"Loaded save: no player in scene '{file.sceneName}'.");
            return;
        }
        // A CharacterController overrides a position set while it is enabled
        CharacterController body = player.GetComponent<CharacterController>();
        bool wasEnabled = body != null && body.enabled;
        if (body != null)
        {
            body.enabled = false;
        }
        player.transform.position = file.playerPosition;
        if (body != null)
        {
            body.enabled = wasEnabled;
        }

        PlayerCamera view = player.GetComponentInChildren<PlayerCamera>();
        if (view == null)
        {
            view = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
        }
        if (view != null)
        {
            view.SetView(file.cameraYaw, file.cameraPitch);
        }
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

    // Runs after the scene's Awake and before its Start. Finishes a save being loaded (the old scene is
    // gone by now) and respawns the items discarded in this scene, which save themselves again on unload
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Runs after the old scene saved itself and before Start, where every system reads its state back
        if (clearOnNextLoad)
        {
            clearOnNextLoad = false;
            Clear();
        }
        startingFresh = false;
        loadingSave = false;
        if (pendingPlacement != null)
        {
            SaveFile file = pendingPlacement;
            pendingPlacement = null;
            PlacePlayer(file);
        }

        if (!droppedItems.TryGetValue(scene.name, out List<DroppedItemSave> list))
        {
            return;
        }
        droppedItems.Remove(scene.name);

        ItemDropper dropper = UnityEngine.Object.FindFirstObjectByType<ItemDropper>();
        foreach (DroppedItemSave drop in list)
        {
            if (drop.data == null)
            {
                continue;
            }
            // Items from a save file have no prefab: same choice the ItemDropper makes when discarding
            GameObject prefab = drop.prefab != null ? drop.prefab
                : drop.data.WorldPrefab != null ? drop.data.WorldPrefab
                : dropper != null ? dropper.DefaultWorldPrefab : null;
            GameObject worldObject = ItemDropper.CreateWorldItem(new Item(drop.data, drop.quantity), prefab, drop.position, drop.rotation);
            SceneManager.MoveGameObjectToScene(worldObject, scene);
        }
    }
}
