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
    const string BossPrefabPath = "Assets/_Project/Prefabs/Units/FirstBoss.prefab";
    // Act 4: the boss ambush. It waits in the Living Room behind its door to the Hall and bursts through it when the
    // player reaches the Hall (it replaces the Hollow that would spawn in the Hall)
    static readonly Vector3 Act4BossSpawn = new Vector3(6.6f, 0f, 3f);
    const float Act4BossYaw = 90f;
    const string Act4BossRoom = "Hall";
    const string Act4BossDoor = "Door_LivingRoom_Hall";

    // Clear height of a story; walls also go through the slab above (WallHeight + FloorThickness)
    const float WallHeight = 3f;
    const float WallThickness = 0.2f;
    const float FloorThickness = 0.2f;
    // Every door or opening takes a 2 m piece of wall
    const float OpeningWidth = 2f;
    // Open passages keep a lintel above this height
    const float OpeningHeight = 2.5f;
    // Visible stairs: steps of about this height (16 for a story)
    const float StepHeight = 0.2f;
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
        // On the pantry bookshelf (placed by hand, 2026-12-02; moved with the shelf to the south wall)
        ("BrassKey", new Vector3(15.021f, 1.284f, 12.461f)),
    };

    // Number codes: study drawer (hint on the living room painting) and master bedroom safe
    // (halves in the child's room and the sewing room)
    const string DrawerCode = "317";
    const string SafeCode = "0429";

    // Things to look at: name, room, center, size, text
    static readonly (string name, string room, Vector3 center, Vector3 size, string text)[] Clues =
    {
        ("Painting", "LivingRoom", new Vector3(0.13f, 1.6f, 4f), new Vector3(0.05f, 0.8f, 1.1f),
            "Uma paisagem a óleo numa moldura dourada. Alguém riscou três números na placa de latão da moldura: 3 1 7."),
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
        ("DiningRoom", 2.296f, 13.642f, 0f), // on the way to the kitchen
        ("Pantry", 15f, 13.8f, 0f),       // guarding the Brass Key in the narrow pantry
        ("Study", 16f, 4.5f, 90f),        // waiting behind the locked door
        ("Bathroom", 6.936f, 7.597f, 118.6f), // the only way into the master bedroom
        ("SewingRoom", 17f, 10.5f, 180f), // next to the safe's clue
        ("Kitchen", 11.5f, 15.2f, 200f),  // in the middle of the kitchen
    };

    // Items lying around: world prefab, room, x, z, quantity (0 = the prefab's own), height of the item's pivot above
    // the room's floor (on furniture) or OnFloor (resting on the floor). Positions as arranged by hand (2026-12-02)
    const string ItemPrefabsFolder = "Assets/_Project/Prefabs/Items/World";
    const float OnFloor = -1f;
    static readonly (string prefab, string room, float x, float z, int quantity, float height)[] ItemPickups =
    {
        ("Item_PistolAmmo", "Kitchen", 9f, 12.479f, 15, 0.772f),       // kitchen table
        ("Item_PistolAmmo", "MaidRoom", 17.513f, 17.685f, 10, 0.724f), // save desk
        ("Item_PistolAmmo", "Study", 18.36f, 5.573f, 15, 0.959f),      // bookshelf
        ("Item_PistolAmmo", "ChildRoom", 6.418f, 1.329f, 10, 0.426f),  // rocking chair
        ("Item_GreenHerb", "Restroom", 18f, 8f, 0, OnFloor),
        ("Item_GreenHerb", "DiningRoom", 4.563f, 11.923f, 0, 0.788f),  // dining table
        ("Item_GreenHerb", "UpperHall", 8.326f, 6.61f, 0, 0.933f),     // console
        ("Item_Serum", "GuestRoom", 16.93f, 3.503f, 0, 1.211f),        // commode
        ("Item_Ink", "MaidRoom", 16.46f, 17.256f, 2, 0.75f),           // save desk
        ("Item_Ink", "UpperHall", 8.417f, 7.196f, 1, 0.98f),           // console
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
        HouseMaterials.ClearCache();

        GameObject oldLevel = FindRoot("Level");
        // The room gizmos stay as they were (off by default: they clutter the Scene view)
        bool showRooms = false;
        if (oldLevel != null)
        {
            if (!EditorUtility.DisplayDialog("Build House",
                    "Rebuild the house? The whole Level object is replaced: hand edits made inside it are lost.", "Rebuild", "Cancel"))
            {
                return;
            }
            Map oldMap = oldLevel.GetComponent<Map>();
            if (oldMap != null)
            {
                showRooms = new SerializedObject(oldMap).FindProperty("showRooms").boolValue;
            }
            Object.DestroyImmediate(oldLevel);
        }
        DeleteOldBakeData();

        Map map = BuildLevel();
        SerializedObject mapSettings = new SerializedObject(map);
        mapSettings.FindProperty("showRooms").boolValue = showRooms;
        mapSettings.ApplyModifiedPropertiesWithoutUndo();
        SetupSceneLighting();
        PlacePlayer();
        // Kept when they already exist, so items and enemies moved by hand stay where they were put
        PlacePlacements(false);

        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        // Nothing selected: a selected NavMeshSurface draws the whole NavMesh over the scene
        Selection.activeGameObject = null;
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
            GameObject landing = Slab("Landing", rooms[room], rect, FloorHeight(plan.floor + 1));
            landing.AddComponent<WalkableSurface>();
            PaintSlab(landing, WoodMaterial, CeilingMaterial);
        }
        BuildRailings(Group("Railings", level.transform));
        BuildTrims(Group("Trims", level.transform));
        BuildLamps(Group("Lights", level.transform));
        PlaceFurniture(Group("Furniture", level.transform));

        // Free items are placed outside the Level (PlacePlacements); keys hidden in the drawer and the safe are
        // part of their puzzles, so they're rebuilt with them (inactive until solved, so the bake ignores them)
        Transform props = Group("Props", level.transform);
        BuildProps(props, rooms, props);
        PlaceCluePictures(Group("Furniture", level.transform), props);
        return map;
    }

    // ========================================================
    // ITEMS AND SAFE ROOMS
    // ========================================================

    // Pickups stay out of the Level (the NavMesh bake would cut them out of the floor)
    static void PlaceItems(Transform parent)
    {
        foreach ((string prefabName, string room, float x, float z, int quantity, float height) in ItemPickups)
        {
            GameObject item = PlaceOnFloor($"{ItemPrefabsFolder}/{prefabName}.prefab", parent, room, x, z, 0f);
            if (item != null && height >= 0f)
            {
                item.transform.position = new Vector3(x, FloorHeight(FindPlan(room).floor) + height, z);
            }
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
            GameObject placed = PlaceOnFloor($"{PropsFolder}/{prefabName}.prefab", parent, room, x, z, yaw);
            if (placed != null)
            {
                FurnitureSetup.AddNavBlocker(placed);
            }
        }
    }

    // Prefab instance with its lowest visible point resting on the room's floor (pivots differ between models)
    // height: where its lowest visible point goes, above the room's floor (on a table, on a wall). Hang (negative):
    // its top touches the ceiling instead
    static GameObject PlaceOnFloor(string path, Transform parent, string room, float x, float z, float yaw)
    {
        return PlaceOnFloor(path, parent, room, x, z, yaw, Vector3.one, 0f);
    }

    static GameObject PlaceOnFloor(string path, Transform parent, string room, float x, float z, float yaw, Vector3 scale, float height)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning($"Build House: prefab not found at {path}");
            return null;
        }
        float floorY = FloorHeight(FindPlan(room).floor);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.localScale = scale;
        instance.transform.SetPositionAndRotation(new Vector3(x, floorY, z), Quaternion.Euler(0f, yaw, 0f));

        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            float shift = height < 0f ? floorY + WallHeight - bounds.max.y : floorY + height - bounds.min.y;
            instance.transform.position += Vector3.up * shift;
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
            PaintSlab(Slab("Floor", room.transform, part, baseY), StyleOf(plan).floor, CeilingMaterial);
        }

        int top = plan.floor + plan.levels;
        if (!Covered(plan, top))
        {
            // The roof on top of it is not floor
            GameObject ceiling = Slab("Ceiling", room.transform, plan.rect, FloorHeight(top));
            PaintSlab(ceiling, ExteriorMaterial, CeilingMaterial);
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
                List<float> breaks = RoomBreaks(floor, alongX);

                float start = span.x;
                foreach (Vector2 cut in cuts)
                {
                    SplitWall(parent, alongX, line, start, cut.x, baseY, start == span.x, false, breaks);
                    start = cut.y;
                }
                SplitWall(parent, alongX, line, start, span.y, baseY, start == span.x, true, breaks);
            }
        }
    }

    // Where rooms start and end along the axis: a wall piece never crosses one, so each of its faces looks
    // into a single room and can take that room's wallpaper
    static List<float> RoomBreaks(int floor, bool alongX)
    {
        List<float> breaks = new();
        foreach (RoomPlan room in Rooms)
        {
            if (room.OnFloor(floor))
            {
                breaks.Add(alongX ? room.rect.xMin : room.rect.yMin);
                breaks.Add(alongX ? room.rect.xMax : room.rect.yMax);
            }
        }
        breaks.Sort();
        return breaks;
    }

    static void SplitWall(Transform parent, bool alongX, float line, float from, float to, float baseY,
        bool startIsEnd, bool endIsEnd, List<float> breaks)
    {
        float start = from;
        bool first = true;
        foreach (float at in breaks)
        {
            if (at <= start + 0.001f || at >= to - 0.001f)
            {
                continue;
            }
            WallPiece(parent, alongX, line, start, at, baseY, first && startIsEnd, false);
            start = at;
            first = false;
        }
        WallPiece(parent, alongX, line, start, to, baseY, first && startIsEnd, endIsEnd);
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
        GameObject wall = Block(alongX ? $"Wall_Z{line}" : $"Wall_X{line}", parent, center, size);
        PaintWall(wall, Mathf.RoundToInt(baseY / (WallHeight + FloorThickness)));
    }

    // Wall strip over an opening, from a height up to the top of the wall (through the slab)
    static void Header(Transform parent, OpeningPlan plan, Vector3 basePoint, float fromHeight)
    {
        float height = WallHeight + FloorThickness - fromHeight;
        Vector3 size = plan.alongX ? new Vector3(OpeningWidth, height, WallThickness) : new Vector3(WallThickness, height, OpeningWidth);
        GameObject header = Block("Header", parent, basePoint + Vector3.up * (fromHeight + height / 2f), size);
        PaintWall(header, plan.floor);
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
        // The prefab's wall gets each room's paper on its side; the leaf is wood
        PaintWall(door, plan.floor);
        Transform doorHinge = (Transform)new SerializedObject(door.GetComponentInChildren<Door>()).FindProperty("hinge").objectReferenceValue;
        foreach (MeshRenderer leafRenderer in doorHinge.GetComponentsInChildren<MeshRenderer>())
        {
            if (leafRenderer.GetComponent<ProBuilderMesh>() == null)
            {
                leafRenderer.sharedMaterial = HouseMaterials.Get("DoorLeaf");
            }
        }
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
        SetLockMetal(plate, key.name);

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
        // With its model built (Props > Build Save Room Props), the key's own pickup lies there instead of a box
        ItemData data = LoadKey(key);
        if (data != null && data.WorldPrefab != null)
        {
            GameObject placed = (GameObject)PrefabUtility.InstantiatePrefab(data.WorldPrefab, parent);
            placed.name = $"Pickup_{key}";
            placed.transform.position = restPoint;
            return placed;
        }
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
            if (name == "Painting" || name == "Drawing")
            {
                // A picture frame model is what you see; this block only takes the examine
                // (Painting: Furniture table; Drawing: PlaceCluePictures)
                clue.GetComponent<MeshRenderer>().enabled = false;
            }
            if (name == "SewingTable")
            {
                Paint(clue, "WoodParquet");
            }
            SerializedObject serialized = new SerializedObject(clue.AddComponent<ExamineText>());
            serialized.FindProperty("text").stringValue = text;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Study: desk against the east wall, drawer facing west, Iron Key inside
        GameObject desk = Block("Desk", parent, new Vector3(19.45f, 0.4f, 3f), new Vector3(0.9f, 0.8f, 1.6f));
        GameObject drawer = Block("Drawer", desk.transform, new Vector3(19.27f, 0.62f, 3f), new Vector3(0.5f, 0.14f, 0.56f));
        Paint(desk, "WoodParquet");
        Paint(drawer, "WoodParquet");
        OpenMotion slide = drawer.AddComponent<OpenMotion>();
        SetMotion(slide, new Vector3(-0.4f, 0f, 0f), Vector3.zero);
        GameObject ironKey = KeyPickup(pickupPrefab, items, "IronKey", new Vector3(18.8f, 0.69f, 3f));
        CombinationLock deskLock = AddCombinationLock(desk, DrawerCode,
            new Vector3(17.9f, 1.15f, 3f), new Vector3(18.95f, 0.6f, 3f));
        WireOpening(deskLock, slide, ironKey);

        PlaceSafeRoomProps(parent);

        // Master bedroom: safe with the Padlock Key inside. Its door, the hidden key and the puzzle camera all
        // follow SafeCenter and SafeFront (the way its door faces)
        float upper = FloorHeight(1);
        Vector3 front = SafeFront.normalized;
        // Seen from the front, the hinge is on the left; the door swings toward the viewer
        Vector3 side = Vector3.Cross(front, Vector3.up);
        Vector3 safeCenter = new Vector3(SafeCenter.x, upper + 0.4f, SafeCenter.y);
        GameObject safe = Block("Safe", parent, safeCenter, new Vector3(0.8f, 0.8f, 0.8f));
        Transform safeHinge = new GameObject("DoorHinge").transform;
        safeHinge.SetParent(safe.transform, false);
        safeHinge.position = safeCenter - side * 0.39f + front * 0.42f;
        Vector3 doorSize = Abs(side) * 0.76f + Abs(front) * 0.04f + Vector3.up * 0.72f;
        Block("SafeDoor", safeHinge, safeCenter + front * 0.42f, doorSize);
        OpenMotion swing = safeHinge.gameObject.AddComponent<OpenMotion>();
        SetMotion(swing, Vector3.zero, new Vector3(0f, 100f, 0f));
        GameObject padlockKey = KeyPickup(pickupPrefab, items, "PadlockKey", safeCenter + front * 0.52f + Vector3.down * 0.15f);
        CombinationLock safeLock = AddCombinationLock(safe, SafeCode,
            safeCenter + front * 1.4f + Vector3.up * 0.8f, safeCenter + front * 0.4f + Vector3.up * 0.05f);
        WireOpening(safeLock, swing, padlockKey);
    }

    // Master bedroom safe, as moved by hand next to the bed: center on the floor plan, and its door facing east
    static readonly Vector2 SafeCenter = new Vector2(0.58f, 14.43f);
    static readonly Vector3 SafeFront = Vector3.right;

    static Vector3 Abs(Vector3 v)
    {
        return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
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
        Paint(leaf, "DoorLeafBlock");

        if (string.IsNullOrEmpty(plan.key))
        {
            SerializedObject examine = new SerializedObject(leaf.AddComponent<ExamineText>());
            examine.FindProperty("text").stringValue = plan.lockedMessage ?? "";
            examine.ApplyModifiedPropertiesWithoutUndo();
            return;
        }

        // Padlock near the leaf's free edge, in the key's metal (placeholder for a real model)
        Vector3 along = plan.alongX ? Vector3.right : Vector3.forward;
        Vector3 lockPoint = leafCenter + Vector3.up * -0.1f + along * 0.45f;
        Vector3 padlockSize = plan.alongX ? new Vector3(0.08f, 0.1f, 0.04f) : new Vector3(0.04f, 0.1f, 0.08f);
        GameObject padlock = Block("Padlock", leaf.transform, lockPoint + inward * 0.05f, padlockSize);
        SetLockMetal(padlock, plan.key);

        // Camera inside the room, looking at the padlock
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

        // What you walk on: the smooth ramp, as a collider only (no renderer), so the player glides up
        // instead of bumping on every step
        GameObject ramp = Wedge("StairsRamp", room, width, length, rise);
        ramp.AddComponent<WalkableSurface>();
        ramp.transform.SetPositionAndRotation(center, rotation);
        // (ProBuilder needs the renderer to exist: it is only switched off)
        ramp.GetComponent<MeshRenderer>().enabled = false;

        // What you see: real steps (also what the NavMesh bake reads, through its renderer). No collider
        int stepCount = Mathf.Max(1, Mathf.RoundToInt(rise / StepHeight));
        ProBuilderMesh stepsMesh = ShapeGenerator.GenerateStair(PivotLocation.Center, new Vector3(width, rise, length), stepCount, true);
        GameObject steps = Finish(stepsMesh, "Stairs", room);
        Object.DestroyImmediate(steps.GetComponent<MeshCollider>());
        steps.transform.SetPositionAndRotation(center + Vector3.up * rise / 2f, rotation);
        steps.AddComponent<WalkableSurface>();
        Paint(steps, WoodMaterial);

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
        Paint(Block("Railing", parent, center, size), WoodMaterial);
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
            if (InAct4BossRoom(spawn))
            {
                continue;
            }
            GameObject hollow = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
            hollow.transform.position = spawn;
            hollow.SetActive(false);
            UnityEventTools.AddBoolPersistentListener(triggered, hollow.SetActive, true);
            UnityEventTools.AddBoolPersistentListener(restored, hollow.SetActive, true);
        }
        PlaceAct4Boss(group, trigger);
        EditorUtility.SetDirty(trigger);
    }

    static bool InAct4BossRoom(Vector3 position)
    {
        RoomPlan hall = FindPlan(Act4BossRoom);
        return hall != null && hall.floor == 0 && position.y < 1.5f && hall.rect.Contains(new Vector2(position.x, position.z));
    }

    // One boss, switched off until its ambush (BossAmbush), plus the roar that wakes it (BossAwakening), on the group
    static void PlaceAct4Boss(GameObject group, ItemTrigger trigger)
    {
        BossBrain existing = group.GetComponentInChildren<BossBrain>(true);
        GameObject boss = existing != null ? existing.gameObject : null;
        if (boss == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"Build House: boss prefab not found at {BossPrefabPath} (run Tools > Amidst Doubts > Setup First Boss)");
                return;
            }
            boss = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
            boss.name = "FirstBoss";
        }
        Vector3 spawn = new Vector3(Act4BossSpawn.x, FloorHeight(0), Act4BossSpawn.z);
        Quaternion facing = Quaternion.Euler(0f, Act4BossYaw, 0f);
        boss.transform.SetPositionAndRotation(spawn, facing);
        boss.SetActive(false);
        // The ambush switches it on, not the key (an older setup did)
        RemoveListenersFor(EventField(trigger, "onTriggered"), boss);
        RemoveListenersFor(EventField(trigger, "onRestored"), boss);

        Transform wait = group.transform.Find("BossWaitPoint");
        if (wait == null)
        {
            wait = new GameObject("BossWaitPoint").transform;
            wait.SetParent(group.transform, false);
        }
        wait.SetPositionAndRotation(spawn, facing);

        Door door = null;
        // The Door component sits on a child of the object named after the rooms
        foreach (Door candidate in Object.FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            for (Transform t = candidate.transform; t != null; t = t.parent)
            {
                if (t.name.StartsWith(Act4BossDoor))
                {
                    door = candidate;
                    break;
                }
            }
        }
        Room hall = null;
        foreach (Room room in Object.FindObjectsByType<Room>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (room.name == Act4BossRoom)
            {
                hall = room;
            }
        }
        if (door == null || hall == null)
        {
            Debug.LogWarning($"Build House: {(door == null ? Act4BossDoor : Act4BossRoom)} not found, the boss ambush has no {(door == null ? "door" : "trigger room")}");
        }
        BossAmbush ambush = group.GetComponent<BossAmbush>();
        if (ambush == null) ambush = group.AddComponent<BossAmbush>();
        SerializedObject ambushSo = new SerializedObject(ambush);
        ambushSo.FindProperty("boss").objectReferenceValue = boss.GetComponent<BossBrain>();
        ambushSo.FindProperty("door").objectReferenceValue = door;
        ambushSo.FindProperty("triggerRoom").objectReferenceValue = hall;
        ambushSo.FindProperty("waitPoint").objectReferenceValue = wait;
        ambushSo.FindProperty("key").objectReferenceValue = LoadKey("PadlockKey");
        ambushSo.ApplyModifiedPropertiesWithoutUndo();

        BossAwakening awakening = group.GetComponent<BossAwakening>();
        if (awakening == null) awakening = group.AddComponent<BossAwakening>();
        SerializedObject serialized = new SerializedObject(awakening);
        serialized.FindProperty("key").objectReferenceValue = LoadKey("PadlockKey");
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    // Puts the boss ambush into the House scene that's already built, without rebuilding anything else: the Act 4
    // Hollow standing in the Hall goes (with its wake-up calls), the boss waits behind the Living Room door.
    // Safe to run again (it updates what's there)
    [MenuItem("Tools/Amidst Doubts/House/Setup Boss Ambush")]
    static void AddBossToAct4()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
        {
            EditorUtility.DisplayDialog("Add Boss", "Open the House scene first.", "OK");
            return;
        }
        GameObject group = FindRoot("Act4Enemies");
        ItemTrigger trigger = group != null ? group.GetComponent<ItemTrigger>() : null;
        if (trigger == null)
        {
            EditorUtility.DisplayDialog("Add Boss", "No Act4Enemies group in the scene.", "OK");
            return;
        }
        UnityEvent triggered = EventField(trigger, "onTriggered");
        UnityEvent restored = EventField(trigger, "onRestored");
        foreach (EnemyBrain hollow in group.GetComponentsInChildren<EnemyBrain>(true))
        {
            if (!InAct4BossRoom(hollow.transform.position))
            {
                continue;
            }
            RemoveListenersFor(triggered, hollow.gameObject);
            RemoveListenersFor(restored, hollow.gameObject);
            Debug.Log($"Add Boss: {hollow.name} in the {Act4BossRoom} removed (the boss takes its place)");
            Object.DestroyImmediate(hollow.gameObject);
        }
        PlaceAct4Boss(group, trigger);
        EditorUtility.SetDirty(trigger);
        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Setup Boss Ambush: after the Padlock Key, the boss waits behind the Living Room door and bursts into the Hall when the player gets there. Scene saved.");
    }

    static void RemoveListenersFor(UnityEvent unityEvent, Object target)
    {
        for (int i = unityEvent.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            if (unityEvent.GetPersistentTarget(i) == target)
            {
                UnityEventTools.RemovePersistentListener(unityEvent, i);
            }
        }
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

    // ========================================================
    // FURNITURE (Prefabs/Furniture, made by Setup Furniture)
    // ========================================================

    // Model id, room, x, z, facing (degrees around Y; the models' front is +Z: 0 faces north, 90 east, 180 south,
    // 270 west), height of its base above the room's floor (Hang = top against the ceiling), scale.
    // Inside the Level, so the NavMesh goes around it. Sizes (w x h x d, m): SourceArt/House/measure_models.py
    const float Hang = -1f;
    // Tops that small pieces stand on: kitchen table (WoodenTable_01 stretched x1.38), painted_wooden_nightstand
    // (also the washstands)
    const float KitchenTableTop = 0.76f;
    const float NightstandTop = 0.62f;
    const float WashstandTop = NightstandTop;
    static readonly (string model, string room, float x, float z, float yaw, float height, Vector3 scale)[] Furniture =
    {
        // Living room
        ("Sofa_01", "LivingRoom", 4f, 0.45f, 0f, 0f, Vector3.one),
        ("gothic_coffee_table", "LivingRoom", 4f, 2.2f, 0f, 0f, Vector3.one),
        ("ArmChair_01", "LivingRoom", 1.9f, 2.2f, 90f, 0f, Vector3.one),
        ("ArmChair_01", "LivingRoom", 6.1f, 2.2f, 270f, 0f, Vector3.one),
        ("vintage_grandfather_clock_01", "LivingRoom", 1f, 7.65f, 180f, 0f, Vector3.one),
        ("Chandelier_02", "LivingRoom", 4f, 4f, 0f, Hang, Vector3.one),
        // The clue painting: the frame model over the (hidden) examine block on the west wall
        ("fancy_picture_frame_01", "LivingRoom", 0.12f, 4f, 90f, 1.18f, Vector3.one * 1.8f),
        // Dining room (the table is a low one, stretched to dining height)
        ("WoodenTable_01", "DiningRoom", 4f, 12f, 0f, 0f, new Vector3(1f, 1.38f, 1f)),
        ("dining_chair_02", "DiningRoom", 3.5f, 11.25f, 0f, 0f, Vector3.one),
        ("dining_chair_02", "DiningRoom", 4.5f, 11.25f, 0f, 0f, Vector3.one),
        ("dining_chair_02", "DiningRoom", 3.5f, 12.75f, 180f, 0f, Vector3.one),
        ("dining_chair_02", "DiningRoom", 4.5f, 12.75f, 180f, 0f, Vector3.one),
        ("vintage_cabinet_01", "DiningRoom", 0.46f, 12f, 90f, 0f, Vector3.one),
        ("Chandelier_01", "DiningRoom", 4f, 12f, 0f, Hang, Vector3.one),
        // Hall
        ("ClassicConsole_01", "Hall", 8.42f, 6.5f, 90f, 0f, Vector3.one),
        ("ornate_mirror_01", "Hall", 8.12f, 6.5f, 90f, 1.15f, Vector3.one * 1.6f),
        ("vintage_oil_lamp", "Hall", 8.338f, 6.247f, 0f, 0.95f, Vector3.one),
        // Study
        ("wooden_bookshelf_worn", "Study", 16.2f, 5.59f, 180f, 0f, Vector3.one),
        ("wooden_bookshelf_worn", "Study", 18.4f, 5.59f, 180f, 0f, Vector3.one),
        ("ArmChair_01", "Study", 17.8f, 1.5f, 0f, 0f, Vector3.one),
        ("vintage_oil_lamp", "Study", 19.53f, 3.51f, 0f, 0.8f, Vector3.one),
        // Kitchen and pantry
        ("WoodenTable_01", "Kitchen", 9.1f, 12.45f, 0f, 0f, new Vector3(1f, 1.38f, 1f)),
        ("wooden_cutting_board", "Kitchen", 8.55f, 12.45f, 10f, KitchenTableTop, Vector3.one),
        ("pot_enamel_01", "Kitchen", 9.6f, 12.45f, 0f, KitchenTableTop, Vector3.one),
        ("painted_wooden_stool", "Kitchen", 8.7f, 13.2f, 180f, 0f, Vector3.one),
        ("painted_wooden_stool", "Kitchen", 9.6f, 13.2f, 190f, 0f, Vector3.one),
        ("painted_wooden_cabinet_02", "Kitchen", 8.62f, 17.52f, 180f, 0f, Vector3.one),
        ("painted_wooden_cabinet", "Kitchen", 13.57f, 14.7f, 270f, 0f, Vector3.one),
        // The pantry is 1.8 m wide: anything on its long walls splits the NavMesh into islands too small
        // to keep, so its only furniture is the shelf against the back (south) wall, facing the door
        ("wooden_bookshelf_worn", "Pantry", 15f, 12.39f, 0f, 0f, Vector3.one),
        // Restroom: washstand with jug and basin under a mirror (no bath models in Poly Haven)
        ("painted_wooden_nightstand", "Restroom", 19.63f, 7.6f, 270f, 0f, Vector3.one),
        ("jug_01", "Restroom", 19.63f, 7.5f, 250f, WashstandTop, Vector3.one),
        ("brass_pan_01", "Restroom", 19.6f, 7.75f, 200f, WashstandTop, Vector3.one),
        ("ornate_mirror_01", "Restroom", 19.88f, 7.6f, 270f, 1f, Vector3.one * 1.2f),
        ("wooden_bucket_01", "Restroom", 19.55f, 9.55f, 0f, 0f, Vector3.one),
        // Maid's room (safe room 1)
        ("old_bed_frame", "MaidRoom", 19.43f, 14.6f, 180f, 0f, Vector3.one),
        ("painted_wooden_nightstand", "MaidRoom", 19.6f, 15.9f, 270f, 0f, Vector3.one),
        ("painted_wooden_chair_01", "MaidRoom", 16.4f, 14.5f, 90f, 0f, Vector3.one),
        // Upper hall
        ("ClassicConsole_01", "UpperHall", 8.42f, 7f, 90f, 0f, Vector3.one),
        ("fancy_picture_frame_01", "UpperHall", 8.12f, 7f, 90f, 1.5f, Vector3.one * 1.2f),
        // Child's room
        ("old_bed_frame", "ChildRoom", 1.12f, 3.5f, 90f, 0f, Vector3.one),
        ("Rockingchair_01", "ChildRoom", 6.5f, 1.2f, 330f, 0f, Vector3.one),
        ("painted_wooden_nightstand", "ChildRoom", 0.38f, 2.55f, 90f, 0f, Vector3.one),
        ("alarm_clock_01", "ChildRoom", 0.38f, 2.55f, 90f, NightstandTop, Vector3.one),
        ("rubber_duck_toy", "ChildRoom", 2.8f, 1.5f, 30f, 0f, Vector3.one),
        ("wicker_basket_02", "ChildRoom", 7.65f, 5.72f, 200f, 0f, Vector3.one),
        // Bathroom: washstand under a mirror on the east wall; the west half is kept free for a bath
        ("painted_wooden_nightstand", "Bathroom", 7.63f, 8f, 270f, 0f, Vector3.one),
        ("jug_01", "Bathroom", 7.63f, 7.9f, 250f, WashstandTop, Vector3.one),
        ("brass_pan_01", "Bathroom", 7.6f, 8.15f, 200f, WashstandTop, Vector3.one),
        ("ornate_mirror_01", "Bathroom", 7.88f, 8f, 270f, 1f, Vector3.one * 1.2f),
        ("wooden_bucket_01", "Bathroom", 7.55f, 9.55f, 0f, 0f, Vector3.one),
        ("wicker_basket_02", "Bathroom", 4f, 9.74f, 180f, 0f, Vector3.one),
        ("painted_wooden_stool", "Bathroom", 6.9f, 6.35f, 0f, 0f, Vector3.one),
        // Master bedroom
        ("GothicBed_01", "MasterBedroom", 1.3f, 13f, 90f, 0f, Vector3.one),
        ("ClassicNightstand_01", "MasterBedroom", 0.33f, 11.85f, 90f, 0f, Vector3.one),
        ("GothicCabinet_01", "MasterBedroom", 5.5f, 15.3f, 180f, 0f, Vector3.one),
        ("GothicCommode_01", "MasterBedroom", 2.6f, 15.6f, 180f, 0f, Vector3.one),
        ("vintage_oil_lamp", "MasterBedroom", 0.58f, 14.42f, 0f, 0.8f, Vector3.one),
        // Guest room (safe room 2)
        ("GothicCommode_01", "GuestRoom", 17.3f, 3.59f, 180f, 0f, Vector3.one),
        ("painted_wooden_chair_01", "GuestRoom", 15f, 3.61f, 180f, 0f, Vector3.one),
        // Sewing room
        ("spinning_wheel_01", "SewingRoom", 18.123f, 8.051f, 0f, 0f, Vector3.one),
        ("vintage_oil_lamp", "SewingRoom", 17.4f, 8.1f, 0f, 0.8f, Vector3.one),
    };

    // Light fixtures among the models: a lamp light near one doesn't get the placeholder shade
    // Chandeliers stand for ceiling lights, oil lamps for low ones
    static bool FixtureNear(string room, float x, float z, bool ceiling)
    {
        foreach (var piece in Furniture)
        {
            bool fits = ceiling ? piece.model.StartsWith("Chandelier") : piece.model.Contains("oil_lamp");
            if (piece.room == room && fits && new Vector2(piece.x - x, piece.z - z).magnitude < 0.6f)
            {
                return true;
            }
        }
        return false;
    }

    static void PlaceFurniture(Transform parent)
    {
        // Prefabs remade every build: picks up texture or setup changes
        HashSet<string> ready = new();
        foreach (var piece in Furniture)
        {
            if (!ready.Contains(piece.model) && FurnitureSetup.Setup(piece.model))
            {
                ready.Add(piece.model);
            }
        }

        foreach (var piece in Furniture)
        {
            if (!ready.Contains(piece.model))
            {
                continue;
            }
            string path = $"{FurnitureSetup.PrefabsFolder}/{piece.model}.prefab";
            GameObject placed = PlaceOnFloor(path, parent, piece.room, piece.x, piece.z, piece.yaw, piece.scale, piece.height);
            if (placed != null)
            {
                placed.name = $"{piece.model}_{piece.room}";
            }
        }
    }

    // ========================================================
    // CLUE PICTURES (textures from SourceArt/House/make_clue_textures.py)
    // ========================================================

    const string ClueTexturesFolder = "Assets/_Project/Textures/Props";
    const string ClueMaterialsFolder = "Assets/_Project/Materials/Props";
    const string FramePrefabPath = FurnitureSetup.PrefabsFolder + "/fancy_picture_frame_01.prefab";
    const string ChildDrawingName = "ChildDrawingFrame";
    const string TornPhotoName = "TornPhoto";
    // The child's drawing: the frame model over the (hidden) Drawing examine block on the child's room south wall,
    // its canvas swapped for the crayon drawing. Frame at scale 1 is 0.6 x 0.46 m
    const float DrawingFrameScale = 1.15f;
    const float DrawingFrameBase = 1.13f;
    static readonly Vector3 DrawingFrameSpot = new Vector3(4f, 0f, 0.12f);
    // The torn photo lying on the sewing table (examined through the table), clear of the oil lamp
    static readonly Vector3 TornPhotoSpot = new Vector3(16.6f, 0f, 7.8f);
    const float TornPhotoYaw = 24f;
    // Width in meters; the height follows the texture's proportions
    const float TornPhotoWidth = 0.6f;
    const float SewingTableTop = 0.8f;

    // Places (or replaces) the two clue pictures of the upper floor in an existing House, without rebuilding it
    [MenuItem("Tools/Amidst Doubts/Place Clue Pictures")]
    static void PlaceCluePicturesMenu()
    {
        if (!OpenHouseScene())
        {
            return;
        }
        GameObject level = FindRoot("Level");
        if (level == null)
        {
            EditorUtility.DisplayDialog("Place Clue Pictures", "No Level in the House scene. Run Build House first.", "OK");
            return;
        }
        Transform props = Group("Props", level.transform);
        HideDrawingBlock(props);
        PlaceCluePictures(Group("Furniture", level.transform), props);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("Place Clue Pictures: child's drawing and torn photo placed. Save the scene (Ctrl+S)");
    }

    // Replaces only the furniture (the Furniture table) and the clue pictures in an existing House, then saves and
    // runs Bake Map (furniture shapes the NavMesh). Walls, doors, props, lights, items and enemies stay as they are;
    // furniture moved by hand goes back to where the table says (copy hand moves into the table first)
    [MenuItem("Tools/Amidst Doubts/Rebuild House Furniture")]
    static void RebuildFurnitureMenu()
    {
        if (!OpenHouseScene())
        {
            return;
        }
        GameObject level = FindRoot("Level");
        Map map = level != null ? level.GetComponent<Map>() : null;
        if (map == null)
        {
            EditorUtility.DisplayDialog("Rebuild House Furniture", "No Level with a Map in the House scene. Run Build House first.", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Rebuild House Furniture",
                "Replace all the furniture with the Furniture table of the House builder, then save and bake? " +
                "Furniture moved by hand goes back to where the table says. Nothing else in the house changes.", "Rebuild", "Cancel"))
        {
            return;
        }

        Transform furniture = Group("Furniture", level.transform);
        for (int i = furniture.childCount - 1; i >= 0; i--)
        {
            Object.DestroyImmediate(furniture.GetChild(i).gameObject);
        }
        PlaceFurniture(furniture);
        Transform props = Group("Props", level.transform);
        HideDrawingBlock(props);
        PlaceCluePictures(furniture, props);

        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = null;
        MapBaker.BakeMap(map);
        Debug.Log("Rebuild House Furniture: done. Bake Map is running; check the Console for its report");
    }

    // The Drawing examine block is shown by the frame model in front of it
    static void HideDrawingBlock(Transform props)
    {
        Transform drawing = props.Find("Drawing");
        if (drawing != null && drawing.TryGetComponent(out MeshRenderer block))
        {
            block.enabled = false;
        }
    }

    static void PlaceCluePictures(Transform furniture, Transform props)
    {
        foreach (Transform parent in new[] { furniture, props })
        {
            foreach (string old in new[] { ChildDrawingName, TornPhotoName })
            {
                Transform existing = parent.Find(old);
                if (existing != null)
                {
                    Object.DestroyImmediate(existing.gameObject);
                }
            }
        }

        // Child's drawing: same frame as the living room painting, with the drawing on its canvas
        if (FurnitureSetup.Setup("fancy_picture_frame_01"))
        {
            GameObject frame = PlaceOnFloor(FramePrefabPath, furniture, "ChildRoom", DrawingFrameSpot.x, DrawingFrameSpot.z, 0f,
                Vector3.one * DrawingFrameScale, DrawingFrameBase);
            if (frame != null)
            {
                frame.name = ChildDrawingName;
                Material drawing = ClueMaterial("M_Clue_ChildDrawing", "T_Clue_ChildDrawing.jpg", false, 0.05f);
                foreach (Renderer renderer in frame.GetComponentsInChildren<Renderer>())
                {
                    Material[] slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] != null && slots[i].name.ToLowerInvariant().Contains("canvas"))
                        {
                            slots[i] = drawing;
                        }
                    }
                    renderer.sharedMaterials = slots;
                }
            }
        }

        // Torn photo: a flat quad on the sewing table, nothing to collide with (the table takes the examine)
        GameObject photo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        photo.name = TornPhotoName;
        Object.DestroyImmediate(photo.GetComponent<Collider>());
        photo.transform.SetParent(props, false);
        float floorY = FloorHeight(FindPlan("SewingRoom").floor);
        photo.transform.SetPositionAndRotation(TornPhotoSpot + Vector3.up * (floorY + SewingTableTop + 0.002f),
            Quaternion.Euler(90f, TornPhotoYaw, 0f));
        MeshRenderer photoRenderer = photo.GetComponent<MeshRenderer>();
        photoRenderer.sharedMaterial = ClueMaterial("M_Clue_TornPhoto", "T_Clue_TornPhoto.png", true, 0.3f);
        // The file's own size: the imported texture may be rescaled to a power of two
        float aspect = 0.7f;
        if (AssetImporter.GetAtPath($"{ClueTexturesFolder}/T_Clue_TornPhoto.png") is TextureImporter photoImporter)
        {
            photoImporter.GetSourceTextureWidthAndHeight(out int width, out int height);
            if (width > 0)
            {
                aspect = (float)height / width;
            }
        }
        photo.transform.localScale = new Vector3(TornPhotoWidth, TornPhotoWidth * aspect, 1f);
        photoRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        MovePhotoExamine();
    }

    // The photo's text used to be on the whole sewing table, so the key prompt sat over the middle of the table
    // (by Maggie's letter) instead of over the photo. The photo gets its own thin collider and the examine
    static bool MovePhotoExamine()
    {
        GameObject table = GameObject.Find("SewingTable");
        GameObject photo = GameObject.Find(TornPhotoName);
        ExamineText tableExamine = table != null ? table.GetComponent<ExamineText>() : null;
        if (photo == null || tableExamine == null)
        {
            return false;
        }
        string text = new SerializedObject(tableExamine).FindProperty("text").stringValue;
        BoxCollider box = photo.GetComponent<BoxCollider>();
        if (box == null) box = photo.AddComponent<BoxCollider>();
        // The quad lies flat (rotated 90 on X): its local Z is the thickness
        box.size = new Vector3(1f, 1f, 0.02f);
        box.center = Vector3.zero;
        ExamineText photoExamine = photo.GetComponent<ExamineText>();
        if (photoExamine == null) photoExamine = photo.AddComponent<ExamineText>();
        SerializedObject serialized = new SerializedObject(photoExamine);
        serialized.FindProperty("text").stringValue = text;
        serialized.FindProperty("promptHeight").floatValue = 0.06f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Object.DestroyImmediate(tableExamine);
        return true;
    }

    // Where the extra Kitchen Hollow waits: the open middle of the kitchen, away from the table and cabinets
    static readonly Vector3 KitchenHollowSpot = new Vector3(11.5f, 0f, 15.2f);
    const float KitchenHollowYaw = 200f;

    // The Pantry Hollow was moved by hand to another room: renamed after the room it now stands in, and a
    // second one added in the Kitchen (a copy of it, with its own save id). Works on the open scene and saves it
    [MenuItem("Tools/Amidst Doubts/House/Update Hollows (Pantry moved + Kitchen)")]
    static void UpdateHollows()
    {
        GameObject enemies = FindRoot("Enemies");
        if (enemies == null)
        {
            Debug.LogWarning("Update Hollows: open the House scene (no 'Enemies' at its root)");
            return;
        }
        Transform moved = enemies.transform.Find("Hollow_Pantry");
        if (moved != null)
        {
            RoomPlan room = RoomAt(moved.position);
            if (room == null)
            {
                Debug.LogWarning($"Update Hollows: no room found at {moved.position}, Hollow_Pantry kept its name");
            }
            else
            {
                Undo.RecordObject(moved.gameObject, "Rename Hollow");
                moved.name = $"Hollow_{room.name}";
                Debug.Log($"Update Hollows: Hollow_Pantry is in the {room.name} -> renamed {moved.name}");
            }
        }

        if (enemies.transform.Find("Hollow_Kitchen") == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HollowPrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("Update Hollows: Hollow prefab not found");
            }
            else
            {
                GameObject hollow = (GameObject)PrefabUtility.InstantiatePrefab(prefab, enemies.transform);
                hollow.name = "Hollow_Kitchen";
                Vector3 spot = KitchenHollowSpot + Vector3.up * FloorHeight(FindPlan("Kitchen").floor);
                if (UnityEngine.AI.NavMesh.SamplePosition(spot, out UnityEngine.AI.NavMeshHit hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas))
                {
                    spot = hit.position;
                }
                hollow.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, KitchenHollowYaw, 0f));
                UniqueId id = hollow.GetComponent<UniqueId>();
                if (id != null)
                {
                    id.Regenerate();
                }
                Undo.RegisterCreatedObjectUndo(hollow, "Add Kitchen Hollow");
                Debug.Log($"Update Hollows: Hollow_Kitchen placed at {spot}");
            }
        }
        EditorSceneManager.MarkSceneDirty(enemies.scene);
        EditorSceneManager.SaveScene(enemies.scene);
    }

    // The room (from the plan) whose floor area holds this point
    static RoomPlan RoomAt(Vector3 position)
    {
        foreach (RoomPlan room in Rooms)
        {
            float bottom = FloorHeight(room.floor) - 0.5f;
            float top = FloorHeight(room.floor + room.levels) - 0.5f;
            if (room.rect.Contains(new Vector2(position.x, position.z)) && position.y >= bottom && position.y < top)
            {
                return room;
            }
        }
        return null;
    }

    [MenuItem("Tools/Amidst Doubts/House/Fix Photo Prompt")]
    static void FixPhotoPrompt()
    {
        if (!MovePhotoExamine())
        {
            EditorUtility.DisplayDialog("Fix Photo Prompt", "Open the House scene (with the SewingTable examine still on the table).", "OK");
            return;
        }
        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Fix Photo Prompt: the torn photo has its own examine now. Scene saved.");
    }

    // URP Lit material for a clue texture (made once, updated on every run). cutout: the texture's alpha cuts holes
    static Material ClueMaterial(string name, string textureFile, bool cutout, float smoothness)
    {
        string texturePath = $"{ClueTexturesFolder}/{textureFile}";
        if (AssetImporter.GetAtPath(texturePath) is TextureImporter importer && cutout && !importer.alphaIsTransparency)
        {
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (texture == null)
        {
            Debug.LogWarning($"Place Clue Pictures: no texture at {texturePath} (run SourceArt/House/make_clue_textures.py)");
        }

        if (!AssetDatabase.IsValidFolder(ClueMaterialsFolder))
        {
            AssetDatabase.CreateFolder("Assets/_Project/Materials", "Props");
        }
        string path = $"{ClueMaterialsFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetTexture("_BaseMap", texture);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
        material.SetFloat("_Cutoff", 0.5f);
        if (cutout)
        {
            material.EnableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }
        else
        {
            material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = -1;
        }
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    // ========================================================
    // LIGHTING
    // ========================================================

    static readonly Color WarmLight = new Color(1f, 0.76f, 0.48f);
    static readonly Color CandleLight = new Color(1f, 0.62f, 0.32f);
    static readonly Color ColdLight = new Color(0.72f, 0.82f, 1f);

    // Practical lights (lamps): room, x, z, height of the light above the room's floor, color, intensity, range in
    // meters, flicker (0 = steady), shadows. Rooms not listed stay dark: only the player's near light shows them.
    // Positions and intensities as arranged by hand in the House scene (2026-12-02)
    static readonly (string room, float x, float z, float height, Color color, float intensity, float range, float flicker, bool shadows)[] Lamps =
    {
        ("Hall", 11f, 4.23f, 2.85f, WarmLight, 2.2f, 7f, 0.08f, true),
        ("LivingRoom", 4f, 4f, 2.83f, WarmLight, 2f, 6.3f, 0.15f, false),
        ("DiningRoom", 4f, 12f, 2.8f, WarmLight, 2f, 6f, 0.05f, true),
        ("Study", 19.53f, 3.51f, 1.06f, CandleLight, 1.1f, 4f, 0.1f, true),
        ("Restroom", 17f, 8f, 2.81f, ColdLight, 0.9f, 4.5f, 0.6f, false),
        ("ServiceHall", 11f, 11f, 2.55f, WarmLight, 0.7f, 5f, 0.2f, false),
        ("Kitchen", 11f, 15f, 2.82f, WarmLight, 1.1f, 5.5f, 0.45f, false),
        ("MaidRoom", 18f, 15f, 2.83f, WarmLight, 1.3f, 5f, 0f, false),
        // Service stairs (one room on two stories): bottom, and above the top landing
        ("ServiceStairs", 21f, 11.85f, 2.65f, CandleLight, 0.9f, 4f, 0.25f, false),
        ("ServiceStairs", 21f, 2.09f, 5.3f, CandleLight, 0.9f, 4f, 0.25f, false),
        ("UpperHall", 10f, 2f, 2.83f, WarmLight, 10f, 5.5f, 0.2f, false),
        ("UpperHall", 10f, 10.5f, 2.81f, WarmLight, 10f, 5f, 0.35f, false),
        ("UpperHall", 13.58f, 6.3f, 2.83f, WarmLight, 10f, 5.5f, 0.2f, false),
        ("ChildRoom", 1.01f, 5.82f, 2.76f, new Color(1f, 0.7f, 0.65f), 0.7f, 3f, 0.05f, false),
        ("Bathroom", 5.85f, 9.83f, 2.34f, CandleLight, 0.1f, 4f, 0.25f, false),
        ("Bathroom", 5.67f, 6.21f, 2.34f, CandleLight, 0.1f, 4f, 0.25f, false),
        ("MasterBedroom", 0.58f, 14.42f, 1.04f, CandleLight, 0.9f, 4f, 0.25f, false),
        ("MasterBedroom", 7.83f, 10.99f, 2.79f, CandleLight, 0.9f, 4f, 0.25f, false),
        ("GuestRoom", 17f, 2f, 2.85f, WarmLight, 1.3f, 5f, 0f, false),
        ("SewingRoom", 17f, 8f, 2.81f, WarmLight, 1.2f, 5f, 0.1f, true),
    };

    // Ambient: near black, a touch of blue; dark fog swallowing anything far away
    static readonly Color AmbientColor = new Color(0.018f, 0.02f, 0.028f);
    static readonly Color FogColor = new Color(0.008f, 0.008f, 0.01f);
    const float FogDensity = 0.09f;

    static void BuildLamps(Transform parent)
    {
        foreach (var lamp in Lamps)
        {
            float floorY = FloorHeight(FindPlan(lamp.room).floor);
            Vector3 position = new Vector3(lamp.x, floorY + lamp.height, lamp.z);

            GameObject lightObject = new GameObject($"Lamp_{lamp.room}");
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.position = position;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = lamp.color;
            light.intensity = lamp.intensity;
            light.range = lamp.range;
            light.shadows = lamp.shadows ? LightShadows.Soft : LightShadows.None;
            if (lamp.flicker > 0f)
            {
                SerializedObject flicker = new SerializedObject(lightObject.AddComponent<CandleFlicker>());
                flicker.FindProperty("baseIntensity").floatValue = lamp.intensity;
                flicker.FindProperty("flicker").floatValue = lamp.flicker;
                flicker.FindProperty("speed").floatValue = lamp.flicker > 0.4f ? 14f : 6f;
                flicker.ApplyModifiedPropertiesWithoutUndo();
            }

            // Visible source: a small glowing shade (placeholder until real lamps), unless a chandelier or oil lamp
            // model is there. The light sits just outside it, so the shade doesn't block it
            bool ceiling = lamp.height > 2f;
            if (FixtureNear(lamp.room, lamp.x, lamp.z, ceiling))
            {
                continue;
            }
            Vector3 shadeCenter = position + Vector3.up * (ceiling ? 0.15f : -0.15f);
            GameObject shade = Block("Shade", lightObject.transform, shadeCenter, ceiling ? new Vector3(0.35f, 0.12f, 0.35f) : new Vector3(0.18f, 0.22f, 0.18f));
            Object.DestroyImmediate(shade.GetComponent<MeshCollider>());
            ProBuilderMesh mesh = shade.GetComponent<ProBuilderMesh>();
            mesh.SetMaterial(mesh.faces, HouseMaterials.GetGlow($"Lamp{ColorUtility.ToHtmlStringRGB(lamp.color)}", lamp.color, 2f));
            mesh.ToMesh();
            mesh.Refresh();
        }
    }

    // Scene-wide: no sun, dark ambient and fog, and the player's near light (RE7 style)
    static void SetupSceneLighting()
    {
        GameObject sun = FindRoot("Directional Light");
        if (sun != null)
        {
            sun.SetActive(false);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = AmbientColor;
        RenderSettings.skybox = null;
        RenderSettings.reflectionIntensity = 0.15f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogDensity = FogDensity;

        GameObject lighting = FindRoot("HouseLighting");
        if (lighting == null)
        {
            lighting = new GameObject("HouseLighting");
            lighting.AddComponent<PlayerNearLight>();
        }
        // PS1 screen look for this scene (the full screen pass is added to the URP renderers once)
        PS1EffectSetup.Setup();
        if (lighting.GetComponent<PS1Effect>() == null)
        {
            lighting.AddComponent<PS1Effect>();
        }
    }

    // ========================================================
    // TRIMS (baseboards and door casings)
    // ========================================================

    const float BaseboardHeight = 0.16f;
    const float BaseboardDepth = 0.025f;
    const float CasingWidth = 0.1f;
    const float CasingDepth = 0.035f;
    // Wood paneling on the lower part of the walls of the formal rooms, topped by a rail (behind the baseboard
    // and the casings, which stick out further)
    static readonly HashSet<string> WainscotRooms = new() { "Hall", "DiningRoom", "Study", "MasterBedroom" };
    const float WainscotHeight = 1f;
    const float WainscotDepth = 0.015f;
    const float RailHeight = 0.06f;
    const float RailDepth = 0.03f;
    // The door prefab's opening (its leaf size)
    const float DoorOpeningWidth = 1.2f;
    const float DoorOpeningHeight = 2.2f;

    // Every room gets a baseboard along the inside of its walls, broken at doors and openings, and a casing
    // framing each door/opening on its side. Built from the plan, not from the wall meshes
    static void BuildTrims(Transform parent)
    {
        foreach (RoomPlan room in Rooms)
        {
            Rect r = room.rect;
            TrimEdge(parent, room, true, r.yMin, r.xMin, r.xMax, 1f);
            TrimEdge(parent, room, true, r.yMax, r.xMin, r.xMax, -1f);
            TrimEdge(parent, room, false, r.xMin, r.yMin, r.yMax, 1f);
            TrimEdge(parent, room, false, r.xMax, r.yMin, r.yMax, -1f);
        }
    }

    // One wall of a room, seen from inside: inward is +1 or -1 along the axis across the wall
    static void TrimEdge(Transform parent, RoomPlan room, bool alongX, float line, float from, float to, float inward)
    {
        float baseY = FloorHeight(room.floor);
        // Gaps along the wall: openings, and floor holes the baseboard would float over
        List<Vector2> gaps = new();
        foreach (OpeningPlan opening in Openings)
        {
            if (opening.floor != room.floor || opening.alongX != alongX || !Mathf.Approximately(opening.line, line)
                || opening.center <= from || opening.center >= to)
            {
                continue;
            }
            bool open = opening.type == Opening.Open;
            float width = open ? OpeningWidth : DoorOpeningWidth;
            float height = open ? OpeningHeight : DoorOpeningHeight;
            gaps.Add(new Vector2(opening.center - width / 2f, opening.center + width / 2f));
            Casing(parent, alongX, line, inward, opening.center, width, height, baseY);
        }
        float boardPlane = line + inward * (WallThickness / 2f + BaseboardDepth / 2f);
        foreach (Rect hole in room.holes)
        {
            bool overHole = alongX ? boardPlane > hole.yMin && boardPlane < hole.yMax : boardPlane > hole.xMin && boardPlane < hole.xMax;
            if (overHole)
            {
                gaps.Add(alongX ? new Vector2(hole.xMin, hole.xMax) : new Vector2(hole.yMin, hole.yMax));
            }
        }
        gaps.Sort((a, b) => a.x.CompareTo(b.x));

        float start = from;
        foreach (Vector2 gap in gaps)
        {
            Baseboard(parent, alongX, boardPlane, start, Mathf.Max(start, gap.x), baseY);
            Wainscot(parent, room, alongX, line, inward, start, Mathf.Max(start, gap.x), baseY);
            start = Mathf.Max(start, gap.y);
        }
        Baseboard(parent, alongX, boardPlane, start, to, baseY);
        Wainscot(parent, room, alongX, line, inward, start, to, baseY);
    }

    static void Wainscot(Transform parent, RoomPlan room, bool alongX, float line, float inward, float from, float to, float baseY)
    {
        if (!WainscotRooms.Contains(room.name) || to - from < 0.05f)
        {
            return;
        }
        float middle = (from + to) / 2f;
        float panelPlane = line + inward * (WallThickness / 2f + WainscotDepth / 2f);
        Vector3 panelCenter = alongX ? new Vector3(middle, baseY + WainscotHeight / 2f, panelPlane) : new Vector3(panelPlane, baseY + WainscotHeight / 2f, middle);
        Vector3 panelSize = alongX ? new Vector3(to - from, WainscotHeight, WainscotDepth) : new Vector3(WainscotDepth, WainscotHeight, to - from);
        GameObject panel = Block("Wainscot", parent, panelCenter, panelSize);
        Object.DestroyImmediate(panel.GetComponent<MeshCollider>());
        Paint(panel, "Wainscot");

        float railPlane = line + inward * (WallThickness / 2f + RailDepth / 2f);
        float railY = baseY + WainscotHeight + RailHeight / 2f - 0.01f;
        Vector3 railCenter = alongX ? new Vector3(middle, railY, railPlane) : new Vector3(railPlane, railY, middle);
        Vector3 railSize = alongX ? new Vector3(to - from, RailHeight, RailDepth) : new Vector3(RailDepth, RailHeight, to - from);
        TrimBlock("ChairRail", parent, railCenter, railSize);
    }

    static void Baseboard(Transform parent, bool alongX, float plane, float from, float to, float baseY)
    {
        if (to - from < 0.05f)
        {
            return;
        }
        float middle = (from + to) / 2f;
        Vector3 center = alongX ? new Vector3(middle, baseY + BaseboardHeight / 2f, plane) : new Vector3(plane, baseY + BaseboardHeight / 2f, middle);
        Vector3 size = alongX ? new Vector3(to - from, BaseboardHeight, BaseboardDepth) : new Vector3(BaseboardDepth, BaseboardHeight, to - from);
        TrimBlock("Baseboard", parent, center, size);
    }

    // Two posts and a head around an opening, on one face of the wall
    static void Casing(Transform parent, bool alongX, float line, float inward, float center, float width, float height, float baseY)
    {
        float plane = line + inward * (WallThickness / 2f + CasingDepth / 2f);
        foreach (float side in new[] { -1f, 1f })
        {
            float along = center + side * (width / 2f + CasingWidth / 2f);
            Vector3 postCenter = alongX ? new Vector3(along, baseY + height / 2f, plane) : new Vector3(plane, baseY + height / 2f, along);
            Vector3 postSize = alongX ? new Vector3(CasingWidth, height, CasingDepth) : new Vector3(CasingDepth, height, CasingWidth);
            TrimBlock("CasingPost", parent, postCenter, postSize);
        }
        float headWidth = width + CasingWidth * 2f;
        Vector3 headCenter = alongX
            ? new Vector3(center, baseY + height + CasingWidth / 2f, plane)
            : new Vector3(plane, baseY + height + CasingWidth / 2f, center);
        Vector3 headSize = alongX ? new Vector3(headWidth, CasingWidth, CasingDepth) : new Vector3(CasingDepth, CasingWidth, headWidth);
        TrimBlock("CasingHead", parent, headCenter, headSize);
    }

    // Thin trim: no collider (nothing should snag on it)
    static void TrimBlock(string name, Transform parent, Vector3 center, Vector3 size)
    {
        GameObject block = Block(name, parent, center, size);
        Object.DestroyImmediate(block.GetComponent<MeshCollider>());
        Paint(block, "Trim");
    }

    // ========================================================
    // MATERIALS (HouseMaterials names)
    // ========================================================

    // Room: floor, walls. Rooms not listed use DefaultStyle
    static readonly Dictionary<string, (string floor, string walls)> RoomStyles = new()
    {
        { "Hall", ("MarbleChecker", "VictorianTeal") },
        { "LivingRoom", ("WoodParquet", "VictorianWine") },
        { "DiningRoom", ("WoodParquet", "VictorianMustard") },
        { "Study", ("WoodParquet", "Morris") },
        { "Restroom", ("BathTiles", "PlasterStained") },
        { "Kitchen", ("KitchenChecker", "BrickPlaster") },
        { "Pantry", ("KitchenChecker", "BrickPlaster") },
        { "ServiceHall", ("WoodFloorWorn", "BrickPlaster") },
        { "MaidRoom", ("WoodFloorWorn", "BrickPlaster") },
        { "ServiceStairs", ("WoodFloorWorn", "BrickPlaster") },
        { "ChildRoom", ("WoodFloorWorn", "VictorianRose") },
        { "Bathroom", ("BathTiles", "PlasterStained") },
        { "MasterBedroom", ("WoodFloorWorn", "VictorianGreen") },
        { "UpperHall", ("WoodFloorWorn", "VictorianDusty") },
        { "GuestRoom", ("WoodFloorWorn", "VictorianTeal") },
        { "SewingRoom", ("WoodFloorWorn", "Morris") },
    };
    static readonly (string floor, string walls) DefaultStyle = ("WoodFloorWorn", "PlasterStained");
    const string CeilingMaterial = "PlasterStained";
    const string ExteriorMaterial = "BrickPlaster";
    const string WoodMaterial = "WoodFloorWorn";

    static (string floor, string walls) StyleOf(RoomPlan room)
    {
        return room != null && RoomStyles.TryGetValue(room.name, out var style) ? style : DefaultStyle;
    }

    // Lock plates and padlocks in the metal of the key that opens them (key asset name)
    static readonly Dictionary<string, (Color color, float smoothness)> KeyMetals = new()
    {
        { "BrassKey", (new Color(0.72f, 0.55f, 0.22f), 0.55f) },
        { "IronKey", (new Color(0.22f, 0.22f, 0.24f), 0.3f) },
        { "PadlockKey", (new Color(0.6f, 0.08f, 0.06f), 0.45f) },
    };

    static void SetLockMetal(GameObject block, string keyAsset)
    {
        if (!KeyMetals.TryGetValue(keyAsset, out var metal))
        {
            return;
        }
        ProBuilderMesh mesh = block.GetComponent<ProBuilderMesh>();
        mesh.SetMaterial(mesh.faces, HouseMaterials.GetMetal(keyAsset, metal.color, metal.smoothness));
        mesh.ToMesh();
        mesh.Refresh();
    }

    // Whole block in one material (stairs, railings, furniture)
    static void Paint(GameObject block, string material)
    {
        ProBuilderMesh mesh = block.GetComponent<ProBuilderMesh>();
        if (mesh == null)
        {
            return;
        }
        mesh.SetMaterial(mesh.faces, HouseMaterials.Get(material));
        mesh.ToMesh();
        mesh.Refresh();
    }

    // Slab: top face (floor), bottom face (ceiling of the story below), edges in plaster
    static void PaintSlab(GameObject block, string top, string bottom)
    {
        PaintFaces(block, (center, normal) => normal.y > 0.5f ? top : normal.y < -0.5f ? bottom : CeilingMaterial);
    }

    // Wall: each vertical face shows the paper of the room it faces (outside: exterior plaster)
    static void PaintWall(GameObject block, int floor)
    {
        PaintFaces(block, (center, normal) =>
        {
            if (Mathf.Abs(normal.y) > 0.5f)
            {
                return CeilingMaterial;
            }
            Vector3 point = center + normal * 0.3f;
            RoomPlan room = RoomAt(floor, point.x, point.z);
            return room != null ? StyleOf(room).walls : ExteriorMaterial;
        });
    }

    // Groups the faces by the material the picker gives them (from each face's world center and normal)
    static void PaintFaces(GameObject block, System.Func<Vector3, Vector3, string> pick)
    {
        ProBuilderMesh mesh = block.GetComponent<ProBuilderMesh>();
        if (mesh == null)
        {
            return;
        }
        Transform t = mesh.transform;
        IList<Vector3> positions = mesh.positions;
        Dictionary<string, List<Face>> groups = new();
        foreach (Face face in mesh.faces)
        {
            Vector3 center = Vector3.zero;
            foreach (int index in face.distinctIndexes)
            {
                center += positions[index];
            }
            center = t.TransformPoint(center / face.distinctIndexes.Count);
            Vector3 normal = t.TransformDirection(UnityEngine.ProBuilder.Math.Normal(mesh, face)).normalized;
            string material = pick(center, normal);
            if (!groups.TryGetValue(material, out List<Face> list))
            {
                list = new List<Face>();
                groups[material] = list;
            }
            list.Add(face);
        }
        foreach (var pair in groups)
        {
            mesh.SetMaterial(pair.Value, HouseMaterials.Get(pair.Key));
        }
        mesh.ToMesh();
        mesh.Refresh();
    }
}
