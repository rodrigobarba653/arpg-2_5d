/// <summary>
/// How an <see cref="EventRunner"/> auto-starts. Trigger modes use the collider
/// on the same GameObject — no separate EventSourceTrigger component.
/// </summary>
public enum EventStartMode
{
    /// <summary>Code / Kill Gate / Inspector Try Start only. No player proximity interact.</summary>
    ManualOnly = 0,
    TriggerOnEnter = 1,
    TriggerOnExit = 2,
    /// <summary>Player Interact in radius with ? / ! prompt.</summary>
    Interact = 3,
    ToggleCross = 4,
    /// <summary>
    /// Same as Interact (assignable Interaction Point + radii, press Interact) but
    /// never shows the player prompt. Use when the object should be usable silently.
    /// </summary>
    InteractSilent = 5,
}
