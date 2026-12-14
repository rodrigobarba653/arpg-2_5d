using System.Collections;
using UnityEngine;

/// <summary>
/// Equips a weapon or weapon part on an explicit party member (Ax / Jyn).
/// Inventory is shared; equipment is per character.
/// Shows the same reward notice box used for chest / grant items.
/// </summary>
[System.Serializable]
public class EquipItemAction : EventAction
{
    [Tooltip("Which party member receives the equipment.")]
    public EventPartyCharacter character = EventPartyCharacter.Jyn;

    [Tooltip("Weapon or Weapon Part asset to equip.")]
    public ItemDefinition item;

    [Tooltip("If the item is not in the shared inventory, add one copy before equipping.")]
    public bool addToInventoryIfMissing = true;

    [Tooltip("Show the reward notice box after a successful equip.")]
    public bool showNotification = true;

    public override string DisplayName
    {
        get
        {
            string who = EventPartyCharacterUtil.ToCharacterId(character);
            string what = item != null ? item.displayName : "?";
            return $"Equip '{what}' → {who}";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        if (item == null)
        {
            ctx?.RequestStop("Equip Item has no Item");
            yield break;
        }

        var equipment = EventPartyCharacterUtil.FindEquipment(character, out string failure);
        if (equipment == null)
        {
            ctx?.RequestStop(failure);
            yield break;
        }

        var inventory = equipment.GetComponent<PlayerInventory>();
        if (inventory == null)
            inventory = Object.FindFirstObjectByType<PlayerInventory>();

        if (addToInventoryIfMissing && inventory != null && !inventory.HasItem(item))
            inventory.Add(item, 1);

        bool ok;
        if (item is WeaponItem weapon)
        {
            ok = equipment.Equip(weapon);
        }
        else if (item is WeaponPart part)
        {
            ok = equipment.EquipPart(part);
        }
        else
        {
            ctx?.RequestStop(
                $"Equip Item '{item.displayName}' is not a Weapon or Weapon Part");
            yield break;
        }

        if (!ok)
        {
            ctx?.RequestStop(
                $"Equip '{item.displayName}' on {EventPartyCharacterUtil.ToCharacterId(character)} failed");
            yield break;
        }

        string who = EventPartyCharacterUtil.ToCharacterId(character);
        ctx?.Log($"Equipped '{item.displayName}' on {who}.");

        if (showNotification)
        {
            string label = string.IsNullOrEmpty(item.displayName) ? item.id : item.displayName;
            Sprite icon = NotificationIconResolver.ForItem(item);
            RewardNoticePanel.Enqueue($"Equipped \"{label}\" ({who})", icon);
            yield return RewardNoticePanel.WaitUntilIdle();
        }
    }

    public override void Cancel(EventContext ctx)
    {
        RewardNoticePanel.CancelAll();
    }
}
