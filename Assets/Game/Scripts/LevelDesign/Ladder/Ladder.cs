using UnityEngine;

public enum ClimberLook
{
    North,
    NorthEast,
    NorthWest
}

public enum ClimbFacingDir
{
    Up,
    UpRight,
    Right,
    DownRight,
    Down,
    DownLeft,
    Left,
    UpLeft
}

/// <summary>
/// Marker for a climbable ladder. Holds the top/bottom anchor points and the
/// horizontal direction the player should be pushed when exiting at the top.
///
/// Place a trigger collider on the SAME GameObject (or assign one manually
/// to ladderTrigger). The trigger is what the player overlaps to be allowed
/// to climb — the player still has to press Up to actually start climbing.
/// </summary>
[RequireComponent(typeof(Collider))]
public class Ladder : MonoBehaviour
{
    [Header("Points")]
    [Tooltip("Top of the RUNG COLUMN only. Used to mount from the ledge onto the " +
             "ladder and as the climb ceiling. Keep this below the platform floor. " +
             "Top dismount stand position is Platform Point — not this.")]
    public Transform topPoint;

    [Tooltip("Optional bottom point. When the player descends past this Y AND is " +
             "grounded, they exit cleanly.")]
    public Transform bottomPoint;

    [Tooltip("Where the player STANDS after climbing off at the top. Separate from " +
             "Top Point on purpose: Top Point = rungs, Platform Point = ledge exit.")]
    public Transform platformPoint;

    [Tooltip("Where the player stands after climbing all the way down. Used when Place At Bottom Stand is on.")]
    public Transform bottomStand;

    [Header("Exit (Top)")]
    [Tooltip("Direction (its forward axis) that the player is pushed when exiting at the top. " +
             "If null, falls back to this Ladder's transform.forward.")]
    public Transform topExitDirection;

    [Tooltip("Vertical lift applied when exiting at the top, to clear the ledge.")]
    public float topExitLift = 0.35f;

    [Tooltip("Horizontal distance the player is pushed onto the floor above.")]
    public float topExitForward = 0.5f;

    [Tooltip("Extra offset added to the top dismount after Platform Point / look swing. " +
             "Useful for fine-tuning without moving the markers.")]
    public Vector3 topDismountOffset;

    [Header("Exit (Bottom)")]
    [Tooltip("If on, the player is placed at Bottom Stand (plus offset / look swing) when leaving the bottom.")]
    public bool placeAtBottomStand = true;

    [Tooltip("Extra offset added to the bottom dismount after Bottom Stand / look swing.")]
    public Vector3 bottomDismountOffset;

    [Header("Remount Cooldown")]
    [Tooltip("Seconds before this ladder can be grabbed again after a dismount. " +
             "Negative = use the player's Ignore Duration.")]
    public float remountCooldown = -1f;

    [Header("Trigger")]
    [Tooltip("Trigger collider that detects the player. Defaults to a Collider on this object.")]
    public Collider ladderTrigger;

    [Header("Climber Look")]
    [Tooltip("Which climb sprite plays. North is the front view, North East and North West are the side views.")]
    public ClimberLook climberLook = ClimberLook.North;

    [HideInInspector] public bool climberLookSet;
    [HideInInspector] public ClimbFacingDir climbFacing = ClimbFacingDir.Up;

    public Vector2 GetClimbFacing2D()
    {
        EnsureClimberLook();
        switch (climberLook)
        {
            case ClimberLook.NorthEast: return new Vector2(1f, 1f);
            case ClimberLook.NorthWest: return new Vector2(-1f, 1f);
            default:                    return new Vector2(0f, 1f);
        }
    }

    void EnsureClimberLook()
    {
        if (climberLookSet)
            return;

        switch (climbFacing)
        {
            case ClimbFacingDir.UpRight:
            case ClimbFacingDir.Right:
            case ClimbFacingDir.DownRight:
                climberLook = ClimberLook.NorthEast;
                break;
            case ClimbFacingDir.UpLeft:
            case ClimbFacingDir.Left:
            case ClimbFacingDir.DownLeft:
                climberLook = ClimberLook.NorthWest;
                break;
            default:
                climberLook = ClimberLook.North;
                break;
        }

        climberLookSet = true;
    }

    public Vector3 GetTopExitDir()
    {
        Vector3 d = (topExitDirection != null ? topExitDirection.forward : transform.forward);
        d.y = 0f;

        if (d.sqrMagnitude < 0.0001f)
            d = transform.forward;

        return d.normalized;
    }

    /// <summary>World Y of the rung column top (Top Point).</summary>
    public float GetRungTopY()
    {
        if (topPoint != null)
            return topPoint.position.y;
        if (platformPoint != null)
            return platformPoint.position.y;
        return transform.position.y;
    }

    /// <summary>
    /// Y where climbing UP leaves the rung column and plays the top dismount
    /// toward Platform Point. Still measured from Top Point — Platform Point is
    /// the stand target, not the climb trigger (it usually sits above the floor).
    /// </summary>
    public float GetTopExitTriggerY(float threshold)
    {
        return GetRungTopY() - Mathf.Max(0f, threshold);
    }

    /// <summary>True when feet are on/above the ledge stand (Platform Point).</summary>
    public bool IsOnPlatformLedge(Vector3 feet, float slack = 0.35f)
    {
        if (platformPoint != null)
            return feet.y >= platformPoint.position.y - slack;
        return feet.y >= GetTopExitTriggerY(0.15f);
    }

    /// <summary>
    /// Stand position after a top dismount. Always prefers Platform Point.
    /// Top Point is only used as the swing anchor for facing offset.
    /// </summary>
    public Vector3 GetTopDismount()
    {
        Vector3 point;
        if (platformPoint != null && topPoint != null)
            point = SwingDismount(topPoint.position, platformPoint.position);
        else if (platformPoint != null)
            point = platformPoint.position;
        else if (topPoint == null)
            point = transform.position;
        else
            point = topPoint.position + SwingDirection(GetTopExitDir()) * topExitForward
                    + Vector3.up * topExitLift;

        return point + transform.TransformVector(topDismountOffset);
    }

    public Vector3 GetBottomDismount()
    {
        Vector3 point;
        if (bottomStand != null && bottomPoint != null)
            point = SwingDismount(bottomPoint.position, bottomStand.position, true);
        else if (bottomStand != null)
            point = bottomStand.position;
        else
        {
            Vector3 anchor = bottomPoint != null ? bottomPoint.position : transform.position;
            point = anchor - SwingDirection(GetTopExitDir()) * 0.45f;
        }

        return point + transform.TransformVector(bottomDismountOffset);
    }

    public float GetRemountCooldown(float playerDefault)
    {
        return remountCooldown >= 0f ? remountCooldown : playerDefault;
    }

    Vector3 SwingDismount(Vector3 anchor, Vector3 stand, bool keepOutwardReach = false)
    {
        float yaw = LookYaw();
        if (Mathf.Abs(yaw) < 0.01f)
            return stand;

        Vector3 flat = new Vector3(stand.x - anchor.x, 0f, stand.z - anchor.z);
        float reach = flat.magnitude;
        flat = Quaternion.AngleAxis(yaw, Vector3.up) * flat;

        // A plain 45° turn shortens the step toward the ladder, so the
        // bottom landing still sits on the south pad. Stretch it so the
        // south reach stays and the side step is just as long.
        if (keepOutwardReach && reach > 0.01f)
        {
            float along = Mathf.Cos(Mathf.Abs(yaw) * Mathf.Deg2Rad);
            if (along > 0.01f)
                flat = flat.normalized * (reach / along);
        }

        return new Vector3(anchor.x + flat.x, stand.y, anchor.z + flat.z);
    }

    Vector3 SwingDirection(Vector3 direction)
    {
        float yaw = LookYaw();
        if (Mathf.Abs(yaw) < 0.01f)
            return direction;
        return Quaternion.AngleAxis(yaw, Vector3.up) * direction;
    }

    float LookYaw()
    {
        EnsureClimberLook();
        switch (climberLook)
        {
            case ClimberLook.NorthEast: return 45f;
            case ClimberLook.NorthWest: return -45f;
            default:                    return 0f;
        }
    }

    void Awake()
    {
        EnsureClimberLook();

        if (!ladderTrigger)
            ladderTrigger = GetComponent<Collider>();

        if (ladderTrigger != null && !ladderTrigger.isTrigger)
            Debug.LogWarning($"Ladder '{name}' collider is not a trigger. Player will collide with it.", this);
    }

    void OnValidate()
    {
        EnsureClimberLook();
    }

    void OnTriggerEnter(Collider other)
    {
        var climb = other.GetComponentInParent<PlayerClimbing>();
        if (climb != null)
            climb.SetCandidateLadder(this, true);
    }

    void OnTriggerExit(Collider other)
    {
        var climb = other.GetComponentInParent<PlayerClimbing>();
        if (climb != null)
            climb.SetCandidateLadder(this, false);
    }

    void OnDrawGizmosSelected()
    {
        // Green = rung column top (mount / climb ceiling).
        // Magenta = platform stand after top dismount.
        if (topPoint != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(topPoint.position, 0.15f);
        }

        if (bottomPoint != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(bottomPoint.position, 0.15f);
        }

        if (platformPoint != null)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(GetTopDismount(), 0.15f);
            if (topPoint != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(topPoint.position, GetTopDismount());
            }
        }

        if (bottomStand != null)
        {
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(GetBottomDismount(), 0.12f);
        }
    }
}
