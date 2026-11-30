using System;
using System.Collections.Generic;
using UnityEngine;

// What goes into a save file (JSON, written with JsonUtility).
// Only plain data: assets are referenced by id (ItemData.Id) and dictionaries are stored as lists,
// because JsonUtility can't write either of them
[Serializable]
public class SaveFile
{
    // Raised when the format changes, so old files can be converted or refused
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;

    // Shown in the slot list
    public string sceneName;
    // ISO 8601 ("o" format), in local time
    public string savedAt;
    // Seconds of play (paused time doesn't count)
    public float playTime;

    // Where the player was and where they were looking
    public Vector3 playerPosition;
    public float cameraYaw;
    public float cameraPitch;

    public SavedPlayer player = new SavedPlayer();
    // Contents of the item box shared by the safe rooms
    public List<SavedBoxEntry> itemBox = new List<SavedBoxEntry>();
    public List<SavedDrop> droppedItems = new List<SavedDrop>();
    public List<string> collectedItems = new List<string>();
    public List<SavedQuantity> remainingQuantities = new List<SavedQuantity>();
    public List<SavedPuzzle> puzzles = new List<SavedPuzzle>();

    public DateTime SavedAtTime => DateTime.TryParse(savedAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime time) ? time : DateTime.MinValue;

    // Replaces the entry for this key (the live scene overrides what the session had)
    public void SetRemainingQuantity(string key, int quantity)
    {
        remainingQuantities.RemoveAll(entry => entry.key == key);
        remainingQuantities.Add(new SavedQuantity { key = key, quantity = quantity });
    }
}

[Serializable]
public class SavedPlayer
{
    public bool hasInventory;
    public List<SavedItemEntry> items = new List<SavedItemEntry>();
    public int equippedIndex = -1;

    public bool hasHealth;
    public float health;

    public bool hasMagazine;
    public int magazineAmmo;
}

[Serializable]
public class SavedItemEntry
{
    public string itemId;
    public int quantity;
    public int x;
    public int y;
    public bool rotated;
}

[Serializable]
public class SavedBoxEntry
{
    public string itemId;
    public int quantity;
}

[Serializable]
public class SavedDrop
{
    public string sceneName;
    public string itemId;
    public int quantity;
    public Vector3 position;
    public Quaternion rotation;
}

[Serializable]
public class SavedQuantity
{
    public string key;
    public int quantity;
}

[Serializable]
public class SavedPuzzle
{
    public string key;
    public bool[] fulfilled;
}

// Summary of a slot for the slot list, without loading the game
public class SaveSlotInfo
{
    public int slot;
    public bool exists;
    // The file exists but couldn't be read (corrupted or from a newer version)
    public bool unreadable;
    public string sceneName;
    public DateTime savedAt;
    public float playTime;
}
