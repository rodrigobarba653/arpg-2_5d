using UnityEngine;

/// <summary>
/// Drives an enemy along a set of waypoints when EnemyAI says it's out of
/// combat. Add to the same GameObject as EnemyAI / EnemyMotor.
///
/// The AI calls Tick() each frame while in patrol mode; this component then
/// decides whether to move toward the next waypoint, wait, or sit idle.
/// </summary>
public class EnemyPatrol : MonoBehaviour
{
    public enum Mode
    {
        Loop,      // ... 0 → 1 → 2 → 0 → 1 → 2 ...
        PingPong,  // ... 0 → 1 → 2 → 1 → 0 → 1 → 2 ...
        Once       // ... 0 → 1 → 2 (stop)
    }

    [Header("Route")]
    [Tooltip("World-space waypoints visited in order. Empty array disables patrol.")]
    public Transform[] waypoints;

    public Mode mode = Mode.Loop;

    [Header("Behavior")]
    [Tooltip("How close (XZ) the enemy must be to a waypoint to consider it reached.")]
    public float arriveDistance = 0.5f;

    [Tooltip("Seconds to pause at each waypoint before moving to the next.")]
    public float waitAtWaypoint = 1.0f;

    [Tooltip("If true, the patrol restarts from waypoint 0 whenever AI re-enters " +
             "patrol mode (after chasing the player, etc). If false, resumes from " +
             "wherever it left off.")]
    public bool restartOnResume = false;

    [Tooltip("When returning from a chase/leash, pick the nearest reachable waypoint " +
             "by NavMesh path length (falls back to straight-line distance).")]
    public bool pickNearestOnReturn = true;

    [Tooltip("Seconds without advancing before giving up on the current waypoint and " +
             "trying the next one (blocked or unreachable). 0 = never give up.")]
    [Min(0f)]
    public float stuckTimeout = 2f;

    [Tooltip("Moving at least this far (XZ) counts as advancing and restarts the stuck timer.")]
    [Min(0.01f)]
    public float stuckMinProgress = 0.2f;

    [Header("Gizmos")]
    public bool drawGizmos = true;
    public Color gizmoColor = new Color(0.2f, 0.8f, 1f, 0.8f);

    int currentIndex;
    int pingPongDir = 1;
    float waitTimer;
    bool finished;
    bool wasActiveLastFrame;
    bool preferNearestNextResume;
    bool waitingAtWaypoint;
    float stuckTimer;
    Vector3 stuckAnchor;

    /// <summary>At least one waypoint is assigned; empty slots do not make a route.</summary>
    public bool HasRoute
    {
        get
        {
            if (waypoints == null)
                return false;
            for (int i = 0; i < waypoints.Length; i++)
                if (waypoints[i] != null)
                    return true;
            return false;
        }
    }

    /// <summary>True once a waypoint has been reached since patrol last resumed.</summary>
    public bool IsOnRoute { get; private set; }

    /// <summary>Centroid of valid waypoints, or this transform if none.</summary>
    public Vector3 GetHomePosition()
    {
        if (!HasRoute)
            return transform.position;

        Vector3 sum = Vector3.zero;
        int count = 0;
        for (int i = 0; i < waypoints.Length; i++)
        {
            if (waypoints[i] == null)
                continue;
            sum += waypoints[i].position;
            count++;
        }

        return count > 0 ? sum / count : transform.position;
    }

    /// <summary>
    /// Drive the motor toward the current waypoint, handle the wait, and
    /// advance when reached. Called by EnemyAI each frame while in patrol mode.
    /// </summary>
    public void Tick(Transform self, EnemyMotor motor)
    {
        if (!HasRoute || motor == null)
            return;

        // Detect "just resumed patrol" — optionally restart route or snap to nearest.
        if (!wasActiveLastFrame)
        {
            finished = false;
            waitTimer = 0f;
            waitingAtWaypoint = false;
            IsOnRoute = false;
            ResetStuck(self.position);
            // Drop the chase / return path so its "Arrived" is not read as this waypoint's.
            EnemyNavigation.ResetPath(motor);

            if (restartOnResume)
            {
                currentIndex = 0;
                pingPongDir = 1;
            }
            else if (preferNearestNextResume || pickNearestOnReturn)
            {
                SelectNearestWaypoint(motor.FeetPosition);
            }

            preferNearestNextResume = false;
        }
        wasActiveLastFrame = true;

        if (finished)
        {
            motor.Stop();
            EnemyNavigation.ResetPath(motor);
            return;
        }

        Transform wp = GetCurrentWaypoint();
        if (wp == null)
        {
            motor.Stop();
            AdvanceWaypoint();
            return;
        }

        Vector3 toWp = wp.position - self.position;
        toWp.y = 0f;
        float dist = toWp.magnitude;

        if (dist <= arriveDistance)
            waitingAtWaypoint = true;

        if (waitingAtWaypoint)
        {
            IsOnRoute = true;
            TickWait(self, motor);
            return;
        }

        if (TickStuck(self.position))
        {
            motor.Stop();
            EnemyNavigation.ResetPath(motor);
            AdvanceWaypoint();
            return;
        }

        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, wp.position);

        // End of the path but not within arriveDistance: the waypoint is off the NavMesh
        // or cut off. This is as close as it gets, so treat it as reached.
        if (status == EnemyNavigation.NavStatus.Arrived)
        {
            waitingAtWaypoint = true;
            return;
        }

        if (!EnemyNavigation.UsesFallback(status))
            return;

        // No usable NavMesh: physics-probed step toward the waypoint.
        if (EnemyNavigation.TryUnblockedDir(motor, self.position, toWp, out Vector3 moveDir))
            motor.SetMoveDirection(moveDir);
        else
            motor.Stop();
    }

    void TickWait(Transform self, EnemyMotor motor)
    {
        motor.Stop();
        EnemyNavigation.ResetPath(motor);

        waitTimer -= EnemyClock.deltaTime;
        if (waitTimer > 0f)
            return;

        AdvanceWaypoint();
        ResetStuck(self.position);
    }

    /// <summary>True once the body has gone stuckTimeout seconds without advancing.</summary>
    bool TickStuck(Vector3 position)
    {
        if (stuckTimeout <= 0f)
            return false;

        Vector3 moved = position - stuckAnchor;
        moved.y = 0f;
        if (moved.magnitude >= stuckMinProgress)
        {
            ResetStuck(position);
            return false;
        }

        stuckTimer += EnemyClock.deltaTime;
        if (stuckTimer < stuckTimeout)
            return false;

        ResetStuck(position);
        return true;
    }

    void ResetStuck(Vector3 position)
    {
        stuckTimer = 0f;
        stuckAnchor = position;
    }

    /// <summary>Called by EnemyAI when patrol stops (combat starts, etc).</summary>
    public void OnPatrolPaused()
    {
        wasActiveLastFrame = false;
    }

    /// <summary>
    /// Next resume should path to the nearest waypoint (leash / aborted chase).
    /// </summary>
    public void RequestNearestOnResume()
    {
        preferNearestNextResume = true;
        wasActiveLastFrame = false;
        IsOnRoute = false;
    }

    public void SelectNearestWaypoint(Vector3 from)
    {
        if (!HasRoute)
            return;

        int best = -1;
        float bestCost = float.PositiveInfinity;

        for (int i = 0; i < waypoints.Length; i++)
        {
            if (waypoints[i] == null)
                continue;

            float cost = EnemyNavigation.PathLength(from, waypoints[i].position);
            if (float.IsInfinity(cost))
            {
                Vector3 flat = waypoints[i].position - from;
                flat.y = 0f;
                cost = flat.magnitude + 1000f; // Prefer real paths over straight fallback.
            }

            if (cost < bestCost)
            {
                bestCost = cost;
                best = i;
            }
        }

        if (best >= 0)
            currentIndex = best;
    }

    Transform GetCurrentWaypoint()
    {
        currentIndex = Mathf.Clamp(currentIndex, 0, waypoints.Length - 1);
        return waypoints[currentIndex];
    }

    void AdvanceWaypoint()
    {
        waitTimer = waitAtWaypoint;
        waitingAtWaypoint = false;

        switch (mode)
        {
            case Mode.Loop:
                currentIndex = (currentIndex + 1) % waypoints.Length;
                break;

            case Mode.PingPong:
                if (waypoints.Length <= 1) { currentIndex = 0; break; }

                currentIndex += pingPongDir;

                if (currentIndex >= waypoints.Length)
                {
                    currentIndex = waypoints.Length - 2;
                    pingPongDir = -1;
                }
                else if (currentIndex < 0)
                {
                    currentIndex = 1;
                    pingPongDir = 1;
                }
                break;

            case Mode.Once:
                if (currentIndex < waypoints.Length - 1)
                    currentIndex++;
                else
                    finished = true;
                break;
        }
    }

    void OnDrawGizmos()
    {
        if (!drawGizmos || waypoints == null || waypoints.Length == 0) return;

        Gizmos.color = gizmoColor;

        for (int i = 0; i < waypoints.Length; i++)
        {
            if (waypoints[i] == null) continue;

            Gizmos.DrawWireSphere(waypoints[i].position, 0.25f);

            // Lines between waypoints
            if (i < waypoints.Length - 1 && waypoints[i + 1] != null)
                Gizmos.DrawLine(waypoints[i].position, waypoints[i + 1].position);
        }

        // Closing line for Loop / PingPong
        if (mode == Mode.Loop && waypoints.Length > 1 &&
            waypoints[0] != null && waypoints[waypoints.Length - 1] != null)
        {
            Gizmos.DrawLine(waypoints[waypoints.Length - 1].position, waypoints[0].position);
        }
    }
}
