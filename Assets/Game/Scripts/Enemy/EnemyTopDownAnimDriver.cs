using UnityEngine;

public class EnemyTopDownAnimDriver : MonoBehaviour
{
    [Header("Refs")]
    public Animator animator;
    public EnemyMotor motor;
    public EnemyAI ai;

    [Header("Tuning")]
    public float moveDeadzone = 0.01f;

    float moveDeadzoneSqr;

    Vector3 lastMoveDir = Vector3.forward;
    bool movingLatched;
    float movingLatchUntil;

    /// <summary>Flat facing the blend tree is showing. Same vector as MoveX / MoveY.</summary>
    public Vector3 SpriteFacing { get; private set; } = Vector3.forward;

    /// <summary>
    /// Direction the sprite keeps while a weapon owns the body (wind-up, leap, hop back),
    /// however the body moves. Zero = decide from the movement.
    /// </summary>
    public Vector3 FacingOverride { get; set; }

    static readonly int IsMovingHash   = Animator.StringToHash("IsMoving");
    static readonly int IsInCombatHash = Animator.StringToHash("IsInCombat");
    static readonly int MoveXHash      = Animator.StringToHash("MoveX");
    static readonly int MoveYHash      = Animator.StringToHash("MoveY");

    bool hasIsMoving;
    bool hasIsInCombat;
    bool hasMoveX;
    bool hasMoveY;

    void Awake()
    {
        if (!animator)
            animator = GetComponent<Animator>();

        if (!motor)
            motor = GetComponentInParent<EnemyMotor>();

        if (!ai)
            ai = GetComponentInParent<EnemyAI>();

        moveDeadzoneSqr = moveDeadzone * moveDeadzone;

        if (animator != null)
            CacheParameterPresence();
    }

    void CacheParameterPresence()
    {
        hasIsMoving = false;
        hasIsInCombat = false;
        hasMoveX = false;
        hasMoveY = false;

        var parms = animator.parameters;
        for (int i = 0; i < parms.Length; i++)
        {
            int h = parms[i].nameHash;
            if (h == IsMovingHash)   hasIsMoving = true;
            if (h == IsInCombatHash) hasIsInCombat = true;
            if (h == MoveXHash)      hasMoveX = true;
            if (h == MoveYHash)      hasMoveY = true;
        }

    }

    void Update()
    {
        if (HitStopperManager.Frozen)
            return;

        if (!animator || !motor)
            return;

        bool defending = ai != null && ai.isDefending;
        float speed = defending ? 0f : motor.GetSpeed();
        bool intent = !defending && motor.HasMoveIntent;
        bool speedMoving = speed > moveDeadzone;

        // Prefer move intent over CC velocity so micro-stops on the ring do not
        // flicker Idle. A short latch covers the frame Stop clears intent early.
        if (intent || speedMoving)
        {
            movingLatched = true;
            movingLatchUntil = Time.time + 0.08f;
        }
        else if (movingLatched && Time.time >= movingLatchUntil)
        {
            movingLatched = false;
        }

        bool isMoving = !defending && movingLatched;

        Vector3 dir = defending ? ai.DefendFacing : GetMoveDirection();

        if (dir.sqrMagnitude > 0.0001f)
            lastMoveDir = dir;

        // When moving, use velocity for instant directional response.
        // When idle, read transform.forward from the motor — for Mobile this
        // is the last facing the motor rotated to; for Fixed enemies this
        // tracks the player in real time (rotated by EnemyAI/motor.RotateToward).
        Vector3 finalDir;

        // Defend pose comes from the facing stored when the guard started.
        // BillboardToCamera still owns the sprite plane. This only sets MoveX/MoveY.
        // A strafe slides sideways, but the walk clip keeps pointing at the player.
        if (defending)
        {
            finalDir = dir.sqrMagnitude > 0.0001f ? dir : lastMoveDir;
        }
        else if (FacingOverride.sqrMagnitude > 0.0001f)
        {
            finalDir = FacingOverride;
            lastMoveDir = finalDir;
        }
        else if (motor.AnimFacesAim)
        {
            finalDir = motor.AnimAimDirection;
            lastMoveDir = finalDir;
        }
        else if (isMoving && dir.sqrMagnitude > 0.0001f)
        {
            finalDir = dir;
        }
        else
        {
            Vector3 fwd = motor.transform.forward;
            fwd.y = 0f;

            if (fwd.sqrMagnitude > 0.0001f)
                finalDir = fwd.normalized;
            else
                finalDir = lastMoveDir;
        }

        Vector2 dir2D =
            new Vector2(finalDir.x, finalDir.z).normalized;
        SpriteFacing = new Vector3(dir2D.x, 0f, dir2D.y);

        if (hasIsMoving)   animator.SetBool(IsMovingHash, isMoving);
        if (hasIsInCombat) animator.SetBool(IsInCombatHash, ai != null && ai.isInCombat);
        if (hasMoveX)      animator.SetFloat(MoveXHash, dir2D.x);
        if (hasMoveY)      animator.SetFloat(MoveYHash, dir2D.y);
    }

    Vector3 GetMoveDirection()
    {
        if (motor.HasMoveIntent)
            return motor.MoveIntent;

        if (!motor.controller)
            return Vector3.zero;

        Vector3 v = motor.controller.velocity;
        v.y = 0f;

        if (v.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        return v.normalized;
    }
}