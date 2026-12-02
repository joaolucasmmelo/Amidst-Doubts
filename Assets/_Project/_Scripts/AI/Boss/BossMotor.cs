using UnityEngine;
using UnityEngine.AI;

// Moves the boss's body like something big and heavy. The NavMeshAgent only plans the path; this walks it:
// the body only walks forward, turns at a limited speed with angular acceleration, and slows down to turn when
// the way to go is far to the side. Movement goes through agent.Move, so it slides along walls but never leaves
// the NavMesh. BossBrain decides where to go and how fast (MoveSpeed), and asks this for turning in place
// (FacePoint) and for walking straight across passages (StepStraight)
[DefaultExecutionOrder(50)]
[RequireComponent(typeof(NavMeshAgent))]
public class BossMotor : MonoBehaviour
{
    // Below this distance a straight step doesn't wait to face the point (it's right there)
    const float StepAlignDistance = 0.2f;
    // Distance before the end of the path where it starts slowing down
    const float SlowDownDistance = 0.6f;
    // Full speed with the way ahead within this angle; stops to turn beyond StopAngle
    const float FullSpeedAngle = 35f;
    const float StopAngle = 100f;
    // Below this walking speed (m/s) a turn counts as turning in place
    const float InPlaceSpeed = 0.4f;

    NavMeshAgent agent;
    BossData data;
    float speed;
    float yawVelocity;
    bool faceRequested;
    Vector3 faceDirection;
    bool steppedThisFrame;

    // Speed the brain wants right now (patrol, search, chase)
    public float MoveSpeed { get; set; } = 1f;
    public float Speed => speed;

    public void Setup(BossData bossData)
    {
        data = bossData;
    }

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        // The agent plans, this moves and turns
        agent.updateRotation = false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || data == null || !agent.enabled || !agent.isOnNavMesh)
        {
            ConsumeRequests();
            return;
        }

        // The agent never walks by itself
        agent.isStopped = true;
        agent.velocity = Vector3.zero;

        if (steppedThisFrame)
        {
            ConsumeRequests();
            return;
        }

        // Crossing a link is driven by the brain (StepStraight); here it only turns in place if asked
        if (agent.isOnOffMeshLink)
        {
            speed = 0f;
            Turn(faceRequested ? faceDirection : Vector3.zero, dt);
            ConsumeRequests();
            return;
        }

        Vector3 goal = Vector3.zero;
        float goalSpeed = 0f;
        if (faceRequested)
        {
            goal = faceDirection;
        }
        else if (agent.hasPath && !agent.pathPending)
        {
            goal = agent.steeringTarget - transform.position;
            goal.y = 0f;
            float remaining = agent.remainingDistance - agent.stoppingDistance;
            if (remaining > 0.01f)
            {
                goalSpeed = MoveSpeed * AlignFactor(goal) * Mathf.Clamp01(remaining / SlowDownDistance + 0.3f);
            }
        }

        Turn(goal, dt);

        speed = Mathf.MoveTowards(speed, goalSpeed, data.acceleration * dt);
        if (speed > 0.001f)
        {
            agent.Move(AvoidDoorLeaves(transform.forward * (speed * dt)));
        }
        ConsumeRequests();
    }

    // Turns in place toward a point this frame (call every frame while it should keep facing it)
    public void FacePoint(Vector3 point)
    {
        FaceDirection(point - transform.position);
    }

    public void FaceDirection(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }
        faceRequested = true;
        faceDirection = direction;
    }

    // One frame of walking straight to a point (across passages, where the path must stay inside the doorway).
    // Returns true when there
    public bool StepStraight(Vector3 target)
    {
        float dt = Time.deltaTime;
        steppedThisFrame = true;

        Vector3 toTarget = target - transform.position;
        Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
        float factor = flat.magnitude < StepAlignDistance ? 1f : AlignFactor(flat);

        Turn(flat, dt);
        speed = Mathf.MoveTowards(speed, MoveSpeed * factor, data.acceleration * dt);
        // Never stalls completely right at the point
        float step = Mathf.Max(speed, flat.magnitude < StepAlignDistance ? MoveSpeed * 0.5f : 0f) * dt;
        transform.position = Vector3.MoveTowards(transform.position, target, step);
        return (transform.position - target).sqrMagnitude <= 0.0025f;
    }

    // A push of its own (the attack's lunge): moves along the NavMesh, stopped by door leaves
    public void Nudge(Vector3 motion)
    {
        if (agent.enabled && agent.isOnNavMesh && !agent.isOnOffMeshLink)
        {
            agent.Move(AvoidDoorLeaves(motion));
        }
    }

    // After a teleport (warp, load): no leftover momentum
    public void ResetMotion()
    {
        speed = 0f;
        yawVelocity = 0f;
    }

    // ==== DOOR LEAVES ====

    const float LeafCastHeight = 1f;
    const float LeafCastSkin = 0.05f;
    readonly RaycastHit[] leafHits = new RaycastHit[8];

    // The NavMesh doesn't always know where a door leaf is: walking into one slides along it instead of going through
    Vector3 AvoidDoorLeaves(Vector3 motion)
    {
        float distance = motion.magnitude;
        if (distance < 0.0001f)
        {
            return motion;
        }
        Vector3 direction = motion / distance;
        Vector3 origin = transform.position + Vector3.up * (LeafCastHeight - agent.baseOffset);
        int count = Physics.SphereCastNonAlloc(origin, agent.radius * 0.8f, direction, leafHits, distance + LeafCastSkin,
            ~0, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;
        Vector3 normal = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = leafHits[i];
            if (hit.distance <= 0f || hit.distance >= nearest || hit.collider.GetComponentInParent<Door>() == null)
            {
                continue;
            }
            nearest = hit.distance;
            normal = hit.normal;
        }
        if (nearest == float.MaxValue)
        {
            return motion;
        }

        float free = Mathf.Max(0f, nearest - LeafCastSkin);
        Vector3 flatNormal = new Vector3(normal.x, 0f, normal.z).normalized;
        Vector3 slide = Vector3.ProjectOnPlane(direction * (distance - free), flatNormal);
        return direction * free + slide;
    }

    // 1 when the way to go is ahead, 0 when it's at StopAngle or more to the side
    float AlignFactor(Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.0001f)
        {
            return 0f;
        }
        float angle = Vector3.Angle(transform.forward, direction);
        return Mathf.InverseLerp(StopAngle, FullSpeedAngle, angle);
    }

    // Turns toward the direction, accelerating and braking the turn. Zero direction = just stops turning
    void Turn(Vector3 direction, float dt)
    {
        float yaw = transform.eulerAngles.y;
        direction.y = 0f;
        float delta = 0f;
        if (direction.sqrMagnitude > 0.0001f)
        {
            delta = Mathf.DeltaAngle(yaw, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
        }

        // Standing still it turns slower, stepping around on the turn clips; walking it curves at the full turn speed
        float walking = Mathf.Clamp01(speed / InPlaceSpeed);
        float maxTurn = Mathf.Lerp(Mathf.Min(data.turnInPlaceSpeed, data.turnSpeed), data.turnSpeed, walking);
        // Fastest speed that can still brake before the goal
        float braking = Mathf.Sqrt(2f * data.turnAcceleration * Mathf.Abs(delta));
        float targetVelocity = Mathf.Sign(delta) * Mathf.Min(maxTurn, braking);
        yawVelocity = Mathf.MoveTowards(yawVelocity, targetVelocity, data.turnAcceleration * dt);

        float turn = yawVelocity * dt;
        if (Mathf.Abs(delta) < 0.01f || (Mathf.Sign(turn) == Mathf.Sign(delta) && Mathf.Abs(turn) > Mathf.Abs(delta)))
        {
            turn = delta;
            yawVelocity = 0f;
        }
        transform.rotation = Quaternion.Euler(0f, yaw + turn, 0f);
    }

    void ConsumeRequests()
    {
        faceRequested = false;
        steppedThisFrame = false;
    }
}
