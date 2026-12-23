using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(CharacterController))]
public class EnemyMotor : MonoBehaviour
{
    public enum EnemyMoveType
    {
        Mobile,
        Fixed
    }

    [Header("Type")]
    public EnemyMoveType moveType = EnemyMoveType.Mobile;

    [Header("References")]
    public CharacterController controller;
    public Transform target;
    public NavMeshAgent agent;

    [Header("Movement")]
    public float moveSpeed = 3f;
    public float gravity = -20f;
    public float rotationSpeed = 10f;

    [HideInInspector]
    public float activeSpeedOverride = -1f;

    /// <summary>1 is full speed. Enemy AI lowers this while strafing, holding, or stepping away.</summary>
    [HideInInspector]
    public float speedScale = 1f;

    /// <summary>
    /// Extra cap while move and facing differ (true strafe via SetMoveAndFacing).
    /// Covers AI orbit and reaction Hold the same way, regardless of script order.
    /// </summary>
    [HideInInspector]
    public float strafeSpeedMultiplier = 0.25f;

    /// <summary>World-space radius of the capsule that actually collides (scale included).</summary>
    public float BodyRadius
    {
        get
        {
            if (controller == null)
                return 0f;
            return controller.radius * HorizontalScale;
        }
    }

    /// <summary>World-space radius other agents steer around (NavMeshAgent.radius is scaled by the Transform).</summary>
    public float AvoidanceRadius => agent != null ? agent.radius * HorizontalScale : 0f;

    float HorizontalScale
    {
        get
        {
            Vector3 scale = transform.lossyScale;
            return Mathf.Max(0.01f, Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        }
    }

    public float GetActiveSpeed()
    {
        float speed = activeSpeedOverride > 0f ? activeSpeedOverride : moveSpeed;
        float scale = Mathf.Clamp(speedScale, 0f, 1f);

        // Sidestepping while looking at the player always slows down, whether
        // EnemyAI set speedScale this frame or a reaction drove SetMoveAndFacing.
        if (faceMoveSeparately)
            scale = Mathf.Min(scale, Mathf.Clamp(strafeSpeedMultiplier, 0.1f, 1f));

        return speed * scale;
    }

    [Header("Knockback")]
    [SerializeField] private bool faceHitSourceDuringKnockback = true;
    [SerializeField] private float postKnockbackRecoveryTime = 0.2f;

    [Header("Hit Stun")]
    [SerializeField] private float hitStunTimer;

    float movementLockTimer;

    Vector3 knockbackVelocity;
    float knockbackTimer;
    Vector3 knockbackFaceDirection;

    float hitFacingLockTimer;
    Vector3 hitFacingLockDirection;

    Vector3 verticalVelocity;
    Vector3 moveDirection;
    Vector3 aimDirection;
    bool faceMoveSeparately;

    /// <summary>
    /// 0..1 fraction of the active speed. NavMeshAgent braking and avoidance lower it;
    /// every other move request runs at full speed (1).
    /// </summary>
    float moveThrottle = 1f;

    // Agent re-sync after knockback / leaps / spawns that leave the NavMesh surface.
    const float AgentResyncDistance = 1f;
    const float AgentRecoverInterval = 0.5f;
    const float AgentRecoverSampleRadius = 1.5f;
    float nextAgentRecoverTime;

    /// <summary>Last destination handed to the agent by EnemyNavigation (agent.destination is the snapped point).</summary>
    [System.NonSerialized] public Vector3 navRequestedGoal;
    [System.NonSerialized] public bool navHasRequest;
    [System.NonSerialized] public float navLastRepathTime = -10f;

    /// <summary>
    /// Set for the current guard only. Blocks rotation from movement, hit-facing,
    /// and knockback. EnemyAI.HoldDefendFacing is what writes the yaw.
    /// Do not also force this rotation in LateUpdate: the sprite billboard runs late,
    /// and a late root turn pulls that sprite off the camera.
    /// </summary>
    public bool lockFacing;

    /// <summary>
    /// When true, EnemyMotor skips its own Move (gravity included).
    /// Used while another system owns the body, e.g. a parabolic leap.
    /// </summary>
    [HideInInspector]
    public bool suppressLocomotion;

    public bool AnimFacesAim => !lockFacing && faceMoveSeparately && aimDirection.sqrMagnitude > 0.0001f;
    public Vector3 AnimAimDirection => aimDirection;

    void Awake()
    {
        if (!controller)
            controller = GetComponent<CharacterController>();

        if (!agent)
            agent = GetComponent<NavMeshAgent>();

        if (agent != null)
        {
            agent.updatePosition = false;
            agent.updateRotation = false;

            // Keep agent footprint close to the capsule that actually moves, but
            // never larger than the baked Humanoid radius — oversized visuals
            // (e.g. Crawling-Robot scale 3.5) otherwise fail narrow corridor paths
            // and steer the long way around (looks like they're walking off).
            if (controller != null)
            {
                float bakedRadius = 0.2f;
                int settingsCount = NavMesh.GetSettingsCount();
                for (int i = 0; i < settingsCount; i++)
                {
                    NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(i);
                    if (settings.agentTypeID == agent.agentTypeID)
                    {
                        bakedRadius = Mathf.Max(0.05f, settings.agentRadius);
                        break;
                    }
                }

                float bodyRadius = Mathf.Max(0.05f, BodyRadius);
                float worldRadius = Mathf.Min(bodyRadius, bakedRadius);
                float verticalScale = Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));
                float bodyHeight = controller.height * verticalScale;
                float worldHeight = Mathf.Max(worldRadius * 2f, Mathf.Min(bodyHeight, bakedRadius * 4f));

                // NavMeshAgent multiplies radius and height by the Transform scale. Assigning
                // meters directly made scale-3.5 enemies avoid each other as if 1.7 m wide.
                agent.radius = worldRadius / HorizontalScale;
                agent.height = worldHeight / verticalScale;
                agent.baseOffset = 0f;
            }

            // Always start disabled: Unity logs "Failed to create agent..." if an
            // enabled agent wakes with no baked NavMesh. Re-enable in Start when safe.
            agent.enabled = false;
        }

        // A planted enemy stays put. A non-kinematic body would still slide when the player hits it.
        if (moveType == EnemyMoveType.Fixed)
        {
            Rigidbody body = GetComponent<Rigidbody>();
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
        }
    }

    void Start()
    {
        if (agent != null && SceneHasNavMesh())
            agent.enabled = true;
    }

    void Update()
    {
        if (HitStopperManager.Frozen)
            return;

        Move();
    }

    void LateUpdate()
    {
        if (HitStopperManager.Frozen)
            return;

        if (agent != null && agent.enabled)
        {
            agent.speed = GetActiveSpeed();
            SyncAgentToBody();
        }

        // A blocked hit still starts a face-the-attacker snap. While the guard
        // is up, drop that snap here so it cannot yaw the root after the billboard.
        if (lockFacing)
            hitFacingLockTimer = 0f;
        else if (hitFacingLockTimer > 0f && faceHitSourceDuringKnockback)
        {
            FaceDirectionInstant(hitFacingLockDirection);
            hitFacingLockTimer -= EnemyClock.deltaTime;
        }

        // Do not clear activeSpeedOverride here. Motor.Update (-100) runs before
        // EnemyAI (-50), so Move() consumes the value AI wrote last frame. AI
        // resets and rewrites the override each Update.
    }

    void Move()
    {
        if (!controller)
            return;

        if (suppressLocomotion)
            return;

        if (controller.isGrounded && verticalVelocity.y < 0f)
            verticalVelocity.y = -2f;

        verticalVelocity.y += gravity * EnemyClock.deltaTime;

        if (moveType == EnemyMoveType.Fixed)
        {
            if (hitStunTimer > 0f)
                hitStunTimer -= EnemyClock.deltaTime;

            Vector3 gravityOnly = new Vector3(0f, verticalVelocity.y, 0f);
            controller.Move(gravityOnly * EnemyClock.deltaTime);
            return;
        }

        // Knockback first. Hit stun must not block it.
        if (knockbackTimer > 0f)
        {
            ApplyKnockbackAndGravityOnly();

            if (!lockFacing && faceHitSourceDuringKnockback)
                FaceDirectionInstant(knockbackFaceDirection);

            knockbackTimer -= EnemyClock.deltaTime;

            if (knockbackTimer <= 0f)
            {
                knockbackTimer = 0f;
                knockbackVelocity = Vector3.zero;
                movementLockTimer = Mathf.Max(movementLockTimer, postKnockbackRecoveryTime);
            }

            return;
        }

        if (hitStunTimer > 0f)
        {
            hitStunTimer -= EnemyClock.deltaTime;

            Vector3 gravityOnly = new Vector3(0f, verticalVelocity.y, 0f);
            controller.Move(gravityOnly * EnemyClock.deltaTime);
            return;
        }

        if (movementLockTimer > 0f)
        {
            movementLockTimer -= EnemyClock.deltaTime;

            if (!lockFacing && faceHitSourceDuringKnockback)
                FaceDirectionInstant(knockbackFaceDirection);

            Vector3 gravityOnly = new Vector3(0f, verticalVelocity.y, 0f);
            controller.Move(gravityOnly * EnemyClock.deltaTime);
            return;
        }

        Vector3 finalMove = moveDirection * (GetActiveSpeed() * moveThrottle);
        finalMove.y = verticalVelocity.y;

        controller.Move(finalMove * EnemyClock.deltaTime);

        Rotate();
    }

    /// <summary>
    /// The agent never moves the Transform (updatePosition = false); it follows the body.
    /// nextPosition handles normal frames. A body that ended up far from the agent
    /// (knockback, leap) or an agent that dropped off the mesh is re-placed once, not every frame.
    /// </summary>
    void SyncAgentToBody()
    {
        Vector3 body = transform.position;

        if (agent.isOnNavMesh)
        {
            agent.nextPosition = body;
            if (PlanarDistance(agent.nextPosition, body) <= AgentResyncDistance)
                return;
        }

        if (EnemyClock.time < nextAgentRecoverTime)
            return;
        nextAgentRecoverTime = EnemyClock.time + AgentRecoverInterval;

        // Only re-place when the mesh point is clearly closer to the body than the agent is,
        // so a body parked off-mesh cannot trigger a Warp loop.
        if (NavMesh.SamplePosition(body, out NavMeshHit hit, AgentRecoverSampleRadius, agent.areaMask)
            && PlanarDistance(hit.position, body) < AgentResyncDistance * 0.5f)
        {
            agent.Warp(hit.position);
            ClearNavRequest();
        }
    }

    static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    public void ClearNavRequest()
    {
        navHasRequest = false;
        navLastRepathTime = -10f;
    }

    void ApplyKnockbackAndGravityOnly()
    {
        Vector3 finalMove = knockbackVelocity;
        finalMove.y = verticalVelocity.y;

        controller.Move(finalMove * EnemyClock.deltaTime);
    }

    void Rotate()
    {
        if (lockFacing || hitFacingLockTimer > 0f)
            return;

        if (moveDirection.sqrMagnitude < 0.001f && aimDirection.sqrMagnitude < 0.001f)
            return;

        RotateToward(aimDirection.sqrMagnitude > 0.001f ? aimDirection : moveDirection);
    }

    public void RotateToward(Vector3 dir)
    {
        if (lockFacing || hitFacingLockTimer > 0f)
            return;

        dir.y = 0f;

        if (dir.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRot = Quaternion.LookRotation(dir.normalized);

        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRot,
            rotationSpeed * EnemyClock.deltaTime
        );
    }

    void FaceDirectionInstant(Vector3 dir)
    {
        dir.y = 0f;

        if (dir.sqrMagnitude < 0.001f)
            return;

        transform.rotation = Quaternion.LookRotation(dir.normalized);
    }

    public void SetMoveDirection(Vector3 dir)
    {
        ApplyMove(dir, dir);
    }

    /// <summary>
    /// Move along a NavMeshAgent desired velocity. Direction comes from the agent;
    /// magnitude becomes a 0..1 throttle against <paramref name="referenceSpeed"/>
    /// (the agent.speed it was computed with), so braking and avoidance slowdowns survive
    /// while this enemy's own speed settings still set the top speed.
    /// </summary>
    public void SetMoveVelocity(Vector3 velocity, float referenceSpeed)
    {
        velocity.y = 0f;
        ApplyMove(velocity, velocity);
        if (moveDirection.sqrMagnitude > 0.0001f && referenceSpeed > 0.0001f)
            moveThrottle = Mathf.Clamp01(velocity.magnitude / referenceSpeed);
    }

    /// <summary>World velocity this motor will try to apply next Move (before collisions).</summary>
    public Vector3 RequestedVelocity => moveDirection * (GetActiveSpeed() * moveThrottle);

    /// <summary>Move one way while looking another. Used when holding turns into a strafe.</summary>
    public void SetMoveAndFacing(Vector3 moveDir, Vector3 faceDir)
    {
        ApplyMove(moveDir, faceDir);
    }

    void ApplyMove(Vector3 dir, Vector3 faceDir)
    {
        if (moveType == EnemyMoveType.Fixed)
            return;

        if (knockbackTimer > 0f)
            return;

        if (hitStunTimer > 0f)
            return;

        if (movementLockTimer > 0f)
            return;

        dir.y = 0f;
        faceDir.y = 0f;
        moveThrottle = 1f;
        moveDirection = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;
        aimDirection = faceDir.sqrMagnitude > 0.0001f ? faceDir.normalized : moveDirection;
        faceMoveSeparately = moveDirection.sqrMagnitude > 0.0001f
            && aimDirection.sqrMagnitude > 0.0001f
            && Vector3.Angle(moveDirection, aimDirection) > 8f;
    }

    public void Stop()
    {
        moveThrottle = 1f;
        moveDirection = Vector3.zero;
        aimDirection = Vector3.zero;
        faceMoveSeparately = false;
    }

    public float GetSpeed()
    {
        if (!controller)
            return 0f;

        Vector3 v = controller.velocity;
        v.y = 0f;
        return v.magnitude;
    }

    /// <summary>True while AI asked to move this frame — steadier than CC velocity for anims.</summary>
    public bool HasMoveIntent => moveDirection.sqrMagnitude > 0.0001f;

    public Vector3 MoveIntent => moveDirection;

    public bool IsGrounded()
    {
        return controller != null && controller.isGrounded;
    }

    public void ForceFacing(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f)
            return;

        transform.rotation = Quaternion.LookRotation(dir.normalized);
    }

    public void FaceDirection(Vector3 dir)
    {
        if (lockFacing || hitFacingLockTimer > 0f)
            return;

        FaceDirectionInstant(dir);
    }

    public void ApplyHitStun(float time)
    {
        if (knockbackTimer > 0f)
            return;

        hitStunTimer = time;
        moveDirection = Vector3.zero;
    }

    public void DoKnockback(Vector3 dir, float force, float time)
    {
        // Fixed enemies take the hit, but they do not slide.
        if (moveType == EnemyMoveType.Fixed)
            return;

        dir.y = 0f;

        if (dir.sqrMagnitude < 0.001f)
            return;

        Vector3 knockbackDir = dir.normalized;

        knockbackVelocity = knockbackDir * force;
        knockbackTimer = time;

        // Move away from hit, but face hit source.
        knockbackFaceDirection = -knockbackDir;

        if (lockFacing)
            return;

        // Lock facing until knockback + recovery finishes.
        hitFacingLockDirection = knockbackFaceDirection;
        hitFacingLockTimer = time + postKnockbackRecoveryTime + 0.05f;

        if (faceHitSourceDuringKnockback)
            FaceDirectionInstant(hitFacingLockDirection);

        hitStunTimer = 0f;
        moveDirection = Vector3.zero;
    }

    public void AddMovementLock(float time)
    {
        movementLockTimer = Mathf.Max(movementLockTimer, time);
        moveDirection = Vector3.zero;
    }

    public bool IsInKnockback()
    {
        return knockbackTimer > 0f;
    }

    public bool IsInHitStun()
    {
        return hitStunTimer > 0f;
    }

    public bool IsMovementLocked()
    {
        return movementLockTimer > 0f || knockbackTimer > 0f || hitStunTimer > 0f;
    }

    static bool SceneHasNavMesh()
    {
        var triangulation = NavMesh.CalculateTriangulation();
        return triangulation.vertices != null && triangulation.vertices.Length > 0;
    }
}