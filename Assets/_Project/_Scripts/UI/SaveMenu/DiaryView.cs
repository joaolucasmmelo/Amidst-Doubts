using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// The 3D half of the save screen: the diary itself (with its pen) flies from the table to right in front of
// the camera, the world behind it darkens, and a world-space canvas lies on each open page so the menu is
// written on them. Closing flies it back to where it was. Runs on real time: the game is paused meanwhile
public class DiaryView : MonoBehaviour
{
    // Pixel size of a page canvas along its width; text sizes are picked for this
    public const float PageCanvasWidth = 500f;

    const float FlyTime = 0.45f;
    const float ReturnTime = 0.3f;
    // How much of the screen width the open diary covers
    const float ScreenFill = 0.77f;
    // Raises the book a little on screen, so its near edge isn't cut off by the bottom of the screen
    const float RaiseOnScreen = 0.014f;
    // Pages turned toward the camera, like a book held up to read
    const float Tilt = -76f;
    const float DimAlpha = 0.82f;
    // The PS1 screen effect (pixels, color banding) made the writing hard to read: it fades out while the
    // diary is up and comes back as it goes
    static readonly int PS1StrengthId = Shader.PropertyToID("_PS1Strength");
    float ps1Strength = -1f;

    public RectTransform LeftPage { get; private set; }
    public RectTransform RightPage { get; private set; }
    public bool IsAnimating => state == State.Flying || state == State.Returning;

    enum State { Idle, Flying, Shown, Returning }
    State state;

    // The diary being shown and how to put it back exactly as it was
    DiaryPages diary;
    Transform diaryTransform;
    Vector3 restLocalPosition;
    Quaternion restLocalRotation;
    Collider[] disabledColliders = Array.Empty<Collider>();
    Renderer[] diaryRenderers = Array.Empty<Renderer>();
    ShadowCastingMode[] diaryShadows = Array.Empty<ShadowCastingMode>();
    Material[][] diaryMaterials = Array.Empty<Material[]>();
    Transform pen;
    Vector3 penLocalPosition;
    Quaternion penLocalRotation;

    Renderer[] viewmodelRenderers = Array.Empty<Renderer>();
    Canvas dimCanvas;
    Image dim;
    Camera viewCamera;

    Vector3 startPosition, endPosition;
    Quaternion startRotation, endRotation;
    float time;
    Action onReturned;

    // Starts the fly-in. False if there is no camera to show it on (the caller falls back to the flat screen)
    public bool Open(DiaryPages pages)
    {
        viewCamera = Camera.main;
        if (pages == null || pages.leftPage == null || pages.rightPage == null || viewCamera == null)
        {
            return false;
        }
        Clear();
        diary = pages;
        diaryTransform = pages.transform;
        restLocalPosition = diaryTransform.localPosition;
        restLocalRotation = diaryTransform.localRotation;

        // While it is in the player's hands it can't be hit, and it casts no shadows on the room
        disabledColliders = Array.FindAll(pages.GetComponentsInChildren<Collider>(), c => c.enabled);
        foreach (Collider collider in disabledColliders)
        {
            collider.enabled = false;
        }
        diaryRenderers = pages.GetComponentsInChildren<Renderer>();
        diaryShadows = Array.ConvertAll(diaryRenderers, r => r.shadowCastingMode);
        diaryMaterials = Array.ConvertAll(diaryRenderers, r => r.sharedMaterials);
        foreach (Renderer renderer in diaryRenderers)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        // Up close it ignores the room's lights (a candle 20 cm away would wash the pages out)
        SetViewMaterial(pages.book, pages.bookViewMaterial);
        SetViewMaterial(pages.pen, pages.penViewMaterial);
        RestPen(pages);

        LeftPage = CreatePage(pages.leftPage, pages.pageSize, "LeftPageCanvas");
        RightPage = CreatePage(pages.rightPage, pages.pageSize, "RightPageCanvas");

        startPosition = diaryTransform.position;
        startRotation = diaryTransform.rotation;
        ComputeEndPose();

        HideViewmodel();
        CreateDim();
        ps1Strength = Shader.GetGlobalFloat(PS1StrengthId);

        time = 0f;
        state = State.Flying;
        Apply(0f);
        SoundBank.Play(Sounds.DiaryOpen, viewCamera.transform.position, 0.9f, 0f);
        return true;
    }

    // Flies the diary back to the table, then calls onDone
    public void Return(Action onDone)
    {
        if (diaryTransform == null || state == State.Idle)
        {
            Clear();
            onDone?.Invoke();
            return;
        }
        onReturned = onDone;
        SoundBank.Play(Sounds.DiaryClose, viewCamera != null ? viewCamera.transform.position : diaryTransform.position, 0.9f, 0f);
        // Arms and gun come back right away, and the writing goes: it's only the book flying back now
        ShowViewmodel();
        if (LeftPage != null) LeftPage.gameObject.SetActive(false);
        if (RightPage != null) RightPage.gameObject.SetActive(false);
        // Flies back from wherever it is (it may still be on its way)
        startPosition = diaryTransform.position;
        startRotation = diaryTransform.rotation;
        Transform parent = diaryTransform.parent;
        endPosition = parent != null ? parent.TransformPoint(restLocalPosition) : restLocalPosition;
        endRotation = parent != null ? parent.rotation * restLocalRotation : restLocalRotation;
        time = 0f;
        state = State.Returning;
    }

    // Puts everything back at once (end of the return, scene change, menu destroyed)
    public void Clear()
    {
        if (ps1Strength >= 0f)
        {
            Shader.SetGlobalFloat(PS1StrengthId, ps1Strength);
            ps1Strength = -1f;
        }
        if (diaryTransform != null)
        {
            diaryTransform.localPosition = restLocalPosition;
            diaryTransform.localRotation = restLocalRotation;
        }
        foreach (Collider collider in disabledColliders)
        {
            if (collider != null) collider.enabled = true;
        }
        for (int i = 0; i < diaryRenderers.Length; i++)
        {
            if (diaryRenderers[i] == null) continue;
            diaryRenderers[i].shadowCastingMode = diaryShadows[i];
            diaryRenderers[i].sharedMaterials = diaryMaterials[i];
        }
        if (pen != null)
        {
            pen.localPosition = penLocalPosition;
            pen.localRotation = penLocalRotation;
        }
        pen = null;
        disabledColliders = Array.Empty<Collider>();
        diaryRenderers = Array.Empty<Renderer>();
        if (LeftPage != null) Destroy(LeftPage.gameObject);
        if (RightPage != null) Destroy(RightPage.gameObject);
        if (dimCanvas != null) Destroy(dimCanvas.gameObject);
        ShowViewmodel();
        diary = null;
        diaryTransform = null;
        LeftPage = RightPage = null;
        state = State.Idle;
    }

    void ShowViewmodel()
    {
        foreach (Renderer renderer in viewmodelRenderers)
        {
            if (renderer != null) renderer.enabled = true;
        }
        viewmodelRenderers = Array.Empty<Renderer>();
    }

    void OnDestroy()
    {
        Clear();
    }

    void Update()
    {
        if (state == State.Flying || state == State.Returning)
        {
            if (diaryTransform == null)
            {
                Clear();
                return;
            }
            time += Time.unscaledDeltaTime;
            float duration = state == State.Flying ? FlyTime : ReturnTime;
            float t = Mathf.Clamp01(time / duration);
            Apply(t);
            if (t >= 1f)
            {
                if (state == State.Flying)
                {
                    state = State.Shown;
                }
                else
                {
                    Action done = onReturned;
                    onReturned = null;
                    Clear();
                    done?.Invoke();
                }
            }
        }
    }

    void Apply(float t)
    {
        // Ease out: quick start, gentle arrival
        float e = 1f - Mathf.Pow(1f - t, 3f);
        diaryTransform.SetPositionAndRotation(
            Vector3.LerpUnclamped(startPosition, endPosition, e),
            Quaternion.SlerpUnclamped(startRotation, endRotation, e));
        float shown = state == State.Returning ? 1f - e : e;
        if (dim != null)
        {
            dim.color = new Color(0f, 0f, 0f, DimAlpha * shown);
        }
        if (ps1Strength > 0f)
        {
            Shader.SetGlobalFloat(PS1StrengthId, ps1Strength * (1f - shown));
        }
    }

    // In front of the camera, centered, sized so the open book fills most of the screen width.
    // Measured on the book alone (the pen lying beside it would make it look wider)
    void ComputeEndPose()
    {
        Quaternion saved = diaryTransform.rotation;
        diaryTransform.rotation = Quaternion.identity;
        Bounds book = BookBounds();
        diaryTransform.rotation = saved;
        // Offset from the pivot to the book's center, in the diary's own axes
        Vector3 centerOffset = book.center - diaryTransform.position;

        float halfVertical = viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float halfHorizontal = Mathf.Atan(Mathf.Tan(halfVertical) * viewCamera.aspect);
        float distance = book.size.x / (ScreenFill * 2f * Mathf.Tan(halfHorizontal));
        // Keep the top and bottom edges on screen too
        float height = book.size.z * Mathf.Abs(Mathf.Sin(Tilt * Mathf.Deg2Rad));
        distance = Mathf.Max(distance, height / (0.85f * 2f * Mathf.Tan(halfVertical)));
        distance = Mathf.Clamp(distance, 0.12f, 1.2f);

        // Reader side (+Z of the diary) toward the camera, pages tilted up to face it
        endRotation = viewCamera.transform.rotation * Quaternion.Euler(Tilt, 0f, 0f) * Quaternion.Euler(0f, 180f, 0f);
        Vector3 center = viewCamera.transform.position + viewCamera.transform.forward * distance + viewCamera.transform.up * RaiseOnScreen;
        endPosition = center - endRotation * centerOffset;
        dimDistance = distance + 0.15f;
        Debug.Log($"[SaveMenu] Diary view: book {book.size.x:0.00} x {book.size.z:0.00} m, {distance:0.00} m from the camera " +
                  $"(camera at {viewCamera.transform.position}, diary goes to {endPosition}).");
    }

    // The largest renderer is the book (the other part is the pen)
    Bounds BookBounds()
    {
        if (diary.book != null)
        {
            return diary.book.bounds;
        }
        Renderer book = null;
        foreach (Renderer renderer in diaryRenderers)
        {
            if (book == null || renderer.bounds.size.sqrMagnitude > book.bounds.size.sqrMagnitude)
            {
                book = renderer;
            }
        }
        return book != null ? book.bounds : new Bounds(diaryTransform.position, Vector3.one * 0.3f);
    }

    float dimDistance = 0.5f;

    // World-space canvas lying on the page; content goes in its RectTransform (PageCanvasWidth wide)
    static RectTransform CreatePage(Transform anchor, Vector2 size, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
        go.layer = anchor.gameObject.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(anchor, false);
        float scale = size.x / PageCanvasWidth;
        rect.sizeDelta = new Vector2(PageCanvasWidth, size.y / scale);
        rect.localScale = Vector3.one * scale;
        rect.localPosition = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        // Drawn after the darkening behind the book
        canvas.sortingOrder = 1;
        return rect;
    }

    // Darkens the world behind the diary: a camera-space canvas just behind the book, so the book
    // (closer to the camera) is drawn over it
    void CreateDim()
    {
        GameObject go = new GameObject("DiaryDim", typeof(RectTransform), typeof(Canvas));
        dimCanvas = go.GetComponent<Canvas>();
        dimCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        dimCanvas.worldCamera = viewCamera;
        dimCanvas.planeDistance = dimDistance;
        dimCanvas.sortingOrder = -1;
        GameObject image = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)image.transform;
        rect.SetParent(go.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        dim = image.GetComponent<Image>();
        dim.raycastTarget = false;
        dim.color = new Color(0f, 0f, 0f, 0f);
    }

    static void SetViewMaterial(Renderer renderer, Material material)
    {
        if (renderer == null || material == null)
        {
            return;
        }
        Material[] materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            materials[i] = material;
        }
        renderer.sharedMaterials = materials;
    }

    // Lays the pen on the right page's outer margin (pose worked out by the builder), so it shows whole
    void RestPen(DiaryPages pages)
    {
        if (pages.pen == null || pages.penRest == null)
        {
            return;
        }
        pen = pages.pen.transform;
        penLocalPosition = pen.localPosition;
        penLocalRotation = pen.localRotation;
        pen.SetPositionAndRotation(pages.penRest.position, pages.penRest.rotation);
    }

    // The arms and gun would be inside the book. Only their meshes are turned off: the camera itself
    // hangs from the arms rig, so the holder object must stay active
    void HideViewmodel()
    {
        viewmodelRenderers = ViewmodelMeshes.Hide(viewCamera.transform);
    }
}
