using UnityEngine;

/// <summary>
/// True when the shared party inventory has (or does not have) the item.
/// Prefer this over a hand-written flag when the chest already granted the item.
/// </summary>
[System.Serializable]
public class HasItemCondition : EventCondition
{
    public ItemDefinition item;

    [Min(1)]
    public int quantity = 1;

    [Tooltip("On = must have the item. Off = must NOT have the item.")]
    public bool requirePresent = true;

    public override string DisplayName
    {
        get
        {
            string name = item != null ? item.displayName : "?";
            int qty = Mathf.Max(1, quantity);
            return requirePresent
                ? $"Has Item '{name}' ×{qty}"
                : $"Missing Item '{name}' ×{qty}";
        }
    }

    public override bool Evaluate()
    {
        if (item == null)
            return false;

        var inventory = Object.FindFirstObjectByType<PlayerInventory>();
        if (inventory == null)
            return !requirePresent;

        bool has = inventory.HasItem(item, Mathf.Max(1, quantity));
        return requirePresent ? has : !has;
    }
}
