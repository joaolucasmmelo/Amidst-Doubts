using UnityEngine;

// A trigger collider on a boss that shots can hit (PlayerShooting), passing them to the BossHealth above it.
// BossHealth builds plain zones on the model's bones at start (torso, head, arms, legs: multiplier 1).
// The weak point is one placed in the prefab (the WeakPoint object), marked Weak Point with its own multiplier.
// It sticks to a bone of the model at start (Follow Bone + Offset, drawn in the Scene view when selected), so
// moving it is just picking another bone or offset in the Inspector. A shot landing on the body right at the weak
// point (inside it, or within Hit Margin) counts as a weak point hit too, so it works even buried inside the body
[RequireComponent(typeof(Collider))]
public class BossHitZone : MonoBehaviour
{
    [Tooltip("This is the boss's weak point: hits here use its multiplier (and can stagger it)")]
    [SerializeField] bool weakPoint;
    [Tooltip("Damage multiplier of hits on this zone (the weak point's should be high, e.g. 3-5)")]
    [SerializeField] float multiplier = 1f;

    [Header("Placement")]
    [Tooltip("Sticks to a bone of the model when the game starts. Off = stays where it is in the prefab")]
    [SerializeField] bool followBone;
    [SerializeField] HumanBodyBones bone = HumanBodyBones.Head;
    [Tooltip("Position relative to the bone, in meters (x = right, y = up, z = forward of the boss)")]
    [SerializeField] Vector3 offset;
    [Tooltip("Shots that land on the body this close to the weak point (meters) still count as hitting it")]
    [SerializeField] float hitMargin = 0.08f;

    BossHealth owner;
    Collider zoneCollider;

    public bool IsWeakPoint => weakPoint;
    public float Multiplier => multiplier;

    void Awake()
    {
        zoneCollider = GetComponent<Collider>();
        zoneCollider.isTrigger = true;
        owner = GetComponentInParent<BossHealth>();
        if (weakPoint && followBone)
        {
            AttachToBone();
        }
        if (owner != null)
        {
            owner.Register(this);
        }
    }

    // A shot: where it hit and which way it was going
    public void TakeShot(float amount, Vector3 point, Vector3 direction)
    {
        if (owner != null)
        {
            owner.TakeHit(amount, this, point, direction);
        }
    }

    // The point is inside this zone or within Hit Margin of it
    public bool Contains(Vector3 point)
    {
        if (zoneCollider == null || !zoneCollider.enabled || !gameObject.activeInHierarchy)
        {
            return false;
        }
        Vector3 closest = zoneCollider.ClosestPoint(point);
        return (closest - point).sqrMagnitude <= hitMargin * hitMargin;
    }

    // Plain zone around a bone (from it to the next bone), made at start by BossHealth
    public static BossHitZone CreateCapsule(Transform from, Transform to, float radius, string zoneName)
    {
        var zone = new GameObject(zoneName);
        zone.layer = from.gameObject.layer;
        zone.transform.SetParent(from, false);

        // Built in the bone's space: the capsule runs along the bone toward the next one
        Vector3 local = to != null ? from.InverseTransformPoint(to.position) : Vector3.up * 0.2f;
        float scale = Mathf.Max(0.0001f, from.lossyScale.x);
        float length = local.magnitude;
        int axis = 0;
        for (int i = 1; i < 3; i++)
        {
            if (Mathf.Abs(local[i]) > Mathf.Abs(local[axis]))
            {
                axis = i;
            }
        }
        CapsuleCollider capsule = zone.AddComponent<CapsuleCollider>();
        capsule.isTrigger = true;
        capsule.direction = axis;
        capsule.radius = radius / scale;
        capsule.height = length + capsule.radius * 2f;
        capsule.center = local * 0.5f;
        return zone.AddComponent<BossHitZone>();
    }

    public static BossHitZone CreateSphere(Transform bone, float radius, Vector3 worldOffset, string zoneName)
    {
        var zone = new GameObject(zoneName);
        zone.layer = bone.gameObject.layer;
        zone.transform.SetParent(bone, false);
        zone.transform.position = bone.position + worldOffset;
        SphereCollider sphere = zone.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = radius / Mathf.Max(0.0001f, bone.lossyScale.x);
        return zone.AddComponent<BossHitZone>();
    }

    // Moves under the bone, at the offset measured in the boss's own axes (so it reads the same whatever the
    // bone's orientation), keeping its world size
    void AttachToBone()
    {
        Animator animator = FindModelAnimator(transform);
        Transform target = animator != null && animator.isHuman ? animator.GetBoneTransform(bone) : null;
        if (target == null)
        {
            Debug.LogWarning($"{name}: bone {bone} not found on the boss model, the weak point stays where it is", this);
            return;
        }
        Transform root = owner != null ? owner.transform : transform.root;
        Vector3 scale = transform.lossyScale;
        transform.SetParent(target, true);
        transform.position = target.position + root.TransformDirection(offset);
        Vector3 parentScale = target.lossyScale;
        transform.localScale = new Vector3(scale.x / Mathf.Max(0.0001f, parentScale.x),
            scale.y / Mathf.Max(0.0001f, parentScale.y), scale.z / Mathf.Max(0.0001f, parentScale.z));
    }

    static Animator FindModelAnimator(Transform from)
    {
        BossHealth health = from.GetComponentInParent<BossHealth>();
        Transform root = health != null ? health.transform : from.root;
        return root.GetComponentInChildren<Animator>();
    }

#if UNITY_EDITOR
    // The weak point, where it will sit in the game (on its bone), so it can be placed without pressing Play
    void OnDrawGizmos()
    {
        if (!weakPoint)
        {
            return;
        }
        Vector3 center = transform.position;
        if (followBone && !Application.isPlaying)
        {
            Animator animator = FindModelAnimator(transform);
            Transform target = animator != null && animator.isHuman && animator.avatar != null ? animator.GetBoneTransform(bone) : null;
            if (target != null)
            {
                BossHealth health = GetComponentInParent<BossHealth>();
                Transform root = health != null ? health.transform : transform.root;
                center = target.position + root.TransformDirection(offset);
            }
        }
        float radius = 0.2f;
        if (TryGetComponent(out SphereCollider sphere))
        {
            radius = sphere.radius * transform.lossyScale.x;
        }
        Gizmos.color = new Color(1f, 0.2f, 0.1f, 0.35f);
        Gizmos.DrawSphere(center, radius);
        Gizmos.color = new Color(1f, 0.2f, 0.1f, 1f);
        Gizmos.DrawWireSphere(center, radius + hitMargin);
    }
#endif
}
