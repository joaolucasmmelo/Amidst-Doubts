using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Viewmodel Animators":
// configures the pistol arms/gun FBX clips and rebuilds AC_Arms_Pistol / AC_Pistol.
//   Base layer: Idle, Walk, Run, Stop, Alert_Idle, Alert_Walk, Reload
//   Fire layer: additive, so the kick adds on top of whatever the base layer plays
public static class ViewmodelAnimatorSetup
{
    const string ArmsFbx = "Assets/_Project/Models/SK_FP_Arms_Pistol.fbx";
    const string GunFbx = "Assets/_Project/Models/SK_Pistol.fbx";
    const string ArmsController = "Assets/_Project/Animations/AC_Arms_Pistol.controller";
    const string GunController = "Assets/_Project/Animations/AC_Pistol.controller";
    const string ArmsPrefix = "Arms_Pistol_";
    const string GunPrefix = "Pistol_";

    // Seconds for the alert pose to fade back to the relaxed Idle/Walk
    const float AlertFadeOut = 0.25f;

    // Frames cut from the start of the Fire clip: in Pistol_Fire the kick peaks on frame 3
    const float FireSkipFrames = 2f;

    static readonly string[] LoopingClips = { "Idle", "Walk", "Run", "Alert_Idle", "Alert_Walk" };
    static readonly string[] AllClips = { "Idle", "Walk", "Run", "Stop", "Alert_Idle", "Alert_Walk", "Fire", "Reload" };

    [MenuItem("Tools/Amidst Doubts/Setup Viewmodel Animators")]
    static void Setup()
    {
        ConfigureModel(ArmsFbx, ArmsPrefix);
        ConfigureModel(GunFbx, GunPrefix);
        BuildController(ArmsController, ArmsFbx, ArmsPrefix);
        BuildController(GunController, GunFbx, GunPrefix);
        AssetDatabase.SaveAssets();
        Debug.Log("Viewmodel animators set up");
    }

    // ========================================================
    // MODEL IMPORT
    // ========================================================

    // Generic rig, short clip names, loops, and the Fire clip's additive reference pose
    static void ConfigureModel(string path, string prefix)
    {
        ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.importCameras = false;
        importer.importLights = false;
        importer.animationType = ModelImporterAnimationType.Generic;
        // Keyframe reduction erases sub-millimeter motion (the alert tremble); viewmodel clips are small, keep every key
        importer.animationCompression = ModelImporterAnimationCompression.Off;

        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        foreach (ModelImporterClipAnimation clip in clips)
        {
            clip.name = ShortName(clip.name);
            string shortName = clip.name.StartsWith(prefix) ? clip.name.Substring(prefix.Length) : clip.name;
            clip.loopTime = LoopingClips.Contains(shortName);

            // Fire's last frame is the clean pose (frame 1 already has the slide back)
            clip.hasAdditiveReferencePose = shortName == "Fire";
            clip.additiveReferencePoseFrame = clip.lastFrame;
            // ...and it starts right at the kick's peak (the animation builds up to it over its first frames),
            // so the gun jumps on the very frame of the shot
            if (shortName == "Fire")
            {
                clip.firstFrame = Mathf.Min(clip.firstFrame + FireSkipFrames, clip.lastFrame - 1f);
            }
        }
        importer.clipAnimations = clips;
        importer.SaveAndReimport();
    }

    // "FP_Arms_Rig|FP_Arms_Rig|Arms_Pistol_Idle" -> "Arms_Pistol_Idle"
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

        // Reset parameters, extra layers and the base layer's states
        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            controller.RemoveParameter(parameter);
        }
        controller.AddParameter(ViewmodelAnimator.MovingParam, AnimatorControllerParameterType.Bool);
        controller.AddParameter(ViewmodelAnimator.RunningParam, AnimatorControllerParameterType.Bool);
        controller.AddParameter(ViewmodelAnimator.AlertParam, AnimatorControllerParameterType.Bool);
        controller.AddParameter(ViewmodelAnimator.FireParam, AnimatorControllerParameterType.Trigger);
        controller.AddParameter(ViewmodelAnimator.ReloadParam, AnimatorControllerParameterType.Trigger);

        for (int i = controller.layers.Length - 1; i > 0; i--)
        {
            controller.RemoveLayer(i);
        }
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        ClearMachine(machine);

        BuildBaseLayer(machine, Clip);
        BuildFireLayer(controller, Clip("Fire"));

        EditorUtility.SetDirty(controller);

        string missing = string.Join(", ", AllClips.Where(n => Clip(n) == null));
        if (missing.Length > 0)
        {
            Debug.LogWarning($"{controllerPath}: clips not found in {fbxPath}: {missing}");
        }
    }

    static void ClearMachine(AnimatorStateMachine machine)
    {
        foreach (ChildAnimatorState child in machine.states)
        {
            machine.RemoveState(child.state);
        }
        foreach (AnimatorStateTransition transition in machine.anyStateTransitions)
        {
            machine.RemoveAnyStateTransition(transition);
        }
    }

    static void BuildBaseLayer(AnimatorStateMachine machine, System.Func<string, AnimationClip> clip)
    {
        const string moving = ViewmodelAnimator.MovingParam;
        const string running = ViewmodelAnimator.RunningParam;
        const string alert = ViewmodelAnimator.AlertParam;

        AnimatorState alertIdle = AddState(machine, "Alert_Idle", clip("Alert_Idle"), new Vector3(0, 0), true);
        AnimatorState alertWalk = AddState(machine, "Alert_Walk", clip("Alert_Walk"), new Vector3(0, 120), true);
        AnimatorState idle = AddState(machine, "Idle", clip("Idle"), new Vector3(300, 0), true);
        AnimatorState walk = AddState(machine, "Walk", clip("Walk"), new Vector3(300, 120), true);
        AnimatorState run = AddState(machine, "Run", clip("Run"), new Vector3(300, 240), true);
        AnimatorState stop = AddState(machine, "Stop", clip("Stop"), new Vector3(600, 240), true);
        AnimatorState reload = AddState(machine, "Reload", clip("Reload"), new Vector3(600, 0), true);
        machine.defaultState = idle;

        // Run from any calm state (not from Reload: the code doesn't run while reloading).
        // Added first so it wins over the alert fade-out when both are true in the same frame
        foreach (AnimatorState from in new[] { idle, walk, alertIdle, alertWalk, stop })
        {
            AddTransition(from, run, 0.2f).AddCondition(AnimatorConditionMode.If, 0, running);
        }

        // Idle <-> Walk, in the relaxed and the alert versions
        AddTransition(idle, walk, 0.15f).AddCondition(AnimatorConditionMode.If, 0, moving);
        AddTransition(walk, idle, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, moving);
        AddTransition(alertIdle, alertWalk, 0.15f).AddCondition(AnimatorConditionMode.If, 0, moving);
        AddTransition(alertWalk, alertIdle, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, moving);

        // Alert comes in fast after a shot and fades out a bit slower
        AddTransition(idle, alertIdle, 0.15f).AddCondition(AnimatorConditionMode.If, 0, alert);
        AddTransition(walk, alertWalk, 0.15f).AddCondition(AnimatorConditionMode.If, 0, alert);
        AddTransition(alertIdle, idle, AlertFadeOut).AddCondition(AnimatorConditionMode.IfNot, 0, alert);
        AddTransition(alertWalk, walk, AlertFadeOut).AddCondition(AnimatorConditionMode.IfNot, 0, alert);

        // Leaving the run: keep walking, or play the stop
        AnimatorStateTransition runToWalk = AddTransition(run, walk, 0.2f);
        runToWalk.AddCondition(AnimatorConditionMode.IfNot, 0, running);
        runToWalk.AddCondition(AnimatorConditionMode.If, 0, moving);
        AnimatorStateTransition runToStop = AddTransition(run, stop, 0.1f);
        runToStop.AddCondition(AnimatorConditionMode.IfNot, 0, running);
        runToStop.AddCondition(AnimatorConditionMode.IfNot, 0, moving);

        AddTransition(stop, walk, 0.15f).AddCondition(AnimatorConditionMode.If, 0, moving);
        AddExitTransition(stop, idle, alertIdle, alert);

        // Reload from anywhere, back to the calm or the alert idle
        AnimatorStateTransition toReload = machine.AddAnyStateTransition(reload);
        toReload.duration = 0.1f;
        toReload.canTransitionToSelf = false;
        toReload.AddCondition(AnimatorConditionMode.If, 0, ViewmodelAnimator.ReloadParam);
        AddExitTransition(reload, idle, alertIdle, alert);
    }

    // At the end of a one-shot clip: Alert_Idle if alert, Idle otherwise
    static void AddExitTransition(AnimatorState from, AnimatorState idle, AnimatorState alertIdle, string alert)
    {
        AnimatorStateTransition toAlert = AddTransition(from, alertIdle, 0.15f);
        toAlert.hasExitTime = true;
        toAlert.exitTime = 1f;
        toAlert.AddCondition(AnimatorConditionMode.If, 0, alert);

        AnimatorStateTransition toIdle = AddTransition(from, idle, 0.15f);
        toIdle.hasExitTime = true;
        toIdle.exitTime = 1f;
        toIdle.AddCondition(AnimatorConditionMode.IfNot, 0, alert);
    }

    // Additive layer: Empty adds nothing, Fire adds the kick and restarts on every shot.
    // Write Defaults off here, or the empty state would add the default pose on top.
    static void BuildFireLayer(AnimatorController controller, AnimationClip fireClip)
    {
        var layer = new AnimatorControllerLayer
        {
            name = "Fire",
            defaultWeight = 1f,
            blendingMode = AnimatorLayerBlendingMode.Additive,
            stateMachine = new AnimatorStateMachine { name = "Fire", hideFlags = HideFlags.HideInHierarchy },
        };
        AssetDatabase.AddObjectToAsset(layer.stateMachine, controller);
        controller.AddLayer(layer);

        AnimatorStateMachine machine = layer.stateMachine;
        AnimatorState empty = AddState(machine, "Empty", null, new Vector3(300, 0), false);
        AnimatorState fire = AddState(machine, "Fire", fireClip, new Vector3(300, 120), false);
        machine.defaultState = empty;

        AnimatorStateTransition toFire = machine.AddAnyStateTransition(fire);
        // Instant: the kick starts on the shot's frame (ViewmodelAnimator.PlayFire also jumps there directly)
        toFire.duration = 0f;
        toFire.canTransitionToSelf = true;
        toFire.AddCondition(AnimatorConditionMode.If, 0, ViewmodelAnimator.FireParam);

        AnimatorStateTransition fireEnd = AddTransition(fire, empty, 0.05f);
        fireEnd.hasExitTime = true;
        fireEnd.exitTime = 1f;
    }

    static AnimatorState AddState(AnimatorStateMachine machine, string name, AnimationClip clip, Vector3 position, bool writeDefaults)
    {
        AnimatorState state = machine.AddState(name, position);
        state.motion = clip;
        state.writeDefaultValues = writeDefaults;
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
