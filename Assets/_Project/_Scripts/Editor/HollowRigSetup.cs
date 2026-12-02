using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;

// Adds "Tools > Amidst Doubts > Setup Hollow Rig": builds the Animation Rigging setup on the Hollow model
// (RigBuilder + LookRig with Multi-Aim on neck and head) and an EnemyLook on the prefab root.
// Safe to run again: the old LookRig is replaced
public static class HollowRigSetup
{
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";
    const string RigName = "LookRig";
    const float NeckWeight = 0.35f;
    const float HeadWeight = 0.9f;
    // Max degrees each bone turns toward the target (keeps the neck human)
    const float NeckLimit = 40f;
    const float HeadLimit = 60f;

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Rig")]
    static void Setup()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Animator animator = root.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                EditorUtility.DisplayDialog("Setup Hollow Rig", "The Hollow prefab needs a humanoid model (Animator with a Humanoid Avatar) inside it.", "OK");
                return;
            }

            Transform head = animator.GetBoneTransform(HumanBodyBones.Head) ?? FindBone(animator.transform, ":Head");
            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck) ?? FindBone(animator.transform, ":Neck");
            if (head == null || neck == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Rig", "Head or Neck bone not mapped in the model's Avatar.", "OK");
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
            rig.weight = 0f;
            builder.layers.Add(new RigLayer(rig));

            // Starts right in front of the face, so the offsets kept at bind time are almost none
            Transform target = new GameObject("LookTarget").transform;
            target.SetParent(rigObject.transform, false);
            target.position = head.position + root.transform.forward * 2f;

            Vector3 forward = root.transform.forward;
            AddAim(rigObject.transform, "NeckAim", neck, target, NeckWeight, NeckLimit, forward);
            AddAim(rigObject.transform, "HeadAim", head, target, HeadWeight, HeadLimit, forward);

            EnemyLook look = root.GetComponent<EnemyLook>();
            if (look == null)
            {
                look = root.AddComponent<EnemyLook>();
            }
            SerializedObject serialized = new SerializedObject(look);
            serialized.FindProperty("lookRig").objectReferenceValue = rig;
            serialized.FindProperty("lookTarget").objectReferenceValue = target;
            serialized.FindProperty("head").objectReferenceValue = head;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"Setup Hollow Rig: LookRig built (neck '{neck.name}', head '{head.name}') and EnemyLook added to the Hollow prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // Fallback when the Avatar can't be read outside Play mode: Mixamo bones end in ":Head", ":Neck"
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

    // The aim axis is the bone's local axis that points most along the body's forward, the up axis the one that
    // points most up: bones from different rigs point different ways (Mixamo: Z forward; Blender: Y along the bone).
    // A fixed Z made the new model's head look straight up. Aim also keeps the small offset from its bind pose
    static void AddAim(Transform parent, string name, Transform bone, Transform target, float weight, float limit, Vector3 forward)
    {
        GameObject aimObject = new GameObject(name);
        aimObject.transform.SetParent(parent, false);
        MultiAimConstraint aim = aimObject.AddComponent<MultiAimConstraint>();
        aim.weight = weight;

        ref MultiAimConstraintData data = ref aim.data;
        data.constrainedObject = bone;
        WeightedTransformArray sources = new WeightedTransformArray();
        sources.Add(new WeightedTransform(target, 1f));
        data.sourceObjects = sources;
        data.maintainOffset = true;
        data.aimAxis = ClosestAxis(bone, forward, null);
        data.upAxis = ClosestAxis(bone, Vector3.up, data.aimAxis);
        data.worldUpType = MultiAimConstraintData.WorldUpType.None;
        data.constrainedXAxis = true;
        data.constrainedYAxis = true;
        data.constrainedZAxis = true;
        data.limits = new Vector2(-limit, limit);
        Debug.Log($"Setup Hollow Rig: {name} on '{bone.name}' aims its {data.aimAxis} axis, up {data.upAxis}");
    }

    // Local axis of the bone (±X, ±Y, ±Z) closest to a world direction, skipping the one already used for aiming
    static MultiAimConstraintData.Axis ClosestAxis(Transform bone, Vector3 direction, MultiAimConstraintData.Axis? exclude)
    {
        (MultiAimConstraintData.Axis axis, Vector3 world)[] axes =
        {
            (MultiAimConstraintData.Axis.X, bone.right), (MultiAimConstraintData.Axis.X_NEG, -bone.right),
            (MultiAimConstraintData.Axis.Y, bone.up), (MultiAimConstraintData.Axis.Y_NEG, -bone.up),
            (MultiAimConstraintData.Axis.Z, bone.forward), (MultiAimConstraintData.Axis.Z_NEG, -bone.forward),
        };
        MultiAimConstraintData.Axis best = MultiAimConstraintData.Axis.Z;
        float bestDot = float.MinValue;
        foreach ((MultiAimConstraintData.Axis axis, Vector3 world) in axes)
        {
            // the up axis can't be the aim axis or its opposite
            if (exclude.HasValue && SameLine(axis, exclude.Value))
            {
                continue;
            }
            float dot = Vector3.Dot(world, direction);
            if (dot > bestDot)
            {
                bestDot = dot;
                best = axis;
            }
        }
        return best;
    }

    static bool SameLine(MultiAimConstraintData.Axis a, MultiAimConstraintData.Axis b)
    {
        return a.ToString().TrimEnd('_', 'N', 'E', 'G') == b.ToString().TrimEnd('_', 'N', 'E', 'G');
    }
}
