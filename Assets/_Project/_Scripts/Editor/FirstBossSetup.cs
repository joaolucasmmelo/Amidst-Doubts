using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Adds "Tools > Amidst Doubts > Setup First Boss": builds everything the first boss needs from its model and clips.
// - AC_FirstBoss: Locomotion blend tree (Idle → Walk by Speed) and an Attack state (played by BossAnimator).
// - FirstBossData: the boss's stats (only created if missing, so tuning is kept).
// - FirstBoss prefab: the model under a root with NavMeshAgent, capsule, BossBrain, BossMotor, BossHealth (its health),
//   BossAnimator, BossRagdoll, BossBlood, a voice and the WeakPoint (on the head by default: move it in the Inspector).
// Run again after changing the clips: the controller is rebuilt and the prefab updated, keeping what was tuned on it
public static class FirstBossSetup
{
    const string ModelPath = "Assets/_Project/Models/Characters/FirstBoss.fbx";
    const string ClipFolder = "Assets/_Project/Animations/Enemies/Boss";
    const string IdlePath = ClipFolder + "/FBossIdle.fbx";
    const string WalkPath = ClipFolder + "/FBossWalk.fbx";
    const string AttackPath = ClipFolder + "/FBossAttack.fbx";
    // Optional: turning in place. Without them the boss turns on the idle (feet slide)
    const string TurnLeftPath = ClipFolder + "/FBossTurnLeft45.fbx";
    const string TurnRightPath = ClipFolder + "/FBossTurnRight45.fbx";
    const string ControllerPath = ClipFolder + "/AC_FirstBoss.controller";
    const string DataPath = "Assets/_Project/Data/Enemies/FirstBossData.asset";
    const string PrefabPath = "Assets/_Project/Prefabs/Units/FirstBoss.prefab";
    // Same blood as the Hollow's
    const string BloodPath = "Assets/_Project/Materials/Enemies/M_Blood.mat";

    const string ModelName = "FirstBoss Model";
    const string WeakPointName = "WeakPoint";

    // Body size (the model is about 2 m tall)
    const float Height = 2.1f;
    const float Radius = 0.5f;

    [MenuItem("Tools/Amidst Doubts/Setup First Boss")]
    static void Setup()
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        AnimationClip idle = FirstClip(IdlePath);
        AnimationClip walk = FirstClip(WalkPath);
        AnimationClip attack = FirstClip(AttackPath);
        if (model == null || idle == null || walk == null || attack == null)
        {
            EditorUtility.DisplayDialog("Setup First Boss",
                $"Missing files. Expected:\n{ModelPath}\n{IdlePath}\n{WalkPath}\n{AttackPath}", "OK");
            return;
        }

        AnimationClip turnLeft = FirstClip(TurnLeftPath);
        AnimationClip turnRight = FirstClip(TurnRightPath);
        bool turns = turnLeft != null && turnRight != null;
        if (!turns)
        {
            Debug.LogWarning($"Setup First Boss: turn clips not found ({TurnLeftPath}, {TurnRightPath}): the boss turns in place on the idle");
        }

        BossData data = LoadOrCreateData();
        AnimatorController controller = BuildController(idle, walk, attack, turns ? turnLeft : null, turns ? turnRight : null, data.walkClipSpeed);
        bool created = BuildPrefab(model, controller, data);

        AssetDatabase.SaveAssets();
        Debug.Log($"Setup First Boss: AC_FirstBoss built (Idle, Walk at {data.walkClipSpeed} m/s, " +
                  (turns ? $"Turn Left {turnLeft.length:0.00} s / Right {turnRight.length:0.00} s, " : "no turn clips, ") +
                  $"Attack {attack.length:0.00} s), prefab {(created ? "created" : "updated")} at {PrefabPath}, stats in {DataPath}");
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
    }

    // ---------- Data ----------

    static BossData LoadOrCreateData()
    {
        BossData data = AssetDatabase.LoadAssetAtPath<BossData>(DataPath);
        if (data != null)
        {
            return data;
        }
        data = ScriptableObject.CreateInstance<BossData>();
        AssetDatabase.CreateAsset(data, DataPath);
        return data;
    }

    // ---------- Animator ----------

    // Locomotion is a 2D blend: Speed (x) from Idle to Walk, Turn (y, -1 left .. +1 right) from Idle to the turn clips.
    // Without turn clips it's a 1D Idle → Walk blend
    static AnimatorController BuildController(AnimationClip idle, AnimationClip walk, AnimationClip attack,
        AnimationClip turnLeft, AnimationClip turnRight, float walkSpeed)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        }

        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            controller.RemoveParameter(parameter);
        }
        controller.AddParameter(BossAnimator.SpeedParam, AnimatorControllerParameterType.Float);
        controller.AddParameter(BossAnimator.TurnParam, AnimatorControllerParameterType.Float);
        controller.AddParameter(new AnimatorControllerParameter
        {
            name = BossAnimator.AttackSpeedParam,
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

        AnimatorState locomotion = controller.CreateBlendTreeInController(BossAnimator.LocomotionState, out BlendTree tree, 0);
        float walkPoint = Mathf.Max(0.1f, walkSpeed);
        if (turnLeft != null && turnRight != null)
        {
            tree.blendType = BlendTreeType.FreeformCartesian2D;
            tree.blendParameter = BossAnimator.SpeedParam;
            tree.blendParameterY = BossAnimator.TurnParam;
            tree.AddChild(idle, Vector2.zero);
            tree.AddChild(walk, new Vector2(walkPoint, 0f));
            tree.AddChild(turnLeft, new Vector2(0f, -1f));
            tree.AddChild(turnRight, new Vector2(0f, 1f));
        }
        else
        {
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = BossAnimator.SpeedParam;
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, walkPoint);
        }

        AnimatorState attackState = machine.AddState(BossAnimator.AttackState);
        attackState.motion = attack;
        attackState.speedParameter = BossAnimator.AttackSpeedParam;
        attackState.speedParameterActive = true;
        // Plays to the end, then back to walking (the brain also fades back when the attack is over or cut)
        AnimatorStateTransition back = attackState.AddTransition(locomotion);
        back.hasExitTime = true;
        back.exitTime = 0.92f;
        back.hasFixedDuration = true;
        back.duration = 0.2f;

        machine.defaultState = locomotion;
        EditorUtility.SetDirty(controller);
        return controller;
    }

    static AnimationClip FirstClip(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<AnimationClip>()
            .FirstOrDefault(clip => !clip.name.StartsWith("__preview__"));
    }

    // ---------- Prefab ----------

    // Creates the prefab, or updates the existing one (controller, data and missing parts only)
    static bool BuildPrefab(GameObject model, AnimatorController controller, BossData data)
    {
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root;
        var scene = default(UnityEngine.SceneManagement.Scene);
        if (exists)
        {
            root = PrefabUtility.LoadPrefabContents(PrefabPath);
        }
        else
        {
            // Built in a preview scene so the open scene isn't touched
            scene = EditorSceneManager.NewPreviewScene();
            root = new GameObject("FirstBoss");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        }

        try
        {
            if (!exists)
            {
                NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
                agent.radius = Radius;
                agent.height = Height;
                agent.baseOffset = Height / 2f;
                agent.speed = data.chaseSpeed;
                agent.angularSpeed = 120f;
                agent.acceleration = 8f;
                agent.stoppingDistance = 0f;
                agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
                agent.avoidancePriority = 30;

                CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = Radius;
                capsule.height = Height;
                capsule.center = Vector3.zero;

                AudioSource voice = root.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
            }

            Ensure<BossMotor>(root);
            Ensure<BossHealth>(root);
            BossBrain brain = Ensure<BossBrain>(root);
            BossAnimator bossAnimator = Ensure<BossAnimator>(root);
            Ensure<BossRagdoll>(root);

            // Blood on shots: the Hollow's blood material, unless another one was set on it already
            BossBlood blood = Ensure<BossBlood>(root);
            SerializedObject bloodObject = new SerializedObject(blood);
            SerializedProperty bloodMaterial = bloodObject.FindProperty("bloodMaterial");
            if (bloodMaterial.objectReferenceValue == null)
            {
                bloodMaterial.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(BloodPath);
                bloodObject.ApplyModifiedPropertiesWithoutUndo();
            }

            Animator animator = root.GetComponentInChildren<Animator>();
            if (animator == null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                instance.name = ModelName;
                instance.transform.localPosition = new Vector3(0f, -Height / 2f, 0f);
                instance.transform.localRotation = Quaternion.identity;
                animator = instance.GetComponentInChildren<Animator>();
                if (animator == null)
                {
                    animator = instance.AddComponent<Animator>();
                }
            }
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            // Keeps animating off screen, so the hit zones on the bones stay where the body is
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            SerializedObject brainObject = new SerializedObject(brain);
            brainObject.FindProperty("data").objectReferenceValue = data;
            brainObject.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject animatorObject = new SerializedObject(bossAnimator);
            animatorObject.FindProperty("animator").objectReferenceValue = animator;
            animatorObject.ApplyModifiedPropertiesWithoutUndo();

            if (root.transform.Find(WeakPointName) == null && root.GetComponentsInChildren<BossHitZone>(true).All(zone => !zone.IsWeakPoint))
            {
                CreateWeakPoint(root);
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            if (exists)
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            else
            {
                Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
        return !exists;
    }

    // On the head by default, a bit above the bone's origin (the middle of the head). Moved in its BossHitZone
    static void CreateWeakPoint(GameObject root)
    {
        var weakPoint = new GameObject(WeakPointName);
        weakPoint.transform.SetParent(root.transform, false);
        SphereCollider sphere = weakPoint.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = 0.18f;

        BossHitZone zone = weakPoint.AddComponent<BossHitZone>();
        SerializedObject serialized = new SerializedObject(zone);
        serialized.FindProperty("weakPoint").boolValue = true;
        serialized.FindProperty("multiplier").floatValue = 4f;
        serialized.FindProperty("followBone").boolValue = true;
        serialized.FindProperty("bone").intValue = (int)HumanBodyBones.Head;
        serialized.FindProperty("offset").vector3Value = new Vector3(0f, 0.12f, 0.04f);
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static T Ensure<T>(GameObject root) where T : Component
    {
        T component = root.GetComponent<T>();
        return component != null ? component : root.AddComponent<T>();
    }
}
