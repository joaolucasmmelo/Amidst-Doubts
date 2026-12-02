using UnityEngine;

public class ItemInspector : MonoBehaviour
{
    [SerializeField] Camera previewCamera;
    [SerializeField] Transform modelRoot;
    [SerializeField] float targetSize = 1f;
    [SerializeField] float rotationSpeed = 0.4f;

    GameObject currentModel;

    void Awake()
    {
        previewCamera.enabled = false;
        AddStageLights();
    }

    // The stage sits far from the level and had no light of its own: it borrowed the scene's sun, and in a
    // scene without one (the House) every item came out black. A warm key light and a cool fill, kept short
    // so they never reach the level
    void AddStageLights()
    {
        Transform view = previewCamera.transform;
        StageLight("InspectKeyLight", view.TransformPoint(new Vector3(-1.2f, 1.4f, 0.4f)), new Color(1f, 0.93f, 0.82f), 7f);
        StageLight("InspectFillLight", view.TransformPoint(new Vector3(1.4f, -0.4f, 0.8f)), new Color(0.7f, 0.78f, 0.95f), 3f);
    }

    void StageLight(string lightName, Vector3 position, Color color, float intensity)
    {
        Light light = new GameObject(lightName).AddComponent<Light>();
        light.transform.SetParent(transform, true);
        light.transform.position = position;
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = 8f;
        light.shadows = LightShadows.None;
    }
    public bool Show(ItemData data)
    {
        Hide();

        if (data.InspectModel == null)
        {
            return false;
        }

        modelRoot.localRotation = Quaternion.identity;
        currentModel = Instantiate(data.InspectModel, modelRoot);
        currentModel.transform.localPosition = Vector3.zero;
        currentModel.transform.localRotation = Quaternion.identity;

        foreach (Collider collider in currentModel.GetComponentsInChildren<Collider>())
        {
            collider.enabled = false;
        }
        foreach (Transform child in currentModel.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = gameObject.layer;
        }

        FitToView(currentModel);
        previewCamera.enabled = true;
        return true;
    }
    public void Hide()
    {
        if (currentModel != null)
        {
            Destroy(currentModel);
            currentModel = null;
        }
        previewCamera.enabled = false;
    }
    public void Rotate(Vector2 delta)
    {
        Transform cam = previewCamera.transform;
        modelRoot.Rotate(cam.up, -delta.x * rotationSpeed, Space.World);
        modelRoot.Rotate(cam.right, delta.y * rotationSpeed, Space.World);
    }
    // Scales the model so its largest side matches targetSize and centers it on the pivot
    void FitToView(GameObject model)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return;
        }

        Bounds bounds = GetBounds(renderers);
        float largest = bounds.size.magnitude;
        if (largest > 0f)
        {
            model.transform.localScale *= targetSize / largest;
        }

        // Bounds change after scaling, so measure again before centering
        bounds = GetBounds(renderers);
        model.transform.position += modelRoot.position - bounds.center;
    }
    static Bounds GetBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }
        return bounds;
    }
}
