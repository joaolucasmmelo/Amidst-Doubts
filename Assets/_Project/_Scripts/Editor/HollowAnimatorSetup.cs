using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Hollow Animator": rebuilds AC_Hollow (Idle/Walk blend tree by Speed,
// a looping Crawl (the fall into it is a blend from the Stand layer, see EnemyAnimator.Fall), an upper-body layer with the Attack clip behind an Avatar
// Mask from the waist up, so the legs stay procedural while it attacks) and wires it into the Hollow
// prefab with an EnemyAnimator. The clip files are imported as Humanoid and played in place.
// Run again after changing the clips
public static class HollowAnimatorSetup
{
    const string Folder = "Assets/_Project/Animations/Enemies/Hollow";
    const string ControllerPath = Folder + "/AC_Hollow.controller";
    const string IdlePath = Folder + "/Hollow Idle.fbx";
    const string WalkPath = Folder + "/Hollow Walk.fbx";
    const string CrawlPath = Folder + "/Hollow Crawl.fbx";
    // Made in Blender from the crawl pose (SourceArt/Hollow/build_crawl_attack.py)
    const string CrawlAttackPath = Folder + "/Hollow Crawl Attack.fbx";
    const string AttackPath = Folder + "/zombie attack.fbx";
    const string BitePath = Folder + "/zombie neck bite.fbx";
    const string UpperBodyMaskPath = Folder + "/Hollow Upper Body.mask";
    // The old Mixamo placeholder: its Avatar is still the source the Mixamo clips are imported with.
    // Humanoid clips retarget to any Humanoid Avatar, so they play on the new model (Hollow.fbx) too
    const string ModelPath = "Assets/_Project/Models/Characters/Hollow Model Old.fbx";
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Animator")]
    static void Setup()
    {
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
        if (avatar == null)
        {
            EditorUtility.DisplayDialog("Setup Hollow Animator", $"No Avatar found in {ModelPath} (the model is kept out of the repo: see context/ANIMATION_SYSTEM.md).", "OK");
            return;
        }
        ImportAsHumanoid(CrawlPath, avatar, true);
        ImportAsHumanoid(CrawlAttackPath, avatar, false);
        ImportAsHumanoid(AttackPath, avatar, false);
        ImportAsHumanoid(BitePath, avatar, false);

        AnimationClip idle = FirstClip(IdlePath);
        AnimationClip walk = FirstClip(WalkPath);
        AnimationClip crawl = FirstClip(CrawlPath);
        AnimationClip crawlAttack = FirstClip(CrawlAttackPath);
        AnimationClip attack = FirstClip(AttackPath);
        AnimationClip bite = FirstClip(BitePath);
        if (idle == null || walk == null || crawl == null || crawlAttack == null || attack == null || bite == null)
        {
            EditorUtility.DisplayDialog("Setup Hollow Animator", $"Clips not found. Expected:\n{IdlePath}\n{WalkPath}\n{CrawlPath}\n{CrawlAttackPath}\n{AttackPath}\n{BitePath}", "OK");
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
        BuildController(controller, idle, walk, crawl, crawlAttack, walkBlendSpeed);
        BuildAttackLayer(controller, attack, bite, UpperBodyMask());
        BuildStandLayer(controller, idle);

        AssetDatabase.SaveAssets();
        Debug.Log($"Setup Hollow Animator: AC_Hollow rebuilt (Idle 0 m/s, Walk {walkBlendSpeed} m/s, Crawl and Crawl Attack, Stand layer for the fall, upper-body Attack {attack.length:0.00} s and Bite {bite.length:0.00} s) and wired into the Hollow prefab");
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

    static void BuildController(AnimatorController controller, AnimationClip idle, AnimationClip walk, AnimationClip crawl, AnimationClip crawlAttack, float walkBlendSpeed)
    {
        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            controller.RemoveParameter(parameter);
        }
        controller.AddParameter(EnemyAnimator.SpeedParam, AnimatorControllerParameterType.Float);
        controller.AddParameter(new AnimatorControllerParameter
        {
            name = EnemyAnimator.AttackSpeedParam,
            type = AnimatorControllerParameterType.Float,
            defaultFloat = 1f
        });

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

        // EnemyAnimator.Fall jumps straight here (the fall is the Stand layer fading out over it) and it stays
        AnimatorState crawlState = machine.AddState(EnemyAnimator.CrawlState);
        crawlState.motion = crawl;

        // Lying on the floor, the whole body is the attack (EnemyAnimator cross-fades in and out of it)
        AnimatorState crawlAttackState = machine.AddState(EnemyAnimator.CrawlAttackState);
        crawlAttackState.motion = crawlAttack;
        crawlAttackState.speedParameterActive = true;
        crawlAttackState.speedParameter = EnemyAnimator.AttackSpeedParam;

        EditorUtility.SetDirty(controller);
    }

    // Spine, chest, head, arms and hands; hips, legs and root stay with the base layer (procedural legs)
    static AvatarMask UpperBodyMask()
    {
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMaskPath);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
        }
        AvatarMaskBodyPart[] upper =
        {
            AvatarMaskBodyPart.Body,
            AvatarMaskBodyPart.Head,
            AvatarMaskBodyPart.LeftArm,
            AvatarMaskBodyPart.RightArm,
            AvatarMaskBodyPart.LeftFingers,
            AvatarMaskBodyPart.RightFingers,
            AvatarMaskBodyPart.LeftHandIK,
            AvatarMaskBodyPart.RightHandIK
        };
        for (AvatarMaskBodyPart part = 0; part < AvatarMaskBodyPart.LastBodyPart; part++)
        {
            mask.SetHumanoidBodyPartActive(part, upper.Contains(part));
        }
        EditorUtility.SetDirty(mask);
        return mask;
    }

    // Second layer, weight driven by EnemyAnimator (0 = off): Empty by default, Attack played from the
    // start each attack, Bite cross-faded in when the lunge grabs the player; speed from AttackSpeed
    // Last layer, over everything, full body: the standing Idle pose. Weight 0 except while falling, when
    // EnemyAnimator fades it from 1 to 0 over the crawl's lying pose (the fall)
    static void BuildStandLayer(AnimatorController controller, AnimationClip idle)
    {
        AnimatorStateMachine machine = new AnimatorStateMachine
        {
            name = EnemyAnimator.StandLayer,
            hideFlags = HideFlags.HideInHierarchy
        };
        AssetDatabase.AddObjectToAsset(machine, controller);
        controller.AddLayer(new AnimatorControllerLayer
        {
            name = EnemyAnimator.StandLayer,
            stateMachine = machine,
            blendingMode = AnimatorLayerBlendingMode.Override,
            defaultWeight = 0f
        });
        AnimatorState standing = machine.AddState(EnemyAnimator.StandState);
        standing.motion = idle;
        machine.defaultState = standing;
        EditorUtility.SetDirty(controller);
    }

    static void BuildAttackLayer(AnimatorController controller, AnimationClip attack, AnimationClip bite, AvatarMask mask)
    {
        while (controller.layers.Length > 1)
        {
            controller.RemoveLayer(1);
        }

        AnimatorStateMachine machine = new AnimatorStateMachine
        {
            name = EnemyAnimator.AttackLayer,
            hideFlags = HideFlags.HideInHierarchy
        };
        AssetDatabase.AddObjectToAsset(machine, controller);
        controller.AddLayer(new AnimatorControllerLayer
        {
            name = EnemyAnimator.AttackLayer,
            stateMachine = machine,
            avatarMask = mask,
            blendingMode = AnimatorLayerBlendingMode.Override,
            defaultWeight = 0f
        });

        AnimatorState empty = machine.AddState("Empty");
        machine.defaultState = empty;
        AnimatorState attackState = machine.AddState(EnemyAnimator.AttackState);
        attackState.motion = attack;
        attackState.speedParameterActive = true;
        attackState.speedParameter = EnemyAnimator.AttackSpeedParam;
        AnimatorState biteState = machine.AddState(EnemyAnimator.BiteState);
        biteState.motion = bite;
        biteState.speedParameterActive = true;
        biteState.speedParameter = EnemyAnimator.AttackSpeedParam;
        EditorUtility.SetDirty(controller);
    }
}
