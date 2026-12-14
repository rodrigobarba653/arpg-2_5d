using System.Collections;
using UnityEngine;

/// <summary>
/// Adds a <see cref="SpellItem"/> to the shared party inventory and optionally
/// equips it on a party member's magic wheel (same path as pickups / menu).
/// </summary>
[System.Serializable]
public class GrantSpellAction : EventAction
{
    [Tooltip("Spell asset to grant (SpellItem / Thunder Punch spell, etc.).")]
    public SpellItem spell;

    [Tooltip("Which party member receives auto-equip. Inventory is shared either way.")]
    public EventPartyCharacter character = EventPartyCharacter.Jyn;

    [Tooltip("After adding to inventory, equip on the chosen character if compatible.")]
    public bool autoEquip = true;

    [Tooltip("Face slot: 0=West(□/U), 1=North(△/I), 2=South(✕/O), 3=East(○/P). -1 = first empty.")]
    [Range(-1, PlayerMagic.SlotCount - 1)]
    public int equipSlot = -1;

    [Tooltip("After equipping, mark this as the HUD selected slot.")]
    public bool selectEquippedSlot = true;

    [Tooltip("Show the reward notice box after granting.")]
    public bool showNotification = true;

    [Tooltip("If set, replaces the default Obtained/Equipped notice text.")]
    public string notificationMessage = "";

    [Tooltip("Optional notice icon. Leave empty to use the spell's own icon.")]
    public Sprite notificationIcon;

    public override string DisplayName
    {
        get
        {
            string what = spell != null
                ? (string.IsNullOrEmpty(spell.displayName) ? spell.name : spell.displayName)
                : "?";
            string who = EventPartyCharacterUtil.ToCharacterId(character);
            if (autoEquip)
            {
                string slot = equipSlot < 0 ? "auto slot" : $"slot {equipSlot + 1}";
                return $"Grant Spell '{what}' + equip → {who} ({slot})";
            }

            return $"Grant Spell '{what}'";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        if (spell == null)
        {
            ctx?.RequestStop("Grant Spell has no Spell");
            yield break;
        }

        var inventory = Object.FindFirstObjectByType<PlayerInventory>();
        if (inventory == null)
        {
            var players = PlayerHealth.All;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] == null) continue;
                inventory = players[i].GetComponent<PlayerInventory>();
                if (inventory != null) break;
            }
        }

        if (inventory == null)
        {
            ctx?.RequestStop("Grant Spell: no PlayerInventory in scene");
            yield break;
        }

        bool alreadyHad = inventory.HasItem(spell);
        if (!alreadyHad)
            inventory.Add(spell, 1);

        if (!inventory.HasItem(spell))
        {
            ctx?.RequestStop($"Grant Spell failed to add '{spell.displayName}'");
            yield break;
        }

        bool equipped = false;
        int equippedSlot = -1;
        string equipNote = null;
        if (autoEquip)
        {
            var magic = EventPartyCharacterUtil.FindMagic(character, out string failure);
            if (magic == null)
            {
                ctx?.RequestStop(failure);
                yield break;
            }

            if (!magic.IsCompatible(spell))
            {
                ctx?.RequestStop(
                    $"Grant Spell '{spell.displayName}' is not compatible with " +
                    EventPartyCharacterUtil.ToCharacterId(character));
                yield break;
            }

            if (equipSlot < 0)
            {
                magic.TryAutoEquip(spell);
                equippedSlot = FindEquippedSlot(magic, spell);
                equipped = equippedSlot >= 0;
                if (!equipped)
                    equipNote = "no free magic slot (already full or already equipped)";
            }
            else
            {
                equipped = magic.Equip(spell, equipSlot);
                if (equipped)
                    equippedSlot = equipSlot;
                else
                    equipNote = $"could not equip into slot {equipSlot + 1}";
            }

            if (equipped && selectEquippedSlot && equippedSlot >= 0)
                magic.SetSelectedSlot(equippedSlot);

            if (!equipped && !string.IsNullOrEmpty(equipNote))
                ctx?.Log($"Grant Spell: added but not equipped — {equipNote}");
        }

        string who = EventPartyCharacterUtil.ToCharacterId(character);
        string label = string.IsNullOrEmpty(spell.displayName) ? spell.name : spell.displayName;
        ctx?.Log(
            alreadyHad
                ? $"Spell '{label}' already in inventory" + (equipped ? $", equipped on {who}." : ".")
                : $"Granted spell '{label}'" + (equipped ? $", equipped on {who}." : "."));

        if (showNotification)
        {
            Sprite icon = notificationIcon != null
                ? notificationIcon
                : (spell.icon != null ? spell.icon : NotificationIconResolver.ForItem(spell));

            string line = !string.IsNullOrEmpty(notificationMessage)
                ? notificationMessage
                : equipped
                    ? $"{label} is now equipped"
                    : alreadyHad
                        ? $"Already have \"{label}\""
                        : $"Obtained \"{label}\"";

            RewardNoticePanel.Enqueue(line, icon);
            yield return RewardNoticePanel.WaitUntilIdle();
        }
    }

    public override void Cancel(EventContext ctx)
    {
        RewardNoticePanel.CancelAll();
    }

    static int FindEquippedSlot(PlayerMagic magic, SpellItem spell)
    {
        if (magic == null || spell == null) return -1;
        for (int i = 0; i < PlayerMagic.SlotCount; i++)
        {
            if (magic.GetEquipped(i) == spell)
                return i;
        }

        return -1;
    }
}
