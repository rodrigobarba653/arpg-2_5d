using UnityEngine;

/// <summary>
/// AND gate: WorldState flag matches + shared inventory has/misses an item.
/// Used by TheDrifter Gear: FirstTalk done AND glove owned.
/// </summary>
[System.Serializable]
public class FlagAndHasItemCondition : EventCondition
{
    public string flagId = "";
    public bool requireFlagTrue = true;

    public ItemDefinition item;

    [Min(1)]
    public int quantity = 1;

    public bool requireItemPresent = true;

    public override string DisplayName
    {
        get
        {
            string flag = string.IsNullOrEmpty(flagId) ? "?" : flagId;
            string flagPart = requireFlagTrue ? $"Flag '{flag}'" : $"!Flag '{flag}'";
            string itemName = item != null ? item.displayName : "?";
            string itemPart = requireItemPresent
                ? $"Has '{itemName}'"
                : $"Missing '{itemName}'";
            return $"{flagPart} AND {itemPart}";
        }
    }

    public override bool Evaluate()
    {
        bool flag = WorldState.GetFlag(flagId);
        bool flagOk = requireFlagTrue ? flag : !flag;
        if (!flagOk)
            return false;

        if (item == null)
            return false;

        var inventory = Object.FindFirstObjectByType<PlayerInventory>();
        bool has = inventory != null && inventory.HasItem(item, Mathf.Max(1, quantity));
        return requireItemPresent ? has : !has;
    }
}
