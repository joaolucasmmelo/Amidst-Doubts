using System.Collections.Generic;
using System.Reflection;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.SceneManagement;

// Tools > Amidst Doubts > Build House: builds the greybox of the old house (context/MAP_DESIGN.md) in the
// House scene, wired for the room system: Level (Map + NavMeshSurface) > zones > rooms, doors and open
// passages on every connection, then runs Bake Map. Walls, floors and stairs are ProBuilder meshes, so they
// can be edited by hand afterwards. Rebuilding replaces the whole Level (hand edits in it are lost).
// Plan units are meters on a 2 m grid; X goes east, Z goes north
public static class HouseBuilder
{
    const string ScenePath = "Assets/_Project/Scenes/House.unity";
    const string TemplateScenePath = "Assets/_Project/Scenes/_Sandbox.unity";
    const string DoorPrefabPath = "Assets/_Project/Prefabs/Level/Walls/WallDoor.prefab";
    const string HollowPrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";

    // Clear height of a story; walls also go through the slab above (WallHeight + FloorThickness)
    const float WallHeight = 3f;
    const float WallThickness = 0.2f;
    const float FloorThickness = 0.2f;
    // Every door or opening takes a 2 m piece of wall
    const float OpeningWidth = 2f;
    // Open passages keep a lintel above this height
    const float OpeningHeight = 2.5f;
    const float RailingHeight = 1f;
    const float RailingThickness = 0.1f;

    enum Zones { Front, Service, Upper }

    enum Opening
    {
        Door,
        // Gap in the wall with a Passage, no leaf
        Open,
        // Wall with a fake leaf on the outside, no Passage (front door, exit)
        Fake,
    }

    // ========================================================
    // PLAN
    // ========================================================

    class RoomPlan
    {
        public string name;
        public Zones zone;
        public int floor;
        // Stories the room spans (a stairwell spans 2)
        public int levels = 1;
        public Rect rect;
        public bool safe;
        // Floor point where the room bake starts (default: the floor center)
        public Vector2? seed;
        // Parts of the floor left open (stair holes on the story above), with railings
        public Rect[] holes = { };
        // Floor removed under stairs and landings (covered by them), no railings
        public Rect[] under = { };

        public RoomPlan(string name, Zones zone, int floor, float x0, float z0, float x1, float z1)
        {
            this.name = name;
            this.zone = zone;
            this.floor = floor;
            rect = Rect.MinMaxRect(x0, z0, x1, z1);
        }

        public bool OnFloor(int f)
        {
            return f >= floor && f < floor + levels;
        }
    }

    class OpeningPlan
    {
        public int floor;
        // True: the wall runs along X (at Z = line). False: along Z (at X = line)
        public bool alongX;
        public float line;
        public float center;
        public Opening type;
        // Fake doors: object name
        public string note;
        // Key lock: one of the Keys entries
        public string key;
        public bool consumeKey;
        public string lockedMessage;
        // Side A is the south/west room, side B the north/east one
        public Door.BoltSide bolt = Door.BoltSide.None;

        public OpeningPlan(int floor, bool alongX, float line, float center, Opening type = Opening.Door, string note = null)
        {
            this.floor = floor;
            this.alongX = alongX;
            this.line = line;
            this.center = center;
            this.type = type;
            this.note = note;
        }
    }

    // Solid ramp from one story to the next, inside a room
    class StairPlan
    {
        public string room;
        public int floor;
        // Footprint of the ramp
        public Rect rect;
        // Direction it goes up (one of the 4 axes)
        public Vector3 up;
        // Open passage at the top (the stairs lead into another room)
        public bool topPassage;

        public StairPlan(string room, int floor, float x0, float z0, float x1, float z1, Vector3 up, bool topPassage)
        {
            this.room = room;
            this.floor = floor;
            rect = Rect.MinMaxRect(x0, z0, x1, z1);
            this.up = up;
            this.topPassage = topPassage;
        }
    }

    static readonly RoomPlan[] Rooms =
    {
        // Ground
        new("LivingRoom", Zones.Front, 0, 0, 0, 8, 8),
        new("Hall", Zones.Front, 0, 8, 0, 14, 10) { seed = new Vector2(10f, 5f), under = new[] { Rect.MinMaxRect(12, 4, 14, 10) } },
        new("Study", Zones.Front, 0, 14, 0, 20, 6),
        new("DiningRoom", Zones.Front, 0, 0, 8, 8, 16),
        new("Restroom", Zones.Service, 0, 14, 6, 20, 10),
        new("ServiceHall", Zones.Service, 0, 8, 10, 20, 12),
        new("Kitchen", Zones.Service, 0, 8, 12, 14, 18),
        new("Pantry", Zones.Service, 0, 14, 12, 16, 18),
        new("MaidRoom", Zones.Service, 0, 16, 12, 20, 18) { safe = true },
        new("ServiceStairs", Zones.Service, 0, 20, 2, 22, 12) { levels = 2, seed = new Vector2(21f, 11f), under = new[] { Rect.MinMaxRect(20, 2, 22, 10) } },
        // Upper
        new("ChildRoom", Zones.Upper, 1, 0, 0, 8, 6),
        new("Bathroom", Zones.Upper, 1, 0, 6, 8, 10),
        new("MasterBedroom", Zones.Upper, 1, 0, 10, 8, 16),
        new("UpperHall", Zones.Upper, 1, 8, 0, 14, 12) { seed = new Vector2(10f, 6f), holes = new[] { Rect.MinMaxRect(12, 4, 14, 10) } },
        new("GuestRoom", Zones.Upper, 1, 14, 0, 20, 4) { safe = true },
        new("SewingRoom", Zones.Upper, 1, 14, 4, 20, 12),
    };

    static readonly OpeningPlan[] Openings =
    {
        // Ground
        new(0, true, 0, 11, Opening.Fake, "FrontDoor") { lockedMessage = "A porta da frente está emperrada. Não se mexe nem um centímetro." },
        new(0, false, 8, 3),
        new(0, false, 14, 1) { key = "BrassKey", consumeKey = true },
        new(0, true, 10, 9),
        new(0, true, 8, 5, Opening.Open),
        new(0, false, 8, 15),
        new(0, true, 12, 13),
        new(0, false, 14, 17),
        new(0, true, 12, 19),
        new(0, true, 10, 15),
        new(0, false, 20, 11, Opening.Open),
        new(0, true, 18, 11, Opening.Fake, "ExitDoor") { key = "PadlockKey", consumeKey = true },
        // Upper
        new(1, false, 8, 3) { key = "IronKey" },
        new(1, true, 6, 1),
        new(1, true, 10, 1),
        new(1, false, 8, 11) { bolt = Door.BoltSide.SideA },
        new(1, false, 14, 1),
        new(1, false, 14, 11) { key = "IronKey" },
        new(1, false, 20, 3) { bolt = Door.BoltSide.SideA },
    };

    // Key items (created in KeysFolder when missing): asset name, item name, description
    const string KeysFolder = "Assets/_Project/_Scripts/ScriptableObjects/Keys";
    static readonly (string asset, string name, string description)[] Keys =
    {
        ("BrassKey", "Chave de Latão", "Uma chave pequena com um emblema de latão na cabeça."),
        ("IronKey", "Chave de Ferro", "Uma chave de ferro pesada e enferrujada."),
        ("PadlockKey", "Chave do Cadeado", "Uma chave curta, de cadeado."),
    };

    // Keys lying on the floor: key asset, floor position (the test pickup is a cube, scaled down to a small box)
    const string PickupPrefabPath = "Assets/_Project/Prefabs/Level/Props/TestItem.prefab";
    const float PickupSize = 0.15f;
    static readonly (string key, Vector3 position)[] KeyPickups =
    {
        ("BrassKey", new Vector3(15f, 0f, 16f)),
    };

    // Number codes: study drawer (hint on the living room painting) and master bedroom safe
    // (halves in the child's room and the sewing room)
    const string DrawerCode = "317";
    const string SafeCode = "0429";

    // Things to look at: name, room, center, size, text
    static readonly (string name, string room, Vector3 center, Vector3 size, string text)[] Clues =
    {
        ("Painting", "LivingRoom", new Vector3(0.13f, 1.6f, 4f), new Vector3(0.05f, 0.8f, 1.1f),
            "Um retrato de família. Alguém riscou três números na placa de latão da moldura: 3 1 7."),
        ("Drawing", "ChildRoom", new Vector3(4f, 1.4f, 0.13f), new Vector3(0.7f, 0.5f, 0.04f),
            "Um desenho de giz de cera de uma mulher com um bolo. Embaixo, com letra de criança: \"O aniversário da mamãe é em abril. 04!\""),
        ("SewingTable", "SewingRoom", new Vector3(17f, 0.4f, 8f), new Vector3(1.4f, 0.8f, 0.8f),
            "Uma fotografia rasgada no meio dos tecidos. No verso, com tinta desbotada: \"...dia 29. Feliz aniversário, meu amor.\""),
    };

    static readonly StairPlan[] Stairs =
    {
        new("Hall", 0, 12, 4, 14, 10, Vector3.forward, true),
        new("ServiceStairs", 0, 20, 4, 22, 10, Vector3.back, false),
    };

    // Slabs at the next story's height (top landing of the service stairs). Only a slab: under it there's
    // no floor (room hole), since the NavMesh bake would find walkable floor inside a tall closed block
    static readonly (string room, Rect rect)[] Landings =
    {
        ("ServiceStairs", Rect.MinMaxRect(20, 2, 22, 4)),
    };

    static readonly Dictionary<Zones, Color> ZoneColors = new()
    {
        { Zones.Front, new Color(1f, 0.6f, 0.2f) },
        { Zones.Service, new Color(0.3f, 0.85f, 0.4f) },
        { Zones.Upper, new Color(0.3f, 0.6f, 1f) },
    };

    // Player start: in the hall, just inside the front door, facing north
    static readonly Vector3 PlayerStart = new Vector3(11f, 0f, 2f);
    // Hollows at the start: room, x, z (on the room's floor), facing (degrees, 0 = north). Rebuilt with the house
    static readonly (string room, float x, float z, float yaw)[] HollowSpawns =
    {
        ("LivingRoom", 6f, 6f, 225f),     // first encounter, heard before seen
        ("DiningRoom", 3f, 13f, 0f),      // on the way to the kitchen
        ("Pantry", 15f, 13.2f, 0f),       // guarding the Brass Key in the narrow pantry
        ("Study", 16f, 4.5f, 90f),        // waiting behind the locked door
        ("Bathroom", 5f, 8f, 270f),       // the only way into the master bedroom
        ("SewingRoom", 17f, 10.5f, 180f), // next to the safe's clue
    };

    // Items lying around: world prefab, room, x, z, quantity (0 = the prefab's own)
    const string ItemPrefabsFolder = "Assets/_Project/Prefabs/Items/World";
    static readonly (string prefab, string room, float x, float z, int quantity)[] ItemPickups =
    {
        ("Item_PistolAmmo", "Kitchen", 9f, 16.5f, 15),
        ("Item_PistolAmmo", "MaidRoom", 16.6f, 13f, 10),
        ("Item_PistolAmmo", "Study", 15f, 5.4f, 15),
        ("Item_PistolAmmo", "ChildRoom", 2f, 2f, 10),
        ("Item_GreenHerb", "Restroom", 18f, 8f, 0),
        ("Item_GreenHerb", "DiningRoom", 1f, 9.5f, 0),
        ("Item_GreenHerb", "UpperHall", 9f, 1f, 0),
        ("Item_Serum", "GuestRoom", 15.2f, 3.4f, 0),
        ("Item_Ink", "MaidRoom", 16.6f, 14.5f, 2),
        ("Item_Ink", "GuestRoom", 19.5f, 1.2f, 1),
    };

    // Safe room furniture (save desk with the diary, item box): prefab, room, x, z, facing.
    // Their front faces +Z at 0 degrees: 180 puts them against a north wall
    const string PropsFolder = "Assets/_Project/Prefabs/Level/Props";
    static readonly (string prefab, string room, float x, float z, float yaw)[] SafeRoomProps =
    {
        ("SavePoint", "MaidRoom", 17f, 17.5f, 180f),
        ("ItemBox", "MaidRoom", 19f, 17.5f, 180f),
        ("SavePoint", "GuestRoom", 16.5f, 0.5f, 0f),
        ("ItemBox", "GuestRoom", 18.6f, 0.5f, 0f),
    };
    // Act 4 Hollows, on the way back from the safe to the exit (upper hall, service hall, kitchen, hall)
    static readonly Vector3[] Act4Spawns =
    {
        new Vector3(10f, 3.2f, 8f), new Vector3(16f, 0f, 11f), new Vector3(12f, 0f, 16f), new Vector3(10f, 0f, 7f),
    };

    // ========================================================
    // MENU
    // ========================================================

    [MenuItem("Tools/Amidst Doubts/Build House")]
    static void BuildHouseMenu()
    {
        if (!OpenHouseScene())
        {
            return;
        }

        GameObject oldLevel = FindRoot("Level");
        if (oldLevel != null)
        {
            if (!EditorUtility.DisplayDialog("Build House",
                    "Rebuild the house? The whole Level object is replaced: hand edits made inside it are lost.", "Rebuild", "Cancel"))
            {
                return;
            }
            Object.DestroyImmediate(oldLevel);
        }
        DeleteOldBakeData();

        Map map = BuildLevel();
        PlacePlayer();
        // Kept when they already exist, so items and enemies moved by hand stay where they were put
        PlacePlacements(false);

        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = map.gameObject;
        MapBaker.BakeMap(map);
        Debug.Log("Build House: done. Bake Map is running; check the Console for its report");
    }

    // Each new Level gets its own NavMesh and room map assets (Scenes/House/NavMesh-Level N, RoomMap-Level N);
    // the old ones belonged to the Level just removed, so they're deleted instead of piling up
    static void DeleteOldBakeData()
    {
        string folder = ScenePath.Substring(0, ScenePath.Length - ".unity".Length);
        if (!AssetDatabase.IsValidFolder(folder))
        {
            return;
        }
        foreach (string guid in AssetDatabase.FindAssets("", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string file = System.IO.Path.GetFileName(path);
            if (file.StartsWith("NavMesh-Level") || file.StartsWith("RoomMap-Level"))
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }

    // Puts the items and enemies back where the tables say (hand changes to them are lost). The house is kept
    [MenuItem("Tools/Amidst Doubts/Reset House Items and Enemies")]
    static void ResetPlacementsMenu()
    {
        if (!OpenHouseScene())
        {
            return;
        }
        if (!EditorUtility.DisplayDialog("Reset House Items and Enemies",
                "Put the items (HouseItems) and enemies (Enemies, Act4Enemies) back where the HouseBuilder tables say? " +
                "Changes made to them by hand are lost.", "Reset", "Cancel"))
        {
            return;
        }
        EnsureKeys();
        PlacePlacements(true);
        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    // The groups placed from the tables (outside the Level): created when missing, or always with reset
    static void PlacePlacements(bool reset)
    {
        if (TakeRoot("HouseItems", reset))
        {
            Transform items = new GameObject("HouseItems").transform;
            PlaceKeyPickups(items);
            PlaceItems(items);
        }
        else
        {
            // Hidden keys used to live here; now they're built with their puzzles in the Level
            foreach (string hidden in new[] { "Pickup_IronKey", "Pickup_PadlockKey" })
            {
                Transform old = FindRoot("HouseItems").transform.Find(hidden);
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }
            }
        }
        if (TakeRoot("Enemies", reset))
        {
            PlaceHollows();
        }
        if (TakeRoot("Act4Enemies", reset))
        {
            PlaceAct4Hollows();
        }
    }

    // True when the group has to be (re)built: it doesn't exist, or it does and is reset (then it's removed)
    static bool TakeRoot(string name, bool reset)
    {
        GameObject existing = FindRoot(name);
        if (existing == null)
        {
            return true;
        }
        if (!reset)
        {
            return false;
        }
        Object.DestroyImmediate(existing);
        return true;
    }

    // Opens House.unity, creating it from the Sandbox the first time (keeps player, UI, lights)
    static bool OpenHouseScene()
    {
        bool houseOpen = SceneManager.GetActiveScene().path == ScenePath;
        if (!houseOpen && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return false;
        }

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            if (!houseOpen)
            {
                EditorSceneManager.OpenScene(ScenePath);
            }
            if (FindRoot("Player") != null || !EditorUtility.DisplayDialog("Build House",
                    "The House scene has no Player. Recreate it from the Sandbox (player, UI, lights)?", "Recreate", "Keep it"))
            {
                return true;
            }
        }

        // First time: open the Sandbox and save it as House (the Sandbox file itself is untouched),
        // then drop the Sandbox's own level, enemies and test items
        Scene scene = EditorSceneManager.OpenScene(TemplateScenePath);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
        {
            Debug.LogError($"Build House: could not save the Sandbox as {ScenePath}");
            return false;
        }
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Level" || root.name == "Enemies" || root.name == "Floor" || root.name.StartsWith("TestItem"))
            {
                Object.DestroyImmediate(root);
            }
        }
        return true;
    }

    static GameObject FindRoot(string name)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name == name)
            {
                return root;
            }
        }
        return null;
    }

    // ========================================================
    // LEVEL
    // ========================================================

    static Map BuildLevel()
    {
        EnsureKeys();
        GameObject level = new GameObject("Level");
        Map map = level.AddComponent<Map>();
        NavMeshSurface surface = level.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.RenderMeshes;

        Dictionary<Zones, Transform> zones = new();
        foreach (Zones zone in System.Enum.GetValues(typeof(Zones)))
        {
            if (!HasRooms(zone))
            {
                continue;
            }
            GameObject zoneObject = new GameObject($"Zone_{zone}");
            zoneObject.transform.SetParent(level.transform, false);
            Zone component = zoneObject.AddComponent<Zone>();
            SerializedObject serialized = new SerializedObject(component);
            serialized.FindProperty("color").colorValue = ZoneColors[zone];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            zones[zone] = zoneObject.transform;
        }

        Dictionary<string, Transform> rooms = new();
        foreach (RoomPlan room in Rooms)
        {
            rooms[room.name] = BuildRoom(room, zones[room.zone]);
        }

        Transform walls = Group("Walls", level.transform);
        Transform zoneConnections = Group("ZoneConnections", level.transform);
        for (int floor = 0; floor <= MaxFloor(); floor++)
        {
            BuildWalls(floor, Group($"Floor{floor}", walls));
        }
        foreach (OpeningPlan opening in Openings)
        {
            BuildOpening(opening, zones, zoneConnections);
        }
        foreach (StairPlan stair in Stairs)
        {
            BuildStair(stair, rooms[stair.room], zones, zoneConnections);
        }
        foreach ((string room, Rect rect) in Landings)
        {
            RoomPlan plan = FindPlan(room);
            Slab("Landing", rooms[room], rect, FloorHeight(plan.floor + 1)).AddComponent<WalkableSurface>();
        }
        BuildRailings(Group("Railings", level.transform));

        // Free items are placed outside the Level (PlacePlacements); keys hidden in the drawer and the safe are
        // part of their puzzles, so they're rebuilt with them (inactive until solved, so the bake ignores them)
        Transform props = Group("Props", level.transform);
        BuildProps(props, rooms, props);
        return map;
    }

    // ========================================================
    // ITEMS AND SAFE ROOMS
    // ========================================================

    // Pickups stay out of the Level (the NavMesh bake would cut them out of the floor)
    static void PlaceItems(Transform parent)
    {
        foreach ((string prefabName, string room, float x, float z, int quantity) in ItemPickups)
        {
            GameObject item = PlaceOnFloor($"{ItemPrefabsFolder}/{prefabName}.prefab", parent, room, x, z, 0f);
            if (item == null || quantity <= 0)
            {
                continue;
            }
            SerializedObject serialized = new SerializedObject(item.GetComponentInChildren<TestItem>());
            serialized.FindProperty("quantity").intValue = quantity;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // Furniture goes in the Level: it's solid, so the NavMesh goes around it
    static void PlaceSafeRoomProps(Transform parent)
    {
        foreach ((string prefabName, string room, float x, float z, float yaw) in SafeRoomProps)
        {
            PlaceOnFloor($"{PropsFolder}/{prefabName}.prefab", parent, room, x, z, yaw);
        }
    }

    // Prefab instance with its lowest visible point resting on the room's floor (pivots differ between models)
    static GameObject PlaceOnFloor(string path, Transform parent, string room, float x, float z, float yaw)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning($"Build House: prefab not found at {path}");
            return null;
        }
        float floorY = FloorHeight(FindPlan(room).floor);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.SetPositionAndRotation(new Vector3(x, floorY, z), Quaternion.Euler(0f, yaw, 0f));

        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            instance.transform.position += Vector3.up * (floorY - bounds.min.y);
        }
        return instance;
    }

    static bool HasRooms(Zones zone)
    {
        foreach (RoomPlan room in Rooms)
        {
            if (room.zone == zone)
            {
                return true;
            }
        }
        return false;
    }

    static RoomPlan FindPlan(string name)
    {
        foreach (RoomPlan room in Rooms)
        {
            if (room.name == name)
            {
                return room;
            }
        }
        return null;
    }

    static int MaxFloor()
    {
        int max = 0;
        foreach (RoomPlan room in Rooms)
        {
            max = Mathf.Max(max, room.floor + room.levels - 1);
        }
        return max;
    }

    static float FloorHeight(int floor)
    {
        return floor * (WallHeight + FloorThickness);
    }

    static Transform Group(string name, Transform parent)
    {
        Transform existing = parent.Find(name);
        if (existing != null)
        {
            return existing;
        }
        GameObject group = new GameObject(name);
        group.transform.SetParent(parent, false);
        return group.transform;
    }

    // ========================================================
    // ROOMS
    // ========================================================

    // The room object sits at the center of its floor; the floor reaches the wall centers (the bake needs
    // neighbours to meet). Rooms with nothing above get a ceiling (the slab of the story above is the ceiling otherwise)
    static Transform BuildRoom(RoomPlan plan, Transform zone)
    {
        float baseY = FloorHeight(plan.floor);
        GameObject room = new GameObject(plan.name);
        room.transform.SetParent(zone, false);
        room.transform.position = new Vector3(plan.rect.center.x, baseY, plan.rect.center.y);
        Room component = room.AddComponent<Room>();
        if (plan.safe)
        {
            room.AddComponent<SafeRoom>();
        }

        Vector2 seedPoint = plan.seed ?? plan.rect.center;
        Transform seed = new GameObject("Seed").transform;
        seed.SetParent(room.transform, false);
        seed.position = new Vector3(seedPoint.x, baseY, seedPoint.y);
        SerializedObject serialized = new SerializedObject(component);
        serialized.FindProperty("seed").objectReferenceValue = seed;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        List<Rect> floorParts = new() { plan.rect };
        foreach (Rect hole in plan.holes)
        {
            floorParts = Subtract(floorParts, hole);
        }
        foreach (Rect hole in plan.under)
        {
            floorParts = Subtract(floorParts, hole);
        }
        foreach (Rect part in floorParts)
        {
            Slab("Floor", room.transform, part, baseY);
        }

        int top = plan.floor + plan.levels;
        if (!Covered(plan, top))
        {
            // The roof on top of it is not floor
            GameObject ceiling = Slab("Ceiling", room.transform, plan.rect, FloorHeight(top));
            NavMeshModifier modifier = ceiling.AddComponent<NavMeshModifier>();
            modifier.overrideArea = true;
            modifier.area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
        }
        return room.transform;
    }

    // Slab whose top is at the given height
    static GameObject Slab(string name, Transform parent, Rect rect, float topY)
    {
        return Block(name, parent, new Vector3(rect.center.x, topY - FloorThickness / 2f, rect.center.y),
            new Vector3(rect.width, FloorThickness, rect.height));
    }

    // Some room on that story overlaps this one from above
    static bool Covered(RoomPlan plan, int floor)
    {
        foreach (RoomPlan other in Rooms)
        {
            if (other != plan && other.floor == floor && other.rect.Overlaps(plan.rect))
            {
                return true;
            }
        }
        return false;
    }

    // Rectangles minus a hole, as up to 4 rectangles around it
    static List<Rect> Subtract(List<Rect> parts, Rect hole)
    {
        List<Rect> result = new();
        foreach (Rect r in parts)
        {
            if (!r.Overlaps(hole))
            {
                result.Add(r);
                continue;
            }
            float x0 = Mathf.Max(r.xMin, hole.xMin);
            float x1 = Mathf.Min(r.xMax, hole.xMax);
            float z0 = Mathf.Max(r.yMin, hole.yMin);
            float z1 = Mathf.Min(r.yMax, hole.yMax);
            AddIfAny(result, Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, z0));
            AddIfAny(result, Rect.MinMaxRect(r.xMin, z1, r.xMax, r.yMax));
            AddIfAny(result, Rect.MinMaxRect(r.xMin, z0, x0, z1));
            AddIfAny(result, Rect.MinMaxRect(x1, z0, r.xMax, z1));
        }
        return result;
    }

    static void AddIfAny(List<Rect> list, Rect rect)
    {
        if (rect.width > 0.01f && rect.height > 0.01f)
        {
            list.Add(rect);
        }
    }

    static RoomPlan RoomAt(int floor, float x, float z)
    {
        foreach (RoomPlan room in Rooms)
        {
            if (room.OnFloor(floor) && room.rect.Contains(new Vector2(x, z)))
            {
                return room;
            }
        }
        return null;
    }

    // ========================================================
    // WALLS
    // ========================================================

    // Every room edge becomes wall; shared edges are merged, then each opening cuts a 2 m piece out
    static void BuildWalls(int floor, Transform parent)
    {
        Dictionary<(bool, float), List<Vector2>> lines = new();
        foreach (RoomPlan room in Rooms)
        {
            if (!room.OnFloor(floor))
            {
                continue;
            }
            Rect r = room.rect;
            AddSpan(lines, true, r.yMin, r.xMin, r.xMax);
            AddSpan(lines, true, r.yMax, r.xMin, r.xMax);
            AddSpan(lines, false, r.xMin, r.yMin, r.yMax);
            AddSpan(lines, false, r.xMax, r.yMin, r.yMax);
        }

        float baseY = FloorHeight(floor);
        foreach (var pair in lines)
        {
            (bool alongX, float line) = pair.Key;
            foreach (Vector2 span in Merge(pair.Value))
            {
                // Cuts from the openings on this line (fake doors keep the wall whole)
                List<Vector2> cuts = new();
                foreach (OpeningPlan opening in Openings)
                {
                    if (opening.floor == floor && opening.alongX == alongX && Mathf.Approximately(opening.line, line)
                        && opening.type != Opening.Fake && opening.center > span.x && opening.center < span.y)
                    {
                        cuts.Add(new Vector2(opening.center - OpeningWidth / 2f, opening.center + OpeningWidth / 2f));
                    }
                }
                cuts.Sort((a, b) => a.x.CompareTo(b.x));

                float start = span.x;
                foreach (Vector2 cut in cuts)
                {
                    WallPiece(parent, alongX, line, start, cut.x, baseY, start == span.x, false);
                    start = cut.y;
                }
                WallPiece(parent, alongX, line, start, span.y, baseY, start == span.x, true);
            }
        }
    }

    static void AddSpan(Dictionary<(bool, float), List<Vector2>> lines, bool alongX, float line, float from, float to)
    {
        if (!lines.TryGetValue((alongX, line), out List<Vector2> spans))
        {
            spans = new List<Vector2>();
            lines[(alongX, line)] = spans;
        }
        spans.Add(new Vector2(from, to));
    }

    static List<Vector2> Merge(List<Vector2> spans)
    {
        spans.Sort((a, b) => a.x.CompareTo(b.x));
        List<Vector2> merged = new();
        foreach (Vector2 span in spans)
        {
            if (merged.Count > 0 && span.x <= merged[^1].y + 0.001f)
            {
                merged[^1] = new Vector2(merged[^1].x, Mathf.Max(merged[^1].y, span.y));
            }
            else
            {
                merged.Add(span);
            }
        }
        return merged;
    }

    // Walls along X grow half a thickness past the span's real ends, so corners close.
    // Height goes through the slab above, so stories meet without a gap
    static void WallPiece(Transform parent, bool alongX, float line, float from, float to, float baseY, bool startIsEnd, bool endIsEnd)
    {
        if (alongX)
        {
            if (startIsEnd) from -= WallThickness / 2f;
            if (endIsEnd) to += WallThickness / 2f;
        }
        if (to - from < 0.01f)
        {
            return;
        }

        float height = WallHeight + FloorThickness;
        float middle = (from + to) / 2f;
        float length = to - from;
        Vector3 center = alongX ? new Vector3(middle, baseY + height / 2f, line) : new Vector3(line, baseY + height / 2f, middle);
        Vector3 size = alongX ? new Vector3(length, height, WallThickness) : new Vector3(WallThickness, height, length);
        Block(alongX ? $"Wall_Z{line}" : $"Wall_X{line}", parent, center, size);
    }

    // Wall strip over an opening, from a height up to the top of the wall (through the slab)
    static void Header(Transform parent, OpeningPlan plan, Vector3 basePoint, float fromHeight)
    {
        float height = WallHeight + FloorThickness - fromHeight;
        Vector3 size = plan.alongX ? new Vector3(OpeningWidth, height, WallThickness) : new Vector3(WallThickness, height, OpeningWidth);
        Block("Header", parent, basePoint + Vector3.up * (fromHeight + height / 2f), size);
    }

    // ========================================================
    // OPENINGS
    // ========================================================

    static void BuildOpening(OpeningPlan plan, Dictionary<Zones, Transform> zones, Transform zoneConnections)
    {
        float baseY = FloorHeight(plan.floor);
        Vector3 center = plan.alongX ? new Vector3(plan.center, baseY, plan.line) : new Vector3(plan.line, baseY, plan.center);
        // Forward crosses the wall, from the south/west room to the north/east one
        Vector3 across = plan.alongX ? Vector3.forward : Vector3.right;
        Quaternion rotation = Quaternion.LookRotation(across);

        RoomPlan back = RoomAt(plan.floor, center.x - across.x * 0.5f, center.z - across.z * 0.5f);
        RoomPlan front = RoomAt(plan.floor, center.x + across.x * 0.5f, center.z + across.z * 0.5f);

        if (plan.type == Opening.Fake)
        {
            BuildFakeDoor(plan, center, back == null ? across : -across, zoneConnections.parent.Find("Walls"));
            return;
        }

        Transform parent = ConnectionParent(back, front, zones, zoneConnections);
        string name = $"{(plan.type == Opening.Open ? "Open" : "Door")}_{back?.name}_{front?.name}";
        if (!string.IsNullOrEmpty(plan.key))
        {
            name += $" [{plan.key}]";
        }
        if (plan.bolt != Door.BoltSide.None)
        {
            name += $" [Bolt {(plan.bolt == Door.BoltSide.SideA ? back?.name : front?.name)}]";
        }

        if (plan.type == Opening.Open)
        {
            Passage passage = BuildPassage(name, parent, center, rotation);
            Header(passage.transform, plan, center, OpeningHeight);
            return;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DoorPrefabPath);
        GameObject door = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        door.name = name;
        // The prefab's wall runs along its local X and its pivot is the wall center
        door.transform.SetPositionAndRotation(center + Vector3.up * WallHeight / 2f, rotation);
        SinkCut(door.GetComponentInChildren<NavMeshModifierVolume>());
        // The prefab is one story tall: close the strip up to the slab above
        Header(door.transform, plan, center, WallHeight);

        Door component = door.GetComponentInChildren<Door>();
        ItemData key = string.IsNullOrEmpty(plan.key) ? null : LoadKey(plan.key);
        SerializedObject serialized = new SerializedObject(component);
        serialized.FindProperty("key").objectReferenceValue = key;
        serialized.FindProperty("consumeKey").boolValue = plan.consumeKey;
        serialized.FindProperty("lockedMessage").stringValue = plan.lockedMessage ?? "";
        serialized.FindProperty("bolt").enumValueIndex = (int)plan.bolt;
        if (key != null)
        {
            serialized.FindProperty("keyLock").objectReferenceValue = BuildKeyLock(component, serialized, key, plan.consumeKey);
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        // The bolt's state is saved by this id
        if (plan.bolt != Door.BoltSide.None)
        {
            component.gameObject.AddComponent<UniqueId>().Regenerate();
        }
    }

    // Lock plate near the leaf's free edge (child of the hinge, so it swings with it) holding a puzzle that
    // requires the key. Solving it, or loading a save where it was solved, unlocks the door
    static PuzzleObject BuildKeyLock(Door door, SerializedObject doorSerialized, ItemData key, bool consume)
    {
        Transform hinge = (Transform)doorSerialized.FindProperty("hinge").objectReferenceValue;
        // The prefab's leaf runs 1.2 m along the hinge's local X
        Vector3 position = hinge.TransformPoint(new Vector3(1.05f, 1f, 0f));
        GameObject plate = Block("Lock", hinge, position, new Vector3(0.12f, 0.2f, 0.12f));
        // No collider: the door measures its leaf from the colliders under the hinge
        Object.DestroyImmediate(plate.GetComponent<MeshCollider>());

        PuzzleObject puzzle = plate.AddComponent<PuzzleObject>();
        plate.GetComponent<UniqueId>().Regenerate();

        SerializedObject serialized = new SerializedObject(puzzle);
        SerializedProperty items = serialized.FindProperty("requiredItems");
        items.arraySize = 1;
        items.GetArrayElementAtIndex(0).FindPropertyRelative("item").objectReferenceValue = key;
        items.GetArrayElementAtIndex(0).FindPropertyRelative("consume").boolValue = consume;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        foreach (string eventName in new[] { "onSolved", "onRestoredSolved" })
        {
            FieldInfo field = typeof(PuzzleObject).GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic);
            UnityEventTools.AddPersistentListener((UnityEvent)field.GetValue(puzzle), door.UnlockWithKey);
        }
        EditorUtility.SetDirty(puzzle);
        return puzzle;
    }

    // ========================================================
    // KEYS
    // ========================================================

    // Creates the key items that don't exist yet (registering them in the item database) and keeps the
    // name and description of every key as written in Keys
    static void EnsureKeys()
    {
        bool created = false;
        if (!AssetDatabase.IsValidFolder(KeysFolder))
        {
            AssetDatabase.CreateFolder("Assets/_Project/_Scripts/ScriptableObjects", "Keys");
        }
        foreach ((string asset, string itemName, string description) in Keys)
        {
            string path = $"{KeysFolder}/{asset}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, path);
                created = true;
            }
            SerializedObject serialized = new SerializedObject(item);
            serialized.FindProperty("itemName").stringValue = itemName;
            serialized.FindProperty("description").stringValue = description;
            // Key items can't be thrown away (RE style)
            serialized.FindProperty("discardable").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        AssetDatabase.SaveAssets();
        if (created)
        {
            ItemDatabaseBuilder.Refresh();
        }
    }

    static ItemData LoadKey(string asset)
    {
        ItemData key = AssetDatabase.LoadAssetAtPath<ItemData>($"{KeysFolder}/{asset}.asset");
        if (key == null)
        {
            Debug.LogError($"Build House: key '{asset}' not found in {KeysFolder}");
        }
        return key;
    }

    // Key lying on the floor, as a pickup
    static void PlaceKeyPickups(Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PickupPrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning($"Build House: pickup prefab not found at {PickupPrefabPath}, keys not placed");
            return;
        }
        foreach ((string key, Vector3 position) in KeyPickups)
        {
            KeyPickup(prefab, parent, key, position);
        }
    }

    // Small box pickup resting on a surface at the given point
    static GameObject KeyPickup(GameObject prefab, Transform parent, string key, Vector3 restPoint)
    {
        GameObject pickup = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        pickup.name = $"Pickup_{key}";
        pickup.transform.localScale = Vector3.one * PickupSize;
        // The test pickup is a 1 m cube centered on its pivot
        pickup.transform.position = restPoint + Vector3.up * PickupSize / 2f;
        SerializedObject serialized = new SerializedObject(pickup.GetComponent<TestItem>());
        serialized.FindProperty("data").objectReferenceValue = LoadKey(key);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return pickup;
    }

    // ========================================================
    // PROPS (puzzles and clues)
    // ========================================================

    static void BuildProps(Transform parent, Dictionary<string, Transform> rooms, Transform items)
    {
        GameObject pickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PickupPrefabPath);

        // Clues: positions are relative to their room's floor
        foreach ((string name, string room, Vector3 center, Vector3 size, string text) in Clues)
        {
            float baseY = FloorHeight(FindPlan(room).floor);
            GameObject clue = Block(name, parent, center + Vector3.up * baseY, size);
            SerializedObject serialized = new SerializedObject(clue.AddComponent<ExamineText>());
            serialized.FindProperty("text").stringValue = text;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Study: desk against the east wall, drawer facing west, Iron Key inside
        GameObject desk = Block("Desk", parent, new Vector3(19.45f, 0.4f, 3f), new Vector3(0.9f, 0.8f, 1.6f));
        GameObject drawer = Block("Drawer", desk.transform, new Vector3(19.27f, 0.62f, 3f), new Vector3(0.5f, 0.14f, 0.56f));
        OpenMotion slide = drawer.AddComponent<OpenMotion>();
        SetMotion(slide, new Vector3(-0.4f, 0f, 0f), Vector3.zero);
        GameObject ironKey = KeyPickup(pickupPrefab, items, "IronKey", new Vector3(18.8f, 0.69f, 3f));
        CombinationLock deskLock = AddCombinationLock(desk, DrawerCode,
            new Vector3(17.9f, 1.15f, 3f), new Vector3(18.95f, 0.6f, 3f));
        WireOpening(deskLock, slide, ironKey);

        PlaceSafeRoomProps(parent);

        // Master bedroom: safe against the north wall, door facing south, Padlock Key inside
        float upper = FloorHeight(1);
        GameObject safe = Block("Safe", parent, new Vector3(4f, upper + 0.4f, 15.5f), new Vector3(0.8f, 0.8f, 0.8f));
        Transform safeHinge = new GameObject("DoorHinge").transform;
        safeHinge.SetParent(safe.transform, false);
        safeHinge.position = new Vector3(3.61f, upper + 0.4f, 15.08f);
        Block("SafeDoor", safeHinge, new Vector3(4f, upper + 0.4f, 15.08f), new Vector3(0.76f, 0.72f, 0.04f));
        OpenMotion swing = safeHinge.gameObject.AddComponent<OpenMotion>();
        SetMotion(swing, Vector3.zero, new Vector3(0f, 100f, 0f));
        GameObject padlockKey = KeyPickup(pickupPrefab, items, "PadlockKey", new Vector3(4f, upper + 0.25f, 14.98f));
        CombinationLock safeLock = AddCombinationLock(safe, SafeCode,
            new Vector3(4f, upper + 1.2f, 14.1f), new Vector3(4f, upper + 0.45f, 15.1f));
        WireOpening(safeLock, swing, padlockKey);
    }

    static void SetMotion(OpenMotion motion, Vector3 offset, Vector3 rotation)
    {
        SerializedObject serialized = new SerializedObject(motion);
        serialized.FindProperty("openOffset").vector3Value = offset;
        serialized.FindProperty("openRotation").vector3Value = rotation;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static CombinationLock AddCombinationLock(GameObject target, string code, Vector3 cameraPosition, Vector3 lookAt)
    {
        Transform cameraPoint = new GameObject("CameraPoint").transform;
        cameraPoint.SetParent(target.transform, false);
        cameraPoint.SetPositionAndRotation(cameraPosition, Quaternion.LookRotation(lookAt - cameraPosition));

        CombinationLock combination = target.AddComponent<CombinationLock>();
        target.GetComponent<UniqueId>().Regenerate();
        SerializedObject serialized = new SerializedObject(combination);
        serialized.FindProperty("code").stringValue = code;
        serialized.FindProperty("cameraPoint").objectReferenceValue = cameraPoint;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return combination;
    }

    // Solving opens the part and shows the hidden key; a save loaded after solving puts both in place at once.
    // The key starts inactive (an item already taken removes itself when it wakes up)
    static void WireOpening(CombinationLock combination, OpenMotion motion, GameObject hiddenKey)
    {
        hiddenKey.SetActive(false);
        UnityEvent solved = EventField(combination, "onSolved");
        UnityEventTools.AddPersistentListener(solved, motion.Open);
        UnityEventTools.AddBoolPersistentListener(solved, hiddenKey.SetActive, true);
        UnityEvent restored = EventField(combination, "onRestoredSolved");
        UnityEventTools.AddPersistentListener(restored, motion.SnapOpen);
        UnityEventTools.AddBoolPersistentListener(restored, hiddenKey.SetActive, true);
        EditorUtility.SetDirty(combination);
    }

    static UnityEvent EventField(Object owner, string field)
    {
        return (UnityEvent)owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
    }

    // Door leaf on the inside face of an outer wall, with no passage. With a key it's the exit: a lock puzzle
    // requiring the key ends the map (EscapeScreen). Otherwise it can only be examined (lockedMessage)
    static void BuildFakeDoor(OpeningPlan plan, Vector3 center, Vector3 inward, Transform parent)
    {
        Vector3 leafCenter = center + Vector3.up * 1.1f + inward * (WallThickness / 2f + 0.03f);
        Vector3 leafSize = plan.alongX ? new Vector3(1.2f, 2.2f, 0.06f) : new Vector3(0.06f, 2.2f, 1.2f);
        GameObject leaf = Block(plan.note, parent, leafCenter, leafSize);

        if (string.IsNullOrEmpty(plan.key))
        {
            SerializedObject examine = new SerializedObject(leaf.AddComponent<ExamineText>());
            examine.FindProperty("text").stringValue = plan.lockedMessage ?? "";
            examine.ApplyModifiedPropertiesWithoutUndo();
            return;
        }

        // Camera inside the room, looking at the lock beside the handle
        Vector3 lockPoint = leafCenter + Vector3.up * -0.1f;
        Transform cameraPoint = new GameObject("CameraPoint").transform;
        cameraPoint.SetParent(leaf.transform, false);
        cameraPoint.position = lockPoint + inward * 0.9f + Vector3.up * 0.35f;
        cameraPoint.rotation = Quaternion.LookRotation(lockPoint - cameraPoint.position);

        PuzzleObject puzzle = leaf.AddComponent<PuzzleObject>();
        leaf.GetComponent<UniqueId>().Regenerate();
        SerializedObject serialized = new SerializedObject(puzzle);
        SerializedProperty items = serialized.FindProperty("requiredItems");
        items.arraySize = 1;
        items.GetArrayElementAtIndex(0).FindPropertyRelative("item").objectReferenceValue = LoadKey(plan.key);
        items.GetArrayElementAtIndex(0).FindPropertyRelative("consume").boolValue = plan.consumeKey;
        serialized.FindProperty("cameraPoint").objectReferenceValue = cameraPoint;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        EscapeScreen ending = leaf.AddComponent<EscapeScreen>();
        UnityEventTools.AddPersistentListener(EventField(puzzle, "onSolved"), ending.Show);
        EditorUtility.SetDirty(puzzle);
    }

    // Same zone: under the zone's Connections. Between zones: ZoneConnections
    static Transform ConnectionParent(RoomPlan back, RoomPlan front, Dictionary<Zones, Transform> zones, Transform zoneConnections)
    {
        return back != null && front != null && back.zone == front.zone ? Group("Connections", zones[back.zone]) : zoneConnections;
    }

    static Passage BuildPassage(string name, Transform parent, Vector3 center, Quaternion rotation)
    {
        Passage passage = LevelObjectsMenu.BuildOpenPassage(name, parent, center, rotation);
        // The cut must reach into the wall ends on both sides, or a strip of floor joins the rooms
        NavMeshModifierVolume cut = passage.GetComponent<NavMeshModifierVolume>();
        cut.size = new Vector3(OpeningWidth + 0.4f, cut.size.y, cut.size.z);
        SinkCut(cut);
        return passage;
    }

    // The floor top is at the passage's base height: a cut starting there leaves the floor on its edge, uncut.
    // Starting it below the floor makes sure the floor is inside
    static void SinkCut(NavMeshModifierVolume cut)
    {
        const float Below = 0.5f;
        cut.center = new Vector3(cut.center.x, cut.center.y - Below / 2f, cut.center.z);
        cut.size = new Vector3(cut.size.x, cut.size.y + Below, cut.size.z);
    }

    // ========================================================
    // STAIRS
    // ========================================================

    // Solid wedge from the floor up to the next story. With topPassage, an open passage at the top edge
    // separates the room below from the room the stairs lead into
    static void BuildStair(StairPlan plan, Transform room, Dictionary<Zones, Transform> zones, Transform zoneConnections)
    {
        float baseY = FloorHeight(plan.floor);
        float rise = FloorHeight(plan.floor + 1) - baseY;
        bool alongZ = Mathf.Abs(plan.up.z) > 0.5f;
        float width = alongZ ? plan.rect.width : plan.rect.height;
        float length = alongZ ? plan.rect.height : plan.rect.width;
        Vector3 center = new Vector3(plan.rect.center.x, baseY, plan.rect.center.y);
        Quaternion rotation = Quaternion.LookRotation(plan.up);

        GameObject ramp = Wedge("Stairs", room, width, length, rise);
        ramp.AddComponent<WalkableSurface>();
        ramp.transform.SetPositionAndRotation(center, rotation);

        if (!plan.topPassage)
        {
            return;
        }

        // Passage on the top edge: side A on the ramp (one meter down it), side B on the floor above
        Vector3 top = center + plan.up * (length / 2f) + Vector3.up * rise;
        RoomPlan below = FindPlan(plan.room);
        RoomPlan above = RoomAt(plan.floor + 1, top.x + plan.up.x * 0.5f, top.z + plan.up.z * 0.5f);
        string name = $"Open_{below.name}_{above?.name} (stairs top)";
        Passage passage = BuildPassage(name, ConnectionParent(below, above, zones, zoneConnections), top, rotation);
        passage.SideA.localPosition += Vector3.down * (rise / length);
    }

    // Ramp mesh: width across X, rising along +Z over its length, pivot at the bottom center.
    // No bottom face and no floor under it (room hole): the NavMesh bake would find walkable floor inside it
    static GameObject Wedge(string name, Transform parent, float width, float length, float rise)
    {
        float w = width / 2f;
        float l = length / 2f;
        Vector3 b0 = new(-w, 0f, -l), b1 = new(w, 0f, -l), b2 = new(w, 0f, l), b3 = new(-w, 0f, l);
        Vector3 t2 = new(w, rise, l), t3 = new(-w, rise, l);
        Vector3[][] faces =
        {
            new[] { b0, t3, t2, b0, t2, b1 },   // slope
            new[] { b2, t2, t3, b2, t3, b3 },   // back
            new[] { b1, t2, b2 },               // right side
            new[] { b3, t3, b0 },               // left side
        };

        // Separate vertices per face for hard edges
        List<Vector3> positions = new();
        List<Face> faceList = new();
        foreach (Vector3[] triangles in faces)
        {
            int[] indices = new int[triangles.Length];
            for (int i = 0; i < triangles.Length; i++)
            {
                indices[i] = positions.Count;
                positions.Add(triangles[i]);
            }
            faceList.Add(new Face(indices));
        }

        ProBuilderMesh mesh = ProBuilderMesh.Create(positions, faceList);
        return Finish(mesh, name, parent);
    }

    // ========================================================
    // RAILINGS
    // ========================================================

    // Low wall around every floor hole, except on the edge where a stair arrives and where a wall already is
    static void BuildRailings(Transform parent)
    {
        foreach (RoomPlan room in Rooms)
        {
            float baseY = FloorHeight(room.floor);
            foreach (Rect hole in room.holes)
            {
                RailingEdge(parent, room, hole, true, hole.yMin, hole.xMin, hole.xMax, baseY);
                RailingEdge(parent, room, hole, true, hole.yMax, hole.xMin, hole.xMax, baseY);
                RailingEdge(parent, room, hole, false, hole.xMin, hole.yMin, hole.yMax, baseY);
                RailingEdge(parent, room, hole, false, hole.xMax, hole.yMin, hole.yMax, baseY);
            }
        }
    }

    static void RailingEdge(Transform parent, RoomPlan room, Rect hole, bool alongX, float line, float from, float to, float baseY)
    {
        // On the room's own wall
        if (alongX ? (line == room.rect.yMin || line == room.rect.yMax) : (line == room.rect.xMin || line == room.rect.xMax))
        {
            return;
        }
        // Where a stair from below arrives
        foreach (StairPlan stair in Stairs)
        {
            Vector2 topEdge = stair.rect.center + new Vector2(stair.up.x, stair.up.z) * ((Mathf.Abs(stair.up.z) > 0.5f ? stair.rect.height : stair.rect.width) / 2f);
            if (alongX ? Mathf.Approximately(topEdge.y, line) && Mathf.Abs(stair.up.z) > 0.5f
                       : Mathf.Approximately(topEdge.x, line) && Mathf.Abs(stair.up.x) > 0.5f)
            {
                if (hole.Overlaps(stair.rect))
                {
                    return;
                }
            }
        }

        float middle = (from + to) / 2f;
        Vector3 center = alongX ? new Vector3(middle, baseY + RailingHeight / 2f, line) : new Vector3(line, baseY + RailingHeight / 2f, middle);
        Vector3 size = alongX ? new Vector3(to - from, RailingHeight, RailingThickness) : new Vector3(RailingThickness, RailingHeight, to - from);
        Block("Railing", parent, center, size);
    }

    // ========================================================
    // PLAYER AND ENEMIES
    // ========================================================

    static void PlacePlayer()
    {
        GameObject player = FindRoot("Player");
        if (player == null)
        {
            Debug.LogWarning("Build House: no 'Player' at the scene root, put one in the hall");
            return;
        }
        // Keeps the prefab's own height above the floor
        player.transform.SetPositionAndRotation(new Vector3(PlayerStart.x, player.transform.position.y, PlayerStart.z), Quaternion.identity);
    }

    // The start Hollows, from HollowSpawns
    static void PlaceHollows()
    {
        Transform enemies = new GameObject("Enemies").transform;
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HollowPrefabPath);
        if (prefab == null)
        {
            return;
        }
        foreach ((string room, float x, float z, float yaw) in HollowSpawns)
        {
            GameObject hollow = (GameObject)PrefabUtility.InstantiatePrefab(prefab, enemies);
            hollow.name = $"Hollow_{room}";
            hollow.transform.SetPositionAndRotation(new Vector3(x, FloorHeight(FindPlan(room).floor), z), Quaternion.Euler(0f, yaw, 0f));
        }
    }

    // Act 4: Hollows waiting inactive on the way back to the exit, woken when the Padlock Key enters the
    // inventory (also on a save loaded after that). Moving them keeps the trigger working (it's on the group)
    static void PlaceAct4Hollows()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HollowPrefabPath);
        if (prefab == null)
        {
            return;
        }

        GameObject group = new GameObject("Act4Enemies");
        ItemTrigger trigger = group.AddComponent<ItemTrigger>();
        group.GetComponent<UniqueId>().Regenerate();
        SerializedObject serialized = new SerializedObject(trigger);
        serialized.FindProperty("item").objectReferenceValue = LoadKey("PadlockKey");
        serialized.ApplyModifiedPropertiesWithoutUndo();

        UnityEvent triggered = EventField(trigger, "onTriggered");
        UnityEvent restored = EventField(trigger, "onRestored");
        foreach (Vector3 spawn in Act4Spawns)
        {
            GameObject hollow = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
            hollow.transform.position = spawn;
            hollow.SetActive(false);
            UnityEventTools.AddBoolPersistentListener(triggered, hollow.SetActive, true);
            UnityEventTools.AddBoolPersistentListener(restored, hollow.SetActive, true);
        }
        EditorUtility.SetDirty(trigger);
    }

    // ========================================================
    // BLOCKS
    // ========================================================

    // Box as an editable ProBuilder mesh with a collider. Center and size are in world axes, whatever the parent's rotation
    static GameObject Block(string name, Transform parent, Vector3 center, Vector3 size)
    {
        GameObject block = Finish(ShapeGenerator.GenerateCube(PivotLocation.Center, size), name, parent);
        block.transform.SetPositionAndRotation(center, Quaternion.identity);
        return block;
    }

    static GameObject Finish(ProBuilderMesh mesh, string name, Transform parent)
    {
        mesh.SetMaterial(mesh.faces, BuiltinMaterials.defaultMaterial);
        mesh.ToMesh();
        mesh.Refresh();

        GameObject block = mesh.gameObject;
        block.name = name;
        block.transform.SetParent(parent, false);
        block.AddComponent<MeshCollider>().sharedMesh = block.GetComponent<MeshFilter>().sharedMesh;
        return block;
    }
}
