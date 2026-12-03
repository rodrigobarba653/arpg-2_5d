/// <summary>
/// How a Screen (no pointer) chatbox picks its on-screen spot.
/// </summary>
public enum DialogueScreenPositionMode
{
    /// <summary>Default: top-center banner (legacy PlaceScreenTop).</summary>
    Automatic = 0,

    /// <summary>Author picks a compass edge/corner on the safe area.</summary>
    Manual = 1,
}
