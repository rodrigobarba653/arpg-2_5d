using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Walks a character to a world point, marker, relative offset, or ordered waypoint
/// list through PlayerMotor / ScriptedNpcMotor. Does not call CharacterController.Move itself.
///
/// For Ambient NPCs, Hold Position Until Event Ends keeps patrol paused after
/// arrival so the body stays put until the EventRunner finishes or another Move
/// takes over.
/// </summary>
[System.Serializable]
public class MoveCharacterAction : EventAction
{
    public enum DestinationMode
    {
        WorldPosition = 0,
        Marker = 1,
        RelativeOffset = 2,
        /// <summary>Walk Transform waypoints in order; finishes at the last valid one.</summary>
        WaypointPath = 3,
    }

    public ScriptedCharacterTarget character = new ScriptedCharacterTarget();

    [Tooltip("Where to walk. Waypoint Path = follow Transforms in order until the last.")]
    public DestinationMode destinationMode = DestinationMode.WorldPosition;

    [Tooltip("Used when Destination Mode = Marker. Also honored for legacy actions that only set this field.")]
    public Transform destination;

    [Tooltip("Used when Destination Mode = World Position.")]
    public Vector3 worldPosition;

    [Tooltip("Used when Destination Mode = Relative Offset. Added to the character's position at start.")]
    public Vector3 relativeOffset = new Vector3(2f, 0f, 0f);

    [Tooltip("Used when Destination Mode = Waypoint Path. Visited in order; nulls are skipped. Stops at the last valid point.")]
    public Transform[] waypoints;

    [Tooltip("Optional pause after each waypoint except the last (Waypoint Path only).")]
    [Min(0f)]
    public float waypointPauseSeconds = 0f;

    [Min(0.1f)]
    public float speed = 4.5f;

    [Min(0.01f)]
    public float stopDistance = 0.2f;

    [Tooltip("Max seconds to reach each destination (each waypoint on a path).")]
    [Min(0.1f)]
    public float timeoutSeconds = 8f;

    public bool faceMovementDirection = true;

    [Tooltip("NPC only. After arriving, keep patrol/dialogue paused until the EventRunner " +
             "ends or another Move Character targets this NPC. Off = resume patrol immediately.")]
    public bool holdPositionUntilEventEnds = true;

    [Tooltip("When on, the character jumps while walking to the destination.")]
    public bool jumpDuringMove = false;

    [Tooltip("How fast the jump rises and falls (average rise speed, m/s). Does not change peak height.")]
    [Min(0.1f)]
    public float jumpSpeed = 7f;

    [Tooltip("Peak jump height in meters. Independent of Jump Speed.")]
    [Min(0.05f)]
    public float jumpHeight = 1.25f;

    [Tooltip("Gravity multiplier once the jump starts to come down. 1 = falls as it rises. 4 = falls twice as fast, for a heavy landing. Above 1 the move also waits for the landing.")]
    [Min(1f)]
    public float jumpFallGravity = 1f;

    [Tooltip("How many times to jump before/while finishing the move. Waits for ground between jumps.")]
    [Min(1)]
    public int jumpCount = 1;

    [Tooltip("Minimum grounded time between jumps.")]
    [Min(0.05f)]
    public float jumpGroundCooldown = 0.2f;

    float jumpLastHeight;
    bool jumpFalling;

    PlayerMotor boundPlayer;
    ScriptedNpcMotor boundNpc;
    bool channelHeld;
    bool holdingAfterArrive;
    EventRunner holdRunner;

    static readonly List<MoveCharacterAction> heldByEvents = new List<MoveCharacterAction>(8);

    public override string DisplayName
    {
        get
        {
            string dest = destinationMode switch
            {
                DestinationMode.Marker => destination != null ? destination.name : "?",
                DestinationMode.RelativeOffset =>
                    $"rel ({relativeOffset.x:0.#},{relativeOffset.y:0.#},{relativeOffset.z:0.#})",
                DestinationMode.WaypointPath => DescribeWaypointPath(),
                _ => $"({worldPosition.x:0.#},{worldPosition.z:0.#})",
            };
            string hold = holdPositionUntilEventEnds ? " hold" : "";
            string jump = jumpDuringMove ? $" jump×{Mathf.Max(1, jumpCount)}" : "";
            return $"Move Character → {dest}{jump}{hold}";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        ClearLocalBindings();

        if (!character.TryResolve(out Transform body, out PlayerMotor playerMotor, out ScriptedNpcMotor npcMotor, out string failure))
        {
            ctx?.RequestStop(failure);
            yield break;
        }

        if (!TryBuildPath(body, out List<Vector3> path, out string destFail))
        {
            ctx?.RequestStop(destFail);
            yield break;
        }

        bool startedChannel = false;
        bool arrivedFinal = false;
        int jumpsDone = 0;
        float sinceJump = jumpGroundCooldown;
        int jumpsNeeded = jumpDuringMove ? Mathf.Max(1, jumpCount) : 0;
        PlayerJump playerJump = null;
        float? savedPlayerGravity = null;
        float? savedNpcGravity = null;

        try
        {
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 dest = path[i];

                // A roll, an attack or a knockback must not cancel the whole event.
                if (playerMotor != null)
                    yield return WaitForFreeBody(playerMotor, ctx);
                if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                    yield break;

                dest.y = body.position.y;

                if (!StartLeg(dest, playerMotor, npcMotor, ctx, ref startedChannel))
                    yield break;

                if (playerJump == null && boundPlayer != null)
                    playerJump = boundPlayer.jump != null ? boundPlayer.jump : boundPlayer.GetComponent<PlayerJump>();

                ctx?.Log(
                    path.Count > 1
                        ? $"Character move WP {i + 1}/{path.Count} → ({dest.x:0.0}, {dest.z:0.0})."
                        : $"Character move → ({dest.x:0.0}, {dest.z:0.0}) speed={speed:0.0} stop={stopDistance:0.00}.");

                bool arrived = false;
                float elapsed = 0f;

                while (true)
                {
                    if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                        yield break;

                    sinceJump += Time.deltaTime;
                    TryScriptedJump(
                        ref jumpsDone,
                        jumpsNeeded,
                        ref sinceJump,
                        playerJump,
                        boundNpc,
                        ref savedPlayerGravity,
                        ref savedNpcGravity);
                    ApplyFallGravity(body, playerJump, boundNpc, savedPlayerGravity, savedNpcGravity);
                    RestoreJumpGravityIfLanded(
                        playerJump,
                        boundNpc,
                        ref savedPlayerGravity,
                        ref savedNpcGravity);

                    if (boundPlayer != null)
                    {
                        if (!boundPlayer.IsScriptedMoving)
                        {
                            if (boundPlayer.ScriptedMoveArrived)
                            {
                                arrived = true;
                                break;
                            }

                            ctx?.RequestStop("character move ended without arrival");
                            yield break;
                        }
                    }
                    else if (boundNpc != null)
                    {
                        if (!boundNpc.IsScriptedMoving)
                        {
                            if (boundNpc.ScriptedMoveArrived)
                            {
                                arrived = true;
                                break;
                            }

                            ctx?.RequestStop("character move ended without arrival");
                            yield break;
                        }
                    }
                    else
                    {
                        yield break;
                    }

                    elapsed += Time.deltaTime;
                    if (elapsed >= timeoutSeconds && boundPlayer != null)
                    {
                        // The player can be anywhere when an event starts (on a crate, behind a
                        // prop). The rest of the event still has to run.
                        Debug.LogWarning(
                            $"[Event:{(ctx?.Runner != null ? ctx.Runner.name : "?")}] {DisplayName}: the player did not " +
                            "arrive in time. The event goes on from here.",
                            ctx?.Runner);
                        boundPlayer.EndScriptedMove(this);
                        arrived = true;
                        break;
                    }

                    if (elapsed >= timeoutSeconds)
                    {
                        ctx?.RequestStop(
                            path.Count > 1
                                ? $"character move timed out on WP {i + 1}/{path.Count}"
                                : "character move timed out");
                        yield break;
                    }

                    yield return null;
                }

                if (!arrived)
                    yield break;

                bool last = i >= path.Count - 1;
                if (last)
                {
                    // Finish remaining jumps after arrival (short move / already at dest).
                    while (jumpsDone < jumpsNeeded)
                    {
                        if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                            yield break;

                        sinceJump += Time.deltaTime;
                        if (!TryScriptedJump(
                                ref jumpsDone,
                                jumpsNeeded,
                                ref sinceJump,
                                playerJump,
                                boundNpc,
                                ref savedPlayerGravity,
                                ref savedNpcGravity))
                        {
                            yield return null;
                            continue;
                        }

                        float airWait = 0f;
                        while (airWait < timeoutSeconds)
                        {
                            if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                                yield break;
                            if (IsJumpBodyGrounded(playerJump, boundNpc))
                            {
                                RestoreJumpGravityIfLanded(
                                    playerJump,
                                    boundNpc,
                                    ref savedPlayerGravity,
                                    ref savedNpcGravity);
                                break;
                            }
                            airWait += Time.deltaTime;
                            yield return null;
                        }
                    }

                    // A heavy landing is part of the move: do not hand over in mid-air.
                    float landWait = 0f;
                    while (jumpFallGravity > 1f && jumpsNeeded > 0 && landWait < timeoutSeconds &&
                           !IsJumpBodyGrounded(playerJump, boundNpc))
                    {
                        if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                            yield break;
                        ApplyFallGravity(body, playerJump, boundNpc, savedPlayerGravity, savedNpcGravity);
                        landWait += Time.deltaTime;
                        yield return null;
                    }

                    arrivedFinal = true;
                    ctx?.Log(
                        path.Count > 1
                            ? $"Character move finished path ({path.Count} waypoints)."
                            : "Character move arrived.");
                    yield break;
                }

                if (waypointPauseSeconds > 0f)
                {
                    float wait = 0f;
                    while (wait < waypointPauseSeconds)
                    {
                        if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                            yield break;
                        wait += Time.deltaTime;
                        yield return null;
                    }
                }
            }
        }
        finally
        {
            RestoreJumpGravity(playerJump, boundNpc, ref savedPlayerGravity, ref savedNpcGravity);

            bool keepHold = arrivedFinal &&
                            boundNpc != null &&
                            holdPositionUntilEventEnds &&
                            ctx != null &&
                            ctx.Runner != null &&
                            !ctx.IsCancelled &&
                            !ctx.StopRequested;

            if (keepHold)
                BeginHoldAfterArrive(ctx.Runner);
            else
                ReleaseChannel();
        }
    }

    /// <summary>
    /// Waits until combat no longer moves the player. An event that holds player control takes the
    /// body at once; any other waits for the action to end.
    /// </summary>
    public static IEnumerator WaitForFreeBody(PlayerMotor motor, EventContext ctx, float timeout = 3f)
    {
        var combat = motor != null ? motor.GetComponent<PlayerCombatController>() : null;
        if (combat == null)
            yield break;

        bool takeOver = ctx?.Runner != null && ctx.Runner.seizesPlayerControl;
        float waited = 0f;
        while (!combat.IsFreeForEvent(takeOver) && waited < timeout)
        {
            if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                yield break;
            waited += Time.deltaTime;
            yield return null;
        }
    }

    bool StartLeg(
        Vector3 dest,
        PlayerMotor playerMotor,
        ScriptedNpcMotor npcMotor,
        EventContext ctx,
        ref bool startedChannel)
    {
        bool started;
        if (playerMotor != null)
        {
            started = playerMotor.TryBeginScriptedMove(dest, speed, stopDistance, faceMovementDirection, this);
            if (started)
            {
                boundPlayer = playerMotor;
                channelHeld = true;
                startedChannel = true;
            }
        }
        else
        {
            if (!startedChannel)
            {
                ReleaseHeldSeizeForMotor(npcMotor);

                if (!npcMotor.TrySeize(this))
                {
                    ctx?.RequestStop("NPC is busy (another event holds it)");
                    return false;
                }
            }

            started = npcMotor.TryBeginScriptedMove(dest, speed, stopDistance, faceMovementDirection, this);
            if (started)
            {
                boundNpc = npcMotor;
                channelHeld = true;
                startedChannel = true;
            }
            else if (!startedChannel)
            {
                npcMotor.ReleaseSeize(this);
            }
        }

        if (!started)
        {
            ctx?.RequestStop("character move rejected (busy or combat locomotion)");
            return false;
        }

        return true;
    }

    public override void Cancel(EventContext ctx)
    {
        ReleaseChannel();
    }

    public static void ReleaseHeldForRunner(EventRunner runner)
    {
        if (runner == null || heldByEvents.Count == 0)
            return;

        for (int i = heldByEvents.Count - 1; i >= 0; i--)
        {
            var action = heldByEvents[i];
            if (action == null || action.holdRunner != runner)
                continue;
            action.ReleaseChannel();
        }
    }

    static void ReleaseHeldSeizeForMotor(ScriptedNpcMotor motor)
    {
        if (motor == null || heldByEvents.Count == 0)
            return;

        for (int i = heldByEvents.Count - 1; i >= 0; i--)
        {
            var action = heldByEvents[i];
            if (action == null || action.boundNpc != motor)
                continue;
            action.ReleaseChannel();
        }
    }

    void BeginHoldAfterArrive(EventRunner runner)
    {
        if (boundNpc == null)
        {
            ReleaseChannel();
            return;
        }

        // Stop walking; keep seize so AmbientNpc patrol stays paused.
        boundNpc.EndScriptedMove(this);
        holdingAfterArrive = true;
        holdRunner = runner;
        if (!heldByEvents.Contains(this))
            heldByEvents.Add(this);

        // channelHeld stays true so ReleaseChannel still clears seize later.
    }

    void ReleaseChannel()
    {
        heldByEvents.Remove(this);
        holdRunner = null;
        holdingAfterArrive = false;

        if (!channelHeld)
        {
            ClearLocalBindings();
            return;
        }

        if (boundPlayer != null)
            boundPlayer.EndScriptedMove(this);
        if (boundNpc != null)
        {
            boundNpc.EndScriptedMove(this);
            boundNpc.ReleaseSeize(this);
        }

        ClearLocalBindings();
    }

    void ClearLocalBindings()
    {
        boundPlayer = null;
        boundNpc = null;
        channelHeld = false;
        holdingAfterArrive = false;
        holdRunner = null;
    }

    /// <summary>
    /// Resolves a single walk target. Legacy actions with a Destination Transform and
    /// mode still at WorldPosition keep using the marker.
    /// </summary>
    public bool TryResolveDestination(Transform body, out Vector3 dest, out string failure)
    {
        if (!TryBuildPath(body, out List<Vector3> path, out failure) || path.Count == 0)
        {
            dest = default;
            return false;
        }

        dest = path[path.Count - 1];
        return true;
    }

    public bool TryBuildPath(Transform body, out List<Vector3> path, out string failure)
    {
        path = new List<Vector3>(8);
        failure = null;

        if (body == null)
        {
            failure = "character body missing";
            return false;
        }

        DestinationMode mode = destinationMode;
        if (mode == DestinationMode.WorldPosition && destination != null)
            mode = DestinationMode.Marker;

        switch (mode)
        {
            case DestinationMode.Marker:
                if (destination == null)
                {
                    failure = "Move Character Marker mode needs a Destination Transform";
                    return false;
                }
                path.Add(destination.position);
                return true;

            case DestinationMode.RelativeOffset:
                path.Add(body.position + relativeOffset);
                return true;

            case DestinationMode.WaypointPath:
                if (waypoints == null || waypoints.Length == 0)
                {
                    failure = "Move Character Waypoint Path needs at least one Transform";
                    return false;
                }

                for (int i = 0; i < waypoints.Length; i++)
                {
                    if (waypoints[i] != null)
                        path.Add(waypoints[i].position);
                }

                if (path.Count == 0)
                {
                    failure = "Move Character Waypoint Path has no valid Transforms";
                    return false;
                }

                return true;

            default:
                path.Add(worldPosition);
                return true;
        }
    }

    bool TryScriptedJump(
        ref int jumpsDone,
        int jumpsNeeded,
        ref float sinceJump,
        PlayerJump playerJump,
        ScriptedNpcMotor npcMotor,
        ref float? savedPlayerGravity,
        ref float? savedNpcGravity)
    {
        if (jumpsDone >= jumpsNeeded)
            return false;
        if (sinceJump < jumpGroundCooldown)
            return false;
        if (!IsJumpBodyGrounded(playerJump, npcMotor))
            return false;

        float baseGravity = playerJump != null && playerJump.motor != null
            ? playerJump.motor.gravity
            : npcMotor != null ? npcMotor.gravity : -20f;
        // Height from jumpHeight; jumpSpeed only shortens/lengthens rise+fall.
        float launch = ResolveJumpLaunch(baseGravity, out float gravityDuringJump);

        bool ok = false;
        if (playerJump != null && playerJump.motor != null)
        {
            if (!savedPlayerGravity.HasValue)
                savedPlayerGravity = playerJump.motor.gravity;
            playerJump.motor.gravity = -Mathf.Abs(gravityDuringJump);
            ok = playerJump.ForceJump(launch);
            if (!ok)
                playerJump.motor.gravity = savedPlayerGravity.Value;
        }
        else if (npcMotor != null)
        {
            if (!savedNpcGravity.HasValue)
                savedNpcGravity = npcMotor.gravity;
            npcMotor.gravity = -Mathf.Abs(gravityDuringJump);
            ok = npcMotor.ForceJump(launch);
            if (!ok)
                npcMotor.gravity = savedNpcGravity.Value;
        }

        if (!ok)
            return false;

        jumpsDone++;
        sinceJump = 0f;
        jumpFalling = false;
        jumpLastHeight = float.NegativeInfinity;
        return true;
    }

    /// <summary>Raises gravity once per jump, on the first frame the body comes down.</summary>
    void ApplyFallGravity(
        Transform body,
        PlayerJump playerJump,
        ScriptedNpcMotor npcMotor,
        float? savedPlayerGravity,
        float? savedNpcGravity)
    {
        // Saved gravity means that a scripted jump is in progress.
        if (jumpFallGravity <= 1f || jumpFalling || (!savedPlayerGravity.HasValue && !savedNpcGravity.HasValue))
            return;

        float height = body.position.y;
        bool descending = height < jumpLastHeight - 0.0001f;
        jumpLastHeight = height;
        if (!descending)
            return;

        jumpFalling = true;
        if (savedPlayerGravity.HasValue && playerJump != null && playerJump.motor != null)
            playerJump.motor.gravity *= jumpFallGravity;
        else if (savedNpcGravity.HasValue && npcMotor != null)
            npcMotor.gravity *= jumpFallGravity;
    }

    /// <summary>
    /// Peak height from <see cref="jumpHeight"/>. <see cref="jumpSpeed"/> is average
    /// rise speed (m/s): higher = snappier up/down, same apex.
    /// </summary>
    float ResolveJumpLaunch(float baseGravity, out float gravityDuringJump)
    {
        float height = Mathf.Max(0.05f, jumpHeight);
        float riseSpeed = Mathf.Max(0.25f, jumpSpeed);
        float tApex = height / riseSpeed;
        float gAbs = Mathf.Abs(baseGravity);
        if (gAbs < 0.01f)
            gAbs = 20f;

        // Same peak height; stronger |g| + higher launch = faster rise/fall.
        gravityDuringJump = Mathf.Clamp(
            2f * height / (tApex * tApex),
            gAbs * 0.25f,
            gAbs * 12f);
        return Mathf.Sqrt(2f * gravityDuringJump * height);
    }

    void RestoreJumpGravityIfLanded(
        PlayerJump playerJump,
        ScriptedNpcMotor npcMotor,
        ref float? savedPlayerGravity,
        ref float? savedNpcGravity)
    {
        if (!IsJumpBodyGrounded(playerJump, npcMotor))
            return;
        RestoreJumpGravity(playerJump, npcMotor, ref savedPlayerGravity, ref savedNpcGravity);
    }

    static void RestoreJumpGravity(
        PlayerJump playerJump,
        ScriptedNpcMotor npcMotor,
        ref float? savedPlayerGravity,
        ref float? savedNpcGravity)
    {
        if (savedPlayerGravity.HasValue && playerJump != null && playerJump.motor != null)
            playerJump.motor.gravity = savedPlayerGravity.Value;
        savedPlayerGravity = null;

        if (savedNpcGravity.HasValue && npcMotor != null)
            npcMotor.gravity = savedNpcGravity.Value;
        savedNpcGravity = null;
    }

    static bool IsJumpBodyGrounded(PlayerJump playerJump, ScriptedNpcMotor npcMotor)
    {
        if (playerJump != null)
            return playerJump.IsGrounded;
        if (npcMotor != null)
            return npcMotor.IsGrounded;
        return false;
    }

    string DescribeWaypointPath()
    {
        int n = 0;
        if (waypoints != null)
        {
            for (int i = 0; i < waypoints.Length; i++)
            {
                if (waypoints[i] != null)
                    n++;
            }
        }

        if (n == 0)
            return "WP (?)";
        if (n == 1 && waypoints != null)
        {
            for (int i = 0; i < waypoints.Length; i++)
            {
                if (waypoints[i] != null)
                    return waypoints[i].name;
            }
        }

        string last = "?";
        if (waypoints != null)
        {
            for (int i = waypoints.Length - 1; i >= 0; i--)
            {
                if (waypoints[i] != null)
                {
                    last = waypoints[i].name;
                    break;
                }
            }
        }

        return $"WP×{n} → {last}";
    }
}
