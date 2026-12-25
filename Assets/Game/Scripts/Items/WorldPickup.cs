using UnityEngine;

/// <summary>Something lying in the world that a player can collect.</summary>
public abstract class WorldPickup : MonoBehaviour
{
    public abstract void Collect(PlayerInventory collector);
}
