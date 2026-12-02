using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Bake Map: bakes the NavMesh, then splits its floor into rooms and checks the map for mistakes.
// Passages cut the floor, so every room is a separate island of NavMesh. Starting at each room's
// seed, the bake floods the island; whatever it reaches is that room's floor
public static class MapBaker
{
    // Vertices closer than 1 / WeldPrecision meters are treated as the same vertex
    const float WeldPrecision = 100f;
    // Extra distance searched below/around a seed to find the floor
    const float SeedSearchMargin = 2f;
    // Editor updates to wait for the baked NavMesh to load before giving up
    const int MaxNavMeshLoadWaits = 300;

    [MenuItem("Tools/Amidst Doubts/Bake Map")]
    static void BakeMapMenu()
    {
        Map map = Object.FindFirstObjectByType<Map>();
        if (map == null)
        {
            EditorUtility.DisplayDialog("Bake Map", "No Map component in the scene. Add it to the Level object (the one with the NavMeshSurface).", "OK");
            return;
        }
        BakeMap(map);
    }

    // NavMesh bake is async: rooms are baked once it finishes
    public static void BakeMap(Map map)
    {
        // The room bake reads the whole scene NavMesh, so a second Map would see this one's floor as roomless
        Map[] maps = Object.FindObjectsByType<Map>(FindObjectsSortMode.None);
        if (maps.Length > 1)
        {
            string names = string.Join(", ", System.Array.ConvertAll(maps, m => $"'{m.name}'"));
            Debug.LogError($"Bake Map: the scene has {maps.Length} Map components ({names}). Use only one: put every level part under one root with the Map and a single NavMeshSurface", map);
            return;
        }

        NavMeshSurface[] surfaces = map.GetComponentsInChildren<NavMeshSurface>();
        if (surfaces.Length == 0)
        {
            Debug.LogError("Bake Map: the Map object has no NavMeshSurface", map);
            return;
        }

        // Old data is kept to tell when the new one has replaced it
        NavMeshData[] oldData = System.Array.ConvertAll(surfaces, surface => surface.navMeshData);
        NavMeshAssetManager.instance.StartBakingSurfaces(surfaces);

        // The new NavMesh is loaded a few editor updates after the bake finishes,
        // so the room bake waits until it can actually read it
        int loadWaits = 0;
        EditorApplication.CallbackFunction waitForNavMesh = null;
        waitForNavMesh = () =>
        {
            if (map == null)
            {
                EditorApplication.update -= waitForNavMesh;
                return;
            }
            foreach (NavMeshSurface surface in surfaces)
            {
                if (NavMeshAssetManager.instance.IsSurfaceBaking(surface))
                {
                    return;
                }
            }

            bool loaded = NavMesh.CalculateTriangulation().indices.Length > 0;
            for (int i = 0; i < surfaces.Length && loaded; i++)
            {
                loaded = surfaces[i].navMeshData != null && surfaces[i].navMeshData != oldData[i];
            }
            if (!loaded && loadWaits++ < MaxNavMeshLoadWaits)
            {
                return;
            }

            EditorApplication.update -= waitForNavMesh;
            BakeRooms(map);
        };
        EditorApplication.update += waitForNavMesh;
    }

    // ========================================================
    // ROOMS
    // ========================================================

    public static void BakeRooms(Map map)
    {
        string scenePath = map.gameObject.scene.path;
        if (string.IsNullOrEmpty(scenePath))
        {
            Debug.LogError("Bake Map: save the scene before baking", map);
            return;
        }

        NavMeshTriangulation navMesh = NavMesh.CalculateTriangulation();
        int triangleCount = navMesh.indices.Length / 3;
        if (triangleCount == 0)
        {
            Debug.LogError("Bake Map: the NavMesh is empty", map);
            return;
        }

        int errors = 0;
        int warnings = 0;

        List<Room> rooms = new List<Room>(map.GetComponentsInChildren<Room>());
        int[] triangleRooms = FloodRooms(navMesh, rooms, ref errors);
        errors += CheckNavMeshInsideColliders(navMesh, map);

        int unclaimed = 0;
        foreach (int room in triangleRooms)
        {
            if (room < 0)
            {
                unclaimed++;
            }
        }
        if (unclaimed > 0)
        {
            Debug.LogWarning($"Bake Map: {unclaimed} NavMesh triangles belong to no room (red in the Scene view). Missing a Room, or a ceiling/top surface without NavMeshModifier?", map);
            warnings++;
        }

        RoomMapData data = GetOrCreateData(map, scenePath);
        data.cellSize = map.CellSize;
        data.cells = BuildCells(navMesh, triangleRooms, map.CellSize);
        EditorUtility.SetDirty(data);

        // Connections are resolved with the new lookup, so it is applied first
        Undo.RecordObject(map, "Bake Map");
        map.SetBakeResult(data, rooms, new List<RoomConnection>());
        List<RoomConnection> connections = BuildConnections(map, ref errors, ref warnings);
        map.SetBakeResult(data, rooms, connections);

        int borderArea = EnsureZoneBorderArea();
        if (borderArea < 0)
        {
            Debug.LogError($"Bake Map: could not create the '{Map.ZoneBorderArea}' NavMesh area. Add it by hand in Navigation > Areas", map);
            errors++;
        }
        else
        {
            ApplyLinkAreas(connections, borderArea);
        }

        foreach (Room room in rooms)
        {
            if (room.Zone == null)
            {
                Debug.LogError($"Bake Map: room '{room.name}' is not under any Zone", room);
                errors++;
            }
        }

        EditorUtility.SetDirty(map);
        EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();

        int borders = 0;
        foreach (RoomConnection connection in connections)
        {
            if (connection.IsBorder)
            {
                borders++;
            }
        }
        string summary = $"Bake Map: {rooms.Count} rooms, {connections.Count} connections ({borders} zone borders), {errors} errors, {warnings} warnings. Save the scene to keep it.";
        if (errors > 0)
        {
            Debug.LogError(summary, map);
        }
        else
        {
            Debug.Log(summary, map);
        }
    }

    // Returns the room index of every NavMesh triangle (-1 when no room reached it)
    static int[] FloodRooms(NavMeshTriangulation navMesh, List<Room> rooms, ref int errors)
    {
        int triangleCount = navMesh.indices.Length / 3;

        // Tiles duplicate vertices, so vertices at the same spot are merged before linking triangles
        int[] welded = new int[navMesh.vertices.Length];
        Dictionary<Vector3Int, int> weldIds = new();
        for (int i = 0; i < navMesh.vertices.Length; i++)
        {
            Vector3Int key = Vector3Int.RoundToInt(navMesh.vertices[i] * WeldPrecision);
            if (!weldIds.TryGetValue(key, out int id))
            {
                id = weldIds.Count;
                weldIds[key] = id;
            }
            welded[i] = id;
        }

        // Triangles touching each vertex. Triangles sharing a vertex are neighbours
        List<int>[] vertexTriangles = new List<int>[weldIds.Count];
        for (int t = 0; t < triangleCount; t++)
        {
            for (int corner = 0; corner < 3; corner++)
            {
                int vertex = welded[navMesh.indices[t * 3 + corner]];
                vertexTriangles[vertex] ??= new List<int>(6);
                vertexTriangles[vertex].Add(t);
            }
        }

        int[] triangleRooms = new int[triangleCount];
        for (int t = 0; t < triangleCount; t++)
        {
            triangleRooms[t] = -1;
        }

        Queue<int> open = new();
        for (int r = 0; r < rooms.Count; r++)
        {
            Room room = rooms[r];
            Vector3 seed = room.GetSeedPoint();
            float searchDistance = GetRoomHeight(room) + SeedSearchMargin;

            if (!NavMesh.SamplePosition(seed, out NavMeshHit hit, searchDistance, NavMesh.AllAreas))
            {
                Debug.LogError($"Bake Map: room '{room.name}' has no NavMesh near its seed point. Is its floor inside the Level? For L/U shaped rooms set a Seed", room);
                errors++;
                continue;
            }

            int start = FindTriangle(navMesh, hit.position);
            if (triangleRooms[start] >= 0)
            {
                Room other = rooms[triangleRooms[start]];
                Debug.LogError($"Bake Map: rooms '{other.name}' and '{room.name}' share the same floor. Missing a passage between them, or a Seed in the wrong room?", room);
                errors++;
                continue;
            }

            triangleRooms[start] = r;
            open.Enqueue(start);
            while (open.Count > 0)
            {
                int current = open.Dequeue();
                for (int corner = 0; corner < 3; corner++)
                {
                    foreach (int neighbour in vertexTriangles[welded[navMesh.indices[current * 3 + corner]]])
                    {
                        if (triangleRooms[neighbour] < 0)
                        {
                            triangleRooms[neighbour] = r;
                            open.Enqueue(neighbour);
                        }
                    }
                }
            }
        }
        return triangleRooms;
    }

    // Triangle under the point (closest in height when floors stack), or the closest one
    static int FindTriangle(NavMeshTriangulation navMesh, Vector3 point)
    {
        int best = 0;
        float bestHeightGap = float.MaxValue;
        float bestDistance = float.MaxValue;
        bool foundUnder = false;

        for (int t = 0; t < navMesh.indices.Length / 3; t++)
        {
            Vector3 a = navMesh.vertices[navMesh.indices[t * 3]];
            Vector3 b = navMesh.vertices[navMesh.indices[t * 3 + 1]];
            Vector3 c = navMesh.vertices[navMesh.indices[t * 3 + 2]];

            if (TryGetHeight(a, b, c, point.x, point.z, out float height))
            {
                float gap = Mathf.Abs(height - point.y);
                if (!foundUnder || gap < bestHeightGap)
                {
                    foundUnder = true;
                    bestHeightGap = gap;
                    best = t;
                }
            }
            else if (!foundUnder)
            {
                float distance = ((a + b + c) / 3f - point).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = t;
                }
            }
        }
        return best;
    }

    // Height of the triangle at (x, z), if that point is inside it seen from above
    static bool TryGetHeight(Vector3 a, Vector3 b, Vector3 c, float x, float z, out float height)
    {
        height = 0f;
        float denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
        if (Mathf.Abs(denominator) < 1e-8f)
        {
            return false;
        }

        float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / denominator;
        float v = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / denominator;
        float w = 1f - u - v;
        const float tolerance = -0.0001f;
        if (u < tolerance || v < tolerance || w < tolerance)
        {
            return false;
        }

        height = u * a.y + v * b.y + w * c.y;
        return true;
    }

    static float GetRoomHeight(Room room)
    {
        float height = 0f;
        foreach (Collider roomCollider in room.GetComponentsInChildren<Collider>())
        {
            height = Mathf.Max(height, roomCollider.bounds.size.y);
        }
        return height;
    }

    // ========================================================
    // LOOKUP GRID
    // ========================================================

    // Marks every grid cell whose center lies on a triangle with that triangle's room
    static List<RoomCell> BuildCells(NavMeshTriangulation navMesh, int[] triangleRooms, float cellSize)
    {
        List<RoomCell> cells = new();
        // Same column can hold several floors; heights closer than this are the same floor
        HashSet<(int, int, int)> used = new();

        for (int t = 0; t < triangleRooms.Length; t++)
        {
            Vector3 a = navMesh.vertices[navMesh.indices[t * 3]];
            Vector3 b = navMesh.vertices[navMesh.indices[t * 3 + 1]];
            Vector3 c = navMesh.vertices[navMesh.indices[t * 3 + 2]];

            int minX = Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x) / cellSize);
            int maxX = Mathf.FloorToInt(Mathf.Max(a.x, b.x, c.x) / cellSize);
            int minZ = Mathf.FloorToInt(Mathf.Min(a.z, b.z, c.z) / cellSize);
            int maxZ = Mathf.FloorToInt(Mathf.Max(a.z, b.z, c.z) / cellSize);

            bool addedAny = false;
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    float centerX = (x + 0.5f) * cellSize;
                    float centerZ = (z + 0.5f) * cellSize;
                    if (TryGetHeight(a, b, c, centerX, centerZ, out float height))
                    {
                        addedAny |= AddCell(cells, used, x, z, height, triangleRooms[t]);
                    }
                }
            }

            // Thin triangles may miss every cell center: keep at least the cell under their middle
            if (!addedAny)
            {
                Vector3 middle = (a + b + c) / 3f;
                AddCell(cells, used, Mathf.FloorToInt(middle.x / cellSize), Mathf.FloorToInt(middle.z / cellSize), middle.y, triangleRooms[t]);
            }
        }
        return cells;
    }

    static bool AddCell(List<RoomCell> cells, HashSet<(int, int, int)> used, int x, int z, float y, int room)
    {
        if (!used.Add((x, z, Mathf.RoundToInt(y))))
        {
            return false;
        }
        cells.Add(new RoomCell { x = x, z = z, y = y, room = room });
        return true;
    }

    static RoomMapData GetOrCreateData(Map map, string scenePath)
    {
        if (map.Data != null && AssetDatabase.Contains(map.Data))
        {
            return map.Data;
        }

        // Next to the scene's NavMesh data: Scenes/<scene name>/RoomMap-<object name>.asset
        string folder = Path.Combine(Path.GetDirectoryName(scenePath), Path.GetFileNameWithoutExtension(scenePath)).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(folder))
        {
            AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
        }

        RoomMapData data = ScriptableObject.CreateInstance<RoomMapData>();
        AssetDatabase.CreateAsset(data, AssetDatabase.GenerateUniqueAssetPath($"{folder}/RoomMap-{map.name}.asset"));
        return data;
    }

    // ========================================================
    // WALL CHECK
    // ========================================================

    // Height range above the floor tested for solid colliders, and how far apart the test points are
    const float WallCheckBottom = 0.3f;
    const float WallCheckTop = 1.6f;
    const float WallCheckSpacing = 0.25f;
    const float WallCheckRadius = 0.05f;

    // Enemies walk wherever the NavMesh is. NavMesh inside a solid collider means that object didn't
    // carve the floor (outside the Map object, no collider when baking, or baked before it existed),
    // so enemies would walk through it. Logs one error per such object. Returns the error count
    static int CheckNavMeshInsideColliders(NavMeshTriangulation navMesh, Map map)
    {
        HashSet<Collider> culprits = new();
        Collider[] hits = new Collider[8];

        for (int t = 0; t < navMesh.indices.Length; t += 3)
        {
            Vector3 a = navMesh.vertices[navMesh.indices[t]];
            Vector3 b = navMesh.vertices[navMesh.indices[t + 1]];
            Vector3 c = navMesh.vertices[navMesh.indices[t + 2]];

            // Samples the triangle on a grid of barycentric points, edges included
            float longest = Mathf.Max((b - a).magnitude, (c - b).magnitude, (a - c).magnitude);
            int steps = Mathf.Clamp(Mathf.CeilToInt(longest / WallCheckSpacing), 1, 40);
            for (int i = 0; i <= steps; i++)
            {
                for (int j = 0; j <= steps - i; j++)
                {
                    float u = (float)i / steps;
                    float v = (float)j / steps;
                    Vector3 point = a + (b - a) * u + (c - a) * v;

                    int count = Physics.OverlapCapsuleNonAlloc(point + Vector3.up * WallCheckBottom, point + Vector3.up * WallCheckTop,
                        WallCheckRadius, hits, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                    for (int h = 0; h < count; h++)
                    {
                        if (IsWallCandidate(hits[h]))
                        {
                            culprits.Add(hits[h]);
                        }
                    }
                }
            }
        }

        foreach (Collider culprit in culprits)
        {
            string where = culprit.transform.IsChildOf(map.transform) ? "inside the Map object, rebake after changing it?" : "outside the Map object";
            Debug.LogError($"Bake Map: the NavMesh goes through '{culprit.name}' ({where}). Enemies will walk through it", culprit);
        }
        return culprits.Count;
    }

    // Moving things standing in the level are not walls, nor surfaces walked on (stairs, landings),
    // nor items lying on the floor to be picked up
    static bool IsWallCandidate(Collider collider)
    {
        return collider.GetComponent<WalkableSurface>() == null
            && collider.GetComponentInParent<TestItem>() == null
            && collider.GetComponentInParent<NavMeshAgent>() == null
            && collider.GetComponentInParent<CharacterController>() == null
            && collider.GetComponentInParent<PlayerController>() == null
            && collider.GetComponentInParent<Door>() == null
            && collider.attachedRigidbody == null;
    }

    // ========================================================
    // ZONE BORDERS
    // ========================================================

    // Returns the ZoneBorder area index, adding it to the project's NavMesh areas when missing
    static int EnsureZoneBorderArea()
    {
        int area = NavMesh.GetAreaFromName(Map.ZoneBorderArea);
        if (area >= 0)
        {
            return area;
        }

        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset");
        if (assets.Length == 0)
        {
            return -1;
        }

        SerializedObject settings = new SerializedObject(assets[0]);
        SerializedProperty areas = settings.FindProperty("areas");
        // 0-2 are Unity's built-in areas
        for (int i = 3; i < areas.arraySize; i++)
        {
            SerializedProperty areaName = areas.GetArrayElementAtIndex(i).FindPropertyRelative("name");
            if (string.IsNullOrEmpty(areaName.stringValue))
            {
                areaName.stringValue = Map.ZoneBorderArea;
                settings.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"Bake Map: added the '{Map.ZoneBorderArea}' NavMesh area (index {i})");
                return i;
            }
        }
        return -1;
    }

    // Border passages get the ZoneBorder area so enemies limited to one zone never path through them
    static void ApplyLinkAreas(List<RoomConnection> connections, int borderArea)
    {
        foreach (RoomConnection connection in connections)
        {
            NavMeshLink link = connection.passage != null ? connection.passage.GetComponent<NavMeshLink>() : null;
            if (link == null)
            {
                continue;
            }

            // Inside a zone the link goes back to Walkable only if it was a border before
            int wanted = connection.IsBorder ? borderArea : (link.area == borderArea ? 0 : link.area);
            if (link.area != wanted)
            {
                Undo.RecordObject(link, "Bake Map");
                link.area = wanted;
                EditorUtility.SetDirty(link);
            }
        }
    }

    // ========================================================
    // ROOM GRAPH
    // ========================================================

    static List<RoomConnection> BuildConnections(Map map, ref int errors, ref int warnings)
    {
        List<RoomConnection> connections = new();

        foreach (Passage passage in map.GetComponentsInChildren<Passage>())
        {
            if (passage.SideA == null || passage.SideB == null)
            {
                Debug.LogError($"Bake Map: passage '{passage.name}' is missing SideA/SideB", passage);
                errors++;
                continue;
            }

            Room roomA = map.GetRoomAt(passage.SideA.position);
            Room roomB = map.GetRoomAt(passage.SideB.position);

            if (roomA == null || roomB == null)
            {
                string side = roomA == null ? "SideA" : "SideB";
                Debug.LogError($"Bake Map: {side} of passage '{passage.name}' is not on any room's floor. Move the side point onto the floor (blue NavMesh)", passage);
                errors++;
                continue;
            }

            if (roomA == roomB)
            {
                Debug.LogWarning($"Bake Map: passage '{passage.name}' has both sides in '{roomA.name}'. Is it cutting the floor all the way across?", passage);
                warnings++;
                continue;
            }

            connections.Add(new RoomConnection { passage = passage, roomA = roomA, roomB = roomB });
        }
        return connections;
    }
}

// Bake button on the Map inspector
[CustomEditor(typeof(Map))]
public class MapEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        Map map = (Map)target;
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox($"{map.Rooms.Count} rooms, {map.Connections.Count} connections", MessageType.None);

        if (GUILayout.Button("Bake Map", GUILayout.Height(30f)))
        {
            MapBaker.BakeMap(map);
        }
    }
}
