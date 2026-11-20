using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Hollow Animator": rebuilds AC_Hollow (Idle/Walk blend tree by Speed)
// and wires it into the Hollow prefab with an EnemyAnimator. Run again after changing the clips
public static class HollowAnimatorSetup
{
    const string Folder = "Assets/_Project/Animations/Enemies/Hollow";
    const string ControllerPath = Folder + "/AC_Hollow.controller";
    const string IdlePath = Folder + "/Hollow Idle.fbx";
    const string WalkPath = Folder + "/Hollow Walk.fbx";
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Animator")]
    static void Setup()
    {
        AnimationClip idle = FirstClip(IdlePath);
        AnimationClip walk = FirstClip(WalkPath);
        if (idle == null || walk == null)
        {
            EditorUtility.DisplayDialog("Setup Hollow Animator", $"Clips not found. Expected:\n{IdlePath}\n{WalkPath}", "OK");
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
        BuildController(controller, idle, walk, walkBlendSpeed);

        AssetDatabase.SaveAssets();
        Debug.Log($"Setup Hollow Animator: AC_Hollow rebuilt (Idle 0 m/s, Walk {walkBlendSpeed} m/s) and wired into the Hollow prefab");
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

    static void BuildController(AnimatorController controller, AnimationClip idle, AnimationClip walk, float walkBlendSpeed)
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

        EditorUtility.SetDirty(controller);
    }
}
