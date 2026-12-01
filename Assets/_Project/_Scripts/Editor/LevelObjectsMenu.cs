using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// Adds "GameObject > Amidst Doubts" entries that build level objects already wired up,
// so every door/passage in every scene is set up the same way
public static class LevelObjectsMenu
{
    const float DefaultWidth = 1.5f;
    const float DefaultHeight = 2.5f;
    const float LeafThickness = 0.2f;
    // Walls run along world Z, so passages are turned to cross them along X
    static readonly Quaternion DefaultRotation = Quaternion.Euler(0f, 90f, 0f);
    // How far each side point sits from the passage center. Has to clear the cut floor plus the agent radius
    const float SideDistance = 1f;
    // Depth of the floor strip removed from the NavMesh under the passage
    const float CutDepth = 0.4f;

    [MenuItem("GameObject/Amidst Doubts/Door", false, 10)]
    static void CreateDoor(MenuCommand command)
    {
        GameObject root = CreatePassageRoot("Door", command);
        Door door = root.AddComponent<Door>();

        // Hinge on the left edge, leaf rotates around it
        Transform hinge = new GameObject("Hinge").transform;
        hinge.SetParent(root.transform, false);
        hinge.localPosition = new Vector3(-DefaultWidth / 2f, 0f, 0f);

        GameObject leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leaf.name = "Leaf";
        leaf.transform.SetParent(hinge, false);
        leaf.transform.localPosition = new Vector3(DefaultWidth / 2f, DefaultHeight / 2f, 0f);
        leaf.transform.localScale = new Vector3(DefaultWidth, DefaultHeight, LeafThickness);

        // Trigger that detects the player getting close
        BoxCollider trigger = root.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = new Vector3(0f, DefaultHeight / 2f, 0f);
        trigger.size = new Vector3(DefaultWidth, DefaultHeight, SideDistance * 3f);

        SerializedObject serialized = new SerializedObject(door);
        serialized.FindProperty("hinge").objectReferenceValue = hinge;
        AssignSides(serialized, root.transform);
        serialized.ApplyModifiedPropertiesWithoutUndo();

        Finish(root);
    }

    [MenuItem("GameObject/Amidst Doubts/Open Passage", false, 11)]
    static void CreateOpenPassage(MenuCommand command)
    {
        GameObject root = CreatePassageRoot("OpenPassage", command);
        Passage passage = root.AddComponent<Passage>();

        SerializedObject serialized = new SerializedObject(passage);
        AssignSides(serialized, root.transform);
        serialized.ApplyModifiedPropertiesWithoutUndo();

        Finish(root);
    }

    // Open passage placed by code (House builder). The passage crosses along the rotation's forward
    public static Passage BuildOpenPassage(string name, Transform parent, Vector3 position, Quaternion rotation)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(position, rotation);
        AddPassageParts(root);
        Passage passage = root.AddComponent<Passage>();

        SerializedObject serialized = new SerializedObject(passage);
        AssignSides(serialized, root.transform);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return passage;
    }

    // Root with the side points, the NavMeshLink and the volume that cuts the floor
    static GameObject CreatePassageRoot(string name, MenuCommand command)
    {
        GameObject root = new GameObject(name);
        GameObjectUtility.SetParentAndAlign(root, command.context as GameObject);
        if (command.context == null && SceneView.lastActiveSceneView != null)
        {
            root.transform.position = SceneView.lastActiveSceneView.pivot;
        }
        root.transform.localRotation = DefaultRotation;
        AddPassageParts(root);
        return root;
    }

    static void AddPassageParts(GameObject root)
    {
        Transform sideA = new GameObject("SideA").transform;
        sideA.SetParent(root.transform, false);
        sideA.localPosition = new Vector3(0f, 0f, -SideDistance);

        Transform sideB = new GameObject("SideB").transform;
        sideB.SetParent(root.transform, false);
        sideB.localPosition = new Vector3(0f, 0f, SideDistance);

        NavMeshModifierVolume cut = root.AddComponent<NavMeshModifierVolume>();
        cut.center = new Vector3(0f, DefaultHeight / 2f, 0f);
        cut.size = new Vector3(DefaultWidth + 0.4f, DefaultHeight, CutDepth);
        cut.area = NavMesh.GetAreaFromName("Not Walkable");

        NavMeshLink link = root.AddComponent<NavMeshLink>();
        link.startTransform = sideA;
        link.endTransform = sideB;
        link.width = DefaultWidth;
        link.bidirectional = true;
    }

    static void AssignSides(SerializedObject serialized, Transform root)
    {
        serialized.FindProperty("sideA").objectReferenceValue = root.Find("SideA");
        serialized.FindProperty("sideB").objectReferenceValue = root.Find("SideB");
    }

    static void Finish(GameObject root)
    {
        Undo.RegisterCreatedObjectUndo(root, "Create " + root.name);
        Selection.activeGameObject = root;
    }
}
