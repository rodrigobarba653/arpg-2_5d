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
    public bool rollActive;
    public float rollTimer;
    public float rollDuration;
    [Tooltip("Extra scale on the Roll Speed passed from PlayerCombatController. 1 = use that value as-is.")]
    [Range(0.1f, 3f)] public float rollSpeedMultiplier = 1f;

    [Header("Air Control")]
    [Range(0f, 1f)]
    public float airControl = 0.4f;
    Vector3 airMoveDirection;

    [Header("Slope")]
    [InspectorName("Disable Custom Slope Movement (DEBUG)")]
    [Tooltip("Temporary test. Skips slope projection, steep sliding, the slope wall push, and the steep-slope exception to the grounded velocity stick. Gravity, jumping, and horizontal input stay active.")]
    public bool disableCustomSlopeMovement;

    public float slopeSlideSpeed = 6f;
    public float wallPushForce = 4f;
    public float slopeCheckDistance = 0.6f;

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

    bool onSteepSlope;
    bool slopeSupported;
    Vector3 slopeNormal;
    Vector3 groundNormal = Vector3.up;

    // ATTACK LUNGE
    bool attackLungeActive;
    float attackLungeTimer;
    float attackLungeDuration;
    float attackLungeSpeed;
    float attackLungeEaseOutPower; // 0 = constant speed, >=1 = ease-out (1 - t^power)
    Vector3 attackLungeDir;

    bool attackLungePending;
    float attackLungeDelayTimer;
    float pendingAttackLungeSpeed;
    float pendingAttackLungeDuration;
    float pendingAttackLungeEaseOutPower;
    Vector3 pendingAttackLungeDir;

    // KNOCKBACK
    bool knockbackActive;
    float knockbackTimer;
    float knockbackSpeed;
    Vector3 knockbackDir;

    Vector3 rollDirection;
    float rollMoveSpeed;

    MovementDiagnostics diagnostics;
    bool slopeProbeHit;
    string slopeProbeCollider;
    Vector3 slopeProbePoint;
    Vector3 slopeProbeNormal;

    private Vector2 moveInput;
    private Vector2 lastNonZeroFacing = Vector2.down;
    private Vector3 verticalVelocity;
    private Vector2 rawInput;
    public bool movementLocked = false;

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

    void OnEnable()
    {
        // Reset transient state so a party-swap doesn't inherit stale locks.
        rollActive = false;
        movementLocked = false;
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

        diagnostics = GetComponent<MovementDiagnostics>();

        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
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
        Move();
    }

    void Move()
    {
        Vector3 moveWorld = Vector3.zero;
        float speed = moveSpeed;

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
                attackLungeSpeed = pendingAttackLungeSpeed;
                attackLungeDuration = pendingAttackLungeDuration;
                attackLungeTimer = pendingAttackLungeDuration;
                attackLungeEaseOutPower = pendingAttackLungeEaseOutPower;
                attackLungeDir = pendingAttackLungeDir;
            }
        }

        // ---------- ATTACK LUNGE ----------
        else if (attackLungeActive)
        {
            attackLungeTimer -= Time.deltaTime;

            moveWorld = attackLungeDir;
            speed = attackLungeSpeed * GetAttackLungeSpeedFactor();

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
                {
                    Vector2 face = WorldToFacing(moveWorld);
                    if (snapTo8Directions)
                        face = SnapTo8(face);
                    scriptedMoveInput2D = face;
                    if (!facingLocked)
                        lastNonZeroFacing = face;
                }
            }
        }

        // ---------- NORMAL ----------
        else if (!movementLocked)
        {
            Vector3 targetMove = GetMoveWorld(moveInput);

            if (targetMove.sqrMagnitude > 1f)
                targetMove.Normalize();

            if (controller.isGrounded)
            {
                moveWorld = targetMove;
                airMoveDirection = moveWorld;
            }
            else
            {
                airMoveDirection = Vector3.Lerp(
                    airMoveDirection,
                    targetMove,
                    airControl
                );

                moveWorld = airMoveDirection;
            }
        }

        // ---------- GRAVITY ----------
        bool traceMove = diagnostics != null && diagnostics.IsRecording;
        float vyBeforeGravity = verticalVelocity.y;
        bool groundedBeforeMove = traceMove && controller.isGrounded;

        CheckSlope(speed);

        // A slope/flat seam often drops CharacterController.isGrounded for several
        // frames while the feet are still on walkable ground. Keep the stick so
        // the controller can reacquire the floor instead of staying airborne.
        bool stickToGround = controller.isGrounded
            || (slopeSupported && verticalVelocity.y <= 0.5f);

        float groundAngle = Vector3.Angle(groundNormal, Vector3.up);
        float groundStick = ResolveGroundStick(speed, groundAngle);

        if (disableCustomSlopeMovement)
        {
            if (controller.isGrounded && verticalVelocity.y < 0f)
                verticalVelocity.y = -groundStickMin;
        }
        else if (stickToGround && !onSteepSlope && verticalVelocity.y < 0f)
            verticalVelocity.y = -groundStick;

        verticalVelocity.y += gravity * Time.deltaTime;

        Vector3 finalMove = moveWorld * speed;

        if (disableCustomSlopeMovement)
        {
            finalMove.y = verticalVelocity.y;
        }
        else
        {
            // A jump while holding downhill still has the controller grounded for a
            // frame, and this projection was throwing away the upward velocity.
            if (stickToGround && !onSteepSlope && groundAngle > 3f
                && moveWorld.sqrMagnitude > 0.001f && verticalVelocity.y <= 0.5f)
            {
                // Wish is flat walk intent. Project onto the ramp, then keep XZ speed
                // stable both ways. Do NOT add speed*tan as -groundNormal — on a tilted
                // box (Stairs Collider / CatWalk) that horizontal into-surface push
                // accelerates uphill and brakes downhill.
                Vector3 wish = new Vector3(finalMove.x, 0f, finalMove.z);
                Vector3 slopedMove = Vector3.ProjectOnPlane(wish, groundNormal);
                if (slopedMove.sqrMagnitude > 0.0001f)
                {
                    float gradeScale = ResolveSlopeGradeSpeedScale(slopedMove, groundAngle);
                    Vector3 flat = new Vector3(slopedMove.x, 0f, slopedMove.z);
                    float flatMag = flat.magnitude;
                    if (flatMag > 0.0001f)
                        slopedMove *= (speed * gradeScale) / flatMag;
                    else
                        slopedMove = slopedMove.normalized * (speed * gradeScale);
                }

                if (slopeContactStick > 0f)
                    slopedMove -= groundNormal * slopeContactStick;

                finalMove = slopedMove;
            }
            else
            {
                finalMove.y = verticalVelocity.y;
            }

            if (onSteepSlope)
            {
                Vector3 horizontal = new Vector3(finalMove.x, 0f, finalMove.z);

                horizontal = Vector3.ProjectOnPlane(horizontal, slopeNormal);

                finalMove.x = horizontal.x;
                finalMove.z = horizontal.z;

                Vector3 slideDir = Vector3.ProjectOnPlane(
                    Vector3.down,
                    slopeNormal
                ).normalized;

                finalMove += slideDir * slopeSlideSpeed;
            }

            if (onSteepSlope && !controller.isGrounded)
            {
                Vector3 push = Vector3.ProjectOnPlane(
                    slopeNormal,
                    Vector3.up
                ).normalized;

                finalMove += push * wallPushForce;
            }
        }

        Vector3 positionBeforeMove = traceMove ? transform.position : default;
        CollisionFlags moveFlags = controller.Move(finalMove * Time.deltaTime);

        // High walk speeds can still clear the capsule past the floor for a frame
        // even after projection. Pull back down by the same velocity-relative amount.
        if (!disableCustomSlopeMovement
            && stickToGround
            && !onSteepSlope
            && verticalVelocity.y <= 0.5f)
        {
            TrySnapToGround(speed, groundAngle);
        }

        if (traceMove)
            diagnostics.RecordMotor(BuildMoveObservation(positionBeforeMove, finalMove, vyBeforeGravity, groundedBeforeMove, moveFlags));
    }

    MovementDiagnostics.MotorObservation BuildMoveObservation(
        Vector3 positionBeforeMove,
        Vector3 finalMove,
        float vyBeforeGravity,
        bool groundedBeforeMove,
        CollisionFlags moveFlags)
    {
        return new MovementDiagnostics.MotorObservation
        {
            input = moveInput,
            airMoveDirection = airMoveDirection,
            requestedVelocity = finalMove,
            requestedStep = finalMove * Time.deltaTime,
            actualDisplacement = transform.position - positionBeforeMove,
            verticalVelocityBefore = vyBeforeGravity,
            verticalVelocityApplied = verticalVelocity.y,
            controllerGroundedBefore = groundedBeforeMove,
            controllerGroundedAfter = controller.isGrounded,
            onSteepSlope = onSteepSlope,
            groundNormal = groundNormal,
            groundAngle = Vector3.Angle(groundNormal, Vector3.up),
            probeHit = slopeProbeHit,
            probeCollider = slopeProbeCollider,
            probePoint = slopeProbePoint,
            probeNormal = slopeProbeNormal,
            flags = moveFlags,
            movementLocked = movementLocked
        };
    }

    Vector3 GetMoveWorld(Vector2 input)
    {
        if (input.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        if (!mainCam)
            mainCam = Camera.main;

        if (!mainCam)
            return new Vector3(input.x, 0f, input.y);

        Vector3 camForward = mainCam.transform.forward;
        camForward.y = 0f;
        camForward.Normalize();

        Vector3 camRight = mainCam.transform.right;
        camRight.y = 0f;
        camRight.Normalize();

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

        if (!mainCam)
            mainCam = Camera.main;

        if (!mainCam)
            return new Vector2(worldDir.x, worldDir.z).normalized;

        Vector3 camForward = mainCam.transform.forward;
        camForward.y = 0f;
        camForward.Normalize();

        Vector3 camRight = mainCam.transform.right;
        camRight.y = 0f;
        camRight.Normalize();

        float x = Vector3.Dot(worldDir.normalized, camRight);
        float y = Vector3.Dot(worldDir.normalized, camForward);
        Vector2 facing = new Vector2(x, y);
        return facing.sqrMagnitude > 0.0001f ? facing.normalized : lastNonZeroFacing;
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
            if (rollActive)
                TryBufferFacingFromRawInput();

            return;
        }

        float mag = rawInput.magnitude;

        if (mag < deadZone)
        {
            moveInput = Vector2.zero;
            return;
        }

        Vector2 dir = rawInput.normalized;

        if (snapTo8Directions)
            dir = SnapTo8(dir);

        if (preserveAnalogMagnitude)
        {
            float remapped = Mathf.InverseLerp(deadZone, 1f, mag);
            moveInput = dir * remapped;
        }
        else
        {
            moveInput = dir;
        }

        if (!facingLocked && moveInput.sqrMagnitude > 0.0001f)
            lastNonZeroFacing = moveInput;
    }

    public bool TryReadStickFacing(out Vector2 facing)
    {
        facing = Vector2.zero;
        float mag = rawInput.magnitude;
        if (mag < deadZone)
            return false;

        Vector2 dir = rawInput.normalized;
        if (snapTo8Directions)
            dir = SnapTo8(dir);

        facing = dir;
        return true;
    }

    void TryBufferFacingFromRawInput()
    {
        float mag = rawInput.magnitude;
        if (mag < deadZone)
            return;

        Vector2 dir = rawInput.normalized;
        if (snapTo8Directions)
            dir = SnapTo8(dir);

        lastNonZeroFacing = dir;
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

        if (rollActive || attackLungeActive || attackLungePending || knockbackActive)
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
            Vector2 face = WorldToFacing(toDest.normalized);
            if (snapTo8Directions)
                face = SnapTo8(face);
            scriptedMoveInput2D = face;
            if (!facingLocked)
                lastNonZeroFacing = face;
        }
        else
        {
            scriptedMoveInput2D = GetFacing2D();
        }

        return true;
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

        rollDuration = duration;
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

        attackLungeActive = false;
        attackLungePending = false;

        if (delay <= 0f)
        {
            attackLungeDir = worldDir;
            attackLungeSpeed = speed;
            attackLungeDuration = duration;
            attackLungeTimer = duration;
            attackLungeEaseOutPower = easeOutPower;
            attackLungeActive = true;
            return;
        }

        pendingAttackLungeDir = worldDir;
        pendingAttackLungeSpeed = speed;
        pendingAttackLungeDuration = duration;
        pendingAttackLungeEaseOutPower = easeOutPower;
        attackLungeDelayTimer = delay;
        attackLungePending = true;
    }

    /// <summary>
    /// World-space distance this attack lunge still has to travel, including a lunge
    /// that is waiting on its delay. Zero once the lunge has finished.
    /// </summary>
    public Vector3 GetRemainingAttackLungeDisplacement()
    {
        if (attackLungePending)
        {
            return LungeTravel(
                pendingAttackLungeDir,
                pendingAttackLungeSpeed,
                pendingAttackLungeDuration,
                pendingAttackLungeEaseOutPower,
                0f);
        }

        if (!attackLungeActive || attackLungeDuration <= 0.0001f)
            return Vector3.zero;

        float elapsed = attackLungeDuration - attackLungeTimer;
        float t0 = Mathf.Clamp01(elapsed / attackLungeDuration);
        return LungeTravel(
            attackLungeDir,
            attackLungeSpeed,
            attackLungeDuration,
            attackLungeEaseOutPower,
            t0);
    }

    static Vector3 LungeTravel(Vector3 dir, float speed, float duration, float easeOutPower, float t0)
    {
        if (speed <= 0f || duration <= 0f || dir.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        t0 = Mathf.Clamp01(t0);
        float factor;
        if (easeOutPower < 1f)
            factor = 1f - t0;
        else
        {
            float p = easeOutPower;
            factor = (p / (p + 1f)) - t0 + Mathf.Pow(t0, p + 1f) / (p + 1f);
        }

        return dir * (speed * duration * Mathf.Max(0f, factor));
    }

    public void CancelAttackLunge()
    {
        attackLungeActive = false;
        attackLungePending = false;
        attackLungeTimer = 0f;
        attackLungeDelayTimer = 0f;
        attackLungeEaseOutPower = 0f;
        pendingAttackLungeEaseOutPower = 0f;
    }

    float GetAttackLungeSpeedFactor()
    {
        if (attackLungeEaseOutPower < 1f || attackLungeDuration <= 0.0001f)
            return 1f;

        float elapsed = attackLungeDuration - attackLungeTimer;
        float t = Mathf.Clamp01(elapsed / attackLungeDuration);
        return 1f - Mathf.Pow(t, attackLungeEaseOutPower);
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
    float ResolveGroundStick(float planarSpeed, float groundAngleDeg)
    {
        float angleRad = Mathf.Clamp(groundAngleDeg, 0f, 89f) * Mathf.Deg2Rad;
        float needed = Mathf.Abs(planarSpeed) * Mathf.Tan(angleRad) * groundStickMargin;
        return Mathf.Max(groundStickMin, needed);
    }

    /// <summary>
    /// Scales planar (XZ) speed from travel direction vs downhill and ground angle.
    /// +1 downhill, -1 uphill (from the projected move).
    /// </summary>
    float ResolveSlopeGradeSpeedScale(Vector3 alongSlopeMove, float groundAngleDeg)
    {
        Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, groundNormal);
        if (downhill.sqrMagnitude < 0.0001f || alongSlopeMove.sqrMagnitude < 0.0001f)
            return 1f;

        float grade = Vector3.Dot(alongSlopeMove.normalized, downhill.normalized);
        float angleT = Mathf.InverseLerp(3f, Mathf.Max(4f, slopeGradeReferenceAngle), groundAngleDeg);

        if (grade >= 0f)
            return Mathf.Lerp(1f, slopeDownhillSpeedScale, grade * angleT);

        return Mathf.Lerp(1f, slopeUphillSpeedScale, -grade * angleT);
    }

    void TrySnapToGround(float planarSpeed, float groundAngleDeg)
    {
        if (!controller)
            return;

        float maxDrop = ResolveGroundStick(planarSpeed, groundAngleDeg) * Time.deltaTime;
        maxDrop = Mathf.Max(maxDrop, controller.skinWidth + 0.02f);
        if (maxDrop <= 0.0001f)
            return;

        float radius = Mathf.Clamp(controller.radius * 0.4f, 0.05f, 0.1f);
        Vector3 origin = transform.position
                       + controller.center
                       + Vector3.up * 0.05f;

        if (!Physics.SphereCast(
                origin,
                radius,
                Vector3.down,
                out RaycastHit hit,
                maxDrop + 0.05f,
                ~0,
                QueryTriggerInteraction.Ignore))
            return;

        float gap = hit.distance - 0.05f;
        if (gap <= 0.001f || gap > maxDrop)
            return;

        float hitAngle = Vector3.Angle(hit.normal, Vector3.up);
        if (hitAngle > controller.slopeLimit + 0.5f)
            return;

        controller.Move(Vector3.down * gap);
    }

    void CheckSlope(float planarSpeed = 0f)
    {
        onSteepSlope = false;
        slopeSupported = false;
        slopeNormal = Vector3.up;
        groundNormal = Vector3.up;

        if (!controller)
            return;

        bool traceSlope = diagnostics != null && diagnostics.IsRecording;
        if (traceSlope)
            slopeProbeHit = false;

        // A sphere almost as wide as the body still hits the ramp after the feet
        // are on the flat floor, so the move keeps following the old slope.
        float radius = Mathf.Clamp(controller.radius * 0.4f, 0.05f, 0.1f);
        float castDistance = (controller.height * 0.5f) - controller.radius + slopeCheckDistance;

        Vector3 origin = transform.position
                       + controller.center
                       + Vector3.up * 0.1f;

        if (Physics.SphereCast(
            origin,
            radius,
            Vector3.down,
            out RaycastHit hit,
            castDistance,
            ~0,
            QueryTriggerInteraction.Ignore))
        {
            groundNormal = hit.normal;
            float slopeAngle = Vector3.Angle(hit.normal, Vector3.up);
            float feetReach = 0.1f + controller.height * 0.5f - radius;
            // Fast walks clear more floor per frame; keep support a bit longer.
            float supportSlack = 0.15f
                + Mathf.Abs(planarSpeed) * Time.deltaTime
                  * Mathf.Tan(Mathf.Clamp(slopeAngle, 0f, 89f) * Mathf.Deg2Rad)
                  * groundStickMargin;

            if (slopeAngle > controller.slopeLimit)
            {
                onSteepSlope = true;
                slopeNormal = hit.normal;
            }
            else if (hit.distance <= feetReach + supportSlack)
                slopeSupported = true;

            if (traceSlope)
            {
                slopeProbeHit = true;
                slopeProbePoint = hit.point;
                slopeProbeNormal = hit.normal;
                slopeProbeCollider = hit.collider != null ? hit.collider.name : "(no collider)";
            }
        }
    }
}