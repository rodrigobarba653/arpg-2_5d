using System.Collections;
using UnityEngine;

/// <summary>
/// Shows an enemy's "!" while the event holds it. Visual only: it does not notice the player.
/// </summary>
[System.Serializable]
public class EnemyAlertAction : EventAction
{
    public EnemyAI enemy;

    [Min(0f)]
    public float seconds = 1f;

    [Tooltip("If true, wait until the icon is gone before the next action.")]
    public bool waitForCompletion = true;

    public override string DisplayName =>
        $"Enemy Alert ({(enemy != null ? enemy.name : "?")}, {seconds:0.##}s)";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (enemy == null)
        {
            Debug.LogWarning("[EnemyAlertAction] Enemy reference is missing.", ctx?.Runner);
            yield break;
        }

        if (!enemy.IsHeldByEvent)
            Debug.LogWarning("[EnemyAlertAction] The enemy is not held. Turn on Stops Enemies.", ctx?.Runner);

        enemy.ShowEventAlert(seconds);

        float end = Time.time + seconds;
        while (waitForCompletion && Time.time < end)
        {
            if (ctx != null && ctx.IsCancelled)
                break;
            yield return null;
        }

        if (ctx != null && ctx.IsCancelled)
            Cancel(ctx);
    }

    public override void Cancel(EventContext ctx)
    {
        if (enemy != null)
            enemy.ShowEventAlert(0f);
    }
}
