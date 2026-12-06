/// <summary>
/// Flavor of damage applied to the player. Normal uses the usual Hit anim.
/// Electrocute / Burn replace Hit with a reusable status (pose + VFX + lock).
/// Shared by hazards and enemies.
/// </summary>
public enum DamageType
{
    Normal = 0,
    Electrocute = 1,
    Burn = 2
}
