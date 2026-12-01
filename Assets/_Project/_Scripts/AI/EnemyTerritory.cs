using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public enum TerritoryMode
{
    // Every room of the home room's zone (default)
    Zone,
    // Only the home room
    Room,
    // Every room of the zones in the list
    Zones
}

// Where an enemy is allowed to be. Built on the rooms and zones found by Bake Map
public class EnemyTerritory : MonoBehaviour
{
    [SerializeField] TerritoryMode mode = TerritoryMode.Zone;
    [Tooltip("Room the enemy returns to. Empty = the room it spawns in")]
    [SerializeField] Room homeRoom;
    [Tooltip("Zones mode only: zones the enemy can go into")]
    [SerializeField] List<Zone> zones = new();

    [Header("Exceptions (any mode)")]
    [Tooltip("Rooms allowed even when outside the mode's area")]
    [SerializeField] List<Room> extraRooms = new();
    [Tooltip("Rooms never allowed, even inside the mode's area. Wins over everything else")]
    [SerializeField] List<Room> blockedRooms = new();

    Room cachedHome;

    public TerritoryMode Mode => mode;
    public Zone HomeZone => HomeRoom != null ? HomeRoom.Zone : null;

    public Room HomeRoom
    {
        get
        {
            // The enemy can be moved while editing, so only cache in Play mode
            if (!Application.isPlaying || cachedHome == null)
            {
                cachedHome = FindHomeRoom();
            }
            return cachedHome;
        }
    }

    void Start()
    {
        // Resolves the home room before the enemy walks away from its spawn point
        Room home = HomeRoom;
        if (home == null)
        {
            Debug.LogWarning($"{name} has no home room: it spawned outside every room and no Home Room is set", this);
            return;
        }
        if (IsBlocked(home))
        {
            string reason = home.IsSafeRoom ? "a safe room" : "in Blocked Rooms";
            Debug.LogError($"{name}: home room '{home.name}' is {reason}", this);
        }
        else if (!Contains(home))
        {
            Debug.LogWarning($"{name}: home room '{home.name}' is outside its territory (its zone is not in the Zones list)", this);
        }
    }

    // Blocked Rooms of this enemy, plus every safe room (blocked for all enemies)
    public bool IsBlocked(Room room)
    {
        return room != null && (room.IsSafeRoom || blockedRooms.Contains(room));
    }

    // Room under the enemy right now (null when not on any room's floor)
    public Room RoomHere()
    {
        Map map = GetMap();
        return map != null ? map.GetRoomAt(transform.position) : null;
    }

    public bool Contains(Vector3 point)
    {
        Map map = GetMap();
        return map != null && Contains(map.GetRoomAt(point));
    }

    public bool Contains(Room room)
    {
        // Blocked wins over everything else, Extra Rooms included
        if (room == null || IsBlocked(room))
        {
            return false;
        }
        if (extraRooms.Contains(room))
        {
            return true;
        }

        switch (mode)
        {
            case TerritoryMode.Room:
                return room == HomeRoom;
            case TerritoryMode.Zones:
                return room.Zone != null && zones.Contains(room.Zone);
            default:
                return room.Zone != null && room.Zone == HomeZone;
        }
    }

    // True when the territory has rooms in more than one zone, so the enemy needs border passages
    public bool CrossesZones()
    {
        Map map = GetMap();
        if (map == null)
        {
            return false;
        }

        Zone first = null;
        foreach (Room room in map.Rooms)
        {
            if (room == null || room.Zone == null || !Contains(room))
            {
                continue;
            }
            if (first == null)
            {
                first = room.Zone;
            }
            else if (room.Zone != first)
            {
                return true;
            }
        }
        return false;
    }

    Room FindHomeRoom()
    {
        if (homeRoom != null)
        {
            return homeRoom;
        }
        Map map = GetMap();
        return map != null ? map.GetRoomAt(transform.position) : null;
    }

    static Map GetMap()
    {
        // Map.Instance only exists in Play mode
        return Map.Instance != null ? Map.Instance : FindFirstObjectByType<Map>();
    }

    // ========================================================
    // GIZMOS
    // ========================================================

#if UNITY_EDITOR
    // Selected enemy: home room marked (the Map paints the territory floor)
    void OnDrawGizmosSelected()
    {
        Room home = HomeRoom;
        if (home == null)
        {
            Handles.Label(transform.position + Vector3.up * 1.5f, "NO HOME\nnot on any room's floor", Map.LabelStyle(Color.red));
            return;
        }

        Vector3 homePoint = home.GetSeedPoint();
        Handles.color = Color.yellow;
        Handles.DrawWireDisc(homePoint, Vector3.up, 0.6f, 4f);
        Handles.DrawDottedLine(transform.position, homePoint, 4f);

        Handles.Label(homePoint + Vector3.up * 0.8f, $"HOME\n{home.name}", Map.LabelStyle(Color.yellow));
    }
#endif
}
