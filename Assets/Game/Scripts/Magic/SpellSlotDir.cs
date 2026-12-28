/// <summary>
/// Face-button / keyboard spell equip slots.
/// Gamepad: hold R2 + face button. Keyboard: U / I / O / P.
/// </summary>
public enum SpellSlotDir
{
    /// <summary>Square (□) / keyboard U.</summary>
    West = 0,
    /// <summary>Triangle (△) / keyboard I.</summary>
    North = 1,
    /// <summary>Cross (✕) / keyboard O.</summary>
    South = 2,
    /// <summary>Circle (○) / keyboard P.</summary>
    East = 3,
}

public static class SpellSlotDirUtil
{
    public const int Count = 4;

    public static string Label(SpellSlotDir dir) => dir switch
    {
        SpellSlotDir.West => "West (□ / U)",
        SpellSlotDir.North => "North (△ / I)",
        SpellSlotDir.South => "South (✕ / O)",
        SpellSlotDir.East => "East (○ / P)",
        _ => dir.ToString(),
    };

    public static int ToIndex(SpellSlotDir dir) => (int)dir;

    public static SpellSlotDir FromIndex(int index)
    {
        if (index < 0 || index >= Count) return SpellSlotDir.West;
        return (SpellSlotDir)index;
    }
}
