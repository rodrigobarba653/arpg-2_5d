using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Shared NavMesh steering for enemies. EnemyMotor still owns the body;
/// this only picks a walkable move direction toward a goal.
/// </summary>
public static class EnemyNavigation
{
    const float RepathSqr = 0.25f;
    const float DesiredMinSqr = 0.0004f;
    const float MaxSampleDrift = 0.85f;
    static readonly float[] SampleRadii = { 0.45f, 0.9f, 1.6f, 2.5f };
    static readonly RaycastHit[] Hits = new RaycastHit[24];
    static readonly NavMeshPath SharedPath = new NavMeshPath();

    public static bool HasAgent(EnemyMotor motor)
    {
        return motor != null
            && motor.agent != null
            && motor.agent.enabled
            && motor.agent.isOnNavMesh;
    }

    public static bool SampleReachable(Vector3 worldPos, out Vector3 hit)
    {
        return SampleReachableFrom(worldPos, worldPos, out hit);
    }

    /// <summary>
    /// Pick a NavMesh point near <paramref name="intended"/> that is actually on
    /// the intended side of walls (not snapped through a thin collider toward <paramref name="from"/>).
    /// </summary>
    public static bool SampleReachableFrom(Vector3 from, Vector3 intended, out Vector3 hit)
    {
        hit = intended;
        bool any = false;
        Vector3 best = intended;
        float bestScore = float.PositiveInfinity;

        for (int r = 0; r < SampleRadii.Length; r++)
        {
            if (!NavMesh.SamplePosition(intended, out NavMeshHit nh, SampleRadii[r], NavMesh.AllAreas))
                continue;

            Vector3 candidate = nh.position;
            float drift = PlanarDistance(candidate, intended);
            if (drift > Mathf.Max(MaxSampleDrift, SampleRadii[r] * 0.65f))
                continue;

            // Reject samples that sit on the opposite side of a wall from the intended point.
            if (PhysicsBlocked(intended + Vector3.up * 0.4f, candidate + Vector3.up * 0.4f))
                continue;

            float pathCost = PathLength(from, candidate);
            if (float.IsInfinity(pathCost))
                continue;

            // Prefer little drift, then shorter path.
            float score = drift * 10f + pathCost * 0.05f;
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
                any = true;
            }

            // Tight sample with a valid path is good enough.
            if (drift < 0.35f && r <= 1)
            {
                hit = candidate;
                return true;
            }
        }

        if (any)
        {
            hit = best;
            return true;
        }

        // Last resort: plain sample, still reject hard wall snaps toward the seeker.
        if (NavMesh.SamplePosition(intended, out NavMeshHit fallback, 2.5f, NavMesh.AllAreas))
        {
            Vector3 candidate = fallback.position;
            if (PlanarDistance(candidate, intended) <= 1.25f
                && !PhysicsBlocked(intended + Vector3.up * 0.4f, candidate + Vector3.up * 0.4f))
            {
                hit = candidate;
                return true;
            }
        }

        hit = intended;
        return false;
    }

    /// <summary>
    /// Steer toward a world goal. Returns false when the enemy should stop
    /// (no useful path / blocked) instead of grinding into a wall.
    /// </summary>
    public static bool TrySteer(EnemyMotor motor, Vector3 selfPos, Vector3 worldGoal, out Vector3 moveDir)
    {
        moveDir = Vector3.zero;
        if (motor == null)
            return false;

        Vector3 goal = worldGoal;
        bool sampled = SampleReachableFrom(selfPos, worldGoal, out goal);

        if (HasAgent(motor))
        {
            if (!sampled)
            {
                motor.agent.ResetPath();
                return false;
            }

            return SteerAgentToward(motor.agent, selfPos, goal, out moveDir);
        }

        // No NavMesh: avoid driving straight into colliders.
        Vector3 flat = worldGoal - selfPos;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.0001f)
            return false;

        if (TryUnblockedDir(motor, selfPos, flat.normalized, out moveDir))
            return true;

        return false;
    }

    /// <summary>
    /// Path around obstacles without SampleReachableFrom's wall-side rejection.
    /// Used when LOS is blocked and we have no last-seen crumb yet — destination
    /// snaps to the nearest walkable point, and we follow path corners around doors.
    /// </summary>
    public static bool TrySteerCornersOnly(EnemyMotor motor, Vector3 selfPos, Vector3 worldGoal, out Vector3 moveDir)
    {
        moveDir = Vector3.zero;
        if (motor == null)
            return false;

        Vector3 goal = worldGoal;
        if (NavMesh.SamplePosition(worldGoal, out NavMeshHit gh, 2.5f, NavMesh.AllAreas))
            goal = gh.position;

        if (HasAgent(motor))
            return SteerAgentToward(motor.agent, selfPos, goal, out moveDir);

        Vector3 flat = goal - selfPos;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.0001f)
            return false;

        return TryUnblockedDir(motor, selfPos, flat.normalized, out moveDir);
    }

    static bool SteerAgentToward(NavMeshAgent agent, Vector3 selfPos, Vector3 goal, out Vector3 moveDir)
    {
        moveDir = Vector3.zero;

        if (!agent.hasPath
            || agent.pathStatus == NavMeshPathStatus.PathInvalid
            || (agent.destination - goal).sqrMagnitude > RepathSqr)
        {
            agent.SetDestination(goal);
        }

        if (agent.pathStatus == NavMeshPathStatus.PathInvalid)
        {
            agent.ResetPath();
            return false;
        }

        // Follow the next path corner when desiredVelocity is sleepy near walls.
        if (agent.hasPath && agent.path != null && agent.path.corners != null
            && agent.path.corners.Length >= 2)
        {
            Vector3 corner = NextCorner(selfPos, agent.path.corners);
            Vector3 toCorner = corner - selfPos;
            toCorner.y = 0f;
            if (toCorner.sqrMagnitude > 0.0004f)
            {
                moveDir = toCorner.normalized;
                return true;
            }
        }

        Vector3 desired = agent.desiredVelocity;
        desired.y = 0f;
        if (desired.sqrMagnitude > DesiredMinSqr)
        {
            moveDir = desired.normalized;
            return true;
        }

        if (agent.pathPending
            || agent.pathStatus == NavMeshPathStatus.PathPartial
            || agent.hasPath)
        {
            return false;
        }

        return false;
    }

    public static void ResetPath(EnemyMotor motor)
    {
        if (HasAgent(motor))
            motor.agent.ResetPath();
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

    public static float PathLength(Vector3 from, Vector3 to)
    {
        if (!NavMesh.SamplePosition(from, out NavMeshHit aHit, 2.5f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(to, out NavMeshHit bHit, 2.5f, NavMesh.AllAreas))
            return float.PositiveInfinity;

        if (!NavMesh.CalculatePath(aHit.position, bHit.position, NavMesh.AllAreas, SharedPath)
            || SharedPath.status == NavMeshPathStatus.PathInvalid
            || SharedPath.corners == null
            || SharedPath.corners.Length < 2)
            return float.PositiveInfinity;

        float len = 0f;
        for (int i = 1; i < SharedPath.corners.Length; i++)
            len += Vector3.Distance(SharedPath.corners[i - 1], SharedPath.corners[i]);
        return len;
    }

    public static bool TryUnblockedDir(EnemyMotor motor, Vector3 selfPos, Vector3 desired, out Vector3 moveDir)
    {
        moveDir = Vector3.zero;
        desired.y = 0f;
        if (desired.sqrMagnitude < 0.0001f)
            return false;
        desired.Normalize();

        float body = 0.25f;
        float probe = 0.65f;
        if (motor != null && motor.controller != null)
        {
            float scale = Mathf.Max(motor.transform.lossyScale.x, motor.transform.lossyScale.z);
            body = motor.controller.radius * scale + 0.08f;
            probe = Mathf.Max(0.45f, body + 0.35f);
        }

        if (!Blocked(selfPos, desired, body, probe, motor != null ? motor.transform : null))
        {
            moveDir = desired;
            return true;
        }

        for (int i = 1; i <= 4; i++)
        {
            float yaw = 30f * i;
            Vector3 left = Quaternion.AngleAxis(-yaw, Vector3.up) * desired;
            if (!Blocked(selfPos, left, body, probe, motor != null ? motor.transform : null))
            {
                moveDir = left;
                return true;
            }

            Vector3 right = Quaternion.AngleAxis(yaw, Vector3.up) * desired;
            if (!Blocked(selfPos, right, body, probe, motor != null ? motor.transform : null))
            {
                moveDir = right;
                return true;
            }
        }

        return false;
    }

    static Vector3 NextCorner(Vector3 selfPos, Vector3[] corners)
    {
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 delta = corners[i] - selfPos;
            delta.y = 0f;
            if (delta.sqrMagnitude > 0.12f * 0.12f)
                return corners[i];
        }

        return corners[corners.Length - 1];
    }

    static bool PhysicsBlocked(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float dist = delta.magnitude;
        if (dist < 0.05f)
            return false;

        return Physics.Raycast(
            from,
            delta / dist,
            out _,
            dist,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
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

    static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
