using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// What an enemy type leaves on the floor when it dies. Entries are rolled from top to bottom
/// and stop at <see cref="maxKinds"/>, so put the rare ones first.
/// </summary>
[CreateAssetMenu(fileName = "Loot_Enemy", menuName = "ARPG/Enemies/Loot Table")]
public class EnemyLootTable : ScriptableObject
{
    const float ReachableRadius = 4f;
    const float MinScatter = 0.5f;
    const float MaxScatter = 1.3f;
    const float HopVariation = 0.2f;

    [System.Serializable]
    public class Entry
    {
        [Tooltip("Prefab of one piece: a health orb, a varium crystal, an item...")]
        public PickupDropMotion pickup;

        [Range(0f, 1f)]
        [Tooltip("0 = never, 1 = always.")]
        public float chance = 0.5f;

        [Tooltip("Fewest pieces when it drops.")]
        [Min(1)] public int min = 1;

        [Tooltip("Most pieces when it drops (inclusive).")]
        [Min(1)] public int max = 1;
    }

    [Tooltip("Most entries one enemy can drop at once.")]
    [Min(1)] public int maxKinds = 2;

    public List<Entry> entries = new List<Entry>();

    [Header("Help A Wounded Player")]
    [Tooltip("At or below this fraction of health, health drops get the bonuses below. 0 = no help.")]
    [Range(0f, 1f)] public float woundedHealth = 0.3f;

    [Tooltip("Added to the chance of health drops.")]
    [Range(0f, 1f)] public float woundedChanceBonus = 0.35f;

    [Tooltip("Extra health pieces when they drop.")]
    [Min(0)] public int woundedExtraPieces = 2;

    public void Drop(Vector3 origin)
    {
        // Pieces never land inside a wall or off the walkable floor.
        bool walkable = NavMesh.SamplePosition(origin, out NavMeshHit ground, ReachableRadius, NavMesh.AllAreas);
        Vector3 center = walkable ? ground.position : origin;

        bool wounded = IsPlayerWounded();
        int kinds = 0;
        for (int i = 0; i < entries.Count && kinds < maxKinds; i++)
        {
            Entry entry = entries[i];
            if (entry == null || entry.pickup == null)
                continue;

            bool help = wounded && RestoresHealth(entry.pickup);
            float chance = entry.chance + (help ? woundedChanceBonus : 0f);
            if (chance < 1f && Random.value >= chance)
                continue;

            kinds++;
            int pieces = Random.Range(entry.min, Mathf.Max(entry.min, entry.max) + 1);
            if (help)
                pieces += woundedExtraPieces;
            for (int piece = 0; piece < pieces; piece++)
                Spawn(entry.pickup, origin, center, walkable);
        }
    }

    bool IsPlayerWounded()
    {
        PlayerHealth player = Party.Active;
        return player != null && player.currentHealth <= player.maxHealth * woundedHealth;
    }

    static bool RestoresHealth(PickupDropMotion pickup)
    {
        return pickup.TryGetComponent(out ResourcePickup resource)
            && resource.resource == ResourcePickup.Resource.Health;
    }

    static void Spawn(PickupDropMotion prefab, Vector3 origin, Vector3 center, bool walkable)
    {
        float angle = Random.value * Mathf.PI * 2f;
        Vector3 landing = center +
            new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(MinScatter, MaxScatter);

        if (walkable)
        {
            if (NavMesh.Raycast(center, landing, out NavMeshHit wall, NavMesh.AllAreas))
                landing = wall.position;
            else if (NavMesh.SamplePosition(landing, out NavMeshHit floor, MaxScatter, NavMesh.AllAreas))
                landing = floor.position;
        }

        PickupDropMotion piece = Instantiate(prefab, origin, Quaternion.identity);
        piece.hopHeight *= Random.Range(1f - HopVariation, 1f + HopVariation);
        piece.Drop(landing, origin);
    }
}
