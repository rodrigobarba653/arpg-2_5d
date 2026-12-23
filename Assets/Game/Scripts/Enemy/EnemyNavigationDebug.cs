using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Scene-view gizmos for enemy navigation. Read-only: never moves the enemy.
/// Add to an enemy and enable <see cref="showDebug"/> to compare the agent's plan
/// (path, steering target, desired velocity) against what EnemyMotor requested and
/// where the CharacterController actually went. Off by default; when off, navigation
/// records nothing and only a dictionary lookup remains.
/// </summary>
[DisallowMultipleComponent]
public class EnemyNavigationDebug : MonoBehaviour
{
    [Tooltip("Master switch. Off = no recording, no gizmos.")]
    public bool showDebug;

    [Header("Layers")]
    public bool drawPath = true;
    public bool drawSteering = true;
    public bool drawVelocities = true;
    public bool drawAgentPosition = true;
    public bool drawWallContacts = true;
    public bool drawLabel = true;

    [Header("Tuning")]
    [Min(0.1f)] public float vectorLength = 1f;
    [Min(0.1f)] public float contactMemory = 0.75f;

    struct Contact
    {
        public Vector3 point;
        public Vector3 normal;
        public float time;
    }

    static readonly Dictionary<EnemyMotor, EnemyNavigationDebug> Registry =
        new Dictionary<EnemyMotor, EnemyNavigationDebug>();

    EnemyMotor motor;
    EnemyAI ai;
    EnemyReactionChart reactions;

    EnemyNavigation.NavStatus lastStatus = EnemyNavigation.NavStatus.NoNavMesh;
    Vector3 lastGoal;
    Vector3 lastDesired;
    float navRecordedAt = -10f;
    string lastFallback;
    float fallbackAt = -10f;
    readonly List<Contact> contacts = new List<Contact>();

    /// <summary>Debug sink for this motor, or null when debug is off.</summary>
    public static EnemyNavigationDebug For(EnemyMotor m)
    {
        if (m == null || Registry.Count == 0)
            return null;
        return Registry.TryGetValue(m, out EnemyNavigationDebug d) && d.showDebug ? d : null;
    }

    void OnEnable()
    {
        motor = GetComponent<EnemyMotor>();
        ai = GetComponent<EnemyAI>();
        reactions = GetComponent<EnemyReactionChart>();
        if (motor != null)
            Registry[motor] = this;
    }

    void OnDisable()
    {
        if (motor != null && Registry.TryGetValue(motor, out EnemyNavigationDebug d) && d == this)
            Registry.Remove(motor);
    }

    public void RecordNav(EnemyNavigation.NavStatus status, Vector3 goal, Vector3 desiredVelocity)
    {
        lastStatus = status;
        lastGoal = goal;
        lastDesired = desiredVelocity;
        navRecordedAt = Time.time;
    }

    public void RecordFallback(string what)
    {
        lastFallback = what;
        fallbackAt = Time.time;
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (!showDebug || !drawWallContacts)
            return;
        // Floors and ramps are expected contacts; only side hits mean scraping.
        if (hit.normal.y > 0.45f)
            return;

        contacts.Add(new Contact { point = hit.point, normal = hit.normal, time = Time.time });
        if (contacts.Count > 64)
            contacts.RemoveAt(0);
    }

    int ContactsWithin(float seconds)
    {
        int n = 0;
        float since = Time.time - seconds;
        for (int i = 0; i < contacts.Count; i++)
        {
            if (contacts[i].time >= since)
                n++;
        }
        return n;
    }

    string ReactionState()
    {
        if (reactions == null)
            return "none";
        if (reactions.WantsDefend) return "Defend";
        if (reactions.CloseActive)
        {
            if (reactions.WantsCloseHold) return "Close Hold";
            if (reactions.WantsCloseStepBack) return "Close StepBack";
            if (reactions.WantsCloseMelee) return "Close Melee";
            if (reactions.WantsCloseShoot) return "Close Shoot";
            return "Close (idle)";
        }
        if (reactions.WantsHold) return "Hold";
        if (reactions.WantsStepBack) return "StepBack";
        if (reactions.WantsShoot) return "Shoot";
        return reactions.HasReaction ? "Press" : "none";
    }

    string Authority()
    {
        if (motor != null)
        {
            if (motor.suppressLocomotion) return "Special move (motor suppressed)";
            if (motor.IsInKnockback()) return "Knockback";
            if (motor.IsInHitStun()) return "HitStun";
            if (motor.IsMovementLocked()) return "Movement lock";
        }
        return ai != null ? ai.LocomotionOwner : "?";
    }

    void OnDrawGizmos()
    {
        if (!showDebug)
            return;

        if (motor == null)
            motor = GetComponent<EnemyMotor>();

        Vector3 self = transform.position;
        Vector3 lift = Vector3.up * 0.06f;
        // Navigation data goes stale when Reaction / combat owns the motor this frame.
        bool navFresh = Time.time - navRecordedAt < 0.25f;

        NavMeshAgent agent = motor != null ? motor.agent : null;
        bool agentLive = agent != null && agent.enabled && agent.isOnNavMesh;

        if (drawPath && agentLive && agent.hasPath)
        {
            Vector3[] corners = agent.path.corners;
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.9f);
            for (int i = 1; i < corners.Length; i++)
                Gizmos.DrawLine(corners[i - 1] + lift, corners[i] + lift);
            for (int i = 0; i < corners.Length; i++)
                Gizmos.DrawWireSphere(corners[i] + lift, 0.06f);

            // Agent destination (snapped) vs requested goal.
            Gizmos.color = Color.white;
            Gizmos.DrawWireCube(agent.destination + lift, Vector3.one * 0.2f);
        }

        if (drawPath && navFresh)
        {
            Gizmos.color = new Color(1f, 1f, 1f, 0.4f);
            Gizmos.DrawWireSphere(lastGoal + lift, 0.18f);
        }

        if (drawSteering && agentLive && agent.hasPath)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(agent.steeringTarget + lift, 0.08f);
            Gizmos.DrawLine(self + lift, agent.steeringTarget + lift);
        }

        if (drawVelocities)
        {
            Vector3 up = Vector3.up * 0.3f;

            // Desired velocity from the agent (cyan).
            if (agentLive)
                DrawVector(self + up + Vector3.up * 0.08f, agent.desiredVelocity, Color.cyan);

            // Velocity requested to EnemyMotor (green).
            if (motor != null)
                DrawVector(self + up, motor.RequestedVelocity, Color.green);

            // Real physical displacement after collisions (red).
            if (motor != null && motor.controller != null)
                DrawVector(self + up + Vector3.up * 0.04f, motor.controller.velocity, Color.red);
        }

        if (drawAgentPosition && agentLive)
        {
            Vector3 ap = agent.nextPosition;
            Gizmos.color = new Color(1f, 0.55f, 0f);
            Gizmos.DrawWireCube(ap + lift, new Vector3(0.12f, 0.02f, 0.12f));
            Gizmos.DrawLine(self + lift, ap + lift);

            // Physical body position.
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(self + lift, new Vector3(0.16f, 0.02f, 0.16f));
        }

        if (drawWallContacts)
        {
            float now = Time.time;
            for (int i = 0; i < contacts.Count; i++)
            {
                float age = now - contacts[i].time;
                if (age > contactMemory)
                    continue;
                float a = 1f - age / contactMemory;
                Gizmos.color = new Color(1f, 0.1f, 0.1f, a);
                Gizmos.DrawSphere(contacts[i].point, 0.05f);
                Gizmos.DrawLine(contacts[i].point, contacts[i].point + contacts[i].normal * 0.3f);
            }
        }

#if UNITY_EDITOR
        if (!drawLabel)
            return;

        float drift = 0f;
        string pathState = "no agent";
        if (agentLive)
        {
            Vector3 d = agent.nextPosition - self;
            d.y = 0f;
            drift = d.magnitude;
            pathState = agent.pathPending ? "pending" : agent.hasPath ? agent.pathStatus.ToString() : "no path";
        }
        else if (agent != null && agent.enabled)
            pathState = "off NavMesh";

        string fallback = Time.time - fallbackAt < 0.5f ? lastFallback : "-";
        string nav = navFresh ? lastStatus.ToString() : "idle (not navigating)";
        UnityEditor.Handles.Label(self + Vector3.up * 1.4f,
            $"owner: {Authority()}\n" +
            $"reaction: {ReactionState()}\n" +
            $"nav: {nav}  path: {pathState}\n" +
            $"fallback: {fallback}\n" +
            $"wall hits/s: {ContactsWithin(1f)}  agent drift: {drift:0.00}m");
#endif
    }

    void DrawVector(Vector3 from, Vector3 v, Color c)
    {
        v.y = 0f;
        if (v.sqrMagnitude < 0.0001f)
            return;
        Gizmos.color = c;
        Gizmos.DrawLine(from, from + v.normalized * Mathf.Min(vectorLength, v.magnitude * 0.3f));
    }
}
