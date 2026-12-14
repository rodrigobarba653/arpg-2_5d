using UnityEngine;

/// <summary>
/// Marks enemy traits for status damage (robots vs electricity, etc.).
/// Add to Flying/Crawler robots now; expand to more kinds later.
/// </summary>
[DisallowMultipleComponent]
public class EnemyAffinity : MonoBehaviour
{
    [Tooltip("Robot enemies take extra electricity damage and longer electrocute stun.")]
    public bool isRobot = true;

    [Tooltip("Extra damage from electricity as a fraction (0.15 = +15%).")]
    [Range(0f, 2f)]
    public float electricityExtraDamage = 0.15f;

    [Tooltip("Electrocute / Thunder Punch stun length for this enemy when isRobot.")]
    [Min(0.05f)]
    public float electricityStunDuration = 2f;

    public int ModifyDamage(int amount, DamageType type)
    {
        if (amount <= 0)
            return amount;
        if (type != DamageType.Electrocute || !isRobot)
            return amount;

        return Mathf.Max(1, Mathf.RoundToInt(amount * (1f + Mathf.Max(0f, electricityExtraDamage))));
    }

    public float ResolveStunDuration(DamageType type, float defaultDuration)
    {
        if (type != DamageType.Electrocute)
            return defaultDuration;
        if (isRobot)
            return Mathf.Max(0.05f, electricityStunDuration);
        return defaultDuration;
    }
}
