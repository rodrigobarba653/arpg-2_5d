using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Ladder climbing. While it lasts this is the only thing that moves the player: the motor is
/// held (<see cref="PlayerMotor.HoldBody"/>) and the body follows the ladder's own points, so
/// colliders cannot push it and it always ends in the same place.
///
/// Hits hurt and stop the climb for a moment, but do not knock the player off.
///
/// Pushing the stick towards a ladder grabs it: from the floor, from the air or from the
/// platform above. Pushing away never does, so arriving somewhere cannot grab it again.
/// </summary>
public class PlayerClimbing : MonoBehaviour
{
    enum Phase
    {
        None,
        Rungs,      // On the climb line, up and down with the stick.
        OverTop,    // Between the climb line and the platform, in either direction.
        StepOff,    // From the foot of the ladder to the floor.
    }

    [Header("Refs")]
    public PlayerMotor motor;
    public PlayerJump jump;
    public Animator animator;

    [Header("Climb")]
    public float climbSpeed = 1.7f;

    [Tooltip("How fast the body slides to the climb line after grabbing the ladder.")]
    [Min(0.1f)] public float attachSpeed = 9f;

    [Tooltip("Seconds to go over the top when the character has no ClimbEnd animation.")]
    [Min(0.05f)] public float climbEndDuration = 0.6f;

    [Header("Grab")]
    [Tooltip("Stick push needed to grab a ladder.")]
    [Range(0.05f, 1f)] public float grabPush = 0.4f;

    [Tooltip("Distance from the climb line at which the ladder can be grabbed.")]
    [Min(0.1f)] public float grabReach = 1.1f;

    [Tooltip("Same, sideways.")]
    [Min(0.1f)] public float grabHalfWidth = 0.75f;

    [Tooltip("Seconds without grabbing any ladder after letting go of one.")]
    [Min(0f)] public float regrabDelay = 0.4f;

    [Header("Jump Off")]
    [Tooltip("Lets go of the ladder. Empty = Interact.")]
    public InputActionReference jumpOffAction;

    [Tooltip("Vertical velocity when jumping off the ladder.")]
    public float jumpOffForce = 4f;

    // The stick has to point this much towards the ladder (cosine): about 55 degrees each way.
    const float GrabAlignment = 0.57f;
    const float StickDeadZone = 0.35f;
    // How far above or below the floor of the platform the feet can be to grab from the top.
    const float TopHeightSlack = 0.6f;
    const float BottomHeightSlack = 0.6f;
    // Moved further than this by someone else: a respawn or a teleport, not climbing.
    const float TeleportDistance = 0.5f;

    static readonly int ClimbState = Animator.StringToHash("Climb-Up");
    static readonly int ClimbEndState = Animator.StringToHash("ClimbEnd");
    static readonly int IsClimbingParam = Animator.StringToHash("isClimbing");
    static readonly int ClimbSpeedParam = Animator.StringToHash("ClimbSpeed");
    static readonly int ClimbEndSpeedParam = Animator.StringToHash("ClimbEndSpeed");
    static readonly int IsMovingParam = Animator.StringToHash("IsMoving");
    static readonly int MoveXParam = Animator.StringToHash("MoveX");
    static readonly int MoveYParam = Animator.StringToHash("MoveY");

    PlayerCombatController combat;
    PlayerHealth health;
    PlayerInput playerInput;
    InputAction grabAction;

    Phase phase;
    Ladder ladder;
    float height;
    Vector3 attachOffset;
    float regrabTimer;
    bool hurt;
    Vector3 placed;

    // OverTop and StepOff
    float progress;
    float duration;
    bool goingDown;
    Vector3 stepFrom;
    Vector3 stepTo;

    /// <summary>True from grabbing a ladder until standing on the floor again.</summary>
    public bool IsClimbing() => phase != Phase.None;

    void Awake()
    {
        if (!motor)    motor    = GetComponent<PlayerMotor>();
        if (!jump)     jump     = GetComponent<PlayerJump>();
        if (!animator) animator = GetComponentInChildren<Animator>();
        combat = GetComponent<PlayerCombatController>();
        health = GetComponent<PlayerHealth>();
        playerInput = GetComponent<PlayerInput>();

        // Triangle / I, besides Interact.
        grabAction = new InputAction("ClimbGrab", InputActionType.Button);
        grabAction.AddBinding("<Keyboard>/i");
        grabAction.AddBinding("<Gamepad>/buttonNorth");
    }

    void OnEnable()
    {
        grabAction.Enable();
    }

    void OnDisable()
    {
        grabAction.Disable();
        LetGo();
    }

    void OnDestroy()
    {
        grabAction.Dispose();
    }

    void Update()
    {
        if (Time.deltaTime <= 0f)
            return;

        if (phase == Phase.None)
        {
            regrabTimer -= Time.deltaTime;
            if (regrabTimer <= 0f && CanGrab())
                TryGrab();
            return;
        }

        if (ladder == null || !ladder.isActiveAndEnabled || WasInterrupted())
        {
            LetGo();
            return;
        }

        // The motor is held: a push would wait and act when the climb ends.
        motor.CancelKnockback();

        switch (phase)
        {
            case Phase.Rungs:   UpdateRungs();   break;
            case Phase.OverTop: UpdateOverTop(); break;
            case Phase.StepOff: UpdateStepOff(); break;
        }
    }

    // ---------- GRAB ----------

    bool CanGrab()
    {
        return motor != null && motor.enabled && !motor.movementLocked && !motor.IsScriptedMoving
            && !motor.rollActive && !motor.IsKnockbackActive()
            && (health == null || !health.isTakingDamage);
    }

    void TryGrab()
    {
        bool action = grabAction.WasPressedThisFrame() || InteractInput.WasPressedThisFrame(null);
        Vector2 stick = motor.GetRawInput();
        bool pushing = stick.magnitude >= grabPush;
        if (!action && !pushing)
            return;

        Vector3 push = pushing ? motor.FacingToWorld(stick) : Vector3.zero;
        Vector3 feet = transform.position;

        var ladders = Ladder.Active;
        for (int i = 0; i < ladders.Count; i++)
        {
            Ladder candidate = ladders[i];
            Vector3 inward = candidate.Inward;
            float towards = Vector3.Dot(push, inward);

            if ((action || towards >= GrabAlignment) && InReachOfRungs(candidate, feet, inward))
            {
                GrabRungs(candidate, feet);
                return;
            }

            if ((action || towards <= -GrabAlignment) && InReachOfTop(candidate, feet, inward))
            {
                GrabFromTop(candidate, feet);
                return;
            }
        }
    }

    bool InReachOfRungs(Ladder candidate, Vector3 feet, Vector3 inward)
    {
        if (feet.y < candidate.Bottom.y - BottomHeightSlack || feet.y >= candidate.Top.y)
            return false;

        Vector3 offset = feet - candidate.PointAt(feet.y);
        float depth = -Vector3.Dot(offset, inward);
        return depth <= grabReach && depth >= -grabReach * 0.5f && Sideways(offset, inward) <= grabHalfWidth;
    }

    bool InReachOfTop(Ladder candidate, Vector3 feet, Vector3 inward)
    {
        Vector3 stand = candidate.TopStandPosition;
        if (Mathf.Abs(feet.y - stand.y) > TopHeightSlack)
            return false;

        // Anywhere between the climb line and the place where a climb up ends.
        Vector3 offset = feet - candidate.PointAt(candidate.Top.y);
        float depth = Vector3.Dot(offset, inward);
        float standDepth = Vector3.Dot(stand - candidate.Top, inward);
        return depth <= standDepth && depth >= -grabReach * 0.5f && Sideways(offset, inward) <= grabHalfWidth;
    }

    static float Sideways(Vector3 offset, Vector3 inward)
    {
        return Mathf.Abs(offset.x * inward.z - offset.z * inward.x);
    }

    void GrabRungs(Ladder target, Vector3 feet)
    {
        BeginClimb(target);
        phase = Phase.Rungs;
        hurt = false;
        height = Mathf.Max(feet.y, target.Bottom.y);
        attachOffset = feet - target.PointAt(height);
        PlayState(ClimbState, 0f);
    }

    void GrabFromTop(Ladder target, Vector3 feet)
    {
        BeginClimb(target);
        BeginOverTop(true);
        attachOffset = feet - stepTo;
    }

    void BeginClimb(Ladder target)
    {
        ladder = target;
        placed = transform.position;

        combat?.CancelCombatImmediate();
        jump?.ForceExitAirState();

        motor.HoldBody(true);
        motor.LockFacing(target.Facing2D);

        if (animator == null)
            return;

        animator.ResetTrigger("Attack");
        animator.ResetTrigger("Roll");
        animator.SetBool(IsMovingParam, false);
        animator.SetBool(IsClimbingParam, true);
        animator.SetFloat(ClimbSpeedParam, 0f);
        ShowFacing(target.Facing2D);
    }

    // ---------- RUNGS ----------

    void UpdateRungs()
    {
        if (health != null && health.isTakingDamage)
        {
            // Hold on until the hit pose ends.
            hurt = true;
            Place(ladder.PointAt(height) + attachOffset);
            return;
        }

        if (hurt)
        {
            hurt = false;
            motor.LockFacing(ladder.Facing2D);
            ShowFacing(ladder.Facing2D);
            PlayState(ClimbState, 0f);
        }

        if (JumpOffPressed())
        {
            LetGo();
            motor.SetVerticalVelocity(jumpOffForce);
            return;
        }

        float push = Vector2.Dot(motor.GetRawInput(), ladder.Facing2D);
        float direction = push > StickDeadZone ? 1f : push < -StickDeadZone ? -1f : 0f;

        height = Mathf.Clamp(height + direction * climbSpeed * Time.deltaTime, ladder.Bottom.y, ladder.Top.y);
        SettleOnPath();
        Place(ladder.PointAt(height) + attachOffset);

        if (direction > 0f && height >= ladder.Top.y)
        {
            BeginOverTop(false);
            return;
        }

        if (direction < 0f && height <= ladder.Bottom.y)
        {
            BeginStepOff();
            return;
        }

        if (animator != null)
            animator.SetFloat(ClimbSpeedParam, direction);
    }

    /// <summary>The body starts where the player grabbed and slides onto the path.</summary>
    void SettleOnPath()
    {
        attachOffset = Vector3.MoveTowards(attachOffset, Vector3.zero, attachSpeed * Time.deltaTime);
    }

    // ---------- OVER THE TOP ----------

    void BeginOverTop(bool down)
    {
        phase = Phase.OverTop;
        goingDown = down;
        progress = 0f;
        stepFrom = ladder.PointAt(ladder.Top.y);
        stepTo = OnFloor(ladder.TopStandPosition);
        duration = climbEndDuration;

        if (animator == null)
            return;

        // Played backwards on the way down.
        float speed = down ? -1f : 1f;
        animator.SetFloat(ClimbSpeedParam, speed);
        animator.SetFloat(ClimbEndSpeedParam, speed);
        if (!PlayState(ClimbEndState, down ? 1f : 0f))
        {
            PlayState(ClimbState, 0f);
            return;
        }

        float clip = animator.GetCurrentAnimatorStateInfo(0).length;
        if (clip > 0.05f && !float.IsInfinity(clip))
            duration = clip;
    }

    void UpdateOverTop()
    {
        progress = Mathf.Min(1f, progress + Time.deltaTime / duration);
        float t = goingDown ? 1f - progress : progress;

        // Up first, then forward: a straight line would cut through the edge of the platform.
        Vector3 position = Vector3.Lerp(stepFrom, stepTo, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 1f, t)));
        position.y = Mathf.Lerp(stepFrom.y, stepTo.y, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.7f, t)));

        SettleOnPath();
        Place(position + attachOffset);

        if (progress < 1f)
            return;

        if (goingDown)
        {
            phase = Phase.Rungs;
            hurt = false;
            height = ladder.Top.y;
            PlayState(ClimbState, 0f);
        }
        else
        {
            StandUp(ladder.Facing2D);
        }
    }

    // ---------- STEP OFF ----------

    void BeginStepOff()
    {
        phase = Phase.StepOff;
        progress = 0f;
        stepFrom = transform.position;
        stepTo = OnFloor(ladder.BottomStandPosition);

        // Walking speed, so it joins the walk that follows when the stick is still held.
        Vector3 step = stepTo - stepFrom;
        step.y = 0f;
        duration = Mathf.Max(0.08f, step.magnitude / Mathf.Max(0.1f, motor.moveSpeed));

        if (animator != null)
        {
            animator.SetBool(IsClimbingParam, false);
            animator.SetBool(IsMovingParam, true);
        }
    }

    void UpdateStepOff()
    {
        progress = Mathf.Min(1f, progress + Time.deltaTime / duration);
        Place(Vector3.Lerp(stepFrom, stepTo, progress));

        // Turns around in 45 degree steps, by the open side of the sprite.
        Vector2 facing = ladder.Facing2D;
        float side = facing.x > 0f ? -1f : 1f;
        float angle = Mathf.Round(progress * 4f) * 45f * side;
        Vector2 turned = Quaternion.Euler(0f, 0f, angle) * facing;
        motor.LockFacing(turned);
        ShowFacing(turned);

        if (progress >= 1f)
            StandUp(-facing);
    }

    // ---------- END ----------

    void StandUp(Vector2 facing)
    {
        LetGo();
        regrabTimer = 0f;
        motor.SetFacing(facing);
        ShowFacing(facing);
    }

    /// <summary>Gives the body back to the motor wherever it is.</summary>
    void LetGo()
    {
        if (phase == Phase.None)
            return;

        phase = Phase.None;
        ladder = null;
        attachOffset = Vector3.zero;
        regrabTimer = regrabDelay;

        jump?.ForceExitAirState();
        motor.UnlockFacing();
        motor.HoldBody(false);

        if (animator != null)
        {
            animator.SetBool(IsClimbingParam, false);
            animator.SetFloat(ClimbSpeedParam, 0f);
        }
    }

    /// <summary>Died, or was moved by a respawn or a teleport, which must not be undone.</summary>
    bool WasInterrupted()
    {
        return (health != null && health.currentHealth <= 0)
            || (transform.position - placed).sqrMagnitude > TeleportDistance * TeleportDistance;
    }

    bool JumpOffPressed()
    {
        if (jumpOffAction == null || jumpOffAction.action == null)
            return InteractInput.WasPressedThisFrame(null);

        // Read this character's own copy: the shared asset is switched off while the
        // party member that uses it is dormant.
        InputAction own = playerInput != null ? playerInput.actions.FindAction(jumpOffAction.action.id) : null;
        return (own ?? jumpOffAction.action).WasPressedThisFrame();
    }

    // ---------- BODY ----------

    void Place(Vector3 position)
    {
        transform.position = position;
        placed = position;
        // The controller keeps its own position. Without this it would jump back on its next Move.
        Physics.SyncTransforms();
    }

    /// <summary>Position of the player root when standing on the floor under a point.</summary>
    Vector3 OnFloor(Vector3 point)
    {
        const float Above = 0.6f;
        const float Below = 1.2f;

        float floor = float.NegativeInfinity;
        var hits = Physics.RaycastAll(point + Vector3.up * Above, Vector3.down, Above + Below, ~0,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].point.y > floor && !hits[i].transform.IsChildOf(transform))
                floor = hits[i].point.y;
        }

        if (float.IsNegativeInfinity(floor))
            return point;

        // The controller rests its skin on the floor, and the root is not at its base.
        CharacterController body = motor.GetCharacterController();
        float scale = transform.lossyScale.y;
        point.y = floor + body.skinWidth - (body.center.y - body.height * 0.5f) * scale;
        return point;
    }

    // ---------- ANIMATOR ----------

    void ShowFacing(Vector2 facing)
    {
        if (animator == null)
            return;

        animator.SetFloat(MoveXParam, facing.x);
        animator.SetFloat(MoveYParam, facing.y);
    }

    bool PlayState(int state, float normalizedTime)
    {
        if (animator == null || !animator.HasState(0, state))
            return false;

        animator.Play(state, 0, normalizedTime);
        animator.Update(0f);
        return true;
    }
}
