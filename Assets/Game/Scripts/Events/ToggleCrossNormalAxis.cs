/// <summary>
/// Plane normal for <see cref="EventStartMode.ToggleCross"/> direction detection.
/// Crossing toward +normal runs ON actions (unless inverted on the runner).
/// </summary>
public enum ToggleCrossNormalAxis
{
    /// <summary>Thinnest BoxCollider local axis; falls back to local Z.</summary>
    AutoThin = 0,
    LocalX = 1,
    LocalY = 2,
    LocalZ = 3,
}
