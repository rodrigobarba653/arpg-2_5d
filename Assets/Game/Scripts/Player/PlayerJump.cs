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
    [Tooltip("Seconds the player stands still in the land pose.")]
    public float landingLockTime = 0.12f;

    [Tooltip("Jumps shorter than this skip the land pose and its lock.")]
    public float minAirTimeForLanding = 0.5f;

    [Tooltip("Same, for falls without a jump. Small drops go straight back to walking instead of stopping the player.")]
    public float minLedgeAirTimeForLanding = 0.2f;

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
    }

    void Update()
    {
        if (jumpLockTimer > 0f)
            jumpLockTimer -= Time.deltaTime;

        CheckGround();
        HandleLanding();
        HandleAirState();
        UpdateWaterSplashPending();

        if (animator)
            animator.SetBool("IsGrounded", isGrounded);
    }

    void CheckGround()
    {
        // While on the rungs climbing owns vertical motion — contacts are not ground.
        // Bottom step-off is Idle on the floor, so it must still count as grounded.
        bool onRungs = climbing != null && climbing.IsOnLadderRungs();
        isGrounded = !onRungs && motor != null && motor.IsSupported();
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
        if (isGrounded && !wasGrounded)
        {
            float minAirTime = jumpStartedFromGround ? minAirTimeForLanding : minLedgeAirTimeForLanding;
            bool fullLanding = airTimer >= minAirTime;

            if (fullLanding)
            {
                landingLock = true;
                landingTimer = landingLockTime;

                if (motor != null)
                    motor.LockMovement(true);

                if (animator)
                {
                    animator.ResetTrigger("Jump");
                    animator.SetTrigger("Land");
                }
            }

            // Without Land the Animator leaves the fall pose when InAir turns off
            // (HandleAirState, this same frame).
            if (debugLog)
                Debug.Log(fullLanding ? "Landing (valid)" : "Landing ignored (too short)");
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
                    // A short jump can leave Land unused; it would cut this fall at once.
                    animator.ResetTrigger("Land");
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