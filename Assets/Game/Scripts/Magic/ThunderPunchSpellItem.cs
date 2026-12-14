using UnityEngine;

/// <summary>
/// Spell-wheel entry for Jyn's Thunder Punch. Casting runs
/// <see cref="ThunderPunch.TryPlay"/> on the caster (no projectile prefab).
/// Mana is charged by <see cref="PlayerMagic"/> via <see cref="SpellItem.manaCost"/>;
/// punch cooldown / armor / anim live on the <see cref="ThunderPunch"/> component.
/// </summary>
[CreateAssetMenu(fileName = "ThunderPunchSpell", menuName = "ARPG/Items/Spell (Thunder Punch)")]
public class ThunderPunchSpellItem : SpellItem
{
    public override string GetExtraCastBlockReason(PlayerHealth caster)
    {
        if (caster == null)
            return "no caster";

        var punch = caster.GetComponent<ThunderPunch>();
        if (punch == null)
            return "missing ThunderPunch";

        return punch.GetPlayBlockReason();
    }

    public override bool Cast(PlayerHealth caster)
    {
        if (caster == null)
            return false;

        var punch = caster.GetComponent<ThunderPunch>();
        if (punch == null)
        {
            Debug.LogWarning("[ThunderPunchSpellItem] Caster has no ThunderPunch component.", caster);
            return false;
        }

        // PlayerMagic spends this asset's manaCost after a successful Cast.
        return punch.TryPlay(spendMana: false);
    }
}
