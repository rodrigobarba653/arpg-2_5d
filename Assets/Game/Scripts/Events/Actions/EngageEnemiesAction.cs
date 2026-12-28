using System.Collections;
using UnityEngine;

/// <summary>
/// Sends enemies after the player at any distance, for good. If the event stops enemies,
/// they start when it ends.
/// </summary>
[System.Serializable]
public class EngageEnemiesAction : EventAction
{
    public EnemyAI[] enemies;

    [Tooltip("Seconds the active player stays in combat stance, weapon drawn, from this moment. 0 = leave the player as is.")]
    [Min(0f)]
    public float playerCombatSeconds;

    public override string DisplayName => $"Engage Enemies (×{(enemies != null ? enemies.Length : 0)})";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (playerCombatSeconds > 0f && Party.Active != null)
        {
            var combat = Party.Active.GetComponent<PlayerCombatController>();
            if (combat != null)
                combat.RefreshCombatTimer(playerCombatSeconds);
        }

        if (enemies == null)
            yield break;

        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] != null)
                enemies[i].EngagePlayer();
        }
    }
}
