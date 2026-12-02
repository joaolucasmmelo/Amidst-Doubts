using UnityEngine;
using UnityEngine.Rendering.Universal;

// Single camera shared by every puzzle: takes over from the player camera and glides to the puzzle's camera point
[RequireComponent(typeof(Camera))]
public class PuzzleCameraRig : MonoBehaviour
{
    [SerializeField, Min(0.01f)] float transitionTime = 0.6f;

    static PuzzleCameraRig instance;

    // Uses the rig placed in the scene, or creates one, so puzzles work without any setup
    public static PuzzleCameraRig Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindFirstObjectByType<PuzzleCameraRig>(FindObjectsInactive.Include);
            }
            if (instance == null)
            {
                instance = new GameObject("PuzzleCameraRig").AddComponent<PuzzleCameraRig>();
            }
            return instance;
        }
    }

    Camera cam;
    Camera playerCamera;
    Transform target;
    Vector3 fromPosition;
    Quaternion fromRotation;
    float progress;
    bool returning;

    void Awake()
    {
        instance = this;
        cam = GetComponent<Camera>();
        cam.enabled = false;
    }

    // Starts at the player camera's exact view and moves to the given point
    public void Focus(Transform point)
    {
        // Already active (e.g. still returning): keep the stored player camera and just change the target
        if (!cam.enabled)
        {
            playerCamera = Camera.main;
            if (playerCamera == null)
            {
                Debug.LogWarning("PuzzleCameraRig: no camera tagged MainCamera found.");
                return;
            }
            // CopyFrom also copies the transform, so the transition starts exactly at the player's view
            cam.CopyFrom(playerCamera);
            CopyRenderSettings(playerCamera, cam);
            cam.enabled = true;
            playerCamera.enabled = false;
        }
        MoveTo(point, false);
    }

    // Glides back to the player camera and hands control back to it at the end
    public void Release()
    {
        if (!cam.enabled || playerCamera == null)
        {
            return;
        }
        MoveTo(playerCamera.transform, true);
    }

    void MoveTo(Transform destination, bool backToPlayer)
    {
        target = destination;
        returning = backToPlayer;
        fromPosition = transform.position;
        fromRotation = transform.rotation;
        progress = 0f;
    }

    // Unscaled time, because the game is paused while the puzzle inventory is open
    void LateUpdate()
    {
        if (!cam.enabled || target == null)
        {
            return;
        }
        progress = Mathf.Clamp01(progress + Time.unscaledDeltaTime / transitionTime);
        float k = Mathf.SmoothStep(0f, 1f, progress);
        transform.SetPositionAndRotation(
            Vector3.Lerp(fromPosition, target.position, k),
            Quaternion.Slerp(fromRotation, target.rotation, k));

        if (progress >= 1f && returning)
        {
            playerCamera.enabled = true;
            cam.enabled = false;
            target = null;
            returning = false;
        }
    }

    // Keeps the URP look (post-processing, anti-aliasing) identical to the player camera
    static void CopyRenderSettings(Camera source, Camera destination)
    {
        UniversalAdditionalCameraData from = source.GetUniversalAdditionalCameraData();
        UniversalAdditionalCameraData to = destination.GetUniversalAdditionalCameraData();
        to.renderPostProcessing = from.renderPostProcessing;
        to.antialiasing = from.antialiasing;
        to.antialiasingQuality = from.antialiasingQuality;
        to.renderShadows = from.renderShadows;
    }
}
