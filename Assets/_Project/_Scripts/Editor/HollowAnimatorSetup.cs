using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Hollow Animator": rebuilds AC_Hollow (Idle/Walk blend tree by Speed,
// Fall that moves on to a looping Crawl) and wires it into the Hollow prefab with an EnemyAnimator.
// The fall and crawl files are imported as Humanoid with the Hollow Model's Avatar and played in place.
// Run again after changing the clips (to try another fall, change FallPath)
public static class HollowAnimatorSetup
{
    const string Folder = "Assets/_Project/Animations/Enemies/Hollow";
    const string ControllerPath = Folder + "/AC_Hollow.controller";
    const string IdlePath = Folder + "/Hollow Idle.fbx";
    const string WalkPath = Folder + "/Hollow Walk.fbx";
    const string FallPath = Folder + "/zombie scream.fbx";
    const string CrawlPath = Folder + "/Hollow Crawl.fbx";
    const string ModelPath = "Assets/_Project/Models/Characters/Hollow Model.fbx";
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";
    // Part of the fall played before fading into the crawl, and the fade length (seconds)
    const float FallExitTime = 0.85f;
    const float FallToCrawlFade = 0.4f;

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Animator")]
    static void Setup()
    {
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
        if (avatar == null)
        {
            EditorUtility.DisplayDialog("Setup Hollow Animator", $"No Avatar found in {ModelPath} (the model is kept out of the repo: see context/ANIMATION_SYSTEM.md).", "OK");
            return;
        }
        ImportAsHumanoid(FallPath, avatar, false);
        ImportAsHumanoid(CrawlPath, avatar, true);

        AnimationClip idle = FirstClip(IdlePath);
        AnimationClip walk = FirstClip(WalkPath);
        AnimationClip fall = FirstClip(FallPath);
        AnimationClip crawl = FirstClip(CrawlPath);
        if (idle == null || walk == null || fall == null || crawl == null)
        {
            EditorUtility.DisplayDialog("Setup Hollow Animator", $"Clips not found. Expected:\n{IdlePath}\n{WalkPath}\n{FallPath}\n{CrawlPath}", "OK");
            return;
        }

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        }

        if (!SetupPrefab(controller, out float walkBlendSpeed))
        {
            return;
        }
        BuildController(controller, idle, walk, fall, crawl, walkBlendSpeed);

        AssetDatabase.SaveAssets();
        Debug.Log($"Setup Hollow Animator: AC_Hollow rebuilt (Idle 0 m/s, Walk {walkBlendSpeed} m/s, Fall > Crawl) and wired into the Hollow prefab");
    }

    // Mixamo files come in as Generic: Humanoid with the model's Avatar, everything baked into the pose
    // (the agent moves the enemy, the clip plays in place as authored)
    static void ImportAsHumanoid(string path, Avatar avatar, bool loop)
    {
        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
        {
            return;
        }
        importer.animationType = ModelImporterAnimationType.Human;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        if (UsesSameBones(importer, avatar))
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
        }
        else
        {
            // Mixamo downloads without skin name the bones "mixamorig:" instead of the model's "mixamorig5:",
            // so the model's Avatar can't be copied: the file gets its own Avatar, mapped automatically
            // (humanoid retargeting plays it on the model anyway). An empty mapping = map it again
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.sourceAvatar = null;
            HumanDescription description = importer.humanDescription;
            description.human = new HumanBone[0];
            description.skeleton = new SkeletonBone[0];
            importer.humanDescription = description;
            importer.autoGenerateAvatarMappingIfUnspecified = true;
        }

        ModelImporterClipAnimation[] clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
        foreach (ModelImporterClipAnimation clip in clips)
        {
            clip.loopTime = loop;
            clip.loopPose = loop;
            clip.lockRootRotation = true;
            clip.keepOriginalOrientation = true;
            clip.lockRootHeightY = true;
            clip.keepOriginalPositionY = true;
            clip.lockRootPositionXZ = true;
            clip.keepOriginalPositionXZ = true;
        }
        importer.clipAnimations = clips;
        importer.SaveAndReimport();
    }

    // The model's hips bone exists in the file under the same name (same skeleton naming)
    static bool UsesSameBones(ModelImporter importer, Avatar avatar)
    {
        HumanDescription modelDescription = avatar.humanDescription;
        string hips = modelDescription.human.FirstOrDefault(bone => bone.humanName == "Hips").boneName;
        if (string.IsNullOrEmpty(hips))
        {
            return false;
        }
        GameObject file = AssetDatabase.LoadAssetAtPath<GameObject>(importer.assetPath);
        return file != null && file.GetComponentsInChildren<Transform>(true).Any(bone => bone.name == hips);
    }

    // Each Mixamo file holds one clip (named "mixamo.com")
    static AnimationClip FirstClip(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<AnimationClip>()
            .FirstOrDefault(clip => !clip.name.StartsWith("__preview__"));
    }

    // Gives the model's Animator the controller and adds the EnemyAnimator to the prefab root
    static bool SetupPrefab(AnimatorController controller, out float walkBlendSpeed)
    {
        walkBlendSpeed = 0.3f;
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Animator animator = root.GetComponentInChildren<Animator>();
            if (animator == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Animator", "The Hollow prefab has no Animator. Put the model (Hollow Model) inside it first.", "OK");
                return false;
            }
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            EnemyAnimator enemyAnimator = root.GetComponent<EnemyAnimator>();
            if (enemyAnimator == null)
            {
                enemyAnimator = root.AddComponent<EnemyAnimator>();
            }
            SerializedObject serialized = new SerializedObject(enemyAnimator);
            serialized.FindProperty("animator").objectReferenceValue = animator;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            walkBlendSpeed = enemyAnimator.WalkBlendSpeed;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void BuildController(AnimatorController controller, AnimationClip idle, AnimationClip walk, AnimationClip fall, AnimationClip crawl, float walkBlendSpeed)
    {
        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            controller.RemoveParameter(parameter);
        }
        controller.AddParameter(EnemyAnimator.SpeedParam, AnimatorControllerParameterType.Float);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states)
        {
            machine.RemoveState(child.state);
        }
        // Old blend trees stay in the file as sub-assets otherwise
        foreach (BlendTree oldTree in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>())
        {
            Object.DestroyImmediate(oldTree, true);
        }

        AnimatorState locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = EnemyAnimator.SpeedParam;
        tree.useAutomaticThresholds = false;
        tree.AddChild(idle, 0f);
        tree.AddChild(walk, walkBlendSpeed);
        machine.defaultState = locomotion;

        // EnemyAnimator.Fall cross-fades into Fall; it moves on to Crawl by itself and stays there
        AnimatorState fallState = machine.AddState(EnemyAnimator.FallState);
        fallState.motion = fall;
        AnimatorState crawlState = machine.AddState(EnemyAnimator.CrawlState);
        crawlState.motion = crawl;
        AnimatorStateTransition toCrawl = fallState.AddTransition(crawlState);
        toCrawl.hasExitTime = true;
        toCrawl.exitTime = FallExitTime;
        toCrawl.hasFixedDuration = true;
        toCrawl.duration = FallToCrawlFade;

        EditorUtility.SetDirty(controller);
    }
}
