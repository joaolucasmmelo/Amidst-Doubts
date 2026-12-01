using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Hollow Model":
// imports the dismemberable Hollow (Models/Characters/Hollow.fbx, built by SourceArt/Hollow/build_hollow.py)
// as Humanoid with its own bone names mapped and the arms/legs put in a T-pose for the Avatar,
// gives it its materials, puts it in the Hollow prefab in place of the old model (keeping its place and Animator
// settings) and then runs the other Hollow setups in order (Rig, Legs, Body, Hitboxes, Animator). Safe to run again.
public static class HollowModelSetup
{
    const string ModelPath = "Assets/_Project/Models/Characters/Hollow.fbx";
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";
    const string TextureFolder = "Assets/_Project/Textures/Hollow/";
    const string MaterialFolder = "Assets/_Project/Materials/Enemies";
    const string ModelName = "Hollow Model";

    // Model bone -> Unity human bone (HumanTrait.BoneName)
    static readonly Dictionary<string, string> BodyBones = new()
    {
        { "hips", "Hips" }, { "spine", "Spine" }, { "chest", "Chest" }, { "neck", "Neck" }, { "head", "Head" },
        { "jaw", "Jaw" }, { "L_eye", "LeftEye" }, { "R_eye", "RightEye" },
    };

    static readonly (string model, string human)[] LimbBones =
    {
        ("shoulder", "Shoulder"), ("arm", "UpperArm"), ("elbow", "LowerArm"), ("wrist", "Hand"),
        ("leg", "UpperLeg"), ("knee", "LowerLeg"), ("ankle", "Foot"), ("foot", "Toes"),
    };

    static readonly (string model, string human)[] Fingers =
    {
        ("thumb", "Thumb"), ("point", "Index"), ("middle", "Middle"), ("ring", "Ring"), ("pink", "Little"),
    };

    static readonly string[] Phalanges = { "Proximal", "Intermediate", "Distal" };

    static readonly string[] FollowUpMenus =
    {
        "Tools/Amidst Doubts/Setup Hollow Rig",
        "Tools/Amidst Doubts/Setup Hollow Legs",
        "Tools/Amidst Doubts/Setup Hollow Body",
        "Tools/Amidst Doubts/Setup Hollow Hitboxes",
        "Tools/Amidst Doubts/Setup Hollow Animator",
        "Tools/Amidst Doubts/Setup Hollow Dismember",
    };

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Model")]
    static void Setup()
    {
        Avatar avatar = ConfigureModel();
        if (avatar == null || !avatar.isHuman)
        {
            EditorUtility.DisplayDialog("Setup Hollow Model", "The Humanoid Avatar wasn't built. Check the Console for the import errors.", "OK");
            return;
        }
        if (!SwapIntoPrefab(avatar))
        {
            return;
        }
        foreach (string menu in FollowUpMenus)
        {
            EditorApplication.ExecuteMenuItem(menu);
        }
        Debug.Log("Hollow model set up (and Rig, Legs, Body, Hitboxes, Animator run again)");
    }

    // ========================================================
    // IMPORT
    // ========================================================

    static Avatar ConfigureModel()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        if (importer == null)
        {
            Debug.LogError($"Model not found: {ModelPath}");
            return null;
        }
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.importNormals = ModelImporterNormals.Import;

        // Skeleton from the model as it is, arms and legs straightened into a T-pose
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        GameObject posed = Object.Instantiate(asset);
        try
        {
            posed.name = asset.name;
            PoseInT(posed.transform);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.humanDescription = new HumanDescription
            {
                human = HumanBones(posed.transform),
                skeleton = posed.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone
                {
                    name = t.name,
                    position = t.localPosition,
                    rotation = t.localRotation,
                    scale = t.localScale,
                }).ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };
        }
        finally
        {
            Object.DestroyImmediate(posed);
        }

        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Hollow"), SkinMaterial());
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Hollow_Gore"), GoreMaterial());
        importer.SaveAndReimport();
        return AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
    }

    static HumanBone[] HumanBones(Transform root)
    {
        var map = new Dictionary<string, string>(BodyBones);
        foreach ((string prefix, string side) in new[] { ("L_", "Left"), ("R_", "Right") })
        {
            foreach ((string model, string human) in LimbBones)
            {
                map[prefix + model] = side + human;
            }
            foreach ((string model, string human) in Fingers)
            {
                for (int i = 0; i < Phalanges.Length; i++)
                {
                    map[$"{prefix}{model}{i + 1}"] = $"{side} {human} {Phalanges[i]}";
                }
            }
        }

        var names = new HashSet<string>(root.GetComponentsInChildren<Transform>().Select(t => t.name));
        var bones = new List<HumanBone>();
        foreach (KeyValuePair<string, string> pair in map)
        {
            if (!names.Contains(pair.Key))
            {
                Debug.LogWarning($"Hollow model: bone '{pair.Key}' not found, '{pair.Value}' left unmapped");
                continue;
            }
            var bone = new HumanBone { boneName = pair.Key, humanName = pair.Value };
            bone.limit.useDefaultValues = true;
            bones.Add(bone);
        }
        return bones.ToArray();
    }

    // The model comes in an A-pose; the Avatar expects a T-pose (arms out level, legs straight down),
    // or every animation plays with the arms and legs off by the difference
    static void PoseInT(Transform root)
    {
        foreach (string side in new[] { "L_", "R_" })
        {
            Transform upperArm = Find(root, side + "arm");
            Transform lowerArm = Find(root, side + "elbow");
            Transform hand = Find(root, side + "wrist");
            Vector3 outward = new Vector3(Mathf.Sign((lowerArm.position - upperArm.position).x), 0f, 0f);
            Aim(upperArm, lowerArm, outward);
            Aim(lowerArm, hand, outward);

            Transform upperLeg = Find(root, side + "leg");
            Transform lowerLeg = Find(root, side + "knee");
            Transform foot = Find(root, side + "ankle");
            Aim(upperLeg, lowerLeg, Vector3.down);
            Aim(lowerLeg, foot, Vector3.down);
        }
    }

    // Rotates the bone so the direction to its child points along the target direction
    static void Aim(Transform bone, Transform child, Vector3 direction)
    {
        Vector3 current = child.position - bone.position;
        bone.rotation = Quaternion.FromToRotation(current, direction) * bone.rotation;
    }

    static Transform Find(Transform root, string name)
    {
        return root.GetComponentsInChildren<Transform>().First(t => t.name == name);
    }

    // ========================================================
    // MATERIALS (URP Lit)
    // ========================================================

    static Material SkinMaterial()
    {
        SetNormalMap("zombie1Normal");
        Material material = LoadOrCreate("M_Hollow");
        material.SetTexture("_BaseMap", Texture("zombie1Color"));
        material.SetTexture("_BumpMap", Texture("zombie1Normal"));
        material.EnableKeyword("_NORMALMAP");
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", 0.3f);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Flesh caps of the cuts: wet look
    static Material GoreMaterial()
    {
        Material material = LoadOrCreate("M_Hollow_Gore");
        material.SetTexture("_BaseMap", Texture("Hollow_Gore"));
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", 0.6f);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material LoadOrCreate(string name)
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
        {
            AssetDatabase.CreateFolder("Assets/_Project/Materials", "Enemies");
        }
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    static Texture2D Texture(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + name + ".png");
    }

    static void SetNormalMap(string name)
    {
        var importer = AssetImporter.GetAtPath(TextureFolder + name + ".png") as TextureImporter;
        if (importer != null && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }
    }

    // ========================================================
    // PREFAB
    // ========================================================

    // Replaces the model inside the Hollow prefab, keeping its place and Animator settings.
    // The old model's rigs and hitboxes go with it; the follow-up setups rebuild them on the new one
    static bool SwapIntoPrefab(Avatar avatar)
    {
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Animator old = root.GetComponentInChildren<Animator>();
            Transform parent = old != null ? old.transform.parent : root.transform;
            Vector3 position = old != null ? old.transform.localPosition : new Vector3(0f, -0.9f, 0f);
            Quaternion rotation = old != null ? old.transform.localRotation : Quaternion.identity;
            int sibling = old != null ? old.transform.GetSiblingIndex() : 0;
            RuntimeAnimatorController controller = old != null ? old.runtimeAnimatorController : null;
            AnimatorCullingMode culling = old != null ? old.cullingMode : AnimatorCullingMode.AlwaysAnimate;
            AnimatorUpdateMode update = old != null ? old.updateMode : AnimatorUpdateMode.Normal;
            if (old != null)
            {
                Object.DestroyImmediate(old.gameObject);
            }

            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, parent);
            model.name = ModelName;
            model.transform.SetLocalPositionAndRotation(position, rotation);
            model.transform.localScale = Vector3.one;
            model.transform.SetSiblingIndex(sibling);

            Animator animator = model.GetComponent<Animator>();
            if (animator == null)
            {
                animator = model.AddComponent<Animator>();
            }
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = culling;
            animator.updateMode = update;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
