using UnityEditor;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Hollow Hitboxes": puts trigger capsules on the Hollow model's bones
// (head, neck, torso, arms, legs), each a child object "Hitbox_*" with a Hitbox telling its body part.
// Sizes are in meters (the bones' scale is undone). Safe to run again: old Hitbox_* objects are replaced
public static class HollowHitboxSetup
{
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";
    const string Prefix = "Hitbox_";

    // ==== SIZES (meters) ====
    const float HeadRadius = 0.11f;
    const float HeadCenterUp = 0.09f;
    const float NeckRadius = 0.06f;
    const float TorsoRadius = 0.15f;
    const float UpperArmRadius = 0.055f;
    const float LowerArmRadius = 0.045f;
    const float HandRadius = 0.045f;
    const float HandLength = 0.16f;
    const float UpperLegRadius = 0.085f;
    const float LowerLegRadius = 0.065f;
    const float FootRadius = 0.05f;
    const float FootLength = 0.18f;

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Hitboxes")]
    static void Setup()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Animator animator = root.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                EditorUtility.DisplayDialog("Setup Hollow Hitboxes", "The Hollow prefab needs a humanoid model (Animator with a Humanoid Avatar) inside it.", "OK");
                return;
            }
            if (root.GetComponent<EnemyHealth>() == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Hitboxes", "The Hollow prefab has no EnemyHealth.", "OK");
                return;
            }

            // Replace hitboxes from a previous run
            foreach (Hitbox old in root.GetComponentsInChildren<Hitbox>(true))
            {
                if (old != null && old.name.StartsWith(Prefix))
                {
                    Object.DestroyImmediate(old.gameObject);
                }
            }

            Transform model = animator.transform;
            Transform hips = Bone(animator, HumanBodyBones.Hips, ":Hips");
            Transform spine = Bone(animator, HumanBodyBones.Spine, ":Spine");
            Transform chest = Bone(animator, HumanBodyBones.Chest, ":Spine1");
            Transform upperChest = Bone(animator, HumanBodyBones.UpperChest, ":Spine2");
            Transform neck = Bone(animator, HumanBodyBones.Neck, ":Neck");
            Transform head = Bone(animator, HumanBodyBones.Head, ":Head");
            if (hips == null || spine == null || head == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Hitboxes", "Hips, Spine or Head not mapped in the model's Avatar.", "OK");
                return;
            }

            int count = 0;

            // ==== HEAD AND TORSO ====
            Vector3 headCenter = head.position + model.up * HeadCenterUp;
            count += AddCapsule(head, "Head", headCenter, headCenter, HeadRadius, BodyPart.Head);
            if (neck != null)
            {
                count += AddCapsule(neck, "Neck", neck.position, head.position, NeckRadius, BodyPart.Head);
            }

            Transform top = upperChest != null ? upperChest : chest;
            count += AddCapsule(hips, "Hips", hips.position, spine.position, TorsoRadius, BodyPart.Torso);
            if (chest != null)
            {
                count += AddCapsule(spine, "Spine", spine.position, chest.position, TorsoRadius, BodyPart.Torso);
            }
            if (top != null)
            {
                if (top != chest && chest != null)
                {
                    count += AddCapsule(chest, "Chest", chest.position, top.position, TorsoRadius, BodyPart.Torso);
                }
                // Up to the base of the neck, leaving the head to the head hitboxes
                Vector3 neckBase = neck != null ? neck.position : head.position;
                count += AddCapsule(top, "UpperChest", top.position, neckBase, TorsoRadius, BodyPart.Torso);
            }

            // ==== LIMBS ====
            count += AddLimb(animator, model, BodyPart.LeftArm, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                ":LeftArm", ":LeftForeArm", ":LeftHand", UpperArmRadius, LowerArmRadius, HandRadius, HandLength, false);
            count += AddLimb(animator, model, BodyPart.RightArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                ":RightArm", ":RightForeArm", ":RightHand", UpperArmRadius, LowerArmRadius, HandRadius, HandLength, false);
            count += AddLimb(animator, model, BodyPart.LeftLeg, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
                ":LeftUpLeg", ":LeftLeg", ":LeftFoot", UpperLegRadius, LowerLegRadius, FootRadius, FootLength, true);
            count += AddLimb(animator, model, BodyPart.RightLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
                ":RightUpLeg", ":RightLeg", ":RightFoot", UpperLegRadius, LowerLegRadius, FootRadius, FootLength, true);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"Setup Hollow Hitboxes: {count} hitboxes added to the Hollow prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // Upper bone to lower bone, lower bone to end bone, then the hand/foot: along the forearm for a
    // hand, forward along the model for a foot
    static int AddLimb(Animator animator, Transform model, BodyPart part, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones endBone,
        string upperSuffix, string lowerSuffix, string endSuffix, float upperRadius, float lowerRadius, float endRadius, float endLength, bool isLeg)
    {
        Transform upper = Bone(animator, upperBone, upperSuffix);
        Transform lower = Bone(animator, lowerBone, lowerSuffix);
        Transform end = Bone(animator, endBone, endSuffix);
        if (upper == null || lower == null || end == null)
        {
            Debug.LogWarning($"Setup Hollow Hitboxes: {part} bones not found, skipped");
            return 0;
        }

        string side = part.ToString();
        int count = 0;
        count += AddCapsule(upper, side + "Upper", upper.position, lower.position, upperRadius, part);
        count += AddCapsule(lower, side + "Lower", lower.position, end.position, lowerRadius, part);

        Vector3 direction = isLeg ? Vector3.ProjectOnPlane(model.forward, Vector3.up).normalized : (end.position - lower.position).normalized;
        count += AddCapsule(end, side + (isLeg ? "Foot" : "Hand"), end.position, end.position + direction * endLength, endRadius, part);
        return count;
    }

    // A capsule from one point to another (same point = sphere), as a child of the bone with the
    // bone's scale undone, so the numbers are meters
    static int AddCapsule(Transform bone, string name, Vector3 from, Vector3 to, float radius, BodyPart part)
    {
        GameObject box = new GameObject(Prefix + name);
        Transform boxTransform = box.transform;
        boxTransform.SetParent(bone, false);

        Vector3 axis = to - from;
        float length = axis.magnitude;
        Quaternion rotation = length > 0.001f ? Quaternion.FromToRotation(Vector3.up, axis / length) : bone.rotation;
        boxTransform.SetPositionAndRotation((from + to) * 0.5f, rotation);
        Vector3 scale = bone.lossyScale;
        boxTransform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);

        CapsuleCollider capsule = box.AddComponent<CapsuleCollider>();
        capsule.isTrigger = true;
        capsule.direction = 1;
        capsule.radius = radius;
        capsule.height = length + radius * 2f;
        capsule.center = Vector3.zero;

        box.AddComponent<Hitbox>().Setup(part);
        return 1;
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
}
