using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerJump : MonoBehaviour
{
    [Header("References")]
    public PlayerMotor motor;
    public Animator animator;
    PlayerSwimming swim;
    PlayerClimbing climbing;

    [Header("Jump")]
    public float jumpForce = 7f;

    [Header("Landing")]
    public float landingLockTime = 0.12f;
    public float minAirTimeForLanding = 0.5f;

    [Header("Debug")]
    public bool debugLog = false;

    [Header("Air")]
    [Tooltip("Seconds after a jump before the falling sprite. Does not affect walking off a ledge.")]
    public float airJumpDelay = 0.08f;

    [Tooltip("Seconds after walking off a ledge before the falling sprite. Kept short so the walk pose does not hang in the air.")]
    public float ledgeFallDelay = 0.08f;

    [Header("Jump Lock")]
    public float jumpCooldown = 0.15f;

    float jumpLockTimer;

    // External lock counter — triggers (switches, doors, dialogs, cutscenes…)
    // can add/remove a lock so jumping is disabled while the player is inside
    // their zone. Multiple overlapping locks supported.
    int externalLockCount;
    public bool IsExternallyLocked => externalLockCount > 0;

    void OnEnable()
    {
        // Reset transient state whenever the component is enabled (party-swap
        // toggles this). Triggers we are inside will re-add their lock via
        // OnTriggerEnter when the CharacterController re-enables.
        externalLockCount = 0;
        airTimer = 0f;
        inAir = false;
        waterSplashPending = false;
        groundedTime = 0f;
        isGrounded = true;          // CC.Move on the next frame will correct this if not true.
        wasGrounded = true;
        landingLock = false;
        landingTimer = 0f;
        jumpStartedFromGround = false;

        // Clear any queued animator triggers so the new character doesn't
        // inherit a pending jump / land animation from before the swap.
        if (animator != null)
        {
            animator.ResetTrigger("Jump");
            animator.ResetTrigger("Land");
            animator.SetBool("InAir", false);
            animator.SetBool("IsGrounded", true);
        }
    }

    void OnDisable()
    {
        // Clear lock count when we go dormant so the next swap doesn't inherit
        // a stale state.
        externalLockCount = 0;
        inAir = false;
        landingLock = false;
    }

    private float airTimer;
    private bool inAir;

    private bool isGrounded;
    private bool wasGrounded;

    private bool landingLock;
    private float landingTimer;

    // this tells us whether the player actually pressed jump,
    // so walking off a ledge does NOT play the Jump trigger
    private bool jumpStartedFromGround;

    // Stays on through a jump or a fall until the player has been standing
    // on the ground again. Entering water reads this so a jump and a fall
    // share the same splash.
    bool waterSplashPending;
    float groundedTime;
    bool trackingAirPeak;
    float airPeakY;

    public bool IsGrounded => isGrounded;

    MovementDiagnostics diagnostics;
    bool debugLandedThisFrame;
    bool jumpProbeHit;
    bool jumpProbeWalkable;
    float jumpProbeAngle;
    string jumpProbeCollider;
    Vector3 jumpProbePoint;
    Vector3 jumpProbeNormal;
    bool animatorParamCached;
    bool animatorHasInAir;
    bool animatorHasIsGrounded;

    /// <summary>True from the jump press until landing. Walking off a ledge does not set this.</summary>
    public bool JumpedFromGround => jumpStartedFromGround;

    public bool WaterSplashPending => waterSplashPending;

    public void ConsumeWaterSplash()
    {
        waterSplashPending = false;
    }

    /// <summary>How far the player dropped from the highest point of this jump or fall to the water surface.</summary>
    public float AirborneDrop(float surfaceY)
    {
        if (!trackingAirPeak)
            return 0f;

        return Mathf.Max(0f, airPeakY - surfaceY);
    }

    void Awake()
    {
        if (!motor)
            motor = GetComponent<PlayerMotor>();

        if (!animator)
            animator = GetComponentInChildren<Animator>();

        swim = GetComponent<PlayerSwimming>();
        climbing = GetComponent<PlayerClimbing>();
        diagnostics = GetComponent<MovementDiagnostics>();
    }

    void Update()
{
    bool traceJump = diagnostics != null && diagnostics.IsRecording;
    if (traceJump)
        debugLandedThisFrame = false;

    if (jumpLockTimer > 0f)
        jumpLockTimer -= Time.deltaTime;

    CheckGround();
    HandleLanding();
    HandleAirState();
    UpdateWaterSplashPending();
    UpdateAnimator();

    if (traceJump)
        diagnostics.RecordJump(BuildJumpObservation());
}

    void CheckGround()
    {
        bool traceGround = diagnostics != null && diagnostics.IsRecording;
        if (traceGround)
            jumpProbeHit = false;

        // While on the rungs we own vertical motion — don't treat CC contacts as ground.
        // Bottom step-off is Idle on the floor, so it must still count as grounded.
        if (climbing != null && climbing.IsOnLadderRungs())
        {
            isGrounded = false;
            return;
        }

        CharacterController cc = motor != null ? motor.GetCharacterController() : null;

        if (cc == null)
        {
            isGrounded = false;
            return;
        }

        bool ccGrounded = cc.isGrounded;

        float probeDistance = 0.35f;
        float radius = Mathf.Max(0.05f, cc.radius * 0.9f);

        Vector3 worldCenter = transform.position + cc.center;
        Vector3 sphereOrigin = worldCenter + Vector3.up * 0.05f;

        bool foundGround = Physics.SphereCast(
            sphereOrigin,
            radius,
            Vector3.down,
            out RaycastHit hit,
            probeDistance,
            ~0,
            QueryTriggerInteraction.Ignore
        );

        bool slopeWalkable = false;
        bool supportUnderFeet = false;

        if (foundGround)
        {
            float slopeAngle = Vector3.Angle(hit.normal, Vector3.up);
            slopeWalkable = slopeAngle <= cc.slopeLimit + 0.5f;
            Vector3 flat = hit.point - worldCenter;
            flat.y = 0f;
            supportUnderFeet = slopeWalkable && flat.sqrMagnitude <= cc.radius * cc.radius;

            if (debugLog)
                Debug.Log($"Ground hit: {hit.collider.name} | slope: {slopeAngle:F2} | walkable: {slopeWalkable}");
        }

        if ((ccGrounded || supportUnderFeet) && motor.GetVerticalVelocity() <= 0.5f)
            isGrounded = true;
        else
            isGrounded = false;

        // Walking off a ledge: the probe can still hit the lip beside the body.
        // A slope/flat seam drops CharacterController.isGrounded while the hit
        // stays under the feet. That contact is still the floor, not a fall.
        if (!jumpStartedFromGround && !ccGrounded && !supportUnderFeet && motor.GetVerticalVelocity() <= 0.5f)
            isGrounded = false;

        if (traceGround && foundGround)
        {
            jumpProbeHit = true;
            jumpProbeWalkable = slopeWalkable;
            jumpProbeAngle = Vector3.Angle(hit.normal, Vector3.up);
            jumpProbePoint = hit.point;
            jumpProbeNormal = hit.normal;
            jumpProbeCollider = hit.collider != null ? hit.collider.name : "(no collider)";
        }
    }

    public void OnJump(InputAction.CallbackContext ctx)
    {
        if (MagicCastInput.BlocksFaceButtons)
            return;

        if (swim != null && swim.IsSwimming())
            return;

        if (!ctx.started)
            return;

        // No jump, attack, roll, etc. while climbing. Leave the ladder first.
        if (climbing != null && climbing.IsClimbing())
            return;

        if (!isGrounded)
            return;

        if (jumpLockTimer > 0f)
            return;

        if (landingLock)
            return;

        if (externalLockCount > 0)
            return;

        Jump();
    }

    /// <summary>
    /// Increment external jump lock. Pair with RemoveExternalLock when the
    /// trigger / cutscene / dialog ends.
    /// </summary>
    public void AddExternalLock()
    {
        externalLockCount++;
    }

    public void RemoveExternalLock()
    {
        externalLockCount = Mathf.Max(0, externalLockCount - 1);
    }

    void Jump()
    {
        ForceJump(jumpForce);
    }

    /// <summary>
    /// Scripted / event jump. Ignores input locks and jump cooldown, but still
    /// refuses swim / climb. Used by Move Character during EventRunner walks.
    /// </summary>
    public bool ForceJump(float force)
    {
        if (swim != null && swim.IsSwimming())
            return false;

        if (climbing != null && climbing.IsClimbing())
            return false;

        if (motor == null)
            return false;

        if (debugLog)
            Debug.Log($"ForceJump force={force:0.##}");

        motor.SetVerticalVelocity(Mathf.Max(0.1f, force));
        jumpLockTimer = jumpCooldown;
        jumpStartedFromGround = true;
        waterSplashPending = true;
        groundedTime = 0f;
        landingLock = false;

        if (animator)
        {
            Vector2 dir = motor.GetFacing2D();

            animator.SetFloat("MoveX", dir.x);
            animator.SetFloat("MoveY", dir.y);

            animator.ResetTrigger("Land");
            animator.SetTrigger("Jump");
        }

        isGrounded = false;
        wasGrounded = false;
        return true;
    }

    /// <summary>Vertical launch speed for a peak height under the motor's gravity.</summary>
    public static float ForceFromHeight(float height, float gravity)
    {
        float g = Mathf.Abs(gravity);
        if (g < 0.01f)
            g = 20f;
        return Mathf.Sqrt(2f * g * Mathf.Max(0f, height));
    }

    void HandleLanding()
    {
        bool landedThisFrame = !wasGrounded && isGrounded;
        if (landedThisFrame && diagnostics != null && diagnostics.IsRecording)
            debugLandedThisFrame = true;

        if (landedThisFrame)
        {
            // Walking off a slope onto flat ground drops grounded for a few frames.
            // That is not a landing, so it must not stop the walk or play the land pose.
            bool slopeSeam = !jumpStartedFromGround && airTimer < 0.2f;
            if (!slopeSeam && airTimer >= minAirTimeForLanding)
            {
                landingLock = true;
                landingTimer = landingLockTime;

                if (motor != null)
                    motor.LockMovement(true);

                if (animator)
                {
                    animator.SetBool("InAir", false);
                    animator.ResetTrigger("Jump");
                    animator.SetTrigger("Land");
                }

                if (debugLog)
                    Debug.Log("Landing (valid)");
            }
            else
            {
                if (animator)
                    animator.SetBool("InAir", false);

                if (debugLog)
                    Debug.Log("Landing ignored (too short)");
            }

            inAir = false;
            airTimer = 0f;
            jumpStartedFromGround = false;
        }

        if (landingLock)
        {
            landingTimer -= Time.deltaTime;

            if (landingTimer <= 0f)
            {
                landingLock = false;

                if (motor != null)
                    motor.LockMovement(false);
            }
        }

        wasGrounded = isGrounded;
    }

    void UpdateWaterSplashPending()
    {
        if (!isGrounded)
        {
            waterSplashPending = true;
            groundedTime = 0f;
            if (!trackingAirPeak)
            {
                trackingAirPeak = true;
                airPeakY = transform.position.y;
            }
            else
                airPeakY = Mathf.Max(airPeakY, transform.position.y);
            return;
        }

        if (jumpStartedFromGround)
            return;

        groundedTime += Time.deltaTime;
        if (groundedTime > 0.15f)
        {
            waterSplashPending = false;
            trackingAirPeak = false;
        }
    }

    void HandleAirState()
    {
        if (!isGrounded)
        {
            airTimer += Time.deltaTime;

            // Jumps keep airJumpDelay so the jump clip plays before the fall pose.
            // A ledge fall uses the shorter delay.
            float fallDelay = jumpStartedFromGround ? airJumpDelay : ledgeFallDelay;
            if (!inAir && airTimer >= fallDelay)
            {
                inAir = true;

                if (animator)
                {
                    animator.SetBool("InAir", true);

                    if (debugLog)
                    {
                        if (jumpStartedFromGround)
                            Debug.Log("Entered InAir after jump");
                        else
                            Debug.Log("Entered InAir from ledge fall");
                    }
                }
            }
        }
        else
        {
            if (inAir && animator)
                animator.SetBool("InAir", false);

            inAir = false;
            airTimer = 0f;
            jumpStartedFromGround = false;
        }
    }

    void UpdateAnimator()
    {
        if (!animator)
            return;

        animator.SetBool("IsGrounded", isGrounded);
    }

    MovementDiagnostics.JumpObservation BuildJumpObservation()
    {
        MovementDiagnostics.JumpObservation observation = new MovementDiagnostics.JumpObservation
        {
            isGrounded = isGrounded,
            jumpedFromGround = jumpStartedFromGround,
            fallingPose = inAir,
            landedThisFrame = debugLandedThisFrame,
            landingLock = landingLock,
            probeHit = jumpProbeHit,
            probeCollider = jumpProbeCollider,
            probePoint = jumpProbePoint,
            probeNormal = jumpProbeNormal,
            probeAngle = jumpProbeAngle,
            probeWalkable = jumpProbeWalkable
        };

        if (animator == null)
            return observation;

        CacheAnimatorParams();
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        observation.animatorNormalizedTime = state.normalizedTime;
        AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips != null && clips.Length > 0 && clips[0].clip != null)
            observation.animatorClip = clips[0].clip.name;

        if (animatorHasInAir || animatorHasIsGrounded)
        {
            observation.animatorParamsRead = true;
            if (animatorHasInAir)
                observation.animatorInAir = animator.GetBool("InAir");
            if (animatorHasIsGrounded)
                observation.animatorIsGrounded = animator.GetBool("IsGrounded");
        }

        return observation;
    }

    void CacheAnimatorParams()
    {
        if (animatorParamCached || animator == null)
            return;

        animatorParamCached = true;
        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name == "InAir")
                animatorHasInAir = true;
            else if (parameters[i].name == "IsGrounded")
                animatorHasIsGrounded = true;
        }
    }

    public void ForceExitAirState()
    {
        inAir = false;
        airTimer = 0f;

        landingLock = false;
        jumpLockTimer = 0f;
        jumpStartedFromGround = false;

        isGrounded = true;
        wasGrounded = true;

        if (animator)
        {
            animator.ResetTrigger("Jump");
            animator.ResetTrigger("Land");
            animator.SetBool("InAir", false);
            animator.SetBool("IsGrounded", true);
        }
    }
}