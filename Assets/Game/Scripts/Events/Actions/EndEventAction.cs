using System.Collections;
using UnityEngine;

/// <summary>
/// Ends the EventRunner sequence successfully (remaining actions are skipped).
/// Optional flag gate: empty Required Flag Id = always end when reached.
/// If the flag does not match, this action is a no-op and the sequence continues.
/// </summary>
[System.Serializable]
public class EndEventAction : EventAction
{
    [Tooltip("If set, ends only when the flag equals Required Flag Value. Empty = always end.")]
    public string requiredFlagId = "";

    [Tooltip("Ignored when Required Flag Id is empty.")]
    public bool requiredFlagValue = true;

    public override string DisplayName
    {
        get
        {
            if (string.IsNullOrEmpty(requiredFlagId))
                return "End Event";
            return $"End Event if '{requiredFlagId}'={requiredFlagValue}";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        if (!string.IsNullOrEmpty(requiredFlagId))
        {
            // Same run-snapshot as Start Dialogue gates.
            bool current = ctx.GetFlagForGate(requiredFlagId);
            if (current != requiredFlagValue)
            {
                ctx.Log(
                    $"End Event skipped — flag '{requiredFlagId}' is {current} (run snapshot), need {requiredFlagValue}.");
                yield break;
            }
        }

        string reason = string.IsNullOrEmpty(requiredFlagId)
            ? "End Event"
            : $"End Event (flag '{requiredFlagId}'={requiredFlagValue})";
        ctx.RequestEnd(reason);
        yield break;
    }
}
