using UnityEngine;

/// <summary>
/// OR gate for pre-Gear talk: FirstTalk not done OR item not owned.
/// Keeps NoGear available until the player both finished intro and has the glove.
/// </summary>
[System.Serializable]
public class FlagFalseOrMissingItemCondition : EventCondition
{
    [Tooltip("Usually the FirstTalk flag. Passes while this flag is still false.")]
    public string flagId = "";

    [Tooltip("Usually the gear item. Passes while the inventory does not have it.")]
    public ItemDefinition item;

    [Min(1)]
    public int quantity = 1;

    public override string DisplayName
    {
        get
        {
            string flag = string.IsNullOrEmpty(flagId) ? "?" : flagId;
            string itemName = item != null ? item.displayName : "?";
            return $"!Flag '{flag}' OR missing '{itemName}'";
        }
    }

    public override bool Evaluate()
    {
        if (!WorldState.GetFlag(flagId))
            return true;

        if (item == null)
            return true;

        var inventory = Object.FindFirstObjectByType<PlayerInventory>();
        bool has = inventory != null && inventory.HasItem(item, Mathf.Max(1, quantity));
        return !has;
    }
}
