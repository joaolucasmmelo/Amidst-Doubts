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
    // Seen slightly from above, like a photo of the item
    const float ViewTilt = 14f;

    float spin;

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

        currentModel.transform.localRotation = DisplayPose(data, currentModel, out spin);
        FitToView(currentModel);
        ApplyView();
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
    // Free turn (inventory's Inspect)
    public void Rotate(Vector2 delta)
    {
        Transform cam = previewCamera.transform;
        modelRoot.Rotate(cam.up, -delta.x * rotationSpeed, Space.World);
        modelRoot.Rotate(cam.right, delta.y * rotationSpeed, Space.World);
    }
    // Turntable (pickup screen): around the item's own vertical, keeping the view from slightly above
    public void Spin(float degrees)
    {
        spin += degrees;
        ApplyView();
    }

    void ApplyView()
    {
        Transform view = previewCamera.transform;
        Quaternion facing = Quaternion.LookRotation(view.forward, view.up);
        modelRoot.rotation = Quaternion.AngleAxis(-ViewTilt, view.right) * facing * Quaternion.AngleAxis(spin, Vector3.up);
    }

    // How each kind of item is presented (its visuals stand on their base with their front toward -Z):
    // bottles, pots and herbs as they are; keys stood up on their tip, ring on top, broad side to the camera;
    // the box of bullets leaning back with its label up the right way. 'startSpin' gives a three-quarter view
    static Quaternion DisplayPose(ItemData data, GameObject model, out float startSpin)
    {
        if (data.IsKey)
        {
            startSpin = 25f;
            return StandKey(model);
        }
        if (data.name.Contains("Ammo"))
        {
            startSpin = 30f;
            // Label on the top face, read from the front: turned around, then leaned back toward the camera
            return Quaternion.AngleAxis(-55f, Vector3.right) * Quaternion.AngleAxis(180f, Vector3.up);
        }
        // The inkpot's label is on the side away from its pivot's front: turned around to face the camera
        if (data.name.Contains("Ink"))
        {
            startSpin = 145f;
            return Quaternion.identity;
        }
        startSpin = 20f;
        return Quaternion.identity;
    }

    // Long side up, thinnest side toward the camera, and the wider end (the ring) on top
    static Quaternion StandKey(GameObject model)
    {
        var points = new System.Collections.Generic.List<Vector3>();
        Matrix4x4 toModel = model.transform.worldToLocalMatrix;
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable)
            {
                continue;
            }
            Matrix4x4 m = toModel * filter.transform.localToWorldMatrix;
            foreach (Vector3 v in mesh.vertices)
            {
                points.Add(m.MultiplyPoint3x4(v));
            }
        }
        if (points.Count == 0)
        {
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
            {
                Bounds b = renderer.bounds;
                points.Add(toModel.MultiplyPoint3x4(b.min));
                points.Add(toModel.MultiplyPoint3x4(b.max));
            }
        }
        if (points.Count == 0)
        {
            return Quaternion.identity;
        }
        Vector3 min = points[0], max = points[0];
        foreach (Vector3 p in points)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        Vector3 size = max - min;
        Vector3 center = (min + max) * 0.5f;
        // Axes sorted: longest, middle, thinnest
        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        System.Array.Sort(axes, (a, b) => Vector3.Dot(size, b).CompareTo(Vector3.Dot(size, a)));
        Vector3 longAxis = axes[0], broad = axes[1], thin = axes[2];
        // The ring end spreads wider across the key than the tip end
        float lowMin = float.MaxValue, lowMax = float.MinValue, highMin = float.MaxValue, highMax = float.MinValue;
        foreach (Vector3 p in points)
        {
            float across = Vector3.Dot(p, broad);
            if (Vector3.Dot(p - center, longAxis) >= 0f)
            {
                highMin = Mathf.Min(highMin, across);
                highMax = Mathf.Max(highMax, across);
            }
            else
            {
                lowMin = Mathf.Min(lowMin, across);
                lowMax = Mathf.Max(lowMax, across);
            }
        }
        if (lowMax - lowMin > highMax - highMin)
        {
            longAxis = -longAxis;
        }
        return Quaternion.Inverse(Quaternion.LookRotation(thin, longAxis));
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
