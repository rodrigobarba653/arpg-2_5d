using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

/// <summary>
/// Runs an ordered SerializeReference action list.
/// Player-controlling runners acquire <see cref="GameplayLockChannels.PlayerControl"/>
/// for the duration of the sequence and release it on complete/cancel/disable.
///
/// Completion policy (Sprint 02):
/// - An event is completed only after successful full execution.
/// - Cancelled / failed runs do NOT set session Once or WorldState completed ids.
/// - Actions that already ran before cancel (e.g. SetFlag) are NOT rolled back.
/// </summary>
[DisallowMultipleComponent]
public class EventRunner : MonoBehaviour
{
    [Tooltip("Stable id for WorldState completed-event tracking and Persistent Once. " +
             "Required when Persist Once is enabled. Designer-assigned — never auto-generated.")]
    public string eventId = "";

    [Tooltip("When true, this event locks player input/interact/menu/magic/swap " +
             "and only one such event may run at a time.")]
    public bool seizesPlayerControl = true;

    [Tooltip("When true, every enemy stops where it is and does not notice or attack until " +
             "this event ends or is cancelled. Independent of Seizes Player Control.")]
    public bool stopsEnemies = false;

    [Tooltip("Run limit — independent of Start Mode. Once = at most one successful completion. " +
             "Repeat = may complete again after finishing.")]
    public EventExecutionMode executionMode = EventExecutionMode.Once;

    [Tooltip("When Once + Persist Once: completion is stored in WorldState and " +
             "survives save/load. Session Once (this unchecked) only lasts until domain reload.")]
    public bool persistOnce;

    [Tooltip("Log step progress to the Console.")]
    public bool debugLog = true;

    [Tooltip("When on, Start Dialogue / End Event flag gates freeze on first read for this run. " +
             "SetFlag mid-event will not unlock later gated actions in the same sequence. " +
             "Off = gates always read live WorldState.")]
    public bool freezeFlagGatesDuringRun = false;

    [Header("Start Mode")]
    [Tooltip("Manual = code / Kill Gate / Inspector Try Start only (NOT player proximity).\n" +
             "Interact = player press Interact + ?/! prompt.\n" +
             "Interact Silent = same radii / Interaction Point, but NO prompt.\n" +
             "Trigger / Toggle Cross = Collider volume on this object.\n" +
             "On Scene Start = runs by itself when the level has loaded.")]
    public EventStartMode startMode = EventStartMode.ManualOnly;

    [Header("Interact / Interact Silent")]
    [Tooltip("Optional point used for discovery/interaction distance. Empty = this transform. " +
             "Assign a child near the NPC/object so the radius is measured from the body.")]
    public Transform interactionPoint;

    [Tooltip("Range of the ? prompt. 0 = no discovery, only the ! inside Interaction Radius.")]
    [Min(0f)]
    public float interactDiscoveryRadius = 3.5f;

    [Min(0.05f)]
    public float interactInteractionRadius = 1.6f;

    public InteractionShape interactShape = InteractionShape.Cylinder;

    [Tooltip("Cylinder only. Total height, half above and half below the interaction point.")]
    [Min(0.1f)]
    public float interactHeight = InteractionVolume.DefaultHeight;

    [Tooltip("Trigger modes only. Layers that can fire the volume.")]
    public LayerMask triggerPlayerLayers = ~0;

    [Tooltip("Trigger modes only. Also require Player tag on the collider or its root.")]
    public bool triggerRequirePlayerTag = true;

    [Tooltip("Tag used when Require Player Tag is on.")]
    public string triggerPlayerTag = "Player";

    [Tooltip("Toggle Cross only. Debounce for the same direction. Reverse crosses ignore this and interrupt immediately.")]
    [Min(0f)]
    public float toggleCrossCooldownSeconds = 0.45f;

    [Tooltip("Toggle Cross only. Plane normal used to decide ON vs OFF from travel direction. " +
             "Auto Thin = thinnest BoxCollider axis (recommended for slab triggers).")]
    public ToggleCrossNormalAxis toggleCrossNormalAxis = ToggleCrossNormalAxis.AutoThin;

    [Tooltip("Toggle Cross only. Off = crossing toward +normal runs ON actions. On = reverse.")]
    public bool toggleCrossInvert;

    [SerializeReference]
    public List<EventCondition> conditions = new List<EventCondition>();

    [SerializeReference]
    public List<EventAction> actions = new List<EventAction>();

    [Tooltip("Used by Start Mode Toggle Cross when turning OFF (cross opposite to ON). " +
             "Typical: Gameplay Follow Offset → Restore.")]
    [SerializeReference]
    public List<EventAction> toggleOffActions = new List<EventAction>();

    const int SceneStartReadyFrames = 5;

    CancellationTokenSource cts;
    Coroutine running;
    EventAction currentAction;
    EventContext currentContext;
    bool completedOnce;
    bool holdsSchedulerSlot;
    bool holdsGameplayLock;
    bool cleaningUp;
    bool runningToggleOff;

    // Colliders inside the volume, per root. A collider that is switched off or teleported while
    // inside never sends OnTriggerExit, so stale ones are dropped instead of counted.
    readonly Dictionary<Transform, HashSet<Collider>> triggerInside = new Dictionary<Transform, HashSet<Collider>>();
    readonly Dictionary<Transform, float> toggleCrossLastSide = new Dictionary<Transform, float>();
    readonly Dictionary<Transform, float> toggleCrossEntrySide = new Dictionary<Transform, float>();
    const float SameVisitSeconds = 0.1f;
    float lastInsideTime = -999f;
    Collider volume;
    Coroutine pendingStart;
    bool toggleCrossOn;
    bool toggleCrossAppliedThisVisit;
    float lastToggleCrossUnscaled = -999f;

    public bool IsRunning => running != null;
    public bool HasCompletedOnce => completedOnce;
    public int CurrentActionIndex { get; private set; } = -1;
    public bool ToggleCrossIsOn => toggleCrossOn;

    void Awake()
    {
        SyncInteractableFromStartMode(createIfMissing: true);
    }

    IEnumerator Start()
    {
        if (startMode != EventStartMode.OnSceneStart)
            yield break;

        var overlay = ScreenFadeOverlay.Ensure();
        overlay.SetColor(Color.black);
        overlay.BeginFade(1f, 0f, this);

        // The party, the save data and the spawn position are applied during the first frames.
        int readyFrames = 0;
        while (readyFrames < SceneStartReadyFrames)
        {
            yield return null;
            var active = Party.Active;
            bool ready = active != null && active.isActiveAndEnabled && !LoadingScreen.IsVisible;
            readyFrames = ready ? readyFrames + 1 : 0;
        }

        if (!TryStart())
            ScreenFadeOverlay.ReleaseForRunner(this);
    }

    void OnValidate()
    {
        if (interactDiscoveryRadius > 0f && interactDiscoveryRadius < interactInteractionRadius)
            interactDiscoveryRadius = interactInteractionRadius;
        // Never AddComponent in OnValidate — only mirror onto an existing interactable.
        SyncInteractableFromStartMode(createIfMissing: false);
    }

    void OnEnable()
    {
        WorldState.OnRestored += SyncCompletedFromWorldState;
        SyncCompletedFromWorldState();
        WarnIfDuplicateEventId();
        SyncInteractableFromStartMode(createIfMissing: Application.isPlaying);
    }

    public static bool UsesPlayerInteract(EventStartMode mode) =>
        mode == EventStartMode.Interact || mode == EventStartMode.InteractSilent;

    /// <summary>
    /// Ensures WorldInteractable exists (optional) and mirrors Interaction Point / shape / radii when
    /// Start Mode is Interact or Interact Silent.
    /// </summary>
    public void SyncInteractableFromStartMode(bool createIfMissing = true)
    {
        if (!UsesPlayerInteract(startMode))
            return;

        var interactable = GetComponent<WorldInteractable>();
        if (interactable == null)
        {
            if (!createIfMissing)
                return;
            interactable = gameObject.AddComponent<WorldInteractable>();
        }

        interactable.eventRunner = this;
        interactable.useCentralDetector = true;
        interactable.promptMode = startMode == EventStartMode.InteractSilent
            ? InteractPromptMode.Hidden
            : interactDiscoveryRadius > 0f
                ? InteractPromptMode.DiscoveryAndInteraction
                : InteractPromptMode.InteractionOnly;
        interactable.interactionPoint = interactionPoint;
        interactable.discoveryRadius = Mathf.Max(0.1f, interactInteractionRadius, interactDiscoveryRadius);
        interactable.interactionRadius = Mathf.Max(0.05f, interactInteractionRadius);
        interactable.shape = interactShape;
        interactable.interactionHeight = Mathf.Max(0.1f, interactHeight);
        if (!interactable.enabled)
            interactable.enabled = true;
    }

    void OnDisable()
    {
        WorldState.OnRestored -= SyncCompletedFromWorldState;
        triggerInside.Clear();
        toggleCrossLastSide.Clear();
        toggleCrossEntrySide.Clear();
        pendingStart = null;
        Cancel("OnDisable");
    }

    void OnTriggerEnter(Collider other)
    {
        if (!UsesVolumeTrigger)
            return;
        if (!IsValidTriggerPlayer(other))
            return;

        Transform root = other.transform.root;
        if (!triggerInside.TryGetValue(root, out var inside))
            triggerInside[root] = inside = new HashSet<Collider>();
        DropStaleColliders(inside);
        // A party swap inside the volume changes the colliders, but it is the same visit.
        bool sameVisit = inside.Count > 0 || Time.time - lastInsideTime < SameVisitSeconds;
        inside.Add(other);
        lastInsideTime = Time.time;
        if (sameVisit)
            return;

        if (startMode == EventStartMode.TriggerOnEnter)
        {
            if (!TryStart())
                RetryWhenFree(root);
        }
        else if (startMode == EventStartMode.ToggleCross)
        {
            toggleCrossAppliedThisVisit = false;
            toggleCrossEntrySide[root] = SignedToggleCrossSide(other.transform.position);
            HandleToggleCross(other);
        }
    }

    void DropStaleColliders(HashSet<Collider> inside)
    {
        if (volume == null)
            volume = GetComponent<Collider>();

        inside.RemoveWhere(c =>
            c == null || !c.enabled || !c.gameObject.activeInHierarchy ||
            (volume != null && !c.bounds.Intersects(volume.bounds)));
    }

    /// <summary>
    /// The player came in while another event or a dialogue held control. Starts as soon as it
    /// ends, if the player is still inside.
    /// </summary>
    void RetryWhenFree(Transform root)
    {
        if (pendingStart != null || !seizesPlayerControl || !PlayerControlBusy)
            return;
        pendingStart = StartCoroutine(RetryWhenFreeRoutine(root));
    }

    static bool PlayerControlBusy =>
        EventScheduler.HasPlayerControllingEvent || EventScheduler.HasLockingInteractiveDialogue;

    IEnumerator RetryWhenFreeRoutine(Transform root)
    {
        while (triggerInside.TryGetValue(root, out var inside))
        {
            DropStaleColliders(inside);
            if (inside.Count == 0)
                break;
            if (!PlayerControlBusy && !EventScheduler.PlayerControlSuppressed && (TryStart() || !PlayerControlBusy))
                break;
            yield return null;
        }

        pendingStart = null;
    }

    void OnTriggerExit(Collider other)
    {
        if (!UsesVolumeTrigger)
            return;
        if (!IsValidTriggerPlayer(other))
            return;

        Transform root = other.transform.root;
        if (startMode == EventStartMode.ToggleCross)
            toggleCrossLastSide[root] = SignedToggleCrossSide(other.transform.position);

        if (!triggerInside.TryGetValue(root, out var inside))
            return;

        inside.Remove(other);
        DropStaleColliders(inside);
        if (inside.Count > 0)
            return;

        triggerInside.Remove(root);
        lastInsideTime = -999f;
        if (startMode == EventStartMode.TriggerOnExit)
            TryStart();
        else if (startMode == EventStartMode.ToggleCross)
            SettleToggleCross(root, other);
    }

    /// <summary>
    /// The side the player leaves on is the truth. Fixes a guess that the direction on entry got
    /// wrong (a roll, a jump or a turn back inside the volume), and applies the actions again
    /// after a full cross whose way back skipped this volume (a drop from the floor above).
    /// </summary>
    void SettleToggleCross(Transform root, Collider other)
    {
        float side = SignedToggleCrossSide(other.transform.position);
        bool desiredOn = toggleCrossInvert ? side < 0f : side >= 0f;
        bool crossed = toggleCrossEntrySide.TryGetValue(root, out float entry) && CrossedTogglePlane(entry, side);
        toggleCrossEntrySide.Remove(root);

        if (toggleCrossOn != desiredOn || (crossed && !toggleCrossAppliedThisVisit))
            ApplyToggleCrossState(desiredOn, force: true);
    }

    bool UsesVolumeTrigger =>
        startMode == EventStartMode.TriggerOnEnter ||
        startMode == EventStartMode.TriggerOnExit ||
        startMode == EventStartMode.ToggleCross;

    void HandleToggleCross(Collider other)
    {
        Transform root = other.transform.root;
        float side = SignedToggleCrossSide(other.transform.position);
        bool havePrev = toggleCrossLastSide.TryGetValue(root, out float prevSide);

        if (!TryResolveToggleCrossTowardPositive(
                other, havePrev, prevSide, side, out bool towardPositive))
        {
            // First touch still on the approach half — wait for Stay to see the
            // mid-plane cross instead of forcing OFF and no-oping.
            toggleCrossLastSide[root] = side;
            return;
        }

        bool desiredOn = toggleCrossInvert ? !towardPositive : towardPositive;
        ApplyToggleCrossState(desiredOn);
        toggleCrossLastSide[root] = side;
    }

    void OnTriggerStay(Collider other)
    {
        if (startMode != EventStartMode.ToggleCross)
            return;
        if (!IsValidTriggerPlayer(other))
            return;

        Transform root = other.transform.root;
        // Only the canonical inside root (same gate as Enter) may drive crosses.
        if (!triggerInside.ContainsKey(root))
            return;
        lastInsideTime = Time.time;

        float side = SignedToggleCrossSide(other.transform.position);
        if (!toggleCrossLastSide.TryGetValue(root, out float prevSide))
        {
            toggleCrossLastSide[root] = side;
            return;
        }

        // Mid-volume plane cross (fast movers often enter already past center).
        if (CrossedTogglePlane(prevSide, side))
        {
            bool towardPositive = side > prevSide;
            bool desiredOn = toggleCrossInvert ? !towardPositive : towardPositive;
            ApplyToggleCrossState(desiredOn, force: !toggleCrossAppliedThisVisit);
        }

        toggleCrossLastSide[root] = side;
    }

    /// <summary>
    /// Directional override: force ON or OFF from travel direction. Reverse
    /// interrupts mid-blend; same-direction spam is cooldown-debounced.
    /// </summary>
    void ApplyToggleCrossState(bool desiredOn, bool force = false)
    {
        bool alreadyRunningDesired =
            IsRunning && (desiredOn ? !runningToggleOff : runningToggleOff);

        if (toggleCrossOn == desiredOn && (alreadyRunningDesired || (!IsRunning && !force)))
            return;

        float now = Time.unscaledTime;
        // Same-direction only — never block a reverse that must interrupt.
        if (desiredOn == toggleCrossOn
            && now - lastToggleCrossUnscaled < toggleCrossCooldownSeconds)
            return;

        lastToggleCrossUnscaled = now;
        toggleCrossAppliedThisVisit = true;
        toggleCrossOn = desiredOn;

        if (desiredOn)
            TryStartToggleOn();
        else
            TryStartToggleOff();
    }

    bool TryResolveToggleCrossTowardPositive(
        Collider other,
        bool havePrev,
        float prevSide,
        float sideNow,
        out bool towardPositive)
    {
        towardPositive = false;

        Vector3 normal = GetToggleCrossNormal();
        Vector3 velocity = GetTriggerVelocity(other);
        float along = Vector3.Dot(velocity, normal);
        const float velEpsilon = 0.05f;
        if (Mathf.Abs(along) >= velEpsilon)
        {
            towardPositive = along > 0f;
            return true;
        }

        // Previous exit / last sample: crossing from - → + is toward positive.
        if (havePrev && CrossedTogglePlane(prevSide, sideNow))
        {
            towardPositive = sideNow > prevSide;
            return true;
        }

        if (havePrev && Mathf.Abs(prevSide) > 0.0001f)
        {
            towardPositive = prevSide < 0f;
            return true;
        }

        // No history / no usable velocity: if we already sit on the + half we
        // punched through the plane this frame → ON. Otherwise defer to Stay.
        if (sideNow >= 0f)
        {
            towardPositive = true;
            return true;
        }

        return false;
    }

    static bool CrossedTogglePlane(float prevSide, float sideNow)
    {
        if (prevSide < 0f && sideNow >= 0f)
            return true;
        if (prevSide > 0f && sideNow <= 0f)
            return true;
        return false;
    }

    float SignedToggleCrossSide(Vector3 worldPosition)
    {
        return Vector3.Dot(worldPosition - GetToggleCrossPlanePoint(), GetToggleCrossNormal());
    }

    Vector3 GetToggleCrossPlanePoint()
    {
        var box = GetComponent<BoxCollider>();
        if (box != null)
            return transform.TransformPoint(box.center);
        return transform.position;
    }

    Vector3 GetToggleCrossNormal()
    {
        Vector3 local;
        switch (toggleCrossNormalAxis)
        {
            case ToggleCrossNormalAxis.LocalX:
                local = Vector3.right;
                break;
            case ToggleCrossNormalAxis.LocalY:
                local = Vector3.up;
                break;
            case ToggleCrossNormalAxis.LocalZ:
                local = Vector3.forward;
                break;
            default:
                local = AutoThinLocalAxis();
                break;
        }

        Vector3 world = transform.TransformDirection(local);
        return world.sqrMagnitude > 0.0001f ? world.normalized : transform.forward;
    }

    Vector3 AutoThinLocalAxis()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null)
            return Vector3.forward;

        // BoxCollider.size is pre-scale; DoorCenter etc. flatten via transform
        // scale (e.g. size 1,1,1 + scale z=0.2). Use world thickness.
        Vector3 lossy = transform.lossyScale;
        Vector3 worldSize = new Vector3(
            Mathf.Abs(box.size.x * lossy.x),
            Mathf.Abs(box.size.y * lossy.y),
            Mathf.Abs(box.size.z * lossy.z));

        if (worldSize.x <= worldSize.y && worldSize.x <= worldSize.z)
            return Vector3.right;
        if (worldSize.y <= worldSize.x && worldSize.y <= worldSize.z)
            return Vector3.up;
        return Vector3.forward;
    }

    static Vector3 GetTriggerVelocity(Collider other)
    {
        if (other == null)
            return Vector3.zero;

        var cc = other.GetComponentInParent<CharacterController>();
        if (cc != null)
            return cc.velocity;

        Rigidbody rb = other.attachedRigidbody;
        if (rb != null)
            return rb.linearVelocity;

        return Vector3.zero;
    }

    bool IsValidTriggerPlayer(Collider other)
    {
        if (other == null)
            return false;
        if (((1 << other.gameObject.layer) & triggerPlayerLayers) == 0)
            return false;
        if (!triggerRequirePlayerTag)
            return true;
        if (other.CompareTag(triggerPlayerTag))
            return true;
        Transform root = other.transform.root;
        return root != null && root.CompareTag(triggerPlayerTag);
    }

    /// <summary>
    /// Attempt to start this runner. Returns false if rejected (busy, already
    /// running, Once already done, conditions failed, scheduler conflict).
    /// Conditions are checked BEFORE GameplayLock / EventScheduler ownership.
    /// </summary>
    public bool TryStart()
    {
        if (!isActiveAndEnabled)
            return false;

        // Silent when already running — CharacterController edge jitter / child
        // colliders would otherwise spam the Console every physics touch.
        if (IsRunning)
            return false;

        return BeginSequence(actions, markComplete: true, isToggleOff: false, logLabel: "TryStart");
    }

    /// <summary>
    /// Toggle Cross ON path. Cancels a mid-run OFF (or stale ON) so reverse
    /// crosses can interrupt immediately.
    /// </summary>
    public bool TryStartToggleOn()
    {
        if (!isActiveAndEnabled)
            return false;

        if (IsRunning)
            Cancel("toggle-on-replace");

        return BeginSequence(actions, markComplete: true, isToggleOff: false, logLabel: "TryStartToggleOn");
    }

    /// <summary>
    /// Toggle Cross OFF path. Runs <see cref="toggleOffActions"/> and never marks Once / completed.
    /// Cancels a mid-run ON so reverse crosses interrupt immediately.
    /// </summary>
    public bool TryStartToggleOff()
    {
        if (!isActiveAndEnabled)
            return false;

        if (IsRunning)
            Cancel("toggle-off-replace");

        return BeginSequence(
            toggleOffActions,
            markComplete: false,
            isToggleOff: true,
            logLabel: "TryStartToggleOff");
    }

    bool BeginSequence(
        List<EventAction> sequence,
        bool markComplete,
        bool isToggleOff,
        string logLabel)
    {
        SyncCompletedFromWorldState();

        if (executionMode == EventExecutionMode.Once && completedOnce)
        {
            if (debugLog)
                Debug.Log($"[Event:{name}] {logLabel} rejected — Once already completed.", this);
            return false;
        }

        if (persistOnce)
        {
            if (string.IsNullOrEmpty(eventId))
            {
                Debug.LogWarning(
                    $"[Event:{name}] Persist Once enabled but eventId is empty — " +
                    "refusing start. Assign a stable eventId in the Inspector.",
                    this);
                return false;
            }

            if (WorldState.IsEventCompleted(eventId))
            {
                completedOnce = true;
                if (debugLog)
                    Debug.Log(
                        $"[Event:{name}] {logLabel} rejected — persistent Once " +
                        $"('{eventId}') already completed in WorldState.",
                        this);
                return false;
            }
        }

        if (!EvaluateConditions(out string failedCondition))
        {
            if (debugLog)
                Debug.Log(
                    $"[Event:{name}] {logLabel} rejected — condition failed: {failedCondition}",
                    this);
            return false;
        }

        if (!EventScheduler.TryBegin(this, out string reason))
        {
            if (debugLog)
                Debug.Log($"[Event:{name}] {logLabel} rejected — {reason}.", this);
            return false;
        }

        holdsSchedulerSlot = true;

        GameplayLockChannels channels = GameplayLockChannels.None;
        if (seizesPlayerControl)
            channels |= GameplayLockChannels.PlayerControl;
        if (stopsEnemies)
            channels |= GameplayLockChannels.Enemies;

        if (channels != GameplayLockChannels.None)
        {
            GameplayLock.Acquire(this, channels);
            holdsGameplayLock = true;
        }

        cts = new CancellationTokenSource();
        runningToggleOff = isToggleOff;
        running = StartCoroutine(RunSequence(sequence, markComplete, cts.Token));
        return true;
    }

    public void Cancel(string reason = null)
    {
        if (!IsRunning && !holdsGameplayLock && !holdsSchedulerSlot)
            return;

        if (debugLog)
            Debug.Log(
                $"[Event:{name}] Cancel ({reason ?? "manual"}) — locks released, control should return. " +
                "Completed-event / Once NOT marked. Prior SetFlag actions remain.",
                this);

        if (cts != null && !cts.IsCancellationRequested)
            cts.Cancel();

        if (currentAction != null && currentContext != null)
        {
            try { currentAction.Cancel(currentContext); }
            catch (System.Exception ex)
            {
                Debug.LogException(ex, this);
            }
        }

        if (running != null)
        {
            StopCoroutine(running);
            running = null;
        }

        runningToggleOff = false;
        CleanupAfterRun();
    }

    void OnDestroy()
    {
        WorldState.OnRestored -= SyncCompletedFromWorldState;
        Cancel("OnDestroy");
    }

    bool EvaluateConditions(out string failedDisplayName)
    {
        failedDisplayName = null;
        if (conditions == null || conditions.Count == 0)
            return true;

        for (int i = 0; i < conditions.Count; i++)
        {
            var condition = conditions[i];
            if (condition == null)
                continue;

            if (!condition.Evaluate())
            {
                failedDisplayName = condition.DisplayName;
                return false;
            }
        }

        return true;
    }

    void SyncCompletedFromWorldState()
    {
        if (!persistOnce || string.IsNullOrEmpty(eventId))
            return;

        if (IsRunning)
            return;

        completedOnce = WorldState.IsEventCompleted(eventId);
    }

    IEnumerator RunSequence(List<EventAction> sequence, bool markComplete, CancellationToken token)
    {
        var ctx = new EventContext(this, token);
        currentContext = ctx;
        CurrentActionIndex = -1;
        bool finishedSuccessfully = false;
        string label = runningToggleOff ? "ToggleOff" : "Start";

        if (debugLog)
            Debug.Log($"[Event:{name}] {label} ({sequence?.Count ?? 0} actions, " +
                      $"playerControl={seizesPlayerControl}, stopsEnemies={stopsEnemies}, eventId='{eventId}').", this);

        if (sequence != null)
        {
            for (int i = 0; i < sequence.Count; i++)
            {
                if (token.IsCancellationRequested)
                    break;

                var action = sequence[i];
                if (action == null)
                {
                    if (debugLog)
                        Debug.LogWarning($"[Event:{name}] Skipping null action at [{i}].", this);
                    continue;
                }

                CurrentActionIndex = i;
                currentAction = action;

                var step = action.Execute(ctx);
                while (step.MoveNext())
                {
                    if (token.IsCancellationRequested)
                        break;
                    yield return step.Current;
                }

                currentAction = null;

                if (ctx.EndRequested)
                {
                    if (debugLog)
                        Debug.Log(
                            $"[Event:{name}] Ended at action [{i}] — {ctx.EndReason}. " +
                            "Remaining actions skipped (successful end).",
                            this);
                    break;
                }

                if (ctx.StopRequested)
                {
                    if (debugLog)
                        Debug.Log(
                            $"[Event:{name}] Stopped at action [{i}] — {ctx.StopReason}. " +
                            "Completed NOT marked. Prior actions remain.",
                            this);
                    break;
                }

                if (token.IsCancellationRequested)
                    break;
            }
        }

        finishedSuccessfully = !token.IsCancellationRequested && !ctx.StopRequested;
        if (finishedSuccessfully && markComplete)
            MarkCompletedSuccessfully();

        // Normal completion path (StopCoroutine skips this; Cancel cleans up).
        running = null;
        runningToggleOff = false;
        CleanupAfterRun();
    }

    void MarkCompletedSuccessfully()
    {
        completedOnce = true;

        if (!string.IsNullOrEmpty(eventId))
            WorldState.MarkEventCompleted(eventId);

        if (debugLog)
            Debug.Log($"[Event:{name}] Completed.", this);
    }

    void CleanupAfterRun()
    {
        if (cleaningUp)
            return;

        cleaningUp = true;
        try
        {
            currentAction = null;
            currentContext = null;
            CurrentActionIndex = -1;
            running = null;

            CameraDirector.NotifyRunnerFinished(this);
            PlayCharacterAnimationAction.ReleaseHeldForRunner(this);
            MoveCharacterAction.ReleaseHeldForRunner(this);
            RevealObjectAction.ReleaseHeldForRunner(this);
            ScreenFadeOverlay.ReleaseForRunner(this);
            HideHudAction.ReleaseForRunner(this);
            ShowImageAction.ReleaseForRunner(this);

            if (holdsGameplayLock)
            {
                GameplayLock.Release(this);
                holdsGameplayLock = false;
            }

            if (holdsSchedulerSlot)
            {
                EventScheduler.End(this);
                holdsSchedulerSlot = false;
            }

            if (cts != null)
            {
                cts.Dispose();
                cts = null;
            }
        }
        finally
        {
            cleaningUp = false;
        }
    }

    void WarnIfDuplicateEventId()
    {
        if (string.IsNullOrEmpty(eventId))
            return;

        var runners = Object.FindObjectsByType<EventRunner>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < runners.Length; i++)
        {
            var other = runners[i];
            if (other == null || other == this)
                continue;
            if (other.eventId != eventId)
                continue;

            Debug.LogWarning(
                $"[EventRunner] Duplicate eventId '{eventId}' on " +
                $"'{name}' and '{other.name}'. Persistent Once / " +
                "completed tracking will collide.",
                this);
            break;
        }
    }
}
