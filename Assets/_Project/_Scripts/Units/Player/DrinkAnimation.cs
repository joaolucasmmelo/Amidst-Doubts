using System;
using UnityEngine;
using UnityEngine.Rendering;

// First-person "drink" played when a drinkable item (the serum) is used from the inventory: the arms and gun
// are hidden, the bottle comes up, tips toward the mouth, and goes away again. The effect is applied mid-sip.
// Created on the main camera on demand, so the player prefab needs no setup
public class DrinkAnimation : MonoBehaviour
{
    // Bottle poses relative to the camera (position in meters, rotation in degrees). The model's pivot is
    // its bottom center with the bottle standing up, so tipping it around X brings the neck to the mouth
    struct Pose
    {
        public float time;
        public Vector3 position;
        public Vector3 euler;
        public Pose(float time, Vector3 position, Vector3 euler)
        {
            this.time = time;
            this.position = position;
            this.euler = euler;
        }
    }

    static readonly Pose[] Poses =
    {
        new Pose(0.00f, new Vector3(0.10f, -0.42f, 0.36f), new Vector3(10f, 0f, -12f)),
        new Pose(0.40f, new Vector3(0.05f, -0.17f, 0.32f), new Vector3(-8f, 0f, -6f)),
        new Pose(0.85f, new Vector3(0.01f, -0.10f, 0.20f), new Vector3(-78f, 0f, 0f)),
        new Pose(1.35f, new Vector3(0.01f, -0.09f, 0.19f), new Vector3(-88f, 0f, 0f)),
        new Pose(1.75f, new Vector3(0.06f, -0.20f, 0.30f), new Vector3(-15f, 0f, -8f)),
        new Pose(2.10f, new Vector3(0.10f, -0.45f, 0.36f), new Vector3(10f, 0f, -12f)),
    };
    const float ApplyAt = 1.1f;
    // Arms and gun come back once the bottle is on its way down
    const float ShowArmsAt = 1.85f;

    public static bool IsPlaying { get; private set; }

    Transform bottle;
    // The camera hangs from the arms rig, so the arms are hidden mesh by mesh, never moved or disabled
    Renderer[] viewmodel = Array.Empty<Renderer>();
    Action onDrink;
    float time;
    bool applied;

    // Starts the animation with a copy of 'model'. Returns false when there is no camera to play it on,
    // in which case the effect is applied at once
    public static bool Play(GameObject model, Action onDrink)
    {
        Camera camera = Camera.main;
        if (camera == null || model == null || IsPlaying)
        {
            onDrink?.Invoke();
            return false;
        }
        DrinkAnimation drink = camera.GetComponent<DrinkAnimation>();
        if (drink == null)
        {
            drink = camera.gameObject.AddComponent<DrinkAnimation>();
        }
        drink.Begin(model, onDrink);
        return true;
    }

    void Begin(GameObject model, Action callback)
    {
        onDrink = callback;
        time = 0f;
        applied = false;
        IsPlaying = true;

        // Not parented to the camera: it hangs from the arms rig, whose scale would shrink the bottle to
        // millimeters. Its pose is set from the camera every frame instead (real size, in meters)
        GameObject copy = Instantiate(model);
        copy.name = "DrinkBottle";
        // A prop held in the hand: no physics, no shadows cast on the world
        foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true))
        {
            Destroy(collider);
        }
        foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        bottle = copy.transform;
        // The syrup pouring, as the bottle tips toward the mouth
        SoundBank.Play(Sounds.SerumUse, transform.position, 1f, 0f, 0.55f);

        viewmodel = ViewmodelMeshes.Hide(transform);
        Apply(0f);
        enabled = true;
    }

    // After the camera moved this frame, so the bottle stays glued to the view
    void LateUpdate()
    {
        if (bottle == null)
        {
            Finish();
            return;
        }
        time += Time.deltaTime;
        Apply(time);
        if (time >= ShowArmsAt)
        {
            ShowViewmodel();
        }
        if (!applied && time >= ApplyAt)
        {
            applied = true;
            onDrink?.Invoke();
        }
        if (time >= Poses[Poses.Length - 1].time)
        {
            Finish();
        }
    }

    void Apply(float t)
    {
        int next = 1;
        while (next < Poses.Length - 1 && t > Poses[next].time)
        {
            next++;
        }
        Pose a = Poses[next - 1];
        Pose b = Poses[next];
        float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.time, b.time, t));
        Vector3 offset = Vector3.Lerp(a.position, b.position, k);
        Quaternion turn = Quaternion.Slerp(Quaternion.Euler(a.euler), Quaternion.Euler(b.euler), k);
        bottle.SetPositionAndRotation(transform.position + transform.rotation * offset, transform.rotation * turn);

    }

    void Finish()
    {
        // Never lose the effect, even if the animation was cut short
        if (!applied)
        {
            applied = true;
            onDrink?.Invoke();
        }
        if (bottle != null)
        {
            Destroy(bottle.gameObject);
        }
        ShowViewmodel();
        bottle = null;
        onDrink = null;
        IsPlaying = false;
        enabled = false;
    }

    void ShowViewmodel()
    {
        foreach (Renderer renderer in viewmodel)
        {
            if (renderer != null) renderer.enabled = true;
        }
        viewmodel = Array.Empty<Renderer>();
    }

    void OnDisable()
    {
        if (IsPlaying)
        {
            Finish();
        }
    }

    // Static state survives scene loads in the editor with domain reload off
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IsPlaying = false;
    }
}
