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
            child.gameObject.layer = gameObject.layer; // only the preview camera sees it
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
        float largest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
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
