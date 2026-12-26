using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public enum ClimberLook
{
    North,
    NorthEast,
    NorthWest
}

/// <summary>
/// A climbable ladder, described by four points: the climber moves in a straight line from
/// Bottom Point to Top Point and leaves standing exactly on one of the two stands.
/// <see cref="PlayerClimbing"/> finds the ladders by position; no triggers are involved.
/// </summary>
public class Ladder : MonoBehaviour
{
    // Used by ladders without a Platform Point.
    const float DefaultTopReach = 0.6f;
    const float DefaultTopLift = 0.3f;

    static readonly List<Ladder> active = new List<Ladder>();

    /// <summary>Every enabled ladder.</summary>
    public static IReadOnlyList<Ladder> Active => active;

    [Header("Climb line")]
    [Tooltip("Lowest position of the climber's feet. Empty = this transform.")]
    public Transform bottomPoint;

    [Tooltip("Where the climber stops climbing and steps onto the platform.")]
    public Transform topPoint;

    [Header("Where the climber ends up")]
    [Tooltip("Standing position on the platform. The height adjusts to the floor below it.")]
    [FormerlySerializedAs("platformPoint")]
    public Transform topStand;

    [Tooltip("Standing position at the foot of the ladder. The height adjusts to the floor below it.")]
    public Transform bottomStand;

    [Header("Climber Look")]
    [Tooltip("Which climb sprite plays. North is the front view, North East and North West are the side views.")]
    public ClimberLook climberLook = ClimberLook.North;

    public Vector3 Bottom => bottomPoint != null ? bottomPoint.position : transform.position;
    public Vector3 Top => topPoint != null ? topPoint.position : transform.position;

    public Vector3 TopStandPosition => topStand != null
        ? topStand.position
        : Top + Flat(transform.forward) * DefaultTopReach + Vector3.up * DefaultTopLift;

    public Vector3 BottomStandPosition => bottomStand != null ? bottomStand.position : Bottom;

    /// <summary>Horizontal direction from the climber to the ladder and the platform behind it.</summary>
    public Vector3 Inward
    {
        get
        {
            Vector3 toStand = TopStandPosition - Top;
            toStand.y = 0f;
            return toStand.sqrMagnitude > 0.01f ? toStand.normalized : Flat(transform.forward);
        }
    }

    /// <summary>Position of the feet on the climb line at a world height.</summary>
    public Vector3 PointAt(float y)
    {
        Vector3 bottom = Bottom;
        Vector3 top = Top;
        Vector3 point = Vector3.Lerp(bottom, top, Mathf.InverseLerp(bottom.y, top.y, y));
        point.y = y;
        return point;
    }

    /// <summary>Climb direction as a stick / sprite direction.</summary>
    public Vector2 Facing2D
    {
        get
        {
            switch (climberLook)
            {
                case ClimberLook.NorthEast: return new Vector2(1f, 1f).normalized;
                case ClimberLook.NorthWest: return new Vector2(-1f, 1f).normalized;
                default:                    return Vector2.up;
            }
        }
    }

    static Vector3 Flat(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
    }

    void OnEnable()
    {
        active.Add(this);
    }

    void OnDisable()
    {
        active.Remove(this);
    }

    void OnDrawGizmosSelected()
    {
        // Green = climb line. Magenta / white = where the climber ends up.
        Gizmos.color = Color.green;
        Gizmos.DrawLine(Bottom, Top);
        Gizmos.DrawWireSphere(Bottom, 0.12f);
        Gizmos.DrawWireSphere(Top, 0.12f);

        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(Top, TopStandPosition);
        Gizmos.DrawWireSphere(TopStandPosition, 0.15f);

        Gizmos.color = Color.white;
        Gizmos.DrawLine(Bottom, BottomStandPosition);
        Gizmos.DrawWireSphere(BottomStandPosition, 0.15f);
    }
}
