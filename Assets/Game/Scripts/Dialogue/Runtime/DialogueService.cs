using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Central dialogue director. Interactive has priority over ambient.
/// Safe-area / priority conventions leave room for Sprint 07 notifications.
/// </summary>
[DefaultExecutionOrder(-50)]
public class DialogueService : MonoBehaviour
{
    public static DialogueService Instance { get; private set; }

    [Header("Presentation")]
    public DialogueUIController ui;
    public CharacterPortraitRoster roster;
    public DialogueUiSafeArea safeArea = new DialogueUiSafeArea();

    [Header("Layout (global defaults)")]
    public DialogueLayoutSettings layoutSettings = new DialogueLayoutSettings();

    [Min(0)]
    public int maxAmbientChatboxes = 2;

    public bool debugLog = true;

    public DialogueLayoutSettings LayoutSettings => layoutSettings;

    public DialogueUIController UI
    {
        get
        {
            EnsureUI();
            return ui;
        }
    }

    public DialogueLayoutSolver Layout { get; private set; }

    /// <summary>
    /// True while a session is running, and also while an Interrupt is cancelling
    /// the current one and has not started its replacement yet.
    /// </summary>
    public bool HasInteractive => SessionRunning || interruptReserved;

    /// <summary>
    /// True while an interactive session that freezes player control is active
    /// (or reserved mid-interrupt). Blocks new player-control EventRunners.
    /// </summary>
    public bool HasLockingInteractive =>
        interruptReserved ||
        (SessionRunning && interactive != null && interactive.LocksGameplay);

    bool SessionRunning => interactive != null && !interactive.IsFinished;

    public DialogueSession InteractiveSession => interactive;

    /// <summary>
    /// The session from the latest successful <see cref="TryStartInteractive"/>.
    /// Stays set after that session finishes, including a finish inside <c>Start</c>.
    /// </summary>
    public DialogueSession LastInteractiveSession { get; private set; }

    readonly List<AmbientDialogueHandle> ambients = new List<AmbientDialogueHandle>(4);
    DialogueSession interactive;
    readonly List<System.Action> deferredOnInteractiveEnd = new List<System.Action>(4);
    bool interruptReserved;
    bool allowReplacementStart;
    static bool suppressCreate;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCreateGuard()
    {
        suppressCreate = false;
    }

    /// <summary>
    /// Phase C hook: queue work until interactive dialogue ends (e.g. deferred EventRunners).
    /// CancelDialogue clears these — never silently drop without policy.
    /// </summary>
    public void EnqueueAfterInteractive(System.Action action)
    {
        if (action == null)
            return;
        if (!HasInteractive)
        {
            action.Invoke();
            return;
        }
        deferredOnInteractiveEnd.Add(action);
    }

    public void ClearDeferredAfterInteractive(string reason)
    {
        if (deferredOnInteractiveEnd.Count == 0)
            return;
        if (debugLog)
            Debug.Log($"[Dialogue] Clearing {deferredOnInteractiveEnd.Count} deferred actions ({reason}).", this);
        deferredOnInteractiveEnd.Clear();
    }

    /// <summary>Lazy create for TestLab / play without a pre-placed service.</summary>
    public static DialogueService Ensure()
    {
        if (Instance != null)
            return Instance;

        if (suppressCreate || !Application.isPlaying)
            return null;

        var existing = Object.FindFirstObjectByType<DialogueService>();
        if (existing != null)
            return existing;

        var go = new GameObject("DialogueService");
        return go.AddComponent<DialogueService>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (roster == null)
            roster = Resources.Load<CharacterPortraitRoster>("PortraitRoster");
        // DontDestroyOnLoad only accepts root objects — detach if placed under a scene parent.
        if (transform.parent != null)
            transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
        Layout = new DialogueLayoutSolver
        {
            safeArea = safeArea,
            settings = layoutSettings
        };
        EnsureUI();
        SyncLayoutFromUI();
    }

    /// <summary>Push safe-area, layout settings, and Canvas scale into the shared solver.</summary>
    public void SyncLayoutFromUI()
    {
        if (Layout == null)
            Layout = new DialogueLayoutSolver();

        Layout.safeArea = safeArea;
        Layout.settings = layoutSettings != null ? layoutSettings : new DialogueLayoutSettings();

        EnsureUI();
        float scale = 1f;
        if (ui != null && ui.canvas != null)
            scale = ui.canvas.scaleFactor;
        Layout.canvasScaleFactor = scale > 0.01f ? scale : 1f;
    }

    void OnDestroy()
    {
        // Callbacks call Ensure() and would spawn another service while the scene closes.
        suppressCreate = true;

        if (Instance == this)
            Instance = null;

        ClearDeferredAfterInteractive("service-destroy");

        if (interactive != null && !interactive.IsFinished)
            interactive.Cancel("service-destroy");

        for (int i = ambients.Count - 1; i >= 0; i--)
            ambients[i]?.Dismiss(suppressCooldown: true);

        ambients.Clear();
    }

    void LateUpdate()
    {
        SyncLayoutFromUI();

        var interactiveRects = new List<Rect>(4);
        if (SessionRunning)
            interactive.CollectScreenRects(interactiveRects);

        if (interactiveRects.Count > 0)
            Layout.BeginFrame(interactiveRects[0], useDefaultReserveBand: false);
        else
            Layout.BeginFrame(null, useDefaultReserveBand: true);

        for (int r = 0; r < interactiveRects.Count; r++)
            Layout.RegisterOccupied(interactiveRects[r]);

        // Ambient views re-place themselves via handles.
        for (int i = ambients.Count - 1; i >= 0; i--)
        {
            var h = ambients[i];
            if (h == null || h.IsDead)
            {
                ambients.RemoveAt(i);
                continue;
            }

            h.TickLayout(Layout, HasInteractive);
        }
    }

    public bool TryStartInteractive(
        DialogueAsset asset,
        Transform npcAnchor,
        string npcSpeakerId,
        Vector2 manualOffsetRef,
        DialogueChatboxPlacement preferred,
        float scale,
        float maxWidthRef = 0f,
        bool? lockGameplayOverride = null,
        bool allowCancel = true,
        string initiatorCharacterId = null,
        Transform initiatorTransform = null,
        DialogueProgressionMode progressionMode = DialogueProgressionMode.Manual,
        float autoAdvanceHoldSeconds = 1.75f,
        bool allowWhilePlayerEvent = false)
    {
        if (asset == null)
        {
            Debug.LogWarning("[Dialogue] TryStartInteractive — asset is null.", this);
            return false;
        }

        if (SessionRunning || (interruptReserved && !allowReplacementStart))
        {
            if (debugLog)
                Debug.Log("[Dialogue] Interactive already running — reject start.", this);
            return false;
        }

        bool lockGp = lockGameplayOverride ?? asset.lockGameplay;
        if (lockGp &&
            EventScheduler.HasPlayerControllingEvent &&
            !allowWhilePlayerEvent)
        {
            if (debugLog)
                Debug.Log(
                    "[Dialogue] Player-control EventRunner is busy — reject locking interactive.",
                    this);
            return false;
        }

        // Interactive takes priority: dismiss ambients that would fight for attention.
        DismissAllAmbient("interactive-start");

        float width = maxWidthRef > 1f
            ? maxWidthRef
            : (layoutSettings != null ? layoutSettings.interactiveMaxWidthRef : 560f);
        interactive = new DialogueSession(
            this,
            asset,
            npcAnchor,
            npcSpeakerId,
            roster,
            lockGp,
            manualOffsetRef,
            preferred,
            scale,
            width,
            allowCancel,
            initiatorCharacterId,
            initiatorTransform,
            progressionMode,
            autoAdvanceHoldSeconds);

        LastInteractiveSession = interactive;
        interactive.Start(this);
        if (debugLog)
            Debug.Log($"[Dialogue] Interactive start '{asset.dialogueId}'.", this);
        return true;
    }

    /// <summary>Cancel the running interactive session if any (e.g. narrative Interrupt policy).</summary>
    public void CancelInteractive(string reason = "cancel")
    {
        if (interactive == null || interactive.IsFinished)
            return;
        interactive.Cancel(reason);
    }

    /// <summary>
    /// Cancel the running session and start the replacement before any queued listener can.
    /// The reservation is cleared if the replacement does not start, and those listeners then run.
    /// </summary>
    public void InterruptInteractive(string reason, System.Action startReplacement)
    {
        interruptReserved = true;
        try
        {
            if (debugLog)
                Debug.Log("[Dialogue] Interrupt claimed the interactive slot.", this);

            CancelInteractive(reason);
            allowReplacementStart = true;
            startReplacement?.Invoke();
        }
        finally
        {
            allowReplacementStart = false;
            interruptReserved = false;
            if (!SessionRunning)
            {
                if (debugLog)
                    Debug.Log("[Dialogue] Interrupt did not start. Queued listeners may continue.", this);
                InvokeDeferred();
            }
        }
    }

    public void NotifyInteractiveFinished(DialogueSession session)
    {
        if (interactive != session)
            return;

        interactive = null;

        // Deferred work runs for every terminal outcome (Completed, Cancelled, Failed).
        // Phase C consumers that grant narrative consequences must check
        // session.Outcome == DialogueSessionOutcome.Completed before applying them.
        // An Interrupt holds the slot across this call so a queued listener re-arms
        // instead of starting ahead of the replacement.
        InvokeDeferred();
    }

    void InvokeDeferred()
    {
        if (deferredOnInteractiveEnd.Count == 0)
            return;

        var copy = deferredOnInteractiveEnd.ToArray();
        deferredOnInteractiveEnd.Clear();
        for (int i = 0; i < copy.Length; i++)
        {
            try { copy[i]?.Invoke(); }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    public AmbientDialogueHandle TryBeginAmbient(
        NpcDialogueHost host,
        DialogueAsset asset,
        DialogueLineNode line,
        Transform anchor,
        Vector2 manualOffset,
        DialogueChatboxPlacement preferred,
        float scale,
        float holdSeconds)
    {
        if (host == null || asset == null || line == null)
            return null;

        if (HasInteractive)
            return null; // postpone — host will retry

        int living = 0;
        for (int i = 0; i < ambients.Count; i++)
            if (ambients[i] != null && !ambients[i].IsDead)
                living++;

        if (living >= maxAmbientChatboxes)
            return null;

        var handle = new AmbientDialogueHandle(
            this, host, asset, line, anchor, manualOffset, preferred, scale, holdSeconds);
        if (!handle.TryShow(Layout))
        {
            handle.Dismiss(suppressCooldown: true);
            return null; // no valid placement
        }

        ambients.Add(handle);
        return handle;
    }

    public void UnregisterAmbient(AmbientDialogueHandle handle)
    {
        ambients.Remove(handle);
    }

    public void DismissAllAmbient(string reason)
    {
        for (int i = ambients.Count - 1; i >= 0; i--)
            ambients[i]?.Dismiss(suppressCooldown: false);
        ambients.Clear();
        if (debugLog)
            Debug.Log($"[Dialogue] Dismiss all ambient ({reason}).", this);
    }

    void EnsureUI()
    {
        if (ui == null)
            ui = GetComponentInChildren<DialogueUIController>();
        if (ui == null)
            ui = DialogueUIController.CreateRuntime(transform);
    }
}
