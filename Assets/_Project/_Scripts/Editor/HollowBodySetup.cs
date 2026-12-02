using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;

// Adds "Tools > Amidst Doubts > Setup Hollow Body": builds the body rig on the Hollow model
// (BodyRig with an additive Override Transform on hips, spine, chest, upper arms and forearms) and an
// EnemyBody on the prefab root. BodyRig goes first in the RigBuilder so the leg IK and the head aim
// work on the moved body. Needs Setup Hollow Legs first. Safe to run again: the old BodyRig is replaced
public static class HollowBodySetup
{
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";
    const string RigName = "BodyRig";

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Body")]
    static void Setup()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Animator animator = root.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                EditorUtility.DisplayDialog("Setup Hollow Body", "The Hollow prefab needs a humanoid model (Animator with a Humanoid Avatar) inside it.", "OK");
                return;
            }
            if (root.GetComponent<EnemyLegs>() == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Body", "Run Tools > Amidst Doubts > Setup Hollow Legs first (the body follows the legs).", "OK");
                return;
            }

            Transform hips = Bone(animator, HumanBodyBones.Hips, ":Hips");
            Transform spine = Bone(animator, HumanBodyBones.Spine, ":Spine");
            Transform chest = Bone(animator, HumanBodyBones.Chest, ":Spine1");
            Transform leftUpperArm = Bone(animator, HumanBodyBones.LeftUpperArm, ":LeftArm");
            Transform rightUpperArm = Bone(animator, HumanBodyBones.RightUpperArm, ":RightArm");
            Transform leftLowerArm = Bone(animator, HumanBodyBones.LeftLowerArm, ":LeftForeArm");
            Transform rightLowerArm = Bone(animator, HumanBodyBones.RightLowerArm, ":RightForeArm");
            if (hips == null || spine == null || leftUpperArm == null || rightUpperArm == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Body", "Hips, Spine or arm bones not mapped in the model's Avatar.", "OK");
                return;
            }

            Transform model = animator.transform;
            RigBuilder builder = model.GetComponent<RigBuilder>();
            if (builder == null)
            {
                builder = model.gameObject.AddComponent<RigBuilder>();
            }

            // Replace an old rig from a previous run
            Transform old = model.Find(RigName);
            if (old != null)
            {
                builder.layers.RemoveAll(layer => layer.rig == null || layer.rig.transform == old);
                Object.DestroyImmediate(old.gameObject);
            }

            GameObject rigObject = new GameObject(RigName);
            rigObject.transform.SetParent(model, false);
            Rig rig = rigObject.AddComponent<Rig>();
            rig.weight = 1f;
            builder.layers.Insert(0, new RigLayer(rig));

            EnemyBody body = root.GetComponent<EnemyBody>();
            if (body == null)
            {
                body = root.AddComponent<EnemyBody>();
            }
            SerializedObject serialized = new SerializedObject(body);
            serialized.FindProperty("hips").objectReferenceValue = AddOffset(rigObject.transform, "HipsOffset", hips, true);
            serialized.FindProperty("spine").objectReferenceValue = AddOffset(rigObject.transform, "SpineOffset", spine, false);
            serialized.FindProperty("chest").objectReferenceValue = AddOffset(rigObject.transform, "ChestOffset", chest, false);
            serialized.FindProperty("leftUpperArm").objectReferenceValue = AddOffset(rigObject.transform, "LeftArmOffset", leftUpperArm, false);
            serialized.FindProperty("rightUpperArm").objectReferenceValue = AddOffset(rigObject.transform, "RightArmOffset", rightUpperArm, false);
            serialized.FindProperty("leftLowerArm").objectReferenceValue = AddOffset(rigObject.transform, "LeftForeArmOffset", leftLowerArm, false);
            serialized.FindProperty("rightLowerArm").objectReferenceValue = AddOffset(rigObject.transform, "RightForeArmOffset", rightLowerArm, false);
            serialized.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log("Setup Hollow Body: BodyRig built and EnemyBody added to the Hollow prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static Transform Bone(Animator animator, HumanBodyBones bone, string suffix)
    {
        return animator.GetBoneTransform(bone) ?? FindBone(animator.transform, suffix);
    }

    // Fallback when the Avatar can't be read outside Play mode: Mixamo bones end in ":Hips" etc.
    static Transform FindBone(Transform root, string suffix)
    {
        foreach (Transform bone in root.GetComponentsInChildren<Transform>())
        {
            if (bone.name.EndsWith(suffix))
            {
                return bone;
            }
        }
        return null;
    }

    // Pivot space with no source: the position/rotation set by EnemyBody are added to the animated pose
    static OverrideTransform AddOffset(Transform parent, string name, Transform bone, bool movePosition)
    {
        if (bone == null)
        {
            return null;
        }
        GameObject offsetObject = new GameObject(name);
        offsetObject.transform.SetParent(parent, false);
        OverrideTransform offset = offsetObject.AddComponent<OverrideTransform>();
        offset.weight = 1f;

        ref OverrideTransformData data = ref offset.data;
        data.constrainedObject = bone;
        data.sourceObject = null;
        data.space = OverrideTransformData.Space.Pivot;
        data.position = Vector3.zero;
        data.rotation = Vector3.zero;
        data.positionWeight = movePosition ? 1f : 0f;
        data.rotationWeight = 1f;
        return offset;
    }
}
