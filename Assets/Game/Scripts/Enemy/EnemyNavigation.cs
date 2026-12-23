using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Thin adapter between EnemyAI (what to do), NavMeshAgent (how to get there) and
/// EnemyMotor (the only thing that moves the body). The agent owns pathfinding,
/// corners, steering and avoidance; this class hands it destinations, reads its state
/// and passes agent.desiredVelocity to the motor. Physics probing (TryUnblockedDir)
/// is only for scenes / agents without a usable NavMesh and for combat strafing.
/// </summary>
public static class EnemyNavigation
{
    public enum NavStatus
    {
        /// <summary>No agent, agent disabled, or the scene has no baked NavMesh.</summary>
        NoNavMesh,
        /// <summary>Agent enabled but not standing on the NavMesh (EnemyMotor retries placement).</summary>
        OffNavMesh,
        /// <summary>Path requested, not computed yet, or the agent has not built up a velocity.</summary>
        Pending,
        Moving,
        /// <summary>Goal not fully reachable: following the agent's partial path to the closest point.</summary>
        MovingPartial,
        Arrived,
        Invalid
    }

    const float RepathSqr = 0.25f;
    const float MinRepathInterval = 0.1f;
    const float DesiredMinSqr = 0.0004f;
    const float ArriveSlack = 0.05f;
    const float SnapRadius = 0.75f;
    static readonly RaycastHit[] Hits = new RaycastHit[24];
    static readonly NavMeshPath SharedPath = new NavMeshPath();

    /// <summary>Distance on the ground plane, ignoring height.</summary>
    public static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    public static bool HasAgent(EnemyMotor motor)
    {
        return motor != null
            && motor.agent != null
            && motor.agent.enabled
            && motor.agent.isOnNavMesh;
    }

    public static bool IsMoving(NavStatus status)
    {
        return status == NavStatus.Moving || status == NavStatus.MovingPartial;
    }

    public static bool UsesFallback(NavStatus status)
    {
        return status == NavStatus.NoNavMesh || status == NavStatus.OffNavMesh;
    }

    /// <summary>
    /// Request <paramref name="goal"/> from the agent and read back its desired velocity.
    /// Never moves anything. SetDestination is only called when the goal moved or the
    /// path was lost, and at most every <see cref="MinRepathInterval"/> seconds.
    /// </summary>
    public static NavStatus Navigate(EnemyMotor motor, Vector3 goal, out Vector3 desiredVelocity)
    {
        desiredVelocity = Vector3.zero;

        NavStatus status;
        if (motor == null || motor.agent == null || !motor.agent.enabled)
            status = NavStatus.NoNavMesh;
        else if (!motor.agent.isOnNavMesh)
            status = NavStatus.OffNavMesh;
        else
            status = ReadAgent(motor, goal, out desiredVelocity);

        EnemyNavigationDebug.For(motor)?.RecordNav(status, goal, desiredVelocity);
        return status;
    }

    static NavStatus ReadAgent(EnemyMotor motor, Vector3 goal, out Vector3 desiredVelocity)
    {
        desiredVelocity = Vector3.zero;
        NavMeshAgent agent = motor.agent;

        RequestDestination(motor, agent, goal);

        if (agent.pathPending && !agent.hasPath)
            return NavStatus.Pending;

        if (agent.pathStatus == NavMeshPathStatus.PathInvalid)
            return NavStatus.Invalid;

        // A partial path ends against whatever blocks it (closed door, wall). A body wider
        // than the agent can never reach that last point: stop there instead of pushing.
        if (agent.pathStatus == NavMeshPathStatus.PathPartial && !agent.pathPending && agent.hasPath)
        {
            float skin = motor.controller != null ? motor.controller.skinWidth : 0f;
            float bodyExcess = Mathf.Max(0f, motor.BodyRadius + skin - motor.AvoidanceRadius);
            if (agent.remainingDistance <= agent.stoppingDistance + ArriveSlack + bodyExcess)
                return NavStatus.Arrived;
        }

        Vector3 desired = agent.desiredVelocity;
        desired.y = 0f;
        if (desired.sqrMagnitude > DesiredMinSqr)
        {
            desiredVelocity = desired;
            return agent.pathStatus == NavMeshPathStatus.PathPartial
                ? NavStatus.MovingPartial
                : NavStatus.Moving;
        }

        if (!agent.pathPending && agent.hasPath
            && agent.remainingDistance <= agent.stoppingDistance + ArriveSlack)
            return NavStatus.Arrived;

        return NavStatus.Pending;
    }

    static void RequestDestination(EnemyMotor motor, NavMeshAgent agent, Vector3 goal)
    {
        bool goalMoved = !motor.navHasRequest || (motor.navRequestedGoal - goal).sqrMagnitude > RepathSqr;
        bool lostPath = !agent.hasPath && !agent.pathPending;
        if (!goalMoved && !lostPath)
            return;

        if (motor.navHasRequest && EnemyClock.time - motor.navLastRepathTime < MinRepathInterval)
            return;

        motor.navRequestedGoal = goal;
        motor.navHasRequest = true;
        motor.navLastRepathTime = EnemyClock.time;
        agent.SetDestination(goal);
    }

    /// <summary>
    /// Navigation owns the motor this frame: request the goal and hand the agent's
    /// desired velocity to EnemyMotor. Pending / Arrived / Invalid stop the body
    /// (never a direct shove at the goal). NoNavMesh / OffNavMesh leave the motor
    /// untouched so the caller can pick its explicit fallback.
    /// </summary>
    public static NavStatus TryNavigate(EnemyMotor motor, Vector3 goal)
    {
        NavStatus status = Navigate(motor, goal, out Vector3 velocity);
        if (UsesFallback(status))
            return status;

        if (IsMoving(status))
            motor.SetMoveVelocity(velocity, motor.agent.speed);
        else
            motor.Stop();

        return status;
    }

    /// <summary>
    /// Direction-only steering for callers that set their own speed (Reaction step-back).
    /// Uses the agent's desired velocity; falls back to physics probes only without a NavMesh.
    /// Returns false only when the goal cannot be pathed or no free direction exists.
    /// </summary>
    public static bool TrySteer(EnemyMotor motor, Vector3 selfPos, Vector3 worldGoal, out Vector3 moveDir)
    {
        moveDir = Vector3.zero;
        if (motor == null)
            return false;

        NavStatus status = Navigate(motor, worldGoal, out Vector3 velocity);
        if (IsMoving(status))
        {
            moveDir = velocity.normalized;
            return true;
        }

        if (status == NavStatus.Pending || status == NavStatus.Arrived)
            return true;

        if (status == NavStatus.Invalid)
            return false;

        Vector3 flat = worldGoal - selfPos;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.0001f)
            return false;

        if (!TryUnblockedDir(motor, selfPos, flat.normalized, out moveDir))
            return false;

        EnemyNavigationDebug.For(motor)?.RecordFallback("TryUnblockedDir (no NavMesh)");
        return true;
    }

    /// <summary>Drop the current path; the next Navigate requests a fresh one.</summary>
    public static void ResetPath(EnemyMotor motor)
    {
        if (motor == null)
            return;
        if (HasAgent(motor))
            motor.agent.ResetPath();
        motor.ClearNavRequest();
    }

    /// <summary>Nearest NavMesh point within a short radius (no path query).</summary>
    public static bool SnapToNavMesh(Vector3 worldPos, out Vector3 hit)
    {
        if (NavMesh.SamplePosition(worldPos, out NavMeshHit nh, SnapRadius, NavMesh.AllAreas))
        {
            hit = nh.position;
            return true;
        }

        hit = worldPos;
        return false;
    }

    public static bool HasLineOfSight(Vector3 from, Vector3 to, Transform ignoreA = null, Transform ignoreB = null)
    {
        return !IsGeometryBlocked(from, to, ignoreA, ignoreB);
    }

    /// <summary>
    /// True when a non-trigger collider (mesh/box/etc.) sits between two points.
    /// Ignores floors, the two ignore transforms, players, and other enemies.
    /// Used to decide when chase should follow player breadcrumbs.
    /// </summary>
    public static bool IsGeometryBlocked(
        Vector3 from,
        Vector3 to,
        Transform ignoreA = null,
        Transform ignoreB = null)
    {
        // Chest height avoids false floor hits on uneven NavMesh.
        Vector3 a = from + Vector3.up * 1.1f;
        Vector3 b = to + Vector3.up * 1.1f;
        Vector3 delta = b - a;
        float dist = delta.magnitude;
        if (dist < 0.05f)
            return false;

        Vector3 dir = delta / dist;
        int count = Physics.RaycastNonAlloc(
            a,
            dir,
            Hits,
            dist,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
            Transform t = hit.transform;
            if (t == null)
                continue;
            if (ignoreA != null && (t == ignoreA || t.IsChildOf(ignoreA)))
                continue;
            if (ignoreB != null && (t == ignoreB || t.IsChildOf(ignoreB)))
                continue;
            if (t.GetComponentInParent<PlayerHealth>() != null)
                continue;
            if (t.CompareTag("Enemy") || t.GetComponentInParent<EnemyAI>() != null)
                continue;
            if (hit.normal.y > 0.45f)
                continue;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Path length between two points, infinite when the path does not get all the way there.
    /// Not for per-frame use (patrol resume only).
    /// </summary>
    public static float PathLength(Vector3 from, Vector3 to)
    {
        if (!NavMesh.SamplePosition(from, out NavMeshHit aHit, 2.5f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(to, out NavMeshHit bHit, 2.5f, NavMesh.AllAreas))
            return float.PositiveInfinity;

        // Already there: Unity gives no usable path between coincident points, which is not "unreachable".
        if ((aHit.position - bHit.position).sqrMagnitude < 0.01f)
            return 0f;

        if (!NavMesh.CalculatePath(aHit.position, bHit.position, NavMesh.AllAreas, SharedPath)
            || SharedPath.status != NavMeshPathStatus.PathComplete
            || SharedPath.corners == null
            || SharedPath.corners.Length < 2)
            return float.PositiveInfinity;

        float len = 0f;
        for (int i = 1; i < SharedPath.corners.Length; i++)
            len += Vector3.Distance(SharedPath.corners[i - 1], SharedPath.corners[i]);
        return len;
    }

    /// <summary>
    /// Physics-probe direction (straight, then ±30°..120°). For scenes without a NavMesh
    /// and for combat strafing, which deliberately does not path.
    /// </summary>
    public static bool TryUnblockedDir(EnemyMotor motor, Vector3 selfPos, Vector3 desired, out Vector3 moveDir)
    {
        moveDir = Vector3.zero;
        desired.y = 0f;
        if (desired.sqrMagnitude < 0.0001f)
            return false;
        desired.Normalize();

        Transform self = motor != null ? motor.transform : null;
        float body = 0.25f;
        float probe = 0.65f;
        if (motor != null && motor.controller != null)
        {
            body = motor.BodyRadius + 0.08f;
            probe = Mathf.Max(0.45f, body + 0.35f);
        }

        if (!Blocked(selfPos, desired, body, probe, self))
        {
            moveDir = desired;
            return true;
        }

        for (int i = 1; i <= 4; i++)
        {
            float yaw = 30f * i;
            Vector3 left = Quaternion.AngleAxis(-yaw, Vector3.up) * desired;
            if (!Blocked(selfPos, left, body, probe, self))
            {
                moveDir = left;
                return true;
            }

            Vector3 right = Quaternion.AngleAxis(yaw, Vector3.up) * desired;
            if (!Blocked(selfPos, right, body, probe, self))
            {
                moveDir = right;
                return true;
            }
        }

        return false;
    }

    static bool Blocked(Vector3 selfPos, Vector3 dir, float body, float probe, Transform self)
    {
        Vector3 origin = selfPos + Vector3.up * 0.4f + dir * body;
        int count = Physics.RaycastNonAlloc(
            origin,
            dir,
            Hits,
            probe,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Transform hit = Hits[i].transform;
            if (hit == null)
                continue;
            if (self != null && (hit == self || hit.IsChildOf(self)))
                continue;
            return true;
        }

        return false;
    }
}
