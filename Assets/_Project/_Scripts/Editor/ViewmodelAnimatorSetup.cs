using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Viewmodel Animators":
// configures the arms/gun FBX clips and rebuilds AC_Arms / AC_Gun with Idle, Walk, Fire and Reload
public static class ViewmodelAnimatorSetup
{
    const string ArmsFbx = "Assets/_Project/Models/SK_FP_Arms.fbx";
    const string GunFbx = "Assets/_Project/Models/SK_Gun.fbx";
    const string ArmsController = "Assets/_Project/Animations/AC_Arms.controller";
    const string GunController = "Assets/_Project/Animations/AC_Gun.controller";

    static readonly string[] LoopingClips = { "Idle", "Walk" };

    [MenuItem("Tools/Amidst Doubts/Setup Viewmodel Animators")]
    static void Setup()
    {
        ConfigureModel(ArmsFbx);
        ConfigureModel(GunFbx);
        BuildController(ArmsController, ArmsFbx, "Arms_");
        BuildController(GunController, GunFbx, "Gun_");
        AssetDatabase.SaveAssets();
        Debug.Log("Viewmodel animators set up");
    }

    // ========================================================
    // MODEL IMPORT
    // ========================================================

    // Skips the Blender camera/lights and loops only the Idle and Walk clips
    static void ConfigureModel(string path)
    {
        ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.importCameras = false;
        importer.importLights = false;
        importer.animationType = ModelImporterAnimationType.Generic;

        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        foreach (ModelImporterClipAnimation clip in clips)
        {
            clip.name = ShortName(clip.name);
            clip.loopTime = LoopingClips.Any(loop => clip.name.EndsWith(loop));
        }
        importer.clipAnimations = clips;
        importer.SaveAndReimport();
    }

    // "Arms_Rig|Arms_Idle" -> "Arms_Idle"
    static string ShortName(string takeName)
    {
        int bar = takeName.LastIndexOf('|');
        return bar >= 0 ? takeName.Substring(bar + 1) : takeName;
    }

    // ========================================================
    // CONTROLLER
    // ========================================================

    static void BuildController(string controllerPath, string fbxPath, string prefix)
    {
        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
            .OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__"))
            .ToArray();

        AnimationClip Clip(string name) => clips.FirstOrDefault(c => c.name == prefix + name);

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }

        // Reset parameters and the base layer's states
        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            controller.RemoveParameter(parameter);
        }
        controller.AddParameter(ViewmodelAnimator.MovingParam, AnimatorControllerParameterType.Bool);
        controller.AddParameter(ViewmodelAnimator.FireParam, AnimatorControllerParameterType.Trigger);
        controller.AddParameter(ViewmodelAnimator.ReloadParam, AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states)
        {
            machine.RemoveState(child.state);
        }
        foreach (AnimatorStateTransition transition in machine.anyStateTransitions)
        {
            machine.RemoveAnyStateTransition(transition);
        }

        AnimatorState idle = AddState(machine, "Idle", Clip("Idle"), new Vector3(300, 0));
        AnimatorState walk = AddState(machine, "Walk", Clip("Walk"), new Vector3(300, 120));
        AnimatorState fire = AddState(machine, "Fire", Clip("Fire"), new Vector3(600, 0));
        AnimatorState reload = AddState(machine, "Reload", Clip("Reload"), new Vector3(600, 120));
        machine.defaultState = idle;

        // Idle <-> Walk while moving
        AddTransition(idle, walk, 0.15f).AddCondition(AnimatorConditionMode.If, 0, ViewmodelAnimator.MovingParam);
        AddTransition(walk, idle, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, ViewmodelAnimator.MovingParam);

        // Fire restarts on every shot; Reload cannot restart itself
        AnimatorStateTransition toFire = machine.AddAnyStateTransition(fire);
        toFire.duration = 0.02f;
        toFire.canTransitionToSelf = true;
        toFire.AddCondition(AnimatorConditionMode.If, 0, ViewmodelAnimator.FireParam);

        AnimatorStateTransition toReload = machine.AddAnyStateTransition(reload);
        toReload.duration = 0.05f;
        toReload.canTransitionToSelf = false;
        toReload.AddCondition(AnimatorConditionMode.If, 0, ViewmodelAnimator.ReloadParam);

        // Back to Idle when the one-shot clips end
        AnimatorStateTransition fireEnd = AddTransition(fire, idle, 0.1f);
        fireEnd.hasExitTime = true;
        fireEnd.exitTime = 1f;
        AnimatorStateTransition reloadEnd = AddTransition(reload, idle, 0.1f);
        reloadEnd.hasExitTime = true;
        reloadEnd.exitTime = 1f;

        EditorUtility.SetDirty(controller);

        string missing = string.Join(", ", new[] { "Idle", "Walk", "Fire", "Reload" }.Where(n => Clip(n) == null));
        if (missing.Length > 0)
        {
            Debug.LogWarning($"{controllerPath}: clips not found in {fbxPath}: {missing}");
        }
    }

    static AnimatorState AddState(AnimatorStateMachine machine, string name, AnimationClip clip, Vector3 position)
    {
        AnimatorState state = machine.AddState(name, position);
        state.motion = clip;
        state.writeDefaultValues = true;
        return state;
    }

    static AnimatorStateTransition AddTransition(AnimatorState from, AnimatorState to, float duration)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = duration;
        return transition;
    }
}
