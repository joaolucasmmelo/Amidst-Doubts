using UnityEditor;
using UnityEngine;

// Drops the selected objects straight down until their bottom touches the first mesh below them
// (a table, a shelf, the floor). Works on the visible meshes, so colliders don't need to match.
//   Tools > Amidst Doubts > Drop To Surface   (shortcut: End)
public static class DropToSurface
{
    // How far above the object's bottom the search starts, so an object slightly sunk into a surface comes up
    const float StartAbove = 0.05f;

    [MenuItem("Tools/Amidst Doubts/Drop To Surface _END")]
    static void Drop()
    {
        MeshFilter[] meshes = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
        foreach (Transform target in Selection.transforms)
        {
            Bounds bounds = BoundsOf(target);
            Vector3 origin = new Vector3(bounds.center.x, bounds.min.y + StartAbove, bounds.center.z);
            if (FindSurface(origin, target, meshes, out float distance))
            {
                Undo.RecordObject(target, "Drop To Surface");
                target.position += Vector3.down * (distance - StartAbove);
            }
            else
            {
                Debug.LogWarning($"[Drop] Nothing below {target.name}.", target);
            }
        }
    }

    [MenuItem("Tools/Amidst Doubts/Drop To Surface _END", true)]
    static bool DropValidate() => Selection.transforms.Length > 0;

    static Bounds BoundsOf(Transform target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(target.position, Vector3.zero);
        }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }
        return bounds;
    }

    // Closest mesh hit straight down from 'origin', ignoring the object itself
    static bool FindSurface(Vector3 origin, Transform self, MeshFilter[] meshes, out float best)
    {
        best = float.PositiveInfinity;
        foreach (MeshFilter filter in meshes)
        {
            if (filter.sharedMesh == null || filter.transform.IsChildOf(self))
            {
                continue;
            }
            MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled || !filter.gameObject.activeInHierarchy)
            {
                continue;
            }
            Bounds b = renderer.bounds;
            if (origin.x < b.min.x || origin.x > b.max.x || origin.z < b.min.z || origin.z > b.max.z || b.min.y > origin.y)
            {
                continue;
            }
            if (RaycastMesh(filter, origin, out float distance) && distance < best)
            {
                best = distance;
            }
        }
        return !float.IsPositiveInfinity(best);
    }

    // Downward ray against every triangle of the mesh (Möller–Trumbore, in world space)
    internal static bool RaycastMesh(MeshFilter filter, Vector3 origin, out float best)
    {
        best = float.PositiveInfinity;
        Mesh mesh = filter.sharedMesh;
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = toWorld.MultiplyPoint3x4(vertices[i]);
        }
        Vector3 direction = Vector3.down;
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]];
            Vector3 e1 = vertices[triangles[i + 1]] - a;
            Vector3 e2 = vertices[triangles[i + 2]] - a;
            Vector3 p = Vector3.Cross(direction, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f)
            {
                continue;
            }
            float inv = 1f / det;
            Vector3 s = origin - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f)
            {
                continue;
            }
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(direction, q) * inv;
            if (v < 0f || u + v > 1f)
            {
                continue;
            }
            float t = Vector3.Dot(e2, q) * inv;
            if (t >= 0f && t < best)
            {
                best = t;
            }
        }
        return !float.IsPositiveInfinity(best);
    }
}
