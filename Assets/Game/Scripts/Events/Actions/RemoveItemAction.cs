using System.Collections;
using UnityEngine;

/// <summary>
/// Removes an item from the shared party inventory and/or unequips it from an
/// explicit party member (Ax / Jyn). Toggle either or both.
/// </summary>
[System.Serializable]
public class RemoveItemAction : EventAction
{
    [Tooltip("Item to remove and/or unequip.")]
    public ItemDefinition item;

    [Tooltip("How many to remove from the shared inventory. Ignored when Remove From Inventory is off.")]
    [Min(1)]
    public int quantity = 1;

    [Tooltip("Remove from the shared party inventory.")]
    public bool removeFromInventory = true;

    [Tooltip("Unequip from the chosen character if that item is currently equipped.")]
    public bool unequipIfEquipped = true;

    [Tooltip("Which party member to unequip. Only used when Unequip If Equipped is on.")]
    public EventPartyCharacter unequipOnCharacter = EventPartyCharacter.Jyn;

    public override string DisplayName
    {
        get
        {
            string what = item != null ? item.displayName : "?";
            if (removeFromInventory && unequipIfEquipped)
            {
                return $"Remove+Unequip '{what}' ({EventPartyCharacterUtil.ToCharacterId(unequipOnCharacter)})";
            }

            if (removeFromInventory)
                return $"Remove Inventory '{what}' ×{Mathf.Max(1, quantity)}";

            if (unequipIfEquipped)
            {
                return $"Unequip '{what}' → {EventPartyCharacterUtil.ToCharacterId(unequipOnCharacter)}";
            }

            return "Remove Item (nothing selected)";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        if (item == null)
        {
            ctx?.RequestStop("Remove Item has no Item");
            yield break;
        }

        if (!removeFromInventory && !unequipIfEquipped)
        {
            ctx?.RequestStop("Remove Item: enable Remove From Inventory and/or Unequip");
            yield break;
        }

        if (unequipIfEquipped)
        {
            var equipment = EventPartyCharacterUtil.FindEquipment(unequipOnCharacter, out string failure);
            if (equipment == null)
            {
                ctx?.RequestStop(failure);
                yield break;
            }

            UnequipMatching(equipment, item);
            ctx?.Log(
                $"Unequip check for '{item.displayName}' on " +
                $"{EventPartyCharacterUtil.ToCharacterId(unequipOnCharacter)}.");
        }

        if (removeFromInventory)
        {
            var inventory = Object.FindFirstObjectByType<PlayerInventory>();
            if (inventory == null)
            {
                ctx?.RequestStop("no PlayerInventory in scene");
                yield break;
            }

            int qty = Mathf.Max(1, quantity);
            if (!inventory.Remove(item, qty))
            {
                ctx?.RequestStop(
                    $"Remove Item failed — inventory does not have '{item.displayName}' ×{qty}");
                yield break;
            }

            ctx?.Log($"Removed '{item.displayName}' ×{qty} from inventory.");
        }

        yield break;
    }

    static void UnequipMatching(PlayerEquipment equipment, ItemDefinition item)
    {
        if (equipment == null || item == null)
            return;

        if (item is WeaponItem weapon)
        {
            if (equipment.CurrentWeapon == weapon)
                equipment.Unequip();
            return;
        }

        if (item is WeaponPart part)
        {
            for (int i = 0; i < 3; i++)
            {
                if (equipment.GetSlotPart(i) == part)
                    equipment.UnequipSlot(i);
            }
        }
    }
}
