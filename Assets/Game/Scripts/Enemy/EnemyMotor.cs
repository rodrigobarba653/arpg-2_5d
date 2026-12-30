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
    public NavMeshAgent agent;

    [Header("Movement")]
    [Tooltip("Base speed in units per second. EnemyAI uses it to chase when its Chase Speed is 0; patrol and return have their own speeds there.")]
    public float moveSpeed = 3f;
    public float gravity = -20f;
    public float rotationSpeed = 10f;

    const float MinStrafeScale = 0.1f;

    // Speed for this frame. EnemyAI is the only writer: one speed, one scale.
    float requestedSpeed = -1f;
    float speedScale = 1f;

    /// <summary>True while the AI asked for strafe speed this frame.</summary>
    public bool IsStrafeSpeed { get; private set; }
    float strafeScale = 0.25f;

    /// <summary>Start of an AI frame: back to Move Speed, full scale, and this cap while strafing.</summary>
    public void ResetSpeed(float strafeCap)
    {
        requestedSpeed = -1f;
        speedScale = 1f;
        IsStrafeSpeed = false;
        strafeScale = strafeCap;
    }

    /// <summary>Top speed for the current movement. 0 or less uses Move Speed.</summary>
    public void SetSpeed(float unitsPerSecond)
    {
        requestedSpeed = unitsPerSecond;
    }

    /// <summary>Slows the current movement (strafe, hold, step back). 1 is full speed.</summary>
    public void SetStrafeScale(float scale)
    {
        speedScale = scale;
        IsStrafeSpeed = true;
        strafeScale = scale;
    }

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

    /// <summary>
    /// Ground point under the capsule. The pivot can sit well below the floor (visual offset),
    /// so any NavMesh query must start here: with two walkable levels, one above the other,
    /// the pivot is closer to the wrong one.
    /// </summary>
    public Vector3 FeetPosition
    {
        get
        {
            Vector3 position = transform.position;
            if (controller == null)
                return position;

            float verticalScale = Mathf.Abs(transform.lossyScale.y);
            position.y = transform.TransformPoint(controller.center).y
                - controller.height * 0.5f * verticalScale - controller.skinWidth;
            return position;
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

    /// <summary>Speed before the strafe / hold scale.</summary>
    public float TopSpeed => requestedSpeed > 0f ? requestedSpeed : moveSpeed;

    /// <summary>
    /// 0..1 applied to TopSpeed. Moving one way while looking another (SetMoveAndFacing)
    /// is always capped by the strafe scale, whatever drove the move.
    /// </summary>
    public float ActiveSpeedScale
    {
        get
        {
            float scale = Mathf.Clamp(speedScale, 0f, 1f);
            if (faceMoveSeparately)
                scale = Mathf.Min(scale, Mathf.Clamp(strafeScale, MinStrafeScale, 1f));
            return scale;
        }
    }

    /// <summary>The speed in use right now, in units per second.</summary>
    public float GetActiveSpeed() => TopSpeed * ActiveSpeedScale;

    [Header("Knockback")]
    [SerializeField] private bool faceHitSourceDuringKnockback = true;
    [SerializeField] private float postKnockbackRecoveryTime = 0.2f;

    float hitStunTimer;
    float movementLockTimer;

    Vector3 knockbackVelocity;
    float knockbackTimer;
    Vector3 knockbackFaceDirection;

    float hitFacingLockTimer;
    Vector3 hitFacingLockDirection;

    // Set when the enemy appears, cleared once its feet stay on something. One touch is not
    // enough: a body that appears against a ceiling reports ground for a frame.
    bool dropping;
    float dropTime;
    float dropGroundedTime;
    const float LandedSeconds = 0.08f;
    const float MaxDropSeconds = 6f;

    /// <summary>Appeared in the air (event reveal) and has not landed yet. EnemyAI waits for it.</summary>
    public bool IsDropping => dropping && moveType == EnemyMoveType.Mobile;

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
    /// <summary>Taller than any step or slope error, lower than the gap between two walkable levels.</summary>
    const float AgentLevelHeight = 0.6f;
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
    [System.NonSerialized] public bool lockFacing;

    /// <summary>
    /// When true, EnemyMotor skips its own Move (gravity included).
    /// Used while another system owns the body, e.g. a parabolic leap.
    /// </summary>
    [System.NonSerialized] public bool suppressLocomotion;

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

    void OnEnable()
    {
        dropping = true;
        dropTime = 0f;
        dropGroundedTime = 0f;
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
            ForceFacing(hitFacingLockDirection);
            hitFacingLockTimer -= EnemyClock.deltaTime;
        }

        // Do not clear the requested speed here. Motor.Update (-100) runs before
        // EnemyAI (-50), so Move() consumes the value AI wrote last frame. AI
        // resets and rewrites it each Update (ResetSpeed / SetSpeed).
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

            MoveBody(Vector3.zero);
            return;
        }

        // Knockback first. Hit stun must not block it.
        if (knockbackTimer > 0f)
        {
            MoveBody(knockbackVelocity);

            if (!lockFacing && faceHitSourceDuringKnockback)
                ForceFacing(knockbackFaceDirection);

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

            MoveBody(Vector3.zero);
            return;
        }

        if (movementLockTimer > 0f)
        {
            movementLockTimer -= EnemyClock.deltaTime;

            if (!lockFacing && faceHitSourceDuringKnockback)
                ForceFacing(knockbackFaceDirection);

            MoveBody(Vector3.zero);
            return;
        }

        MoveBody(RequestedVelocity);
        Rotate();
    }

    /// <summary>Planar velocity plus gravity, for one frame.</summary>
    void MoveBody(Vector3 planarVelocity)
    {
        planarVelocity.y = verticalVelocity.y;
        controller.Move(planarVelocity * EnemyClock.deltaTime);

        if (dropping)
        {
            dropTime += EnemyClock.deltaTime;
            dropGroundedTime = controller.isGrounded ? dropGroundedTime + EnemyClock.deltaTime : 0f;
            if (dropGroundedTime >= LandedSeconds || dropTime > MaxDropSeconds)
                dropping = false;
        }
    }

    /// <summary>
    /// The agent never moves the Transform (updatePosition = false); it follows the body.
    /// nextPosition handles normal frames. A body that ended up far from the agent
    /// (knockback, leap) or an agent that dropped off the mesh is re-placed once, not every frame.
    /// </summary>
    void SyncAgentToBody()
    {
        Vector3 body = FeetPosition;

        if (agent.isOnNavMesh)
        {
            agent.nextPosition = body;
            if (EnemyNavigation.FlatDistance(agent.nextPosition, body) <= AgentResyncDistance
                && Mathf.Abs(agent.nextPosition.y - body.y) <= AgentLevelHeight)
                return;
        }

        if (EnemyClock.time < nextAgentRecoverTime)
            return;
        nextAgentRecoverTime = EnemyClock.time + AgentRecoverInterval;

        // Only re-place when the mesh point is clearly closer to the body than the agent is,
        // so a body parked off-mesh cannot trigger a Warp loop.
        if (NavMesh.SamplePosition(body, out NavMeshHit hit, AgentRecoverSampleRadius, agent.areaMask)
            && EnemyNavigation.FlatDistance(hit.position, body) < AgentResyncDistance * 0.5f
            && (!agent.isOnNavMesh || IsCloserThanAgent(hit.position, body)))
        {
            agent.Warp(hit.position);
            ClearNavRequest();
        }
    }

    /// <summary>Off sideways, or on another level (a tunnel under a walkway) than the body. Airborne bodies are neither.</summary>
    bool IsCloserThanAgent(Vector3 point, Vector3 body)
    {
        return EnemyNavigation.FlatDistance(agent.nextPosition, body) > AgentResyncDistance
            || Mathf.Abs(point.y - body.y) + AgentLevelHeight * 0.5f < Mathf.Abs(agent.nextPosition.y - body.y);
    }

    public void ClearNavRequest()
    {
        navHasRequest = false;
        navLastRepathTime = -10f;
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

    /// <summary>Turns at once, even while the facing is locked.</summary>
    public void ForceFacing(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f)
            return;

        transform.rotation = Quaternion.LookRotation(dir.normalized);
    }

    /// <summary>Turns at once, unless a guard or a hit is holding the facing.</summary>
    public void FaceDirection(Vector3 dir)
    {
        if (lockFacing || hitFacingLockTimer > 0f)
            return;

        ForceFacing(dir);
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
            ForceFacing(hitFacingLockDirection);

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