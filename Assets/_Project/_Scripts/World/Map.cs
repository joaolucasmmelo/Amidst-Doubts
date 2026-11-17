using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Two rooms joined by a passage. Filled by the map bake
[Serializable]
public class RoomConnection
{
    public Passage passage;
    // Room on the passage's SideA / SideB
    public Room roomA;
    public Room roomB;

    public bool IsBorder => roomA != null && roomB != null && roomA.Zone != roomB.Zone;

    public Room GetOtherRoom(Room room)
    {
        return room == roomA ? roomB : roomA;
    }
}

// Root of the level (goes on the object with the NavMeshSurface). Holds what Bake Map found:
// which floor belongs to which room (lookup grid) and how rooms connect (room graph)
public class Map : MonoBehaviour
{
    // A floor cell counts for positions from slightly below it up to about a head above it
    const float MinHeightAboveFloor = -0.5f;
    const float MaxHeightAboveFloor = 2.5f;
    // Cells searched around a position, so spots near walls (where the NavMesh doesn't reach) still find their room
    const int SearchRadius = 2;
    // NavMesh area given to the links of passages between zones (set by Bake Map)
    public const string ZoneBorderArea = "ZoneBorder";

    [Tooltip("Size of the lookup grid cells. Smaller is more precise, bigger is lighter")]
    [SerializeField] float cellSize = 0.5f;
    [SerializeField] bool showRooms = true;

    [SerializeField, HideInInspector] RoomMapData data;
    [SerializeField, HideInInspector] List<Room> rooms = new();
    [SerializeField, HideInInspector] List<RoomConnection> connections = new();

    Dictionary<long, List<RoomCell>> lookup;

    public static Map Instance { get; private set; }
    public float CellSize => cellSize;
    public RoomMapData Data => data;
    public IReadOnlyList<Room> Rooms => rooms;
    public IReadOnlyList<RoomConnection> Connections => connections;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError($"Two Map components in the scene ('{Instance.name}' and '{name}'). Only one is used: keep a single Map", this);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // Returns the room at a position, or null when it is not in any room (passages, outside the map)
    public Room GetRoomAt(Vector3 position)
    {
        if (data == null)
        {
            return null;
        }
        if (lookup == null)
        {
            BuildLookup();
        }

        // Inside a passage the passage decides: the room is the one on the side of its middle line
        foreach (RoomConnection connection in connections)
        {
            if (connection.passage != null && connection.passage.TryGetSide(position, out bool onSideA))
            {
                return onSideA ? connection.roomA : connection.roomB;
            }
        }

        float size = data.cellSize;
        int cellX = Mathf.FloorToInt(position.x / size);
        int cellZ = Mathf.FloorToInt(position.z / size);

        int bestRoom = -1;
        float bestScore = float.MaxValue;

        for (int dx = -SearchRadius; dx <= SearchRadius; dx++)
        {
            for (int dz = -SearchRadius; dz <= SearchRadius; dz++)
            {
                if (!lookup.TryGetValue(Key(cellX + dx, cellZ + dz), out List<RoomCell> stack))
                {
                    continue;
                }

                foreach (RoomCell cell in stack)
                {
                    float height = position.y - cell.y;
                    if (height < MinHeightAboveFloor || height > MaxHeightAboveFloor)
                    {
                        continue;
                    }

                    // Closest cell center wins; height only breaks ties between floors
                    float offsetX = (cell.x + 0.5f) * size - position.x;
                    float offsetZ = (cell.z + 0.5f) * size - position.z;
                    float score = offsetX * offsetX + offsetZ * offsetZ + Mathf.Abs(height) * 0.01f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestRoom = cell.room;
                    }
                }
            }
        }

        return bestRoom >= 0 && bestRoom < rooms.Count ? rooms[bestRoom] : null;
    }

    public IEnumerable<RoomConnection> GetConnections(Room room)
    {
        foreach (RoomConnection connection in connections)
        {
            if (connection.roomA == room || connection.roomB == room)
            {
                yield return connection;
            }
        }
    }

    public RoomConnection GetConnection(Passage passage)
    {
        foreach (RoomConnection connection in connections)
        {
            if (connection.passage == passage)
            {
                return connection;
            }
        }
        return null;
    }

    // Fewest-passages route between two rooms, entering only rooms canEnter allows and using only passages
    // canUse allows (null = any). With allowDestination the destination room is entered even if not allowed
    // (to walk up to its passage). Null when there is none
    public List<RoomConnection> FindRoute(Room from, Room to, Func<Room, bool> canEnter, bool allowDestination = false, Func<Passage, bool> canUse = null)
    {
        if (from == null || to == null)
        {
            return null;
        }
        if (from == to)
        {
            return new List<RoomConnection>();
        }

        Dictionary<Room, RoomConnection> cameFrom = new() { [from] = null };
        Queue<Room> open = new();
        open.Enqueue(from);

        while (open.Count > 0)
        {
            Room room = open.Dequeue();
            foreach (RoomConnection connection in GetConnections(room))
            {
                Room next = connection.GetOtherRoom(room);
                if (connection.passage == null || next == null || cameFrom.ContainsKey(next))
                {
                    continue;
                }
                if (canUse != null && !canUse(connection.passage))
                {
                    continue;
                }
                if (!canEnter(next) && !(allowDestination && next == to))
                {
                    continue;
                }

                cameFrom[next] = connection;
                if (next == to)
                {
                    List<RoomConnection> route = new();
                    for (Room step = to; cameFrom[step] != null; step = cameFrom[step].GetOtherRoom(step))
                    {
                        route.Add(cameFrom[step]);
                    }
                    route.Reverse();
                    return route;
                }
                open.Enqueue(next);
            }
        }
        return null;
    }

    // Called by Bake Map
    public void SetBakeResult(RoomMapData bakedData, List<Room> bakedRooms, List<RoomConnection> bakedConnections)
    {
        data = bakedData;
        rooms = bakedRooms;
        connections = bakedConnections;
        lookup = null;
    }

    void BuildLookup()
    {
        lookup = new Dictionary<long, List<RoomCell>>();
        foreach (RoomCell cell in data.cells)
        {
            long key = Key(cell.x, cell.z);
            if (!lookup.TryGetValue(key, out List<RoomCell> stack))
            {
                stack = new List<RoomCell>(1);
                lookup[key] = stack;
            }
            stack.Add(cell);
        }
    }

    static long Key(int x, int z)
    {
        return ((long)x << 32) ^ (uint)z;
    }

    // ========================================================
    // GIZMOS
    // ========================================================

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        if (!showRooms || data == null)
        {
            return;
        }

        // With an enemy selected the floor shows its territory instead of the room colors
        EnemyTerritory territory = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<EnemyTerritory>() : null;
        Color[] roomColors = territory != null ? GetTerritoryColors(territory) : GetRoomColors();
        float size = data.cellSize;
        Vector3 cellScale = new Vector3(size * 0.9f, 0.02f, size * 0.9f);

        foreach (RoomCell cell in data.cells)
        {
            Gizmos.color = cell.room >= 0 && cell.room < roomColors.Length ? roomColors[cell.room] : new Color(1f, 0f, 0f, 0.8f);
            Gizmos.DrawCube(new Vector3((cell.x + 0.5f) * size, cell.y + 0.05f, (cell.z + 0.5f) * size), cellScale);
        }

        GUIStyle labelStyle = LabelStyle(Color.white);

        // Room graph: a line from room to room through each passage, drawn above the floor.
        // White = passage inside a zone, thick magenta = border between zones
        foreach (RoomConnection connection in connections)
        {
            if (connection.passage == null || connection.roomA == null || connection.roomB == null)
            {
                continue;
            }

            Vector3 roomA = connection.roomA.GetSeedPoint();
            Vector3 roomB = connection.roomB.GetSeedPoint();
            Vector3 passage = connection.passage.transform.position;
            passage.y = (roomA.y + roomB.y) / 2f;

            Handles.color = connection.IsBorder ? Color.magenta : Color.white;
            float thickness = connection.IsBorder ? 8f : 4f;
            Handles.DrawLine(roomA, passage, thickness);
            Handles.DrawLine(passage, roomB, thickness);
            Handles.DrawWireDisc(passage, Vector3.up, 0.3f, thickness);

            if (connection.IsBorder)
            {
                GUIStyle borderStyle = LabelStyle(Color.magenta);
                Handles.Label(passage + Vector3.up * 0.5f, "BORDER", borderStyle);
            }
        }
        foreach (Room room in rooms)
        {
            if (room == null)
            {
                continue;
            }
            string zoneName = room.Zone != null ? room.Zone.name : "NO ZONE";
            Handles.Label(room.GetSeedPoint(), $"{room.name}\n{zoneName}", labelStyle);
        }
    }

    // Scene view label in one color. Every state is set, otherwise hovering the label turns it white
    public static GUIStyle LabelStyle(Color color)
    {
        GUIStyle style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
        style.normal.textColor = color;
        style.hover.textColor = color;
        style.active.textColor = color;
        style.focused.textColor = color;
        return style;
    }

    // Green = inside the enemy's territory, dark = outside
    Color[] GetTerritoryColors(EnemyTerritory territory)
    {
        Color[] colors = new Color[rooms.Count];
        for (int i = 0; i < rooms.Count; i++)
        {
            colors[i] = territory.Contains(rooms[i]) ? new Color(0.2f, 1f, 0.3f, 0.7f) : new Color(0.1f, 0.1f, 0.1f, 0.7f);
        }
        return colors;
    }

    // Each room uses its zone color; rooms of the same zone shift the hue a bit and alternate brightness
    Color[] GetRoomColors()
    {
        Color[] colors = new Color[rooms.Count];
        Dictionary<Zone, int> roomsPerZone = new();

        for (int i = 0; i < rooms.Count; i++)
        {
            Zone zone = rooms[i] != null ? rooms[i].Zone : null;
            if (zone == null)
            {
                colors[i] = new Color(1f, 0f, 0f, 0.8f);
                continue;
            }

            roomsPerZone.TryGetValue(zone, out int shade);
            roomsPerZone[zone] = shade + 1;

            Color.RGBToHSV(zone.Color, out float hue, out float saturation, out float value);
            float shiftedHue = Mathf.Repeat(hue + shade * 0.07f, 1f);
            float shadedValue = shade % 2 == 0 ? value : value * 0.55f;
            Color color = Color.HSVToRGB(shiftedHue, saturation, shadedValue);
            color.a = 0.6f;
            colors[i] = color;
        }
        return colors;
    }
#endif
}
