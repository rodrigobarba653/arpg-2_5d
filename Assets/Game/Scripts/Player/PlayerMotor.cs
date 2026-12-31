using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : MonoBehaviour
{
    [Header("References")]
    public CharacterController controller;
    public Rigidbody rb;
    public Camera mainCam;
    public PlayerJump jump;

    [Header("Movement")]
    public float moveSpeed = 4.5f;
    public float gravity = -20f;
    public float deadZone = 0.15f;

    [Header("Direction")]
    public bool snapTo8Directions = true;
    public bool preserveAnalogMagnitude = false;

    [Header("Roll")]
    [System.NonSerialized] public bool rollActive;
    [Tooltip("Extra scale on the Roll Speed passed from PlayerCombatController. 1 = use that value as-is.")]
    [Range(0.1f, 3f)] public float rollSpeedMultiplier = 1f;

    [Header("Air Control")]
    [Tooltip("How much of the way to the held direction the air movement turns each 1/60 s.")]
    [Range(0f, 1f)]
    public float airControl = 0.4f;
    Vector3 airMoveDirection;

    [Header("Slope")]
    public float slopeSlideSpeed = 6f;
    public float wallPushForce = 4f;

    [Tooltip("World units below the feet that still count as standing on the ground. Covers the frames where a seam or a small step drops CharacterController.isGrounded.")]
    [Range(0.1f, 0.6f)]
    public float groundProbeDistance = 0.36f;

    [Tooltip("Minimum into-ground / downward stick speed while grounded on a slope.")]
    public float groundStickMin = 2f;

    [Tooltip("How hard to stick relative to speed × tan(slope). 1 = geometric follow; >1 keeps contact at high walk speeds.")]
    [Range(1f, 3f)]
    public float groundStickMargin = 1.35f;

    [Tooltip("Planar (XZ) speed multiplier when walking fully uphill at Slope Grade Reference Angle.")]
    [Range(0.25f, 1f)]
    public float slopeUphillSpeedScale = 0.72f;

    [Tooltip("Planar (XZ) speed multiplier when walking fully downhill at Slope Grade Reference Angle.")]
    [Range(0.5f, 1.5f)]
    public float slopeDownhillSpeedScale = 1f;

    [Tooltip("Ground angle (deg) where uphill/downhill speed scales reach their full effect.")]
    [Range(10f, 60f)]
    public float slopeGradeReferenceAngle = 35f;

    [Tooltip("Extra into-surface stick while on a walkable slope. Keep small — large -normal sticks push horizontally uphill on tilted boxes (e.g. Stairs Collider).")]
    [Range(0f, 3f)]
    public float slopeContactStick = 0.35f;

    // Below this angle the floor is treated as flat.
    const float MinSlopeAngle = 3f;
    // Going up faster than this means a jump, not a bump on the floor.
    const float RisingSpeed = 0.5f;
    // Thin on purpose: a wide sphere keeps hitting the ramp after the feet reach the flat floor.
    const float GroundProbeRadius = 0.1f;
    const float GroundProbeLift = 0.3f;

    /// <summary>What is under the feet. The only ground probe the player uses.</summary>
    struct GroundInfo
    {
        public bool hit;
        public Vector3 normal;
        public float angle;
        public float gap;   // From the bottom of the capsule to the ground.
        public bool steep;

        public bool Walkable => hit && !steep;
    }

    GroundInfo ground;
    int groundFrame = -1;
    Vector3 groundPosition;

    // ATTACK LUNGE
    struct AttackLunge
    {
        public Vector3 dir;
        public float speed;
        public float duration;
        public float easeOutPower; // 0 = constant speed, >=1 = ease-out (1 - t^power)

        /// <summary>World-space travel left from normalized time t0 to the end.</summary>
        public Vector3 TravelFrom(float t0)
        {
            if (speed <= 0f || duration <= 0f || dir.sqrMagnitude < 0.0001f)
                return Vector3.zero;

            t0 = Mathf.Clamp01(t0);
            float p = easeOutPower;
            float factor = p < 1f
                ? 1f - t0
                : (p / (p + 1f)) - t0 + Mathf.Pow(t0, p + 1f) / (p + 1f);

            return dir * (speed * duration * Mathf.Max(0f, factor));
        }

        public float SpeedAt(float t)
        {
            return easeOutPower < 1f ? speed : speed * (1f - Mathf.Pow(t, easeOutPower));
        }
    }

    AttackLunge attackLunge;
    bool attackLungeActive;
    bool attackLungePending;
    float attackLungeTimer;
    float attackLungeDelayTimer;

    // KNOCKBACK
    bool knockbackActive;
    float knockbackTimer;
    float knockbackSpeed;
    Vector3 knockbackDir;

    // SLIDE OFF (rails that nobody can stand on)
    const float SlideOffContactSeconds = 0.2f;
    // No progress in this time: something blocks that side, so try another direction.
    const float SlideOffRetrySeconds = 0.35f;
    const float SlideOffMinProgress = 0.4f;
    static readonly float[] SlideOffTurns = { 180f, 90f, -90f };
    Vector3 slideOffFirstDirection;
    Vector3 slideOffMark;
    int slideOffAttempt;
    float slideOffUntil = -1f;
    float slideOffSince;
    float slideOffPausedUntil;
    Vector3 slideOffDirection;
    SlideOffSurface slideOffSurface;

    /// <summary>On top of a rail and being pushed off it. Not standing: no jump, no stick control.</summary>
    bool SlidingOff => Time.time < slideOffUntil;

    Vector3 rollDirection;
    float rollMoveSpeed;
    float rollTimer;

    private Vector2 moveInput;
    private Vector2 lastNonZeroFacing = Vector2.down;
    private Vector3 verticalVelocity;
    private Vector2 rawInput;
    public bool movementLocked = false;
    bool bodyHeld;

    // FACING LOCK
    private bool facingLocked = false;
    private Vector2 lockedFacing = Vector2.down;

    // SCRIPTED LOCOMOTION (EventRunner narrative moves)
    bool scriptedMoveActive;
    object scriptedMoveOwner;
    Vector3 scriptedDestination;
    float scriptedSpeed;
    float scriptedStopDistance;
    bool scriptedFaceMovement;
    bool scriptedArrived;
    Vector2 scriptedMoveInput2D;

    public bool IsScriptedMoving => scriptedMoveActive;
    public bool ScriptedMoveArrived => scriptedArrived;
    public object ScriptedMoveOwner => scriptedMoveOwner;

    /// <summary>A roll, an attack lunge or a knockback is moving the body.</summary>
    public bool IsCombatMoving => rollActive || attackLungeActive || attackLungePending || knockbackActive;

    void OnEnable()
    {
        // Reset transient state so a party-swap doesn't inherit stale locks.
        rollActive = false;
        movementLocked = false;
        bodyHeld = false;
        slideOffUntil = -1f;
        facingLocked = false;
        verticalVelocity = Vector3.zero;
        ForceEndScriptedMove();
    }

    void OnDisable()
    {
        ForceEndScriptedMove();
    }

    void Awake()
    {
        if (!controller)
            controller = GetComponent<CharacterController>();

        if (!jump)
            jump = GetComponent<PlayerJump>();

        if (!rb)
            rb = GetComponent<Rigidbody>();

        if (!mainCam)
            mainCam = Camera.main;

        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
            // The CharacterController moves the Transform. Interpolation writes the
            // Rigidbody's older pose back over it, which ate speed depending on the FPS.
            rb.interpolation = RigidbodyInterpolation.None;
        }
    }

    public void OnMove(InputAction.CallbackContext ctx)
    {
        rawInput = ctx.ReadValue<Vector2>();
    }

    void Update()
    {
        if (!controller)
            return;

        UpdateInput();
        if (!bodyHeld)
            Move();
    }

    /// <summary>
    /// While held the motor reads input but never moves the body: gravity, contacts and
    /// slopes stop acting. For whoever places the body directly, such as ladders.
    /// </summary>
    public void HoldBody(bool held)
    {
        bodyHeld = held;
        verticalVelocity = Vector3.zero;
        airMoveDirection = Vector3.zero;
    }

    bool TryNextSlideOffDirection()
    {
        while (slideOffAttempt < SlideOffTurns.Length)
        {
            Vector3 direction = Quaternion.Euler(0f, SlideOffTurns[slideOffAttempt++], 0f) * slideOffFirstDirection;
            if (!slideOffSurface.CanRetry(transform.TransformPoint(controller.center), direction))
                continue;

            slideOffDirection = direction;
            return true;
        }

        return false;
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // Only the top edge, coming down. Against its side the rail is a normal wall.
        if (hit.normal.y < 0.3f || verticalVelocity.y > RisingSpeed || Time.time < slideOffPausedUntil)
            return;
        if (!hit.collider.TryGetComponent(out SlideOffSurface surface) || !surface.enabled)
            return;

        // The side is chosen once per rail, so the push does not flip while crossing the top.
        if (!SlidingOff || slideOffSurface != surface)
        {
            slideOffSurface = surface;
            slideOffDirection = surface.NearestSide(transform.TransformPoint(controller.center));
            slideOffFirstDirection = slideOffDirection;
            slideOffAttempt = 0;
            slideOffSince = Time.time;
            slideOffMark = transform.position;
        }
        else if (Time.time - slideOffSince > SlideOffRetrySeconds)
        {
            bool moved = (transform.position - slideOffMark).sqrMagnitude > SlideOffMinProgress * SlideOffMinProgress;
            if (!moved && !TryNextSlideOffDirection())
            {
                // Wedged with nowhere to land: give the control back for a moment.
                slideOffUntil = -1f;
                slideOffPausedUntil = Time.time + 1f;
                return;
            }

            slideOffSince = Time.time;
            slideOffMark = transform.position;
        }

        slideOffUntil = Time.time + SlideOffContactSeconds;
    }

    void Move()
    {
        Vector3 moveWorld = Vector3.zero;
        float speed = moveSpeed;
        bool grounded = IsSupported();

        // ---------- KNOCKBACK ----------
        // Hits cancel rolls; knockback must win over leftover roll motion.
        if (knockbackActive)
        {
            knockbackTimer -= Time.deltaTime;

            moveWorld = knockbackDir;
            speed = knockbackSpeed;

            if (knockbackTimer <= 0f)
            {
                knockbackActive = false;
            }
        }

        // ---------- ROLL ----------
        else if (rollActive)
        {
            rollTimer -= Time.deltaTime;

            moveWorld = rollDirection;
            speed = rollMoveSpeed;

            if (rollTimer <= 0f)
            {
                rollActive = false;
                movementLocked = false;
            }
        }

        // ---------- ATTACK LUNGE DELAY ----------
        else if (attackLungePending)
        {
            attackLungeDelayTimer -= Time.deltaTime;

            if (attackLungeDelayTimer <= 0f)
            {
                attackLungePending = false;
                attackLungeActive = true;
                attackLungeTimer = attackLunge.duration;
            }
        }

        // ---------- ATTACK LUNGE ----------
        else if (attackLungeActive)
        {
            attackLungeTimer -= Time.deltaTime;

            moveWorld = attackLunge.dir;
            speed = attackLunge.SpeedAt(AttackLungeProgress());

            if (attackLungeTimer <= 0f)
            {
                attackLungeActive = false;
            }
        }

        // ---------- SCRIPTED ----------
        // Narrative moves own horizontal motion. Combat roll / lunge / knockback
        // still win above. Stick input is ignored while the channel is active.
        else if (scriptedMoveActive)
        {
            Vector3 toDest = scriptedDestination - transform.position;
            toDest.y = 0f;
            float dist = toDest.magnitude;
            if (dist <= Mathf.Max(0.01f, scriptedStopDistance))
            {
                scriptedArrived = true;
                ForceEndScriptedMove();
                moveWorld = Vector3.zero;
                speed = 0f;
            }
            else
            {
                moveWorld = toDest / dist;
                speed = scriptedSpeed > 0f ? scriptedSpeed : moveSpeed;
                airMoveDirection = moveWorld;

                if (scriptedFaceMovement)
                    FaceScriptedMove(moveWorld);
            }
        }

        // ---------- NORMAL ----------
        else if (!movementLocked)
        {
            Vector3 targetMove = GetMoveWorld(moveInput);

            if (targetMove.sqrMagnitude > 1f)
                targetMove.Normalize();

            if (grounded)
            {
                moveWorld = targetMove;
                airMoveDirection = moveWorld;
            }
            else
            {
                airMoveDirection = Vector3.Lerp(
                    airMoveDirection,
                    targetMove,
                    1f - Mathf.Pow(1f - airControl, Time.deltaTime * 60f)
                );

                moveWorld = airMoveDirection;
            }
        }

        if (SlidingOff)
        {
            moveWorld = slideOffDirection;
            speed = slideOffSurface != null ? slideOffSurface.slideSpeed : slopeSlideSpeed;
            airMoveDirection = Vector3.zero;
        }

        // ---------- GRAVITY ----------
        bool onSteepSlope = ground.steep;
        bool stickToGround = grounded && !onSteepSlope;

        if (stickToGround && verticalVelocity.y < 0f)
        {
            // Without contact yet, keep a faster fall: slowing it here brakes the body just above the floor.
            float stick = -ResolveGroundStick(speed);
            verticalVelocity.y = controller.isGrounded ? stick : Mathf.Min(verticalVelocity.y, stick);
        }

        verticalVelocity.y += gravity * Time.deltaTime;

        // ---------- SLOPE ----------
        Vector3 finalMove = moveWorld * speed;

        if (stickToGround && ground.angle > MinSlopeAngle && moveWorld.sqrMagnitude > 0.001f)
            finalMove = AlongSlope(finalMove, speed);
        else
            finalMove.y = verticalVelocity.y;

        if (onSteepSlope)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(new Vector3(finalMove.x, 0f, finalMove.z), ground.normal);
            finalMove.x = horizontal.x;
            finalMove.z = horizontal.z;
            finalMove += Vector3.ProjectOnPlane(Vector3.down, ground.normal).normalized * slopeSlideSpeed;

            if (!controller.isGrounded)
                finalMove += Vector3.ProjectOnPlane(ground.normal, Vector3.up).normalized * wallPushForce;
        }

        controller.Move(finalMove * Time.deltaTime);

        if (stickToGround)
            SnapToGround(speed);
    }

    /// <summary>
    /// Walks along the ramp keeping the horizontal speed stable both ways. Do NOT add
    /// speed*tan as -normal: on a tilted box (Stairs Collider / CatWalk) that push
    /// accelerates uphill and brakes downhill.
    /// </summary>
    Vector3 AlongSlope(Vector3 flatMove, float speed)
    {
        Vector3 sloped = Vector3.ProjectOnPlane(flatMove, ground.normal);
        float flatMagnitude = new Vector2(sloped.x, sloped.z).magnitude;
        if (flatMagnitude > 0.0001f)
            sloped *= speed * ResolveSlopeGradeSpeedScale(sloped) / flatMagnitude;

        return sloped - ground.normal * slopeContactStick;
    }

    Vector3 GetMoveWorld(Vector2 input)
    {
        if (input.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        if (!TryGetCameraBasis(out Vector3 camForward, out Vector3 camRight))
            return new Vector3(input.x, 0f, input.y);

        // Preserve analog magnitude for movement (do not force-normalize).
        return camForward * input.y + camRight * input.x;
    }

    /// <summary>
    /// Stick/facing 2D → normalized world XZ using the current camera basis.
    /// Zero input falls back to world forward (for aiming only — not movement).
    /// </summary>
    public Vector3 FacingToWorld(Vector2 input)
    {
        if (input.sqrMagnitude < 0.0001f)
            return Vector3.forward;

        Vector3 world = GetMoveWorld(input.normalized);
        world.y = 0f;
        return world.sqrMagnitude > 0.0001f ? world.normalized : Vector3.forward;
    }

    /// <summary>
    /// World XZ → stick/facing 2D (inverse of <see cref="FacingToWorld"/>).
    /// </summary>
    public Vector2 WorldToFacing(Vector3 worldDir)
    {
        worldDir.y = 0f;
        if (worldDir.sqrMagnitude < 0.0001f)
            return lastNonZeroFacing;

        if (!TryGetCameraBasis(out Vector3 camForward, out Vector3 camRight))
            return new Vector2(worldDir.x, worldDir.z).normalized;

        float x = Vector3.Dot(worldDir.normalized, camRight);
        float y = Vector3.Dot(worldDir.normalized, camForward);
        Vector2 facing = new Vector2(x, y);
        return facing.sqrMagnitude > 0.0001f ? facing.normalized : lastNonZeroFacing;
    }

    bool TryGetCameraBasis(out Vector3 forward, out Vector3 right)
    {
        forward = Vector3.forward;
        right = Vector3.right;

        if (!mainCam)
            mainCam = Camera.main;
        if (!mainCam)
            return false;

        forward = mainCam.transform.forward;
        forward.y = 0f;
        forward.Normalize();

        right = mainCam.transform.right;
        right.y = 0f;
        right.Normalize();
        return true;
    }

    static Vector2 SnapTo8(Vector2 v)
    {
        float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        float snapped = Mathf.Round(angle / 45f) * 45f;
        float rad = snapped * Mathf.Deg2Rad;

        return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
    }

    public Vector2 GetMoveInput2D()
    {
        return scriptedMoveActive ? scriptedMoveInput2D : moveInput;
    }

    public Vector2 GetFacing2D()
    {
        return facingLocked ? lockedFacing : lastNonZeroFacing;
    }

    /// <summary>
    /// Force the motor's "last facing" without locking. Used by party-swap to
    /// preserve the direction the old character was facing on the new one.
    /// </summary>
    public void SetFacing(Vector2 dir)
    {
        if (dir.sqrMagnitude < 0.0001f) return;
        lastNonZeroFacing = dir.normalized;
    }

    public float GetRealSpeed()
    {
        if (!controller)
            return 0f;

        Vector3 v = controller.velocity;
        v.y = 0f;
        return v.magnitude;
    }

    public CharacterController GetCharacterController()
    {
        return controller;
    }

    /// <summary>Raw contact of the last Move. Gameplay should read <see cref="PlayerJump.IsGrounded"/>.</summary>
    public bool IsGrounded()
    {
        return controller != null && controller.isGrounded;
    }

    public float GetVerticalVelocity()
    {
        return verticalVelocity.y;
    }

    public void SetVerticalVelocity(float y)
    {
        verticalVelocity.y = y;
    }

    void UpdateInput()
    {
        if (scriptedMoveActive)
        {
            // Clear residual stick so unlock after an event cannot leak motion.
            rawInput = Vector2.zero;
            moveInput = scriptedMoveInput2D;
            return;
        }

        if (movementLocked)
        {
            moveInput = Vector2.zero;

            // Roll (and other locks) keep the body facing fixed, but still
            // remember stick aim so the next attack/move uses that direction.
            if (rollActive && TryReadStickFacing(out Vector2 buffered))
                lastNonZeroFacing = buffered;

            return;
        }

        if (!TryReadStickFacing(out Vector2 dir))
        {
            moveInput = Vector2.zero;
            return;
        }

        moveInput = preserveAnalogMagnitude
            ? dir * Mathf.InverseLerp(deadZone, 1f, rawInput.magnitude)
            : dir;

        if (!facingLocked && moveInput.sqrMagnitude > 0.0001f)
            lastNonZeroFacing = moveInput;
    }

    /// <summary>Held stick direction, snapped like movement. False inside the dead zone.</summary>
    public bool TryReadStickFacing(out Vector2 facing)
    {
        facing = Vector2.zero;
        if (rawInput.magnitude < deadZone)
            return false;

        facing = rawInput.normalized;
        if (snapTo8Directions)
            facing = SnapTo8(facing);
        return true;
    }

    public void LockMovement(bool locked)
    {
        movementLocked = locked;
    }

    public void LockFacing(Vector2 dir)
    {
        if (dir.sqrMagnitude < 0.0001f)
            dir = lastNonZeroFacing;

        lockedFacing = dir.normalized;
        facingLocked = true;
    }

    public void UnlockFacing()
    {
        facingLocked = false;
    }

    /// <summary>
    /// Begin a narrative walk to a world-space point. Destination stays fixed
    /// (sampled once). Returns false if another owner already holds the channel
    /// or combat locomotion currently owns the body.
    /// </summary>
    public bool TryBeginScriptedMove(
        Vector3 worldDestination,
        float speed,
        float stopDistance,
        bool faceMovement,
        object owner)
    {
        if (owner == null)
            return false;

        if (scriptedMoveActive && !ReferenceEquals(scriptedMoveOwner, owner))
            return false;

        if (IsCombatMoving)
            return false;

        scriptedMoveActive = true;
        scriptedMoveOwner = owner;
        scriptedDestination = worldDestination;
        scriptedSpeed = speed > 0f ? speed : moveSpeed;
        scriptedStopDistance = Mathf.Max(0.01f, stopDistance);
        scriptedFaceMovement = faceMovement;
        scriptedArrived = false;
        rawInput = Vector2.zero;

        Vector3 toDest = scriptedDestination - transform.position;
        toDest.y = 0f;
        if (toDest.sqrMagnitude > 0.0001f && faceMovement)
        {
            FaceScriptedMove(toDest.normalized);
        }
        else
        {
            scriptedMoveInput2D = GetFacing2D();
        }

        return true;
    }

    void FaceScriptedMove(Vector3 worldDirection)
    {
        Vector2 face = WorldToFacing(worldDirection);
        if (snapTo8Directions)
            face = SnapTo8(face);

        scriptedMoveInput2D = face;
        if (!facingLocked)
            lastNonZeroFacing = face;
    }

    public void EndScriptedMove(object owner)
    {
        if (!scriptedMoveActive)
            return;
        if (owner != null && !ReferenceEquals(scriptedMoveOwner, owner))
            return;
        ForceEndScriptedMove();
    }

    void ForceEndScriptedMove()
    {
        scriptedMoveActive = false;
        scriptedMoveOwner = null;
        scriptedMoveInput2D = Vector2.zero;
        rawInput = Vector2.zero;
        moveInput = Vector2.zero;
    }

    public void BeginRoll(Vector2 rollDir2D, float speed, float duration)
    {
        if (jump != null && !jump.IsGrounded)
            return;

        if (rollActive)
            return;

        movementLocked = true;
        rollActive = true;

        rollTimer = duration;
        // Combat owns the base Roll Speed; multiplier is only an optional motor-side scale.
        float baseSpeed = speed > 0f ? speed : moveSpeed;
        rollMoveSpeed = baseSpeed * Mathf.Max(0.1f, rollSpeedMultiplier);

        Vector2 dir2D = rollDir2D;

        if (dir2D.sqrMagnitude < 0.01f)
            dir2D = lastNonZeroFacing;

        dir2D.Normalize();

        rollDirection = GetMoveWorld(dir2D);
        rollDirection.y = 0f;
        rollDirection.Normalize();
    }

    public void EndRoll()
    {
        rollActive = false;
        movementLocked = false;
    }

    /// <param name="easeOutPower">
    /// 0 = constant speed (old behavior).
    /// >=1 = ease-out: speed *= 1 - t^power (1 = linear, 2 = classic ease-out).
    /// </param>
    public void BeginAttackLunge(Vector2 attackDir2D, float speed, float duration, float delay, float easeOutPower = 0f)
    {
        if (attackDir2D.sqrMagnitude < 0.01f)
            attackDir2D = lastNonZeroFacing;

        attackDir2D.Normalize();

        Vector3 worldDir = GetMoveWorld(attackDir2D);
        worldDir.y = 0f;
        worldDir.Normalize();

        attackLunge = new AttackLunge
        {
            dir = worldDir,
            speed = speed,
            duration = duration,
            easeOutPower = easeOutPower
        };
        attackLungeTimer = duration;
        attackLungeDelayTimer = delay;
        attackLungePending = delay > 0f;
        attackLungeActive = !attackLungePending;
    }

    /// <summary>
    /// World-space distance this attack lunge still has to travel, including a lunge
    /// that is waiting on its delay. Zero once the lunge has finished.
    /// </summary>
    public Vector3 GetRemainingAttackLungeDisplacement()
    {
        if (attackLungePending)
            return attackLunge.TravelFrom(0f);

        return attackLungeActive ? attackLunge.TravelFrom(AttackLungeProgress()) : Vector3.zero;
    }

    public void CancelAttackLunge()
    {
        attackLungeActive = false;
        attackLungePending = false;
    }

    float AttackLungeProgress()
    {
        if (attackLunge.duration <= 0.0001f)
            return 0f;
        return Mathf.Clamp01(1f - attackLungeTimer / attackLunge.duration);
    }

    public void BeginKnockback(Vector3 worldDirection, float speed, float duration)
    {
        // A hit during a roll must stop roll travel so knockback is not
        // added on top of the remaining roll velocity.
        if (rollActive)
            EndRoll();

        CancelAttackLunge();

        Vector3 flatDir = new Vector3(worldDirection.x, 0f, worldDirection.z);

        if (flatDir.sqrMagnitude < 0.0001f)
        {
            Vector2 fallback2D = -GetFacing2D();
            flatDir = GetMoveWorld(fallback2D);
        }

        flatDir.y = 0f;
        flatDir.Normalize();

        knockbackDir = flatDir;
        knockbackSpeed = speed;
        knockbackTimer = duration;
        knockbackActive = true;
    }

    public void CancelKnockback()
    {
        knockbackActive = false;
    }

    public bool IsKnockbackActive()
    {
        return knockbackActive;
    }

    public Vector2 GetRawInput()
    {
        return rawInput;
    }

    // ---------- GROUND ----------

    /// <summary>
    /// Standing on something: the controller touches it, or walkable floor is right under
    /// the feet (a seam or a small step drops the contact for a few frames).
    /// False while going up.
    /// </summary>
    public bool IsSupported()
    {
        ProbeGround();
        return !SlidingOff && verticalVelocity.y <= RisingSpeed && (controller.isGrounded || ground.Walkable);
    }

    /// <summary>Refreshes <see cref="ground"/>, once per frame and position.</summary>
    void ProbeGround()
    {
        if (groundFrame == Time.frameCount && groundPosition == transform.position)
            return;

        groundFrame = Time.frameCount;
        groundPosition = transform.position;
        ground = new GroundInfo { normal = Vector3.up };

        // CharacterController sizes are local; the characters are scaled.
        float height = controller.height * transform.lossyScale.y;
        Vector3 feet = transform.TransformPoint(controller.center) + Vector3.down * (height * 0.5f);

        if (!Physics.SphereCast(
                feet + Vector3.up * GroundProbeLift,
                GroundProbeRadius,
                Vector3.down,
                out RaycastHit hit,
                GroundProbeLift - GroundProbeRadius + groundProbeDistance,
                ~0,
                QueryTriggerInteraction.Ignore))
            return;

        ground.hit = true;
        ground.normal = hit.normal;
        ground.angle = Vector3.Angle(hit.normal, Vector3.up);
        ground.gap = hit.distance + GroundProbeRadius - GroundProbeLift;
        ground.steep = ground.angle > controller.slopeLimit;
    }

    float ResolveGroundStick(float planarSpeed)
    {
        float needed = Mathf.Abs(planarSpeed) * Mathf.Tan(ground.angle * Mathf.Deg2Rad) * groundStickMargin;
        return Mathf.Max(groundStickMin, needed);
    }

    /// <summary>
    /// Scales planar (XZ) speed from travel direction vs downhill and ground angle.
    /// </summary>
    float ResolveSlopeGradeSpeedScale(Vector3 alongSlopeMove)
    {
        Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, ground.normal);

        // +1 downhill, -1 uphill.
        float grade = Vector3.Dot(alongSlopeMove.normalized, downhill.normalized);
        float angleT = Mathf.InverseLerp(MinSlopeAngle, slopeGradeReferenceAngle, ground.angle);

        return grade >= 0f
            ? Mathf.Lerp(1f, slopeDownhillSpeedScale, grade * angleT)
            : Mathf.Lerp(1f, slopeUphillSpeedScale, -grade * angleT);
    }

    /// <summary>
    /// A fast walk can clear the floor for a frame at a seam or the end of a ramp.
    /// Pulls the body back down when the floor is close enough to have been followed.
    /// </summary>
    void SnapToGround(float planarSpeed)
    {
        if (controller.isGrounded)
            return;

        float maxDrop = Mathf.Max(ResolveGroundStick(planarSpeed) * Time.deltaTime, controller.skinWidth);

        ProbeGround();
        float drop = ground.gap - controller.skinWidth;
        if (ground.Walkable && drop > 0f && drop <= maxDrop)
            controller.Move(Vector3.down * drop);
    }
}
