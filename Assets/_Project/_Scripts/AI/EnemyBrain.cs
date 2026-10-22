using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Basic enemy behaviour: waits at its spot, chases the player on sight, goes through
// passages (bashing closed doors open) and attacks in range. Gives up and walks back
// to where it started when the player has been out of sight for a while
[RequireComponent(typeof(NavMeshAgent), typeof(EnemyVision), typeof(EnemyHealth))]
public class EnemyBrain : MonoBehaviour
{
    enum State
    {
        Idle,
        Chase,
        Attack,
        Return
    }

    const float TurnSpeed = 360f;
    const float HomeStoppingDistance = 0.1f;

    [SerializeField] EnemyData data;

    NavMeshAgent agent;
    EnemyVision vision;
    PlayerController player;
    Collider playerCollider;
    IDamageable playerDamageable;

    State state;
    Vector3 homePosition;
    Quaternion homeRotation;
    Vector3 lastKnownPosition;
    float lastSeenTime;
    float nextAttackTime;
    bool traversingLink;

    public EnemyData Data => data;

    void Awake()
    {
        if (data == null)
        {
            Debug.LogError($"{name} has no EnemyData assigned", this);
            enabled = false;
            return;
        }

        agent = GetComponent<NavMeshAgent>();
        vision = GetComponent<EnemyVision>();
        vision.Setup(data);
        GetComponent<EnemyHealth>().Setup(data);

        agent.speed = data.moveSpeed;
        // Links are traversed by hand so doors can be checked first
        agent.autoTraverseOffMeshLink = false;
    }

    void Start()
    {
        homePosition = transform.position;
        homeRotation = transform.rotation;

        player = FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            // The CharacterController is the player's real collider (the prefab also has a disabled capsule)
            playerCollider = player.GetComponent<CharacterController>();
            playerDamageable = player.GetComponent<IDamageable>();
        }
    }

    void Update()
    {
        if (traversingLink)
        {
            return;
        }

        if (agent.isOnOffMeshLink)
        {
            StartCoroutine(TraverseLink());
            return;
        }

        bool seesPlayer = vision.CanSee(playerCollider);
        if (seesPlayer)
        {
            lastKnownPosition = player.transform.position;
            lastSeenTime = Time.time;
        }

        switch (state)
        {
            case State.Idle:
                UpdateIdle(seesPlayer);
                break;
            case State.Chase:
                UpdateChase(seesPlayer);
                break;
            case State.Attack:
                UpdateAttack(seesPlayer);
                break;
            case State.Return:
                UpdateReturn(seesPlayer);
                break;
        }
    }

    // ========================================================
    // STATES
    // ========================================================

    void UpdateIdle(bool seesPlayer)
    {
        if (seesPlayer)
        {
            StartChase();
            return;
        }
        transform.rotation = Quaternion.RotateTowards(transform.rotation, homeRotation, TurnSpeed * Time.deltaTime);
    }

    void UpdateChase(bool seesPlayer)
    {
        if (seesPlayer && InAttackRange())
        {
            state = State.Attack;
            agent.ResetPath();
            return;
        }

        if (LostInterest())
        {
            GoHome();
            return;
        }

        agent.SetDestination(lastKnownPosition);
    }

    void UpdateAttack(bool seesPlayer)
    {
        if (!seesPlayer || !InAttackRange())
        {
            StartChase();
            return;
        }

        FaceTowards(player.transform.position);

        if (Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + data.attackCooldown;
            playerDamageable?.TakeDamage(data.attackDamage);
        }
    }

    void UpdateReturn(bool seesPlayer)
    {
        if (seesPlayer)
        {
            StartChase();
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= HomeStoppingDistance)
        {
            agent.ResetPath();
            state = State.Idle;
        }
    }

    void StartChase()
    {
        state = State.Chase;
        agent.stoppingDistance = data.attackRange * 0.8f;
    }

    void GoHome()
    {
        state = State.Return;
        agent.stoppingDistance = HomeStoppingDistance;
        agent.SetDestination(homePosition);
    }

    bool InAttackRange()
    {
        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        return offset.magnitude <= data.attackRange;
    }

    bool LostInterest()
    {
        return Time.time - lastSeenTime > data.loseInterestTime;
    }

    void FaceTowards(Vector3 point)
    {
        Vector3 direction = point - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
        {
            return;
        }
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), TurnSpeed * Time.deltaTime);
    }

    // ========================================================
    // PASSAGES
    // ========================================================

    // Walks across a passage link by hand. Closed doors are opened or bashed first
    IEnumerator TraverseLink()
    {
        traversingLink = true;
        OffMeshLinkData link = agent.currentOffMeshLinkData;
        Component owner = link.owner as Component;
        Door door = owner != null ? owner.GetComponent<Door>() : null;

        if (door != null)
        {
            yield return OpenDoor(door);

            if (!door.IsOpen)
            {
                // Gave up: leave the link and head back
                agent.Warp(transform.position);
                traversingLink = false;
                GoHome();
                yield break;
            }
            door.Hold(this);
        }

        Vector3 end = link.endPos + Vector3.up * agent.baseOffset;
        while ((transform.position - end).sqrMagnitude > 0.0025f)
        {
            FaceTowards(end);
            transform.position = Vector3.MoveTowards(transform.position, end, agent.speed * Time.deltaTime);
            yield return null;
        }

        agent.CompleteOffMeshLink();
        if (door != null)
        {
            door.Release(this);
        }
        traversingLink = false;
    }

    // Waits until the door is open: opens it directly if allowed, otherwise bashes it.
    // Stops trying after bashGiveUpTime
    IEnumerator OpenDoor(Door door)
    {
        if (data.Can(EnemyCapabilities.OpenDoors))
        {
            door.Hold(this);
            while (!door.IsOpen)
            {
                yield return null;
            }
            yield break;
        }

        float giveUpTime = Time.time + data.bashGiveUpTime;
        float nextBashTime = Time.time;

        while (!door.IsOpen && Time.time < giveUpTime)
        {
            FaceTowards(door.transform.position);

            if (Time.time >= nextBashTime && door.TryStartBashing(this))
            {
                nextBashTime = Time.time + data.bashCooldown;
                door.Bash(this, data.doorDamage);
            }
            yield return null;
        }

        door.StopBashing(this);

        if (door.IsOpen)
        {
            // Forcing the door through counts as a fresh lead on the player
            lastSeenTime = Time.time;
        }
    }
}
