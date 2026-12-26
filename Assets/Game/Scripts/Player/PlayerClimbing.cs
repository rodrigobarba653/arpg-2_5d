using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;

public class PlayerClimbing : MonoBehaviour
{
    [Header("Refs")]
    public PlayerMotor motor;
    public PlayerJump jump;
    public Animator animator;
    PlayerCombatController combat;

    [Header("Climb Settings")]
    public float climbSpeed = 1.7f;

    [Tooltip("Vertical input magnitude needed to start climbing while standing inside a ladder.")]
    [Range(0.05f, 1f)]
    public float enterUpThreshold = 0.4f;

    [Tooltip("How long the player smoothly aligns to the ladder's X/Z center on enter.")]
    public float snapDuration = 0.08f;

    [Tooltip("Cooldown after exiting a ladder before it can grab the player again. " +
             "A ladder can override this with its Remount Cooldown.")]
    public float ignoreDuration = 0.5f;

    [Tooltip("How long the opposite idle is held after a bottom dismount before stick input resumes.")]
    public float dismountIdleDuration = 0.08f;

    [Header("Top Exit")]
    [Tooltip("Y threshold relative to ladder topPoint at which the player is auto-ejected to the floor above.")]
    public float topExitYThreshold = 0.15f;

    [Tooltip("Max planar distance from the ladder top/platform to allow climb-down. " +
             "Also clears a stale TopMount if the player has walked away without an OnTriggerExit.")]
    public float topMountMaxDistance = 1.35f;

    [Header("Bottom Exit")]
    [Tooltip("If the player descends below this offset from the bottomPoint AND is grounded, they leave the ladder cleanly.")]
    public float bottomExitYThreshold = 0.15f;

    [Tooltip("How long the bottom step-off takes (move to Bottom Stand / offset + sprite turn).")]
    public float bottomDismountDuration = 0.05f;

    [Header("Jump Off")]
    [Tooltip("Optional InputAction to drop off the ladder. If empty, falls back to default Interact bindings (Space / X / A).")]
    public InputActionReference jumpOffAction;

    [Tooltip("Vertical velocity given to the player when jumping off the ladder.")]
    public float jumpOffForce = 4f;

    [Header("Animation")]
    public string climbStateName = "Climb-Up";
    public string climbEndStateName = "ClimbEnd";
    public string isClimbingBool = "isClimbing";
    public string climbSpeedFloat = "ClimbSpeed";
    public string climbEndSpeedFloat = "ClimbEndSpeed";

    [Tooltip("How long the climb-off move takes if the clip length cannot be read.")]
    public float climbEndDuration = 0.6f;

    [Tooltip("Print the ClimbSpeed value to the console each frame while climbing.")]
    public bool debugClimbSpeed = false;

    bool isClimbing;
    Ladder currentLadder;
    Ladder candidateLadder;
    bool ignoreLadder;
    float ignoreTimer;
    Coroutine snapRoutine;
    float originalGravity;

    int climbStateHash;
    int climbEndStateHash;
    int isClimbingHash;
    int climbSpeedHash;
    int climbEndSpeedHash;

    InputAction defaultJumpOff;
    InputAction climbDownAction;

    Ladder topMountLadder;
    bool topMountReady;
    bool topMountFromLanding;
    float topMountSettleTimer;
    Ladder bottomApproach;
    Coroutine climbEndRoutine;
    bool playingClimbEnd;
    float dismountIdleTimer;
    Vector2 dismountIdleDir;

    public bool IsClimbing() => isClimbing || playingClimbEnd;

    /// <summary>
    /// True only while on the rung column. Bottom step-off is already on the
    /// floor (Idle turn), so ground checks must still run there.
    /// </summary>
    public bool IsOnLadderRungs() => isClimbing;

    public bool TryGetDismountIdle(out Vector2 dir)
    {
        if (dismountIdleTimer <= 0f)
        {
            dir = default;
            return false;
        }

        dir = dismountIdleDir;
        return true;
    }

    void Awake()
    {
        if (!motor)    motor    = GetComponent<PlayerMotor>();
        if (!jump)     jump     = GetComponent<PlayerJump>();
        if (!animator) animator = GetComponentInChildren<Animator>();

        combat = GetComponent<PlayerCombatController>();

        if (motor != null)
            originalGravity = motor.gravity;

        climbStateHash    = Animator.StringToHash(climbStateName);
        climbEndStateHash = Animator.StringToHash(climbEndStateName);
        isClimbingHash    = Animator.StringToHash(isClimbingBool);
        climbSpeedHash    = Animator.StringToHash(climbSpeedFloat);
        climbEndSpeedHash = Animator.StringToHash(climbEndSpeedFloat);
    }

    void OnEnable()
    {
        if (climbDownAction == null)
        {
            // Keyboard I, PlayStation Triangle (buttonNorth). Xbox Y uses the same button.
            climbDownAction = new InputAction("ClimbDown", InputActionType.Button);
            climbDownAction.AddBinding("<Keyboard>/i");
            climbDownAction.AddBinding("<Gamepad>/buttonNorth");
        }
        climbDownAction.Enable();
    }

    void OnDisable()
    {
        climbDownAction?.Disable();
    }

    void Update()
    {
        // Ignore timer
        if (ignoreLadder)
        {
            ignoreTimer -= Time.deltaTime;
            if (ignoreTimer <= 0f)
                ignoreLadder = false;
        }

        if (dismountIdleTimer > 0f)
        {
            dismountIdleTimer -= Time.deltaTime;
            ApplyDismountIdle();
            if (motor != null)
                motor.LockMovement(true);
            if (dismountIdleTimer <= 0f && motor != null)
                motor.LockMovement(false);
        }

        if (topMountSettleTimer > 0f)
            topMountSettleTimer -= Time.deltaTime;

        // TopMount can stick after a top dismount if OnTriggerExit never fires
        // (teleport place, disabled colliders, etc.). Drop it once we walk away.
        if (!isClimbing && !playingClimbEnd && topMountLadder != null
            && !IsNearTopMount(topMountLadder))
            ClearTopMountState();

        if (playingClimbEnd)
            return;

        if (!isClimbing)
        {
            TryStartClimbDown();
            TryStartClimb();
            return;
        }

        // Active climb
        motor.SetVerticalVelocity(0f);

        HandleClimbMovement();
        CheckTopExit();
        CheckBottomExit();
        CheckJumpOff();
    }

    // =========================
    // CANDIDATE TRACKING (called by Ladder)
    // =========================
    public void SetTopMount(Ladder ladder, bool entered)
    {
        // Climbing off toggles the controller and re-fires this trigger.
        // Keep tracking the overlap, but do not treat it as walking onto the ledge.
        if (topMountSettleTimer > 0f)
        {
            if (entered)
                topMountLadder = ladder;
            else if (topMountLadder == ladder)
                topMountLadder = null;
            topMountReady = false;
            return;
        }

        if (entered)
        {
            topMountLadder = ladder;
            topMountReady = !topMountFromLanding;
        }
        else if (topMountLadder == ladder)
        {
            topMountLadder = null;
            topMountReady = false;
            topMountFromLanding = false;
        }
    }

    public void SetBottomApproach(Ladder ladder, bool entered)
    {
        if (entered)
            bottomApproach = ladder;
        else if (bottomApproach == ladder)
            bottomApproach = null;
    }

    public void SetCandidateLadder(Ladder ladder, bool entered)
    {
        if (entered)
        {
            candidateLadder = ladder;
        }
        else
        {
            if (candidateLadder == ladder)
                candidateLadder = null;

            // Note: we do NOT exit climb just because the trigger left.
            // Exit happens via top, bottom or jump-off explicitly.
        }
    }

    // =========================
    // START
    // =========================
    void TryStartClimb()
    {
        if (ignoreLadder) return;
        if (motor == null) return;

        bool action = WasClimbActionPressed();
        bool up = motor.GetRawInput().y >= enterUpThreshold;

        // Overlapping the rungs: push up to grab — but NOT while standing on the
        // ledge. The main ladder trigger often still overlaps the platform; Up
        // would re-enter and instantly ExitAtTop (teleport glitch).
        if (candidateLadder != null && up && !AlreadyOnLedge(candidateLadder))
        {
            EnterClimb(candidateLadder);
            return;
        }

        if (!action)
            return;

        if (bottomApproach != null && !AlreadyOnLedge(bottomApproach))
            EnterClimb(bottomApproach);
        else if (candidateLadder != null && NearBottom(candidateLadder) && !AlreadyOnLedge(candidateLadder))
            EnterClimb(candidateLadder);
    }

    bool NearBottom(Ladder ladder)
    {
        if (ladder == null || ladder.bottomPoint == null)
            return true;
        return transform.position.y <= ladder.bottomPoint.position.y + 1.25f;
    }

    /// <summary>
    /// True when feet are already at/above the ladder top — i.e. on the platform.
    /// Climbing up must not start here; only TopMount climb-down should.
    /// </summary>
    bool AlreadyOnLedge(Ladder ladder)
    {
        if (ladder == null || ladder.topPoint == null)
            return false;
        return transform.position.y >= ladder.topPoint.position.y - topExitYThreshold;
    }

    bool WasClimbActionPressed()
    {
        if (WasClimbDownPressed())
            return true;

        // Same button doors and pickups use: E / Enter, Cross on PlayStation.
        return InteractInput.WasPressedThisFrame(null);
    }

    void TryStartClimbDown()
    {
        if (topMountLadder == null) return;
        if (playingClimbEnd) return;
        if (dismountIdleTimer > 0f) return;
        if (ignoreLadder) return;
        if (motor == null) return;

        if (!IsNearTopMount(topMountLadder))
        {
            ClearTopMountState();
            return;
        }

        // Finishing a climb leaves the player inside this trigger. That stay
        // does not reverse. Pushing down, or leaving and stepping back on, does.
        bool movingBack = motor.GetRawInput().y <= -enterUpThreshold;
        if (topMountFromLanding && !movingBack) return;
        if (!topMountReady && !movingBack) return;

        topMountReady = false;
        topMountFromLanding = false;
        if (climbEndRoutine != null)
            StopCoroutine(climbEndRoutine);
        climbEndRoutine = StartCoroutine(PlayClimbEnd(topMountLadder, true));
    }

    bool IsNearTopMount(Ladder ladder)
    {
        if (ladder == null)
            return false;

        float maxDist = Mathf.Max(0.35f, topMountMaxDistance);
        float maxDistSq = maxDist * maxDist;

        if (PlanarDistanceSq(ladder.GetTopDismount()) <= maxDistSq)
            return true;

        if (ladder.platformPoint != null
            && PlanarDistanceSq(ladder.platformPoint.position) <= maxDistSq)
            return true;

        if (ladder.topPoint != null
            && PlanarDistanceSq(ladder.topPoint.position) <= maxDistSq)
            return true;

        return false;
    }

    float PlanarDistanceSq(Vector3 worldPoint)
    {
        Vector3 delta = transform.position - worldPoint;
        delta.y = 0f;
        return delta.sqrMagnitude;
    }

    void ClearTopMountState()
    {
        topMountLadder = null;
        topMountReady = false;
        topMountFromLanding = false;
    }

    bool WasClimbDownPressed()
    {
        return climbDownAction != null && climbDownAction.WasPressedThisFrame();
    }

    public void EnterClimb(Ladder ladder)
    {
        if (isClimbing || ignoreLadder) return;
        if (ladder == null) return;

        isClimbing = true;
        currentLadder = ladder;
        IgnoreLadderSolids(ladder, true);

        motor.SetVerticalVelocity(0f);

        combat?.CancelCombatImmediate();
        jump?.ForceExitAirState();

        motor.gravity = 0f;
        motor.SetVerticalVelocity(0f);
        motor.LockMovement(true);

        // Lock visual facing toward the ladder's configured direction so the
        // player sprite always shows the climbing pose regardless of the
        // direction they were facing when they entered.
        motor.LockFacing(ladder.GetClimbFacing2D());

        // Smooth snap to the ladder X/Z over snapDuration.
        if (snapRoutine != null) StopCoroutine(snapRoutine);
        snapRoutine = StartCoroutine(SnapToLadder(ladder));

        // Animator (defensive)
        if (animator != null)
        {
            animator.ResetTrigger("Jump");
            animator.ResetTrigger("Land");
            animator.ResetTrigger("Attack");
            animator.ResetTrigger("Roll");

            // Write facing into MoveX/MoveY so any directional blend (Idle/Walk/Climb)
            // shows the correct sprite, then go straight into the climb state.
            ApplyClimbFacing(ladder);
            animator.SetBool("IsMoving", false);

            PlayState(ResolveClimbState(), 0f);

            animator.SetBool(isClimbingHash, true);
            animator.SetFloat(climbSpeedHash, 0f);

            animator.Update(0f);
        }
    }

    IEnumerator SnapToLadder(Ladder ladder)
    {
        Vector3 startPos  = transform.position;
        Vector3 line = ladder.bottomPoint != null ? ladder.bottomPoint.position : ladder.transform.position;
        Vector3 targetXZ  = new Vector3(line.x, startPos.y, line.z);

        if (snapDuration <= 0f)
        {
            PlaceFeet(targetXZ);
            yield break;
        }

        float t = 0f;
        while (t < snapDuration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / snapDuration);

            Vector3 cur = transform.position;
            Vector3 newPos = Vector3.Lerp(startPos, new Vector3(targetXZ.x, cur.y, targetXZ.z), k);
            PlaceFeet(new Vector3(newPos.x, cur.y, newPos.z));

            yield return null;
        }

        snapRoutine = null;
    }

    // =========================
    // EXIT
    // =========================
    public void ExitClimb()
    {
        if (!isClimbing) return;

        Ladder leaving = currentLadder;
        isClimbing = false;
        currentLadder = null;
        IgnoreLadderSolids(leaving, false);

        if (snapRoutine != null) { StopCoroutine(snapRoutine); snapRoutine = null; }

        if (motor != null)
        {
            motor.gravity = originalGravity;
            motor.LockMovement(false);
            motor.UnlockFacing();
        }

        if (animator != null)
        {
            animator.SetBool(isClimbingHash, false);
            animator.SetFloat(climbSpeedHash, 0f);
        }
    }

    // =========================
    // MOVEMENT
    // =========================
    void HandleClimbMovement()
    {
        // Axis lock: only Up/Down. Sideways aim does not climb, face, or drift.
        Vector2 input = motor.GetRawInput();
        float v = 0f;
        if (Mathf.Abs(input.y) >= Mathf.Abs(input.x))
            v = input.y;

        // Deadzone snap
        if      (v >  0.15f) v =  1f;
        else if (v < -0.15f) v = -1f;
        else                 v =  0f;

        if (currentLadder != null)
            ApplyClimbFacing(currentLadder);

        // Cap at the top / bottom so holding the stick cannot overshoot into
        // a climb-move + exit fight on the same frames.
        float maxY = float.PositiveInfinity;
        float minY = float.NegativeInfinity;
        if (currentLadder != null)
        {
            if (v > 0f && currentLadder.topPoint != null)
                maxY = currentLadder.topPoint.position.y - topExitYThreshold;
            // Cap on the bottom marker itself — the exit threshold is only for
            // detection. Stopping +0.15 above the floor made a post-exit drop.
            if (v < 0f && currentLadder.bottomPoint != null)
                minY = currentLadder.bottomPoint.position.y;
        }

        Vector3 move = Vector3.up * v * climbSpeed;
        CharacterController cc = motor.GetCharacterController();
        if (cc == null || !CanDriveController())
            return;

        if (!cc.enabled)
            cc.enabled = true;

        if (v > 0f && !float.IsPositiveInfinity(maxY))
        {
            float nextY = transform.position.y + move.y * Time.deltaTime;
            if (nextY >= maxY)
            {
                float dy = maxY - transform.position.y;
                move.y = dy > 0.0001f ? dy / Time.deltaTime : 0f;
                v = 0f;
            }
        }
        else if (v < 0f && !float.IsNegativeInfinity(minY))
        {
            float nextY = transform.position.y + move.y * Time.deltaTime;
            if (nextY <= minY)
            {
                float dy = minY - transform.position.y;
                move.y = dy < -0.0001f ? dy / Time.deltaTime : 0f;
                v = 0f;
            }
        }

        cc.Move(move * Time.deltaTime);

        if (currentLadder != null)
        {
            // Pin XZ with Move — PlaceFeet toggles the controller and hops near ground.
            Vector3 onLine = ClimbPointAtHeight(currentLadder, transform.position.y);
            Vector3 planar = onLine - transform.position;
            planar.y = 0f;
            if (planar.sqrMagnitude > 0.0001f)
                cc.Move(planar);
        }

        if (animator != null)
            animator.SetFloat(climbSpeedHash, v);

        if (debugClimbSpeed)
            Debug.Log($"[PlayerClimbing] input.y={input.y:F2}  ClimbSpeed={v:F2}");
    }

    void IgnoreLadderSolids(Ladder ladder, bool ignore)
    {
        if (ladder == null || motor == null)
            return;

        CharacterController cc = motor.GetCharacterController();
        if (cc == null)
            return;

        Collider[] cols = ladder.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] == null || cols[i].isTrigger || cols[i] == cc)
                continue;
            Physics.IgnoreCollision(cc, cols[i], ignore);
        }
    }

    void CheckTopExit()
    {
        if (currentLadder == null || currentLadder.topPoint == null) return;

        // HandleClimbMovement stops the body at this same height, and the controller
        // ignores the last sub-millimetre step, so an exact compare could never pass.
        const float tolerance = 0.01f;
        if (transform.position.y >= currentLadder.topPoint.position.y - topExitYThreshold - tolerance)
            ExitAtTop();
    }

    void CheckBottomExit()
    {
        // Reached the bottom of the climb column → leave cleanly.
        if (currentLadder == null) return;

        bool atBottom;
        if (currentLadder.bottomPoint != null)
        {
            atBottom = transform.position.y <=
                currentLadder.bottomPoint.position.y + bottomExitYThreshold;
        }
        else
        {
            atBottom = motor.IsGrounded();
        }

        if (!atBottom)
            return;

        // Still pushing up → stay on the ladder.
        Vector2 input = motor.GetRawInput();
        if (input.y > 0.1f)
            return;

        // Require down intent, or already grounded with stick neutral.
        bool pullingDown = input.y < -0.1f;
        if (!pullingDown && !motor.IsGrounded())
            return;

        if (playingClimbEnd)
            return;

        Ladder leaving = currentLadder;
        if (climbEndRoutine != null)
            StopCoroutine(climbEndRoutine);
        climbEndRoutine = StartCoroutine(PlayBottomDismount(leaving));
    }

    IEnumerator PlayBottomDismount(Ladder ladder)
    {
        playingClimbEnd = true;
        IgnoreLadderSolids(ladder, true);

        if (snapRoutine != null)
        {
            StopCoroutine(snapRoutine);
            snapRoutine = null;
        }

        if (animator != null)
            animator.SetFloat(climbSpeedHash, 0f);

        if (motor != null)
        {
            motor.SetVerticalVelocity(0f);
            motor.LockMovement(true);
        }

        Vector3 from = transform.position;
        Vector3 to = ResolveBottomDismountFeet(ladder);

        Vector2 faceStart = ladder != null ? ladder.GetClimbFacing2D() : Vector2.up;
        Vector2 faceEnd = -faceStart;
        Vector2[] arc = BuildFacingArc(faceStart, faceEnd);

        // Leave climb anim so Idle/Walk 8-dir can show the turn.
        if (animator != null)
        {
            animator.SetBool(isClimbingHash, false);
            animator.SetBool("IsMoving", true);
            ApplyFacingToAnimator(arc[0]);
            animator.Update(0f);
        }

        isClimbing = false;
        currentLadder = null;
        if (motor != null)
        {
            motor.gravity = originalGravity;
            motor.LockFacing(arc[0]);
        }

        float duration = Mathf.Max(0.005f, bottomDismountDuration);
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / duration);
            PlaceFeet(Vector3.Lerp(from, to, u));
            if (motor != null)
                motor.SetVerticalVelocity(-2f);

            // Hold each octant through the step so NW→W→SW→S→SE reads clearly.
            float stepped = arc.Length <= 1 ? 0f : u * (arc.Length - 1);
            int faceIndex = Mathf.Clamp(Mathf.RoundToInt(stepped), 0, arc.Length - 1);
            ApplyFacingToAnimator(arc[faceIndex]);
            if (motor != null)
                motor.LockFacing(arc[faceIndex]);

            yield return null;
        }

        PlaceFeet(to);
        ApplyFacingToAnimator(faceEnd);
        if (motor != null)
        {
            motor.SetVerticalVelocity(-2f);
            motor.LockFacing(faceEnd);
            motor.UnlockFacing();
            motor.SetFacing(faceEnd);
        }

        if (candidateLadder == ladder)
            candidateLadder = null;

        IgnoreLadderSolids(ladder, true);
        float cooldown = ApplyIgnoreCooldown(ladder);
        // Idle settle is short — remount cooldown only blocks re-grab, not walking.
        HoldDismountIdle(faceEnd, dismountIdleDuration);
        StartCoroutine(ReleaseLadderSolids(ladder, cooldown));

        playingClimbEnd = false;
        climbEndRoutine = null;
    }

    Vector3 ResolveBottomDismountFeet(Ladder ladder)
    {
        Vector3 feet = transform.position;

        if (ladder != null && ladder.placeAtBottomStand)
        {
            Vector3 dismount = ladder.GetBottomDismount();
            feet.x = dismount.x;
            feet.z = dismount.z;
        }

        CharacterController cc = motor != null ? motor.GetCharacterController() : null;
        float probeRadius = cc != null ? Mathf.Max(0.05f, cc.radius * 0.9f) : 0.1f;
        Vector3 origin = new Vector3(feet.x, transform.position.y + 0.4f, feet.z);
        if (Physics.SphereCast(
                origin,
                probeRadius,
                Vector3.down,
                out RaycastHit hit,
                1.25f,
                ~0,
                QueryTriggerInteraction.Ignore))
        {
            feet.y = hit.point.y;
        }
        else if (ladder != null)
        {
            if (ladder.bottomStand != null)
                feet.y = ladder.bottomStand.position.y;
            else if (ladder.bottomPoint != null)
                feet.y = ladder.bottomPoint.position.y;
        }

        return feet;
    }

    /// <summary>
    /// Short, stylized turn for the bottom dismount. We skip the extra octants
    /// so the sprite reads a quick step-off instead of a full 180 sweep.
    /// </summary>
    static Vector2[] BuildFacingArc(Vector2 from, Vector2 to)
    {
        int start = FaceOctantIndex(from);
        int end = FaceOctantIndex(to);

        switch (start)
        {
            case 7: return BuildFacingArc(7, 5, 3); // NW -> SW -> SE
            case 1: return BuildFacingArc(1, 3, 5); // NE -> SE -> SW
            case 0: return BuildFacingArc(0, 6, 4); // N  -> W  -> S
        }

        return BuildFacingArc(start, end);
    }

    static Vector2[] BuildFacingArc(params int[] octants)
    {
        if (octants == null || octants.Length == 0)
            return new[] { Vector2.down };

        var arc = new Vector2[octants.Length];
        for (int n = 0; n < octants.Length; n++)
            arc[n] = OctantFacing(octants[n]);
        return arc;
    }

    static int FaceOctantIndex(Vector2 v)
    {
        if (v.sqrMagnitude < 0.0001f)
            return 0;
        float ang = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
        if (ang < 0f)
            ang += 360f;
        return Mathf.RoundToInt(ang / 45f) % 8;
    }

    static Vector2 OctantFacing(int index)
    {
        switch ((index % 8 + 8) % 8)
        {
            case 0: return new Vector2(0f, 1f);
            case 1: return new Vector2(1f, 1f).normalized;
            case 2: return new Vector2(1f, 0f);
            case 3: return new Vector2(1f, -1f).normalized;
            case 4: return new Vector2(0f, -1f);
            case 5: return new Vector2(-1f, -1f).normalized;
            case 6: return new Vector2(-1f, 0f);
            default: return new Vector2(-1f, 1f).normalized;
        }
    }

    void ApplyFacingToAnimator(Vector2 face)
    {
        if (face.sqrMagnitude < 0.0001f)
            face = Vector2.down;
        face.Normalize();
        if (motor != null)
            motor.SetFacing(face);
        if (animator == null)
            return;
        animator.SetFloat("MoveX", face.x);
        animator.SetFloat("MoveY", face.y);
    }

    IEnumerator ReleaseLadderSolids(Ladder ladder, float delay)
    {
        yield return new WaitForSeconds(Mathf.Max(0f, delay));
        IgnoreLadderSolids(ladder, false);
    }

    void HoldDismountIdle(Vector2 dir, float duration = -1f)
    {
        if (dir.sqrMagnitude < 0.0001f)
            dir = Vector2.down;

        dismountIdleDir = dir;
        dismountIdleTimer = duration >= 0f ? duration : Mathf.Max(0f, dismountIdleDuration);
        if (motor != null)
        {
            motor.SetFacing(dir);
            motor.LockMovement(true);
        }
        ApplyDismountIdle();
    }

    void ApplyDismountIdle()
    {
        if (animator == null)
            return;

        animator.SetBool("IsMoving", false);
        animator.SetFloat("MoveX", dismountIdleDir.x);
        animator.SetFloat("MoveY", dismountIdleDir.y);
    }
    void CheckJumpOff()
    {
        bool pressed = WasJumpOffPressed();
        if (!pressed) return;

        Ladder leaving = currentLadder;
        ExitClimb();
        ApplyIgnoreCooldown(leaving);

        if (motor != null && jumpOffForce > 0f)
            motor.SetVerticalVelocity(jumpOffForce);
    }

    bool WasJumpOffPressed()
    {
        if (jumpOffAction != null && jumpOffAction.action != null)
        {
            // Read this character's own copy: the shared asset is switched off while the
            // party member that uses it is dormant.
            var input = GetComponent<PlayerInput>();
            InputAction own = input != null ? input.actions.FindAction(jumpOffAction.action.id) : null;
            return (own ?? jumpOffAction.action).WasPressedThisFrame();
        }

        // Fallback: reuse the generic Interact action (Enter / K / North).
        return InteractInput.WasPressedThisFrame(null);
    }

    // =========================
    // TOP EXIT WITH EJECTION
    // =========================
    void ExitAtTop()
    {
        if (playingClimbEnd || currentLadder == null)
            return;

        if (climbEndRoutine != null)
            StopCoroutine(climbEndRoutine);
        climbEndRoutine = StartCoroutine(PlayClimbEnd(currentLadder, false));
    }

    IEnumerator PlayClimbEnd(Ladder ladder, bool reverse)
    {
        playingClimbEnd = true;
        IgnoreLadderSolids(ladder, true);

        if (snapRoutine != null)
        {
            StopCoroutine(snapRoutine);
            snapRoutine = null;
        }

        if (!isClimbing)
        {
            isClimbing = true;
            currentLadder = ladder;
            motor.gravity = 0f;
            motor.SetVerticalVelocity(0f);
            motor.LockMovement(true);
            combat?.CancelCombatImmediate();
            jump?.ForceExitAirState();
        }
        else if (motor != null)
        {
            motor.SetVerticalVelocity(0f);
            motor.LockMovement(true);
        }

        ApplyClimbFacing(ladder);

        // Up: ladder → platform point.
        // Down: stay where the feet are → ladder top. Do NOT snap to
        // PlatformPoint first (that was the remount hop).
        Vector3 from = transform.position;
        Vector3 to = reverse ? FeetOnLadder(ladder) : FeetOnPlatform(ladder);

        if (animator != null)
        {
            // Kill climb scroll so ClimbEnd does not fight ClimbSpeed while
            // the stick is still held.
            animator.SetFloat(climbSpeedHash, 0f);
            animator.SetFloat(climbEndSpeedHash, reverse ? -1f : 1f);
            animator.SetBool(isClimbingHash, true);
            PlayState(ResolveEndState(), reverse ? 1f : 0f);
            animator.Update(0f);
        }

        float duration = climbEndDuration;
        if (animator != null)
        {
            float clip = animator.GetCurrentAnimatorStateInfo(0).length;
            if (clip > 0.05f)
                duration = clip;
        }

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            PlaceFeet(Vector3.Lerp(from, to, Mathf.Clamp01(t / duration)));
            motor.SetVerticalVelocity(0f);
            yield return null;
        }

        PlaceFeet(to);

        if (reverse)
        {
            yield return EaseOntoRungs(ladder, to);
            playingClimbEnd = false;
            climbEndRoutine = null;
            yield break;
        }

        playingClimbEnd = false;
        climbEndRoutine = null;

        if (ladder.ladderTrigger != null)
            ladder.ladderTrigger.enabled = false;

        ExitClimb();
        PlaceFeet(to);
        // Drop the rung-overlap candidate so Up on the ledge cannot re-grab.
        if (candidateLadder == ladder)
            candidateLadder = null;
        // Park on idle for the remount cooldown, then walk again even if
        // the stick is still held.
        float cooldown = ApplyIgnoreCooldown(ladder);
        HoldDismountIdle(ladder.GetClimbFacing2D(), cooldown);
        topMountFromLanding = true;
        topMountSettleTimer = cooldown;
        StartCoroutine(ReenableLadder(ladder, cooldown));
    }

    IEnumerator EaseOntoRungs(Ladder ladder, Vector3 from)
    {
        Vector3 onRungs = from;
        if (ladder.topPoint != null)
            onRungs.y = ladder.topPoint.position.y - topExitYThreshold - 0.08f;
        onRungs = ClimbPointAtHeight(ladder, onRungs.y);

        currentLadder = ladder;
        isClimbing = true;
        ApplyClimbFacing(ladder);

        const float blend = 0.16f;
        if (animator != null)
        {
            int climb = ResolveClimbState();
            if (climb != 0)
                animator.CrossFade(climb, blend, 0, 0f);
            animator.SetBool(isClimbingHash, true);
            animator.SetFloat(climbSpeedHash, 0f);
        }

        float u = 0f;
        while (u < blend)
        {
            u += Time.deltaTime;
            PlaceFeet(Vector3.Lerp(from, onRungs, Mathf.Clamp01(u / blend)));
            if (motor != null)
                motor.SetVerticalVelocity(0f);
            yield return null;
        }

        PlaceFeet(onRungs);
    }

    Vector3 FeetOnPlatform(Ladder ladder)
    {
        return ladder.GetTopDismount();
    }

    Vector3 FeetOnLadder(Ladder ladder)
    {
        if (ladder.topPoint != null)
            return ClimbPointAtHeight(ladder, ladder.topPoint.position.y);
        return transform.position;
    }

    Vector3 ClimbPointAtHeight(Ladder ladder, float y)
    {
        Vector3 bottom = ladder.bottomPoint != null
            ? ladder.bottomPoint.position
            : ladder.transform.position;
        Vector3 top = ladder.topPoint != null
            ? ladder.topPoint.position
            : bottom;

        float span = top.y - bottom.y;
        float k = Mathf.Abs(span) > 0.01f ? Mathf.InverseLerp(bottom.y, top.y, y) : 0f;
        Vector3 point = Vector3.Lerp(bottom, top, Mathf.Clamp01(k));
        point.y = y;
        return point;
    }

    void ApplyClimbFacing(Ladder ladder)
    {
        if (ladder == null)
            return;

        Vector2 face = ladder.GetClimbFacing2D();
        motor.LockFacing(face);
        if (animator == null)
            return;

        animator.SetFloat("MoveX", face.x);
        animator.SetFloat("MoveY", face.y);
    }

    void PlaceFeet(Vector3 feet)
    {
        CharacterController cc = motor != null ? motor.GetCharacterController() : null;
        if (cc == null)
        {
            transform.position = feet;
            return;
        }

        if (cc.enabled)
            cc.enabled = false;
        transform.position = feet;
        if (CanDriveController())
            cc.enabled = true;
    }

    bool CanDriveController()
    {
        var control = GetComponent<PartyMemberControl>();
        return control == null || control.isControlled;
    }

    void PlayState(int hash, float normalizedTime)
    {
        if (animator != null && hash != 0 && HasState(hash))
            animator.Play(hash, 0, normalizedTime);
    }

    int ResolveClimbState()
    {
        if (HasState(climbStateHash))
            return climbStateHash;
        int fallback = Animator.StringToHash("Climb-Up");
        return HasState(fallback) ? fallback : 0;
    }

    int ResolveEndState()
    {
        if (HasState(climbEndStateHash))
            return climbEndStateHash;
        int fallback = Animator.StringToHash("ClimbEnd");
        return HasState(fallback) ? fallback : 0;
    }

    IEnumerator ReenableLadder(Ladder ladderRef, float delay)
    {
        yield return new WaitForSeconds(Mathf.Max(0f, delay));

        if (ladderRef != null && ladderRef.ladderTrigger != null)
            ladderRef.ladderTrigger.enabled = true;
    }

    float ApplyIgnoreCooldown(Ladder ladder = null)
    {
        float duration = ladder != null
            ? ladder.GetRemountCooldown(ignoreDuration)
            : ignoreDuration;

        ignoreLadder = true;
        ignoreTimer = duration;
        topMountReady = false;
        return duration;
    }

    bool HasState(int stateHash)
    {
        if (animator == null) return false;
        return animator.HasState(0, stateHash);
    }
}
