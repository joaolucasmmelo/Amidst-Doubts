using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Save files on disk: one JSON file per slot in <persistentDataPath>/saves.
// Saving = the session plus the live state of the current scene; loading = the file becomes the session,
// then the saved scene is loaded and every system restores itself from the session as usual
public static class SaveSystem
{
    public const int SlotCount = 5;

    static string Folder => Path.Combine(Application.persistentDataPath, "saves");

    // Slots are numbered from 0 in code and shown from 1
    static string PathFor(int slot) => Path.Combine(Folder, $"slot_{slot + 1}.json");

    // ---------- Save ----------

    // Slot of the last save made or loaded in this game (-1: none yet). "Try Again" goes back to it
    public static int LastSlot { get; private set; } = -1;

    // A new game forgets it: dying then starts over from the beginning
    public static void ForgetLastSlot()
    {
        LastSlot = -1;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetLastSlot()
    {
        LastSlot = -1;
    }

    public static bool Save(int slot, out string error)
    {
        error = null;
        Scene scene = SceneManager.GetActiveScene();

        // The player's state only reaches the session when a scene unloads: written now instead
        PlayerSave player = GameSession.Player;
        Inventory inventory = UnityEngine.Object.FindFirstObjectByType<Inventory>();
        if (inventory != null)
        {
            inventory.WriteTo(player);
        }
        PlayerHealth health = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
        if (health != null)
        {
            health.WriteTo(player);
        }
        PlayerShooting shooting = UnityEngine.Object.FindFirstObjectByType<PlayerShooting>();
        if (shooting != null)
        {
            shooting.WriteTo(player);
        }

        SaveFile file = GameSession.ToSaveFile(scene.name);

        // Items of this scene: discarded ones on the floor and stacks taken only in part
        foreach (TestItem item in UnityEngine.Object.FindObjectsByType<TestItem>(FindObjectsSortMode.None))
        {
            item.WriteLiveState(file);
        }
        // Enemies of this scene: wounds and position right now (killed ones are already in the session)
        foreach (EnemyBrain enemy in UnityEngine.Object.FindObjectsByType<EnemyBrain>(FindObjectsSortMode.None))
        {
            enemy.WriteLiveState(file);
        }
        foreach (BossBrain boss in UnityEngine.Object.FindObjectsByType<BossBrain>(FindObjectsSortMode.None))
        {
            boss.WriteLiveState(file);
        }

        PlayerController controller = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
        if (controller != null)
        {
            file.playerPosition = controller.transform.position;
        }
        PlayerCamera view = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
        if (view != null)
        {
            file.cameraYaw = view.Yaw;
            file.cameraPitch = view.Pitch;
        }

        try
        {
            Directory.CreateDirectory(Folder);
            string path = PathFor(slot);
            // Written to a temporary file first: if the game closes mid-write, the old save is intact
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(file, true));
            if (File.Exists(path))
            {
                File.Replace(temp, path, null);
            }
            else
            {
                File.Move(temp, path);
            }
            Debug.Log($"Game saved to {path}");
            LastSlot = slot;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            Debug.LogError($"Couldn't save to slot {slot + 1}: {exception}");
            return false;
        }
    }

    // ---------- Load ----------

    // Replaces the session with the slot's content and loads its scene. False if it can't be loaded
    public static bool Load(int slot, out string error)
    {
        SaveFile file = Read(slot, out error);
        if (file == null)
        {
            return false;
        }
        if (!Application.CanStreamedLevelBeLoaded(file.sceneName))
        {
            error = Loc.F("Scene '{0}' is not in the build scene list.", file.sceneName);
            Debug.LogError($"Couldn't load slot {slot + 1}: {error}");
            return false;
        }

        GameSession.ApplySaveFile(file);
        LastSlot = slot;
        // Menus froze the game; the loaded scene starts running
        Time.timeScale = 1f;
        SceneManager.LoadScene(file.sceneName);
        return true;
    }

    // ---------- Delete ----------

    // Removes the slot's file, freeing the slot. Damaged files can be deleted too
    public static bool Delete(int slot, out string error)
    {
        error = null;
        string path = PathFor(slot);
        try
        {
            if (!File.Exists(path))
            {
                error = "This slot is empty.";
                return false;
            }
            File.Delete(path);
            // Leftover of a save interrupted mid-write, if any
            string temp = path + ".tmp";
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
            Debug.Log($"Deleted save {path}");
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            Debug.LogError($"Couldn't delete slot {slot + 1}: {exception}");
            return false;
        }
    }

    // ---------- Slots ----------

    public static SaveSlotInfo GetSlotInfo(int slot)
    {
        SaveSlotInfo info = new SaveSlotInfo { slot = slot, exists = File.Exists(PathFor(slot)) };
        if (!info.exists)
        {
            return info;
        }
        SaveFile file = Read(slot, out _);
        if (file == null)
        {
            info.unreadable = true;
            return info;
        }
        info.sceneName = file.sceneName;
        info.savedAt = file.SavedAtTime;
        info.playTime = file.playTime;
        return info;
    }

    static SaveFile Read(int slot, out string error)
    {
        error = null;
        string path = PathFor(slot);
        if (!File.Exists(path))
        {
            error = "This slot is empty.";
            return null;
        }
        try
        {
            SaveFile file = JsonUtility.FromJson<SaveFile>(File.ReadAllText(path));
            if (file == null || string.IsNullOrEmpty(file.sceneName))
            {
                error = "The save file is damaged.";
                return null;
            }
            if (file.version > SaveFile.CurrentVersion)
            {
                error = "This save was made by a newer version of the game.";
                return null;
            }
            return file;
        }
        catch (Exception exception)
        {
            error = "The save file is damaged.";
            Debug.LogError($"Couldn't read slot {slot + 1}: {exception}");
            return null;
        }
    }
}
