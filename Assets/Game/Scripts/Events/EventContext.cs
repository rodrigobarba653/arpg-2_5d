using System.Collections.Generic;
using System.Threading;
using UnityEngine;

/// <summary>Shared runtime state passed to every action in a sequence.</summary>
public sealed class EventContext
{
    public EventRunner Runner { get; }
    public CancellationToken CancellationToken { get; }
    public bool IsCancelled => CancellationToken.IsCancellationRequested;

    /// <summary>
    /// The current action ended the sequence without a successful run.
    /// Prior actions are kept. The runner does not mark Once or WorldState completed.
    /// </summary>
    public bool StopRequested { get; private set; }

    public string StopReason { get; private set; }

    /// <summary>
    /// Intentional early end. Remaining actions are skipped, but the run still counts as success
    /// (Once / WorldState completed still apply when markComplete is on).
    /// </summary>
    public bool EndRequested { get; private set; }

    public string EndReason { get; private set; }

    /// <summary>True when the sequence should leave the action loop (cancel, fail-stop, or end).</summary>
    public bool ShouldHaltSequence => IsCancelled || StopRequested || EndRequested;

    /// <summary>
    /// Used only when <see cref="EventRunner.freezeFlagGatesDuringRun"/> is on.
    /// </summary>
    readonly Dictionary<string, bool> flagGateSnapshot = new Dictionary<string, bool>();

    public EventContext(EventRunner runner, CancellationToken cancellationToken)
    {
        Runner = runner;
        CancellationToken = cancellationToken;
    }

    public void RequestStop(string reason)
    {
        if (StopRequested || EndRequested)
            return;
        StopRequested = true;
        StopReason = string.IsNullOrEmpty(reason) ? "stopped" : reason;
    }

    /// <summary>Skip remaining actions; treat the event run as successfully finished.</summary>
    public void RequestEnd(string reason = null)
    {
        if (StopRequested || EndRequested)
            return;
        EndRequested = true;
        EndReason = string.IsNullOrEmpty(reason) ? "end" : reason;
    }

    /// <summary>
    /// Flag value for action gates. When the runner has Freeze Flag Gates During Run on,
    /// the first read per id is cached for this sequence; otherwise reads live WorldState.
    /// </summary>
    public bool GetFlagForGate(string flagId)
    {
        if (string.IsNullOrEmpty(flagId))
            return false;

        bool freeze = Runner != null && Runner.freezeFlagGatesDuringRun;
        if (!freeze)
            return WorldState.GetFlag(flagId);

        if (flagGateSnapshot.TryGetValue(flagId, out bool cached))
            return cached;

        bool value = WorldState.GetFlag(flagId);
        flagGateSnapshot[flagId] = value;
        return value;
    }

    public void Log(string message)
    {
        if (Runner != null && Runner.debugLog)
            Debug.Log($"[Event:{Runner.name}] {message}", Runner);
    }
}
