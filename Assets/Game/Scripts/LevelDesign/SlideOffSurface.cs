using UnityEngine;

/// <summary>
/// Put it on the collider of a rail or a thin fence that nobody should stand on. The player
/// slides down to the side of the rail that is nearest. Read by <see cref="PlayerMotor"/>.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class SlideOffSurface : MonoBehaviour
{
    [Tooltip("Horizontal speed of the push, in world units per second.")]
    [Min(0.5f)] public float slideSpeed = 5f;

    [Tooltip("A side with no floor within this height is avoided: some rails stand against the outside of the level.")]
    [Min(1f)] public float maxDrop = 12f;

    [Tooltip("Optional. Always push to the side of this object, for example the platform of a rail at the edge of the level.")]
    public Transform landOn;

    // Far enough from the rail for the whole body to fall clear of it.
    const float LandingDistance = 1.2f;

    /// <summary>
    /// Horizontal world direction of the push: the side of the rail where the body is, unless
    /// the other one is a better place to land. Floor below counts more than a free way.
    /// </summary>
    public Vector3 NearestSide(Vector3 bodyCenter)
    {
        ThinAxis(out Vector3 middle, out Vector3 across);
        if (landOn != null)
            return Vector3.Dot(landOn.position - middle, across) >= 0f ? across : -across;

        Vector3 side = Vector3.Dot(bodyCenter - middle, across) >= 0f ? across : -across;
        return Score(-side) > Score(side) ? -side : side;
    }

    int Score(Vector3 side)
    {
        bool blocked = Physics.Raycast(
            Above(), side, LandingDistance, LandingMask, QueryTriggerInteraction.Ignore);
        return (HasFloor(Above(), side) ? 2 : 0) + (blocked ? 0 : 1);
    }

    /// <summary>The body may be sent this way when the first side is blocked.</summary>
    public bool CanRetry(Vector3 from, Vector3 side)
    {
        return landOn == null && HasFloor(from, side);
    }

    bool HasFloor(Vector3 from, Vector3 side)
    {
        return Physics.Raycast(
            from + side * LandingDistance, Vector3.down, maxDrop, LandingMask, QueryTriggerInteraction.Ignore);
    }

    Vector3 Above()
    {
        Bounds bounds = GetComponent<Collider>().bounds;
        return new Vector3(bounds.center.x, bounds.max.y + 0.5f, bounds.center.z);
    }

    static int LandingMask => ~LayerMask.GetMask("Player", "Player2", "Enemy", "Ignore Raycast");

    void ThinAxis(out Vector3 middle, out Vector3 across)
    {
        var col = GetComponent<Collider>();
        middle = col.bounds.center;

        if (!(col is BoxCollider box))
        {
            Vector3 size = col.bounds.size;
            across = size.x <= size.z ? Vector3.right : Vector3.forward;
            return;
        }

        middle = transform.TransformPoint(box.center);
        across = Vector3.right;
        float thinnest = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            Vector3 local = Vector3.zero;
            local[i] = 1f;
            Vector3 world = transform.TransformDirection(local);
            // The vertical axis is the height of the rail, not its thickness.
            if (Mathf.Abs(world.y) > 0.7f)
                continue;

            float thickness = Mathf.Abs(box.size[i] * transform.lossyScale[i]);
            if (thickness >= thinnest)
                continue;

            thinnest = thickness;
            world.y = 0f;
            across = world.normalized;
        }
    }
}
