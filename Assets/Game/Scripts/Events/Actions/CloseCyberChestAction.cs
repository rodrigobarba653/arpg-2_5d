using System.Collections;
using Mathra.Chests;
using UnityEngine;

[System.Serializable]
public class CloseCyberChestAction : EventAction
{
    public MathraCyberChest chest;

    [Tooltip("If true, wait until the lid finishes closing before the next action.")]
    public bool waitForCompletion = true;

    public override string DisplayName =>
        chest != null ? $"CloseCyberChest ({chest.name})" : "CloseCyberChest (?)";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (chest == null)
        {
            Debug.LogWarning("[CloseCyberChestAction] Chest reference is missing.", ctx.Runner);
            yield break;
        }

        if (chest.IsOpen)
            chest.Close();

        if (waitForCompletion)
        {
            while (chest != null && chest.IsMoving)
            {
                if (ctx.IsCancelled)
                    yield break;
                yield return null;
            }
        }
    }
}
