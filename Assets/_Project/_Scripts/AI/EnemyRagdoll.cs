using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations.Rigging;

// Death as a ragdoll. When EnemyHealth says it died: the brain lets go of everything, AI, motor, animation and
// procedural rigs turn off, and a ragdoll is built right then on the Humanoid bones (bodies, capsules and joints
// with limits), so the prefab needs no setup. The killing shot pushes the part it hit. A head-burst death bursts
// the head first (EnemyDismember); limbs already severed are left out of the ragdoll. The corpse stays
// (EnemyData.corpseLifetime). Built by Tools > Amidst Doubts > Setup Hollow Dismember
[RequireComponent(typeof(EnemyHealth))]
public class EnemyRagdoll : MonoBehaviour
{
    // Seconds-free numbers of the body: kilograms and collider radius as a fraction of the bone's length
    const float HipsMass = 12f, ChestMass = 14f, HeadMass = 5f;
    const float UpperArmMass = 2.5f, LowerArmMass = 2f, UpperLegMass = 8f, LowerLegMass = 5f;
    const float HeadRadius = 0.11f;

    EnemyHealth health;
    EnemyBrain brain;
    EnemyDismember dismember;
    Animator animator;
    readonly List<Rigidbody> bodies = new();
    bool dead;

    public bool IsDead => dead;

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        brain = GetComponent<EnemyBrain>();
        dismember = GetComponent<EnemyDismember>();
        animator = GetComponentInChildren<Animator>();
    }

    void OnEnable()
    {
        health.Died += OnDied;
    }

    void OnDisable()
    {
        health.Died -= OnDied;
    }

    void OnDied(BodyPart part, Vector3 point, Vector3 direction, bool headBurst)
    {
        if (dead)
        {
            return;
        }
        dead = true;

        if (brain != null)
        {
            brain.Die();
        }
        StopEverything();
        if (headBurst && dismember != null)
        {
            dismember.BurstHead(direction);
        }

        if (animator != null && animator.isHuman)
        {
            Build(headBurst);
            IgnoreSelfCollisions();
            Push(point, direction);
        }

        EnemyData data = brain != null ? brain.Data : null;
        if (data != null && data.corpseLifetime > 0f)
        {
            Destroy(gameObject, data.corpseLifetime);
        }
    }

    // Everything that moves or poses the body stops; the bones keep the last pose for the ragdoll to start from
    void StopEverything()
    {
        foreach (MonoBehaviour behaviour in GetComponents<MonoBehaviour>())
        {
            if (behaviour != this && !(behaviour is EnemyHealth) && !(behaviour is EnemyDismember))
            {
                behaviour.enabled = false;
            }
        }
        NavMeshAgent agent = GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.enabled = false;
        }
        foreach (Collider collider in GetComponents<Collider>())
        {
            collider.enabled = false;
        }
        foreach (Hitbox hitbox in GetComponentsInChildren<Hitbox>())
        {
            hitbox.gameObject.SetActive(false);
        }
        foreach (RigBuilder builder in GetComponentsInChildren<RigBuilder>())
        {
            builder.enabled = false;
        }
        if (animator != null)
        {
            animator.enabled = false;
        }
    }

    // ========================================================
    // BUILDING THE RAGDOLL
    // ========================================================

    void Build(bool headBurst)
    {
        Transform hipsBone = Bone(HumanBodyBones.Hips);
        Transform spine = Bone(HumanBodyBones.Spine);
        Transform chestBone = Bone(HumanBodyBones.Chest) ?? spine;
        Transform neck = Bone(HumanBodyBones.Neck);
        Transform headBone = Bone(HumanBodyBones.Head);
        if (hipsBone == null || chestBone == null)
        {
            return;
        }

        Vector3 right = transform.right;
        Vector3 forward = transform.forward;

        Rigidbody hips = Capsule(hipsBone, spine != null ? spine : chestBone, HipsMass, 0.6f, null);
        Rigidbody chest = Capsule(chestBone, neck != null ? neck : headBone, ChestMass, 0.55f, hips);
        // The body thuds on the floor (a couple of times at most)
        ImpactSound.Add(hips.gameObject, Sounds.HollowBodyFall, 1f, 2);
        ImpactSound.Add(chest.gameObject, Sounds.HollowBodyFall, 0.8f, 1);
        Hinge(chest, right, -20f, 30f, 15f, 15f);

        if (headBone != null && !headBurst)
        {
            Rigidbody head = Sphere(headBone, HeadRadius, HeadMass, chest);
            Hinge(head, right, -40f, 40f, 30f, 30f);
        }

        foreach ((BodyPart part, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end, float upperMass, float lowerMass, bool arm) in new[]
        {
            (BodyPart.LeftArm, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, UpperArmMass, LowerArmMass, true),
            (BodyPart.RightArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, UpperArmMass, LowerArmMass, true),
            (BodyPart.LeftLeg, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, UpperLegMass, LowerLegMass, false),
            (BodyPart.RightLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, UpperLegMass, LowerLegMass, false),
        })
        {
            // A severed limb is gone: its (hidden) bones just follow the body
            if (health.IsSevered(part))
            {
                continue;
            }
            Transform upperBone = Bone(upper), lowerBone = Bone(lower), endBone = Bone(end);
            if (upperBone == null || lowerBone == null || endBone == null)
            {
                continue;
            }
            Rigidbody parent = arm ? chest : hips;
            float thickness = arm ? 0.2f : 0.25f;

            Rigidbody upperBody = Capsule(upperBone, lowerBone, upperMass, thickness, parent);
            Vector3 upperDirection = (lowerBone.position - upperBone.position).normalized;
            Twist(upperBody, upperDirection, forward, arm ? 70f : 60f, arm ? 70f : 30f);

            Rigidbody lowerBody = Capsule(lowerBone, endBone, lowerMass, thickness * 0.85f, upperBody);
            Vector3 lowerDirection = (endBone.position - lowerBone.position).normalized;
            // Elbows and knees bend one way only: around the axis that bends them further from the pose they're in
            // (straight: knees bend back, elbows forward)
            Vector3 bendAxis = Vector3.Cross(upperDirection, lowerDirection);
            if (bendAxis.sqrMagnitude < 0.01f)
            {
                bendAxis = arm ? -right : right;
            }
            Hinge(lowerBody, bendAxis.normalized, -5f, 130f, 5f, 5f);
        }
    }

    Transform Bone(HumanBodyBones bone)
    {
        return animator.GetBoneTransform(bone);
    }

    // Body with a capsule along the bone to its child (radius = length x thickness / 2)
    Rigidbody Capsule(Transform bone, Transform child, float mass, float thickness, Rigidbody parent)
    {
        Vector3 local = child != null ? bone.InverseTransformPoint(child.position) : Vector3.up * 0.2f;
        float length = local.magnitude;
        int axis = 0;
        for (int i = 1; i < 3; i++)
        {
            if (Mathf.Abs(local[i]) > Mathf.Abs(local[axis]))
            {
                axis = i;
            }
        }
        CapsuleCollider capsule = bone.gameObject.AddComponent<CapsuleCollider>();
        capsule.direction = axis;
        capsule.radius = length * thickness * 0.5f;
        capsule.height = length + capsule.radius;
        capsule.center = local * 0.5f;
        return AddBody(bone, mass, parent);
    }

    Rigidbody Sphere(Transform bone, float radius, float mass, Rigidbody parent)
    {
        SphereCollider sphere = bone.gameObject.AddComponent<SphereCollider>();
        sphere.radius = radius / Mathf.Max(0.0001f, bone.lossyScale.x);
        sphere.center = bone.InverseTransformPoint(bone.position + Vector3.up * radius * 0.8f);
        return AddBody(bone, mass, parent);
    }

    Rigidbody AddBody(Transform bone, float mass, Rigidbody parent)
    {
        Rigidbody body = bone.gameObject.AddComponent<Rigidbody>();
        body.mass = mass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        bodies.Add(body);

        if (parent != null)
        {
            CharacterJoint joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parent;
            joint.enableProjection = true;
        }
        return body;
    }

    // Joint that bends around one axis (twist limits), with a little give on the others (swing limits)
    static void Hinge(Rigidbody body, Vector3 worldAxis, float low, float high, float swing1, float swing2)
    {
        CharacterJoint joint = body.GetComponent<CharacterJoint>();
        if (joint == null)
        {
            return;
        }
        Transform bone = body.transform;
        joint.axis = bone.InverseTransformDirection(worldAxis);
        joint.swingAxis = bone.InverseTransformDirection(Vector3.Cross(worldAxis, Vector3.up).sqrMagnitude > 0.01f
            ? Vector3.Cross(worldAxis, Vector3.up).normalized : Vector3.forward);
        joint.lowTwistLimit = new SoftJointLimit { limit = low };
        joint.highTwistLimit = new SoftJointLimit { limit = high };
        joint.swing1Limit = new SoftJointLimit { limit = swing1 };
        joint.swing2Limit = new SoftJointLimit { limit = swing2 };
    }

    // Shoulder and hip: turns around the bone a bit, swings freely within the limits
    static void Twist(Rigidbody body, Vector3 boneDirection, Vector3 forward, float swing1, float swing2)
    {
        CharacterJoint joint = body.GetComponent<CharacterJoint>();
        if (joint == null)
        {
            return;
        }
        Transform bone = body.transform;
        Vector3 swing = Vector3.ProjectOnPlane(forward, boneDirection);
        joint.axis = bone.InverseTransformDirection(boneDirection);
        joint.swingAxis = bone.InverseTransformDirection(swing.sqrMagnitude > 0.0001f ? swing.normalized : Vector3.up);
        joint.lowTwistLimit = new SoftJointLimit { limit = -30f };
        joint.highTwistLimit = new SoftJointLimit { limit = 30f };
        joint.swing1Limit = new SoftJointLimit { limit = swing1 };
        joint.swing2Limit = new SoftJointLimit { limit = swing2 };
    }

    // The body's own parts never collide with each other (they'd push apart and jitter on the floor)
    void IgnoreSelfCollisions()
    {
        var colliders = new List<Collider>();
        foreach (Rigidbody body in bodies)
        {
            colliders.AddRange(body.GetComponents<Collider>());
        }
        for (int i = 0; i < colliders.Count; i++)
        {
            for (int j = i + 1; j < colliders.Count; j++)
            {
                Physics.IgnoreCollision(colliders[i], colliders[j]);
            }
        }
    }

    // The killing shot shoves the body part closest to where it hit
    void Push(Vector3 point, Vector3 direction)
    {
        if (bodies.Count == 0)
        {
            return;
        }
        EnemyData data = brain != null ? brain.Data : null;
        float speed = data != null ? data.deathImpulse : 4f;
        Vector3 push = direction.sqrMagnitude > 0.0001f ? direction.normalized : -transform.forward;

        Rigidbody nearest = bodies[0];
        float best = float.MaxValue;
        foreach (Rigidbody body in bodies)
        {
            float distance = (body.worldCenterOfMass - point).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                nearest = body;
            }
        }
        nearest.AddForce(push * speed, ForceMode.VelocityChange);
        // The rest of the body gets a little of it, so it falls the way it was shot
        foreach (Rigidbody body in bodies)
        {
            if (body != nearest)
            {
                body.AddForce(push * speed * 0.2f, ForceMode.VelocityChange);
            }
        }
    }
}
