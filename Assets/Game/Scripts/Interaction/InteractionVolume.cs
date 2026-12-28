using UnityEngine;

/// <summary>Space around the interaction point where the player can interact.</summary>
public enum InteractionShape
{
    /// <summary>Radius on the ground plus a limited height, centered on the point.</summary>
    Cylinder = 0,

    /// <summary>Radius in every direction, height included.</summary>
    Sphere = 1,
}

/// <summary>
/// Shared by every <see cref="IInteractable"/>: the detector and the gizmos use the same
/// shapes, so what is drawn is what works in the game.
/// </summary>
public static class InteractionVolume
{
    /// <summary>
    /// Total height. Reaches 2.5 m above and below the point: enough for switches and
    /// monitors hung on a wall, without touching the floors above or below.
    /// </summary>
    public const float DefaultHeight = 5f;

    /// <summary>
    /// Distance to compare with the discovery / interaction radius.
    /// Infinite when the player is above or below the cylinder.
    /// </summary>
    public static float Distance(IInteractable target, Vector3 player)
    {
        Vector3 offset = player - target.InteractionPosition;

        if (target.Shape == InteractionShape.Sphere)
            return offset.magnitude;

        if (Mathf.Abs(offset.y) > target.InteractionHeight * 0.5f)
            return float.PositiveInfinity;

        offset.y = 0f;
        return offset.magnitude;
    }

    public static void DrawGizmo(IInteractable target, float radius)
    {
        Vector3 center = target.InteractionPosition;

        if (target.Shape == InteractionShape.Sphere)
        {
            Gizmos.DrawWireSphere(center, radius);
            return;
        }

        const int Segments = 32;
        const int SegmentsPerSide = 8;
        Vector3 half = Vector3.up * (target.InteractionHeight * 0.5f);
        Vector3 from = center + Vector3.forward * radius;

        for (int i = 1; i <= Segments; i++)
        {
            float angle = i * Mathf.PI * 2f / Segments;
            Vector3 to = center + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
            Gizmos.DrawLine(from + half, to + half);
            Gizmos.DrawLine(from - half, to - half);
            if (i % SegmentsPerSide == 0)
                Gizmos.DrawLine(to + half, to - half);
            from = to;
        }
    }
}
