using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Background of the item inspection screen: a blurred, darkened still of the game world, so the inventory
// disappears and only the item, its name and description remain (classic survival horror examine screen).
// The still is taken when the inspection opens by rendering the gameplay camera once (UI is not included),
// then blurred by shrinking it a few times and scaling it back up.
public class InspectBackdrop : MonoBehaviour
{
    [SerializeField] RawImage backdrop;
    [Tooltip("Each step halves the resolution; more steps = blurrier")]
    [SerializeField, Range(1, 6)] int blurSteps = 3;

    RenderTexture still;

    void OnEnable()
    {
        Release();
        still = Capture();
        backdrop.texture = still;
        // Without a still (no camera) the backdrop is just black under the tint
        backdrop.color = still != null ? Color.white : Color.black;
    }

    void OnDisable()
    {
        backdrop.texture = null;
        Release();
    }

    RenderTexture Capture()
    {
        Camera camera = FindGameplayCamera();
        if (camera == null)
        {
            Debug.LogWarning("InspectBackdrop: no gameplay camera found, the examine background stays black.", this);
            return null;
        }
        int width = Mathf.Max(64, Screen.width / 2);
        int height = Mathf.Max(64, Screen.height / 2);
        RenderTexture shot = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.Default);

        // URP way of rendering a camera once into a texture; Camera.Render is the fallback for other pipelines
        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = shot };
        if (RenderPipeline.SupportsRenderRequest(camera, request))
        {
            RenderPipeline.SubmitRenderRequest(camera, request);
        }
        else
        {
            RenderTexture previous = camera.targetTexture;
            camera.targetTexture = shot;
            camera.Render();
            camera.targetTexture = previous;
        }

        // Down: each halving averages pixels together
        RenderTexture current = shot;
        for (int i = 0; i < blurSteps; i++)
        {
            RenderTexture smaller = RenderTexture.GetTemporary(Mathf.Max(8, current.width / 2), Mathf.Max(8, current.height / 2), 0);
            smaller.filterMode = FilterMode.Bilinear;
            Graphics.Blit(current, smaller);
            RenderTexture.ReleaseTemporary(current);
            current = smaller;
        }
        // Up two steps, so the result is smooth instead of blocky when stretched over the screen
        for (int i = 0; i < 2; i++)
        {
            RenderTexture bigger = RenderTexture.GetTemporary(current.width * 2, current.height * 2, 0);
            bigger.filterMode = FilterMode.Bilinear;
            Graphics.Blit(current, bigger);
            RenderTexture.ReleaseTemporary(current);
            current = bigger;
        }
        return current;
    }

    // The player's camera (it is not tagged MainCamera), falling back to Camera.main
    static Camera FindGameplayCamera()
    {
        PlayerCamera playerCamera = FindFirstObjectByType<PlayerCamera>();
        if (playerCamera != null)
        {
            Camera camera = playerCamera.GetComponentInChildren<Camera>();
            if (camera == null)
            {
                camera = playerCamera.GetComponentInParent<Camera>();
            }
            if (camera != null)
            {
                return camera;
            }
        }
        return Camera.main;
    }

    void Release()
    {
        if (still != null)
        {
            RenderTexture.ReleaseTemporary(still);
            still = null;
        }
    }
}
