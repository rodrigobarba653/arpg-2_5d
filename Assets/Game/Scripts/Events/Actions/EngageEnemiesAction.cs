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

    public override string DisplayName => $"Engage Enemies (×{(enemies != null ? enemies.Length : 0)})";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (enemies == null)
            yield break;

        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] != null)
                enemies[i].EngagePlayer();
        }
    }
}
