using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;

// Adds "Tools > Amidst Doubts > Setup Hollow Legs": builds the leg rig on the Hollow model
// (LegRig with a Two Bone IK per leg, foot targets and knee hints) and an EnemyLegs on the prefab root.
// Measures the feet in the bind pose, so run it on the model as imported. Safe to run again: the old LegRig is replaced
public static class HollowLegSetup
{
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";
    const string RigName = "LegRig";
    // How far in front of the knee the hint sits (tells the IK which way the knee bends)
    const float HintDistance = 0.5f;

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Legs")]
    static void Setup()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Animator animator = root.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                EditorUtility.DisplayDialog("Setup Hollow Legs", "The Hollow prefab needs a humanoid model (Animator with a Humanoid Avatar) inside it.", "OK");
                return;
            }

            Transform model = animator.transform;
            Transform leftUpper = Bone(animator, HumanBodyBones.LeftUpperLeg, ":LeftUpLeg");
            Transform leftLower = Bone(animator, HumanBodyBones.LeftLowerLeg, ":LeftLeg");
            Transform leftFoot = Bone(animator, HumanBodyBones.LeftFoot, ":LeftFoot");
            Transform rightUpper = Bone(animator, HumanBodyBones.RightUpperLeg, ":RightUpLeg");
            Transform rightLower = Bone(animator, HumanBodyBones.RightLowerLeg, ":RightLeg");
            Transform rightFoot = Bone(animator, HumanBodyBones.RightFoot, ":RightFoot");
            if (leftUpper == null || leftLower == null || leftFoot == null || rightUpper == null || rightLower == null || rightFoot == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Legs", "Leg bones not mapped in the model's Avatar.", "OK");
                return;
            }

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
            // After the body rig (the IK fixes the legs on the moved hips), before the look rig
            int bodyIndex = builder.layers.FindIndex(layer => layer.rig != null && layer.rig.name == "BodyRig");
            builder.layers.Insert(bodyIndex + 1, new RigLayer(rig));

            Transform leftTarget = AddLeg(rigObject.transform, "Left", leftUpper, leftLower, leftFoot, model);
            Transform rightTarget = AddLeg(rigObject.transform, "Right", rightUpper, rightLower, rightFoot, model);

            EnemyLegs legs = root.GetComponent<EnemyLegs>();
            if (legs == null)
            {
                legs = root.AddComponent<EnemyLegs>();
            }
            SerializedObject serialized = new SerializedObject(legs);
            serialized.FindProperty("legRig").objectReferenceValue = rig;
            serialized.FindProperty("model").objectReferenceValue = model;
            serialized.FindProperty("leftTarget").objectReferenceValue = leftTarget;
            serialized.FindProperty("rightTarget").objectReferenceValue = rightTarget;
            serialized.FindProperty("leftRest").vector3Value = model.InverseTransformPoint(leftFoot.position);
            serialized.FindProperty("rightRest").vector3Value = model.InverseTransformPoint(rightFoot.position);
            serialized.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"Setup Hollow Legs: LegRig built (ankles at {model.InverseTransformPoint(leftFoot.position)} / {model.InverseTransformPoint(rightFoot.position)}) and EnemyLegs added to the Hollow prefab");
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

    // Fallback when the Avatar can't be read outside Play mode: Mixamo bones end in ":LeftFoot" etc.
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

    // Target starts on the ankle facing the body's forward, so the foot keeps its own bind rotation as offset
    static Transform AddLeg(Transform parent, string side, Transform upper, Transform lower, Transform foot, Transform model)
    {
        Transform target = new GameObject(side + "FootTarget").transform;
        target.SetParent(parent, false);
        target.SetPositionAndRotation(foot.position, model.rotation);

        Transform hint = new GameObject(side + "KneeHint").transform;
        hint.SetParent(parent, false);
        hint.position = lower.position + model.forward * HintDistance;

        GameObject ikObject = new GameObject(side + "LegIK");
        ikObject.transform.SetParent(parent, false);
        TwoBoneIKConstraint ik = ikObject.AddComponent<TwoBoneIKConstraint>();
        ik.weight = 1f;

        ref TwoBoneIKConstraintData data = ref ik.data;
        data.root = upper;
        data.mid = lower;
        data.tip = foot;
        data.target = target;
        data.hint = hint;
        data.targetPositionWeight = 1f;
        data.targetRotationWeight = 1f;
        data.hintWeight = 1f;
        data.maintainTargetPositionOffset = false;
        data.maintainTargetRotationOffset = true;
        return target;
    }
}
