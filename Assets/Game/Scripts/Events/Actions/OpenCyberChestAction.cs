using System.Collections;
using Mathra.Chests;
using UnityEngine;

[System.Serializable]
public class OpenCyberChestAction : EventAction
{
    public MathraCyberChest chest;

    [Tooltip("If true, wait until the lid finishes opening before the next action.")]
    public bool waitForCompletion = true;

    public override string DisplayName =>
        chest != null ? $"OpenCyberChest ({chest.name})" : "OpenCyberChest (?)";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (chest == null)
        {
            Debug.LogWarning("[OpenCyberChestAction] Chest reference is missing.", ctx.Runner);
            yield break;
        }

        if (!chest.IsOpen)
            chest.Open();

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
