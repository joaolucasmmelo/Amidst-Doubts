using System.Collections.Generic;
using UnityEngine;

// Arms and legs coming off. The model is cut into pieces that share the skeleton (Hollow_Body, Hollow_ArmL,
// Hollow_ArmR, Hollow_LegL, Hollow_LegR, Hollow_Head, built by SourceArt/Hollow/build_hollow.py), every cut closed
// by a flesh cap on both sides. When EnemyHealth says a limb is severed: the piece's renderer turns off (the body
// keeps its capped stump), a copy frozen in the current pose falls off with physics, blood bursts from the cut and
// the stump drips for a while. The limb's hitboxes turn off.
// Built by Tools > Amidst Doubts > Setup Hollow Dismember
[RequireComponent(typeof(EnemyHealth))]
public class EnemyDismember : MonoBehaviour
{
    [Tooltip("Material of the blood particles (URP Particles Unlit)")]
    [SerializeField] Material bloodMaterial;


    // Piece and blood numbers live in the EnemyData (Dismember), read when a piece comes off
    static EnemyData defaults;
    EnemyBrain brain;
    EnemyLegs legs;
    EnemyData Data => brain != null && brain.Data != null ? brain.Data : defaults ??= ScriptableObject.CreateInstance<EnemyData>();
    float pieceSpeed => Data.pieceSpeed;
    float pieceLifetime => Data.pieceLifetime;
    int burstCount => Data.bloodBurstCount;
    float dripTime => Data.bloodDripTime;

    const int IgnoreRaycastLayer = 2;
    const int GoreSubmesh = 1;

    static readonly (BodyPart part, string suffix, HumanBodyBones stump)[] Segments =
    {
        (BodyPart.LeftArm, "ArmL", HumanBodyBones.LeftUpperArm),
        (BodyPart.RightArm, "ArmR", HumanBodyBones.RightUpperArm),
        (BodyPart.LeftLeg, "LegL", HumanBodyBones.LeftUpperLeg),
        (BodyPart.RightLeg, "LegR", HumanBodyBones.RightUpperLeg),
        (BodyPart.Head, "Head", HumanBodyBones.Neck),
    };

    EnemyHealth health;
    Animator animator;
    readonly Dictionary<BodyPart, SkinnedMeshRenderer> pieces = new();

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        brain = GetComponent<EnemyBrain>();
        legs = GetComponent<EnemyLegs>();
        animator = GetComponentInChildren<Animator>();
        foreach (SkinnedMeshRenderer renderer in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            foreach ((BodyPart part, string suffix, _) in Segments)
            {
                if (renderer.name.EndsWith("_" + suffix))
                {
                    pieces[part] = renderer;
                }
            }
        }
    }

    void OnEnable()
    {
        health.Severed += OnSevered;
        health.Damaged += OnDamaged;
    }

    void OnDisable()
    {
        health.Severed -= OnSevered;
        health.Damaged -= OnDamaged;
    }

    // Every shot that lands sprays a little blood where it went in (direction zero = not a shot: no blood)
    void OnDamaged(BodyPart part, float damage, Vector3 point, Vector3 direction)
    {
        // Same scale as the hit reaction: a normal hit (the gait's hitReferenceDamage) gives bloodHitCount
        float reference = legs != null && legs.Gait != null ? legs.Gait.hitReferenceDamage : 10f;
        float scale = reference > 0f ? Mathf.Clamp(damage / reference, 0.5f, 2f) : 1f;
        Blood.Hit(bloodMaterial, point, direction, Mathf.RoundToInt(Data.bloodHitCount * scale));
        if (direction.sqrMagnitude > 0.0001f)
        {
            SoundBank.Play(Sounds.FleshHit, point, Mathf.Lerp(0.6f, 1f, scale - 0.5f));
        }
    }

    void OnSevered(BodyPart part, Vector3 point, Vector3 direction)
    {
        Detach(part, direction);
    }

    // ========================================================
    // PIECES
    // ========================================================

    // Restored from a save with this limb already lost: just gone, no piece, no blood
    public void HideRestored(BodyPart part)
    {
        if (pieces.TryGetValue(part, out SkinnedMeshRenderer renderer) && renderer != null)
        {
            renderer.enabled = false;
            DisableHitboxes(part);
        }
    }

    // Takes the part off the body: hides it, drops a frozen copy with physics, blood at the cut.
    // false when this model has no such piece (or it's already off)
    public bool Detach(BodyPart part, Vector3 direction)
    {
        if (!pieces.TryGetValue(part, out SkinnedMeshRenderer renderer) || renderer == null || !renderer.enabled)
        {
            return false;
        }

        Mesh baked = new Mesh { name = renderer.sharedMesh.name + " (severed)" };
        renderer.BakeMesh(baked, true);
        renderer.enabled = false;
        DisableHitboxes(part);

        Transform frame = renderer.transform;
        bool hasCap = CapOf(baked, out Vector3 localCenter, out Vector3 localNormal);
        Vector3 cut = hasCap ? frame.TransformPoint(localCenter) : renderer.bounds.center;
        // The piece's cap faces the body; the stump sprays the other way, where the piece was
        Vector3 outward = hasCap ? -frame.TransformDirection(localNormal).normalized : Vector3.up;

        GameObject piece = new GameObject($"{name} {part} (severed)") { layer = IgnoreRaycastLayer };
        piece.transform.SetPositionAndRotation(frame.position, frame.rotation);
        piece.AddComponent<MeshFilter>().sharedMesh = baked;
        piece.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        MeshCollider shape = piece.AddComponent<MeshCollider>();
        shape.sharedMesh = baked;
        shape.convex = true;
        piece.AddComponent<SeveredPiece>();
        ImpactSound.Add(piece, Sounds.GoreSplat, 0.9f, 3);

        Rigidbody body = piece.AddComponent<Rigidbody>();
        body.mass = MassOf(part);
        Vector3 fly = direction.sqrMagnitude > 0.0001f ? direction.normalized : outward;
        body.AddForce(fly * pieceSpeed + Vector3.up, ForceMode.VelocityChange);
        body.AddTorque(Random.insideUnitSphere * 4f, ForceMode.VelocityChange);
        if (pieceLifetime > 0f)
        {
            Destroy(piece, pieceLifetime);
        }

        Blood.Burst(bloodMaterial, cut, outward, burstCount);
        Transform stump = StumpBone(part);
        if (stump != null && dripTime > 0f)
        {
            Blood.Drip(bloodMaterial, cut, stump, dripTime);
        }
        return true;
    }

    // The head bursts (EnemyRagdoll on a head-burst death): the head mesh is hidden, blood gushes from the
    // neck and sprays along the shot, and chunks of it fly off with physics
    public void BurstHead(Vector3 direction)
    {
        if (!pieces.TryGetValue(BodyPart.Head, out SkinnedMeshRenderer renderer) || renderer == null || !renderer.enabled)
        {
            return;
        }

        Mesh baked = new Mesh();
        renderer.BakeMesh(baked, true);
        Transform frame = renderer.transform;
        bool hasCap = CapOf(baked, out Vector3 localCenter, out Vector3 localNormal);
        Destroy(baked);
        Vector3 center = renderer.bounds.center;
        Vector3 cut = hasCap ? frame.TransformPoint(localCenter) : center;
        Vector3 up = hasCap ? -frame.TransformDirection(localNormal).normalized : Vector3.up;
        Material[] materials = renderer.sharedMaterials;
        renderer.enabled = false;
        DisableHitboxes(BodyPart.Head);

        Vector3 fly = direction.sqrMagnitude > 0.0001f ? direction.normalized : up;
        Blood.Burst(bloodMaterial, center, (fly + up * 0.5f).normalized, burstCount * 2);
        Blood.Burst(bloodMaterial, cut, up, burstCount);
        Transform stump = StumpBone(BodyPart.Head);
        if (stump != null && dripTime > 0f)
        {
            Blood.Drip(bloodMaterial, cut, stump, dripTime * 2f);
        }

        for (int i = 0; i < Data.headGibCount; i++)
        {
            // Alternates skin and flesh (the gore material is the cut model's second one)
            Material material = materials.Length > 1 && i % 2 == 1 ? materials[1] : materials[0];
            SpawnGib(center, fly, up, material);
        }
    }

    // A small chunk thrown along the shot (spread out), with physics
    void SpawnGib(Vector3 center, Vector3 fly, Vector3 up, Material material)
    {
        GameObject gib = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        gib.name = $"{name} head chunk";
        gib.layer = IgnoreRaycastLayer;
        gib.transform.position = center + Random.insideUnitSphere * 0.06f;
        gib.transform.rotation = Random.rotation;
        gib.transform.localScale = new Vector3(Random.Range(0.03f, 0.07f), Random.Range(0.02f, 0.05f), Random.Range(0.03f, 0.07f));
        gib.GetComponent<MeshRenderer>().sharedMaterial = material;

        Rigidbody body = gib.AddComponent<Rigidbody>();
        body.mass = 0.2f;
        ImpactSound.Add(gib, Sounds.GoreSplat, 0.35f, 1, 2f);
        Vector3 velocity = fly * Random.Range(1.5f, 4f) + Random.insideUnitSphere * 2f + up * Random.Range(0.5f, 2f);
        body.AddForce(velocity, ForceMode.VelocityChange);
        body.AddTorque(Random.insideUnitSphere * 10f, ForceMode.VelocityChange);
        Destroy(gib, pieceLifetime > 0f ? pieceLifetime : 30f);
    }

    // Center and average normal of the flesh cap (the second submesh) in the mesh's space
    static bool CapOf(Mesh mesh, out Vector3 center, out Vector3 normal)
    {
        center = Vector3.zero;
        normal = Vector3.zero;
        if (mesh.subMeshCount <= GoreSubmesh)
        {
            return false;
        }
        int[] triangles = mesh.GetTriangles(GoreSubmesh);
        if (triangles.Length == 0)
        {
            return false;
        }
        Vector3[] vertices = mesh.vertices;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
            Vector3 area = Vector3.Cross(b - a, c - a);
            center += (a + b + c) / 3f * area.magnitude;
            normal += area;
        }
        float total = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            total += Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]], vertices[triangles[i + 2]] - vertices[triangles[i]]).magnitude;
        }
        center = total > 0f ? center / total : vertices[triangles[0]];
        return normal.sqrMagnitude > 0f;
    }

    void DisableHitboxes(BodyPart part)
    {
        foreach (Hitbox hitbox in GetComponentsInChildren<Hitbox>())
        {
            if (hitbox.Part == part)
            {
                hitbox.gameObject.SetActive(false);
            }
        }
    }

    Transform StumpBone(BodyPart part)
    {
        if (animator == null || !animator.isHuman)
        {
            return null;
        }
        foreach ((BodyPart segment, _, HumanBodyBones bone) in Segments)
        {
            if (segment == part)
            {
                return animator.GetBoneTransform(bone);
            }
        }
        return null;
    }

    float MassOf(BodyPart part)
    {
        switch (part)
        {
            case BodyPart.LeftLeg:
            case BodyPart.RightLeg:
                return Data.legMass;
            case BodyPart.Head:
                return Data.headMass;
            default:
                return Data.armMass;
        }
    }
}
