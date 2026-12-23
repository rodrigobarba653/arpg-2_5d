using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared brain for every enemy, including Soldier-Melee and Soldier-Defender.
/// Those two prefabs use this same script. The animator controller on the body
/// is what changes their clips. Turning Can Defend on is what makes an enemy
/// raise a guard: it shows Defend on the reaction chart, and a Defend roll
/// calls StartDefense. Soldier-Melee can defend if that toggle is switched on.
/// Long Range Attacker shows the shot and the directional muzzle. Melee Attack
/// chooses whether this enemy also swings: always, only up close, or never.
/// </summary>
[DefaultExecutionOrder(-50)]
public class EnemyAI : MonoBehaviour
{
    public EnemyMotor motor;
    public Transform player;
    Animator animator;

    EnemyCombatController melee;
    EnemyRangedCombatController ranged;
    EnemyPatrol patrol;
    EnemyReactionChart reactions;

    [Header("Behavior")]
    [Tooltip("If true, this enemy only walks its EnemyPatrol route. Never notices, " +
             "chases, or attacks the player. Use for ambient NPCs (e.g. a Soldier that just paces).")]
    public bool patrolOnly;

    [Tooltip("If true, this enemy always knows where the player is: no notice cone, " +
             "no disengage distance. Toggle per enemy in the Inspector.")]
    public bool alwaysDetectPlayer;

    /// <summary>
    /// Set by EventRunner actions (Reveal Enemies). Skips notice/chase/attack while held;
    /// motor gravity still runs so they can fall into the scene.
    /// </summary>
    bool combatHeldByEvent;

    /// <summary>True while patrol-only or an event is holding combat off.</summary>
    public bool IsCombatSuspended => patrolOnly || combatHeldByEvent;

    public bool IsCombatHeldByEvent => combatHeldByEvent;

    [Header("Distances")]
    [Tooltip("Notice range in the front half. The back half uses Detect Back Distance.")]
    public float detectDistance = 6f;

    [Tooltip("Notice range in the back half. Kept shorter than the front so the enemy is easier to approach from behind.")]
    public float detectBackDistance = 3f;

    [Tooltip("After the enemy has noticed the player, they keep chasing until the player is this far away.")]
    public float disengageDistance = 12f;

    [Header("Detection Share")]
    [Tooltip("When this enemy spots the player itself, tell nearby allies so they can join the fight.")]
    public bool broadcastDetection = true;

    [Tooltip("When a nearby ally spots the player, join the chase even if this enemy has not seen them yet. " +
             "Off = indifferent (keeps patrol until it notices the player on its own).")]
    public bool shareDetection = true;

    [Tooltip("Max planar distance between allies for a detection to be shared. Not scene-wide.")]
    public float detectionShareRadius = 12f;

    [Tooltip("How long an ally-call chase can last before requiring a real re-detect / disengage check.")]
    public float allyCallDuration = 8f;

    [Tooltip("Alert duration multiplier when joining because an ally spotted the player.")]
    [Range(0f, 1f)]
    public float allyCallAlertScale = 0.45f;

    [Tooltip("Orbit radius. The enemy only approaches until it reaches this, then strafes here and the attack countdown starts. A reaction takes over before that countdown fires.")]
    public float stopDistance = 1.5f;

    [Tooltip("If true, this enemy takes a slot on a circle around the player " +
             "(shared with every other engaging enemy of the same target) " +
             "instead of pathing straight to the player's exact position. " +
             "Stops enemies from stacking on top of each other when several " +
             "are chasing at once. Disable for enemies that should always " +
             "approach head-on (e.g. a solo boss).")]
    public bool surroundPlayer = true;

    [Header("Pack Spacing")]
    [Tooltip("While orbiting/strafing, ease away from allies that get too close. " +
             "Does not fight approach/rush toward the player. Off = allowed to clump.")]
    public bool preferSeparation = true;

    [Tooltip("Comfort bubble. Outside this distance: no separation force (the cushion). " +
             "Inside: soft push that grows until the bodies touch. Measured between " +
             "centers, so it must be larger than both body radii added together.")]
    public float separationComfort = 1.2f;

    [Tooltip("How strongly the soft push blends into strafe move when the bodies touch.")]
    [Range(0f, 1.25f)]
    public float separationWeight = 0.55f;

    public enum EngageStyle
    {
        [InspectorName("Orbit (strafe first)")]
        Orbit,
        [InspectorName("Push (opening rush)")]
        Push
    }

    [Header("Engage Style")]
    [Tooltip("Orbit: approach a surround slot, then strafe before attacking. " +
             "Push: on first detect, one enemy is allowed to rush the player and swing ASAP; " +
             "other pushers wait in surround so they don't all charge together.")]
    public EngageStyle engageStyle = EngageStyle.Orbit;

    [Tooltip("How long the opening rush may last before falling back to surround/strafe.")]
    public float openingRushMaxTime = 2.2f;

    [Tooltip("Alert duration multiplier while claiming an opening rush (Push only).")]
    [Range(0f, 1f)]
    public float openingRushAlertScale = 0.3f;

    [Header("Speeds")]
    [Tooltip("Speed used while patrolling (no player in sight).")]
    public float patrolSpeed = 1.5f;

    [Tooltip("Speed used while chasing the player. 0 or less = use EnemyMotor.moveSpeed.")]
    public float chaseSpeed = 0f;

    [Tooltip("Speed while returning home to the patrol route. 0 = chaseSpeed if set, else patrolSpeed × 1.5. " +
             "When the route resumes, patrolSpeed applies again.")]
    public float returnToPatrolSpeed = 0f;

    [Tooltip("Fraction of chase speed when the enemy is not closing in. That covers circling a surround slot, the hold sidestep, and stepping away.")]
    [Range(0.1f, 1f)]
    public float strafeSpeedScale = 0.25f;

    [Header("Patrol Leash")]
    [Tooltip("Max planar distance from the patrol home (waypoint centroid, or spawn) " +
             "while chasing. Beyond this the enemy abandons the chase and returns. " +
             "0 disables the leash.")]
    public float patrolLeashRadius = 18f;

    [Tooltip("Optional override for the leash center. Empty = waypoint centroid, else spawn position.")]
    public Transform patrolHome;

    [Header("Last Seen")]
    [Tooltip("How close the enemy must get to a last-seen / trail point before taking the next one.")]
    public float lastSeenArriveDistance = 0.7f;

    [Tooltip("Seconds to wait on the final last-seen point before giving up and returning to patrol.")]
    public float lastSeenWait = 0.55f;

    [Tooltip("How often a breadcrumb is dropped while the player is visible.")]
    public float trailRecordInterval = 0.2f;

    [Header("Player Breadcrumbs")]
    [Tooltip("When off, chase never steers to PlayerBreadcrumbTrail — live target / last-seen / home trail only.")]
    public bool followPlayerBreadcrumbs = false;

    [Tooltip("Start following crumbs when planar distance exceeds this.")]
    public float breadcrumbFollowDistance = 4f;

    [Tooltip("Also start crumbs when a mesh/collider blocks the bee-line to the player.")]
    public bool breadcrumbFollowWhenOccluded = true;

    [Tooltip("Must stay this close (× Follow Distance) with clear LOS before leaving crumbs for direct chase.")]
    [Range(0.3f, 1f)]
    public float breadcrumbReleaseDistanceScale = 0.65f;

    [Tooltip("Seconds of clear+close required before switching from crumbs back to direct chase.")]
    public float breadcrumbReleaseHold = 0.45f;

    [Tooltip("After the player leaves detect range (once discovered), keep following their breadcrumbs for this long. 0 disables.")]
    public float breadcrumbPursueAfterLostDuration = 2.5f;

    [Header("Home Trail (return to patrol)")]
    [Tooltip("While away from patrol, drop own footsteps so return can retrace a walkable path instead of NavMesh-cutting through walls.")]
    public bool useHomeTrail = true;

    [Tooltip("Seconds between home-trail crumbs while chasing / investigating.")]
    public float homeTrailRecordInterval = 0.35f;

    [Tooltip("Minimum planar move before a new home crumb is stored.")]
    public float homeTrailMinMove = 0.45f;

    [Tooltip("How close to a home crumb before advancing to the previous one on the way back.")]
    public float homeTrailArriveDistance = 0.85f;

    public enum DefendCoverage
    {
        Front,
        AllDirections
    }

    [Header("Defense")]
    [Tooltip("Shows Defend on the reaction chart. A Defend roll raises the guard. Off, and that column is hidden and its points fold back into Hold.")]
    public bool canDefend = true;
    [Tooltip("Front blocks the half in front of the direction they set the guard. All Directions blocks a hit from anywhere.")]
    public DefendCoverage defendCoverage = DefendCoverage.Front;

    [Header("Defense State")]
    public bool isDefending;
    public float defendDuration = 1.5f;

    [Tooltip("How long the sprite jitters when a hit is blocked.")]
    public float blockShakeDuration = 0.22f;

    [Tooltip("How far the sprite jitters, in local units, when a hit is blocked.")]
    public float blockShakeDistance = 0.24f;

    public enum MeleeAttackMode
    {
        Yes,
        [InspectorName("Only When Close")]
        OnlyWhenClose,
        No
    }

    public enum HybridEngage
    {
        [InspectorName("Keep Distance")]
        KeepDistance,
        [InspectorName("Close In")]
        CloseIn
    }

    [Header("Melee Attack")]
    [Tooltip("Yes swings at the melee attack distance. Only When Close swings inside Melee Close Distance. No never swings.")]
    public MeleeAttackMode meleeAttack = MeleeAttackMode.Yes;

    [Tooltip("Swing range when Melee Attack is Only When Close.")]
    public float meleeCloseDistance = 1.5f;

    [Tooltip("Used when this enemy shoots and can also swing. Keep Distance holds the shoot orbit and melees only if the close reaction says so. Close In chases, shoots every attack while the player is outside the punch, and inside the punch rolls melee or shot from Close In Melee Share.")]
    public HybridEngage hybridEngage = HybridEngage.KeepDistance;

    [Tooltip("Close In only. Out of every 10 attacks while the player is inside the punch, this many are melee. The rest are shots. Outside the punch every attack is a shot.")]
    [Range(0, 10)]
    public int closeInMeleeShare = 7;

    bool hasCloseChoice;
    bool closeChoiceIsMelee;

    public enum LongRangeFireMode
    {
        [InspectorName("Timed")]
        Timed,
        [InspectorName("Timed+Reactive")]
        Reactive
    }

    [Header("Long Range")]
    [Tooltip("Shows the ranged attack and the directional shoot point. Mobile or Fixed stays on the motor.")]
    public bool longRangeAttacker;

    [Tooltip("Both modes shoot only after reaching the orbit, on cooldown. A Hold, Step Back, or Defend cancels a shot that has not started. Timed+Reactive also rolls Shoot on the chart.")]
    public LongRangeFireMode longRangeFire = LongRangeFireMode.Timed;

    public bool ReactiveShooter => longRangeAttacker && longRangeFire == LongRangeFireMode.Reactive;

    public bool UsesMelee => meleeAttack != MeleeAttackMode.No;

    public bool CanMixRangeAndMelee => longRangeAttacker && UsesMelee;

    public bool ClosesIn => CanMixRangeAndMelee && hybridEngage == HybridEngage.CloseIn;

    public float MeleeRange(EnemyCombatController combat)
    {
        if (meleeAttack == MeleeAttackMode.OnlyWhenClose)
            return meleeCloseDistance;

        return combat != null ? combat.attackDistance : meleeCloseDistance;
    }

    public bool MeleeOwnsDistance(float dist, EnemyCombatController combat)
    {
        return UsesMelee && dist <= MeleeRange(combat);
    }

    /// <summary>
    /// Where approach ends and the strafe begins. Kept inside weapon range so the
    /// countdown that starts here can actually connect.
    /// </summary>
    public float OrbitRadius()
    {
        if (ClosesIn)
            return Mathf.Max(0.2f, MeleeRange(melee));

        float radius = stopDistance;

        if (longRangeAttacker && ranged != null)
            radius = Mathf.Min(radius, ranged.attackDistance);
        else if (UsesMelee && melee != null)
            radius = Mathf.Min(radius, MeleeRange(melee));

        return Mathf.Max(0.2f, radius);
    }

    /// <summary>
    /// Radius the body is trying to hold this frame. A close reaction keeps the
    /// enemy at punch range. Otherwise this is the shoot orbit or the chase target.
    /// </summary>
    public float EngageBand()
    {
        if (reactions != null && reactions.CloseActive && !reactions.WantsCloseStepBack)
            return Mathf.Max(0.2f, MeleeRange(melee));

        return OrbitRadius();
    }

    public bool InOrbit(float dist)
    {
        float r = OrbitRadius();
        // Combat used to disarm the attack countdown whenever flat/3D distance
        // flickered above the exact orbit — enemies strafed forever without swinging.
        // Stay armed while circling, with a little hysteresis past the ring.
        if (strafing && dist <= r * 1.35f + 0.25f)
            return true;
        return dist <= r + 0.2f;
    }

    public bool AttackCommitted()
    {
        if (melee != null && melee.IsAttacking())
            return true;
        if (ranged != null && ranged.IsAttacking())
            return true;
        return false;
    }

    public bool CloseInChoseMelee => hasCloseChoice && closeChoiceIsMelee;
    public bool CloseInChoseShoot => hasCloseChoice && !closeChoiceIsMelee;

    /// <summary>
    /// Rolls the next Close In attack once, and keeps it until that attack starts.
    /// Outside the punch the roll is dropped and every attack is a shot.
    /// </summary>
    public void TickCloseInMix(float dist)
    {
        if (!ClosesIn)
        {
            hasCloseChoice = false;
            return;
        }

        float range = MeleeRange(melee);
        float exitRange = range * 1.25f + 0.15f;

        // Latch the roll past the punch edge so a 0.05 m bob does not drop melee.
        if (hasCloseChoice)
        {
            if (dist > exitRange)
                hasCloseChoice = false;
            return;
        }

        if (dist > range)
            return;

        if (AttackCommitted())
            return;

        hasCloseChoice = true;
        closeChoiceIsMelee = Random.Range(0, 10) < Mathf.Clamp(closeInMeleeShare, 0, 10);
    }

    public void ConsumeCloseInChoice()
    {
        hasCloseChoice = false;
    }

    [Header("Alert (Spotted Player)")]
    [Tooltip("If true, the enemy freezes and shows alertIcon for alertDuration seconds the first time the player enters detectDistance.")]
    public bool useAlert = true;

    [Tooltip("Child GameObject (usually a '!' sprite) shown during the alert.")]
    public GameObject alertIcon;

    public float alertDuration = 1f;

    [Tooltip("Grace time after losing sight before another alert can fire (prevents flicker at the edge of detect range).")]
    public float reAlertGracePeriod = 0.5f;

    public bool isAlerting;
    float alertEndTime;
    float nextAlertAllowedTime;
    bool sawPlayerLastFrame;

    [Header("Combat State")]
    [Tooltip("Time after losing sight (and finishing any combat action) before the enemy " +
             "returns to non-combat anims (Idle / Move).")]
    public float combatExitDelay = 3f;

    [HideInInspector] public bool isInCombat;
    float exitCombatAt;

    float defendTimer;
    Vector3 defendFacing;
    Coroutine blockShakeRoutine;
    Vector3 blockShakeRestLocal;
    bool blockShakeHasRest;

    Transform lastRegisteredPlayer; // who we're currently registered with in EnemySurroundGroup

    bool chasing;
    bool returningToPatrol;
    bool investigatingLastSeen;
    bool strafing;
    float strafeSign = 1f;
    float strafePhase;
    float strafeFlipAt;
    float strafeStuck;
    float approachStuck;
    Vector3 approachStuckPos;

    /// <summary>Branch that owns the motor this frame. Debug only (EnemyNavigationDebug).</summary>
    public string LocomotionOwner { get; private set; } = "None";
    Vector3 spawnHome;

    const int TrailCapacity = 10;
    readonly Vector3[] sightTrail = new Vector3[TrailCapacity];
    int trailCount;
    int trailHead; // next write index
    float nextTrailRecordTime;
    float lastSeenWaitTimer;
    bool hasLastKnown;

    // Own footsteps while away from patrol — reverse-followed on return.
    const int HomeTrailCapacity = 40;
    readonly Vector3[] homeTrail = new Vector3[HomeTrailCapacity];
    int homeTrailCount;
    int homeTrailHead; // next write index
    float nextHomeTrailRecordTime;
    int homeTrailFollowRemaining; // crumbs left to consume while returning (from newest)
    float homeTrailStuck;
    Vector3 homeTrailStuckPos;

    // Cursor into PlayerBreadcrumbTrail sequences — only advances forward.
    int breadcrumbFollowSeq = -1;
    bool followingPlayerBreadcrumbs;
    float breadcrumbReleaseTimer;
    float lostDetectBreadcrumbUntil;
    bool wasInsideNoticeShape;

    public bool IsChasing => chasing;
    public bool IsReturningToPatrol => returningToPatrol;
    public bool IsStrafing => strafing;
    public bool IsOpeningRushing => openingRushing;

    bool openingRushing;
    float openingRushUntil;

    bool allyCallActive;
    float allyCallUntil;

    static readonly List<EnemyAI> All = new List<EnemyAI>(32);

    /// <summary>EventRunner hold: clear chase state and stop planar move; gravity still applies.</summary>
    public void SetCombatHeldByEvent(bool held)
    {
        combatHeldByEvent = held;
        if (!held)
            return;

        chasing = false;
        strafing = false;
        returningToPatrol = false;
        investigatingLastSeen = false;
        allyCallActive = false;
        EndOpeningRush();
        ClearLastSeen();
        ClearHomeTrail();
        isInCombat = false;
        sawPlayerLastFrame = false;
        approachStuck = 0f;

        if (lastRegisteredPlayer != null)
        {
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);
            lastRegisteredPlayer = null;
        }

        if (motor != null)
        {
            motor.activeSpeedOverride = -1f;
            motor.Stop();
        }
    }

    void TickEventCombatHold()
    {
        chasing = false;
        strafing = false;
        returningToPatrol = false;
        investigatingLastSeen = false;
        allyCallActive = false;
        isInCombat = false;
        approachStuck = 0f;

        if (lastRegisteredPlayer != null)
        {
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);
            lastRegisteredPlayer = null;
        }

        if (isAlerting)
            EndAlert();
        else
            ApplyAlertIconVisibility(forceHide: true);

        if (motor != null)
        {
            motor.activeSpeedOverride = -1f;
            motor.Stop();
        }
    }

    void TickPatrolOnly()
    {
        chasing = false;
        strafing = false;
        returningToPatrol = false;
        investigatingLastSeen = false;
        allyCallActive = false;
        EndOpeningRush();
        ClearLastSeen();
        ClearHomeTrail();
        isInCombat = false;
        approachStuck = 0f;

        if (lastRegisteredPlayer != null)
        {
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);
            lastRegisteredPlayer = null;
        }

        if (motor == null)
            return;

        motor.activeSpeedOverride = patrolSpeed;

        if (patrol != null && patrol.HasRoute)
            patrol.Tick(transform, motor);
        else
            motor.Stop();
    }

    void Awake()
    {
        if (!motor)
            motor = GetComponent<EnemyMotor>();

        // The alert marker has its own Animator. The body driver points at the
        // sprite that plays Idle, Walk, Attack, Hurt, and Defend.
        EnemyTopDownAnimDriver driver = GetComponentInChildren<EnemyTopDownAnimDriver>();
        animator = driver != null && driver.animator != null
            ? driver.animator
            : GetComponentInChildren<Animator>();

        melee = GetComponent<EnemyCombatController>();
        ranged = GetComponent<EnemyRangedCombatController>();
        patrol = GetComponent<EnemyPatrol>();
        reactions = GetComponent<EnemyReactionChart>();

        // Auto-find the player. Prefer PersistentPlayer.Instance (works even
        // if the player is disabled during a scene transition); fall back to
        // FindWithTag for legacy setups without PersistentPlayer.
        if (!player)
            player = ResolvePlayerTransform();

        if (player != null)
            PlayerBreadcrumbTrail.Resolve(player);

        PropagatePlayerToCombat();
        spawnHome = transform.position;

        ResolveAlertIcon();
        ApplyAlertIconVisibility(forceHide: true);
    }

    void OnEnable()
    {
        if (!All.Contains(this))
            All.Add(this);

        // Prefab children may start active; keep them off until a real alert.
        ResolveAlertIcon();
        if (!useAlert || !isAlerting)
            ApplyAlertIconVisibility(forceHide: true);
    }

    void ResolveAlertIcon()
    {
        if (alertIcon != null)
            return;

        Transform found = transform.Find("EnemyDetection");
        if (found == null)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child != null && child.name == "EnemyDetection")
                {
                    found = child;
                    break;
                }

                Transform nested = child != null ? child.Find("EnemyDetection") : null;
                if (nested != null)
                {
                    found = nested;
                    break;
                }
            }
        }

        if (found != null)
            alertIcon = found.gameObject;
    }

    void ApplyAlertIconVisibility(bool forceHide)
    {
        if (alertIcon == null)
            return;

        bool show = !forceHide && useAlert && isAlerting;
        if (alertIcon.activeSelf != show)
            alertIcon.SetActive(show);
    }

    void PropagatePlayerToCombat(bool force = false)
    {
        // Share the resolved Player reference with the combat controllers so
        // the user doesn't have to assign it twice.
        if (player == null) return;

        if (melee != null && (force || melee.player == null || melee.player != player))
            melee.player = player;

        if (ranged != null && (force || ranged.player == null || ranged.player != player))
            ranged.player = player;
    }

    static Transform ResolvePlayerTransform()
    {
        // Best: the persistent singleton — works on disabled GameObjects too
        // (the teleport flow disables the player briefly during scene changes).
        if (PersistentPlayer.Instance != null)
            return PersistentPlayer.Instance.transform;

        // Fallback: tag-based search (only returns active GameObjects).
        var pgo = GameObject.FindWithTag("Player");
        return pgo != null ? pgo.transform : null;
    }

    void Update()
    {
        if (HitStopperManager.Frozen)
            return;

        if (motor != null)
        {
            motor.speedScale = 1f;
            // Default strafe cap. Hold can tighten it further before LooseStrafe.
            motor.strafeSpeedMultiplier = strafeSpeedScale;
            // Fresh each AI tick; chase/patrol paths set this again below.
            // Motor.Move already ran this frame on last frame's value.
            motor.activeSpeedOverride = -1f;
        }

        // Ambient walker: ignore the player completely.
        if (patrolOnly)
        {
            LocomotionOwner = "PatrolOnly";
            TickPatrolOnly();
            return;
        }

        // Event reveal / cinematic hold: idle (and fall), no notice or attack.
        if (combatHeldByEvent)
        {
            LocomotionOwner = "EventHold";
            TickEventCombatHold();
            return;
        }

        // Prefer the active party member every tick (swap must not leave a stale Transform).
        Transform resolvedPlayer = ResolvePlayerTransform();
        if (resolvedPlayer != null && resolvedPlayer != player)
        {
            player = resolvedPlayer;
            PropagatePlayerToCombat(force: true);
        }
        else if (!player)
        {
            player = resolvedPlayer;
            if (player != null)
                PropagatePlayerToCombat();
        }

        if (!player)
        {
            LocomotionOwner = "PatrolOnly (no player)";
            TickPatrolOnly();
            return;
        }

        if (lastRegisteredPlayer != null && lastRegisteredPlayer != player)
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);

        float dist = FlatDistance(player.position, transform.position);
        TickCloseInMix(dist);
        bool seesPlayer = UpdateChase(player.position, dist);

        // ===== COMBAT STATE =====
        bool combatActionActive =
            isAlerting ||
            isDefending ||
            (melee != null && melee.IsAttacking()) ||
            (ranged != null && ranged.IsAttacking());

        if (seesPlayer || combatActionActive)
        {
            isInCombat = true;
            exitCombatAt = EnemyClock.time + combatExitDelay;
        }
        else if (isInCombat && EnemyClock.time >= exitCombatAt)
        {
            isInCombat = false;
        }

        // ===== ALERT (SPOTTING) =====
        bool justSpotted = seesPlayer && !sawPlayerLastFrame;
        sawPlayerLastFrame = seesPlayer;

        // Personal spot only — ally calls never re-broadcast (avoids whole-map cascades).
        if (justSpotted && !allyCallActive)
        {
            TryBeginOpeningRushOnSpot();
            BroadcastDetectionToAllies();
        }

        if (useAlert && justSpotted && !isAlerting && EnemyClock.time >= nextAlertAllowedTime)
        {
            float scale = openingRushing ? openingRushAlertScale : 1f;
            StartAlert(alertDuration * scale);
        }

        if (isAlerting)
        {
            // Push rushers keep closing during a short alert instead of freezing.
            if (openingRushing && motor != null && motor.moveType != EnemyMotor.EnemyMoveType.Fixed)
            {
                LocomotionOwner = "Alert + OpeningRush";
                if (chaseSpeed > 0f)
                    motor.activeSpeedOverride = chaseSpeed;
                else
                    motor.activeSpeedOverride = -1f;
                TickOpeningRushApproach();
            }
            else
            {
                LocomotionOwner = "Alert";
                motor.Stop();
            }

            // Even while alerting, Fixed enemies snap to look at the player.
            if (motor != null && motor.moveType == EnemyMotor.EnemyMoveType.Fixed && seesPlayer)
            {
                Vector3 toPlayer = player.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.001f)
                    motor.RotateToward(toPlayer);
            }

            if (EnemyClock.time >= alertEndTime)
                EndAlert();

            return;
        }

        // ===== ATTACK LOCK =====
        // If a combat controller is mid-attack and has movement-lock enabled,
        // stop the motor and let the animation play out without overrides.
        bool meleeLocking = melee != null && melee.IsAttacking() && melee.LockMovementDuringAttack;
        bool rangedLocking = ranged != null && ranged.IsAttacking() && ranged.LockMovementDuringAttack;

        if (meleeLocking || rangedLocking)
        {
            LocomotionOwner = "Attack";
            motor.Stop();
            return;
        }

        // While the guard is up, hold still and do not roll again, including the
        // frame it ends. The chart samples again on the next frame.
        if (isDefending)
        {
            LocomotionOwner = "Reaction: Defend";
            defendTimer -= EnemyClock.deltaTime;
            HoldDefendFacing();

            if (defendTimer <= 0f)
                EndDefense();

            return;
        }

        // Once per frame. Combat also calls Tick, and the chart ignores a second
        // call in the same frame, so script order does not change the roll.
        if (reactions != null)
            reactions.Tick();

        if (canDefend && reactions != null && reactions.WantsDefend)
        {
            StartDefense();
            return;
        }

        // ===== FIXED ENEMY =====
        // Fixed enemies never move, but they rotate to face the player so their
        // ranged attacks / defense / hit reactions align correctly.
        if (motor != null && motor.moveType == EnemyMotor.EnemyMoveType.Fixed)
        {
            LocomotionOwner = "Fixed";
            motor.Stop();

            if (seesPlayer)
            {
                Vector3 toPlayer = player.position - transform.position;
                toPlayer.y = 0f;

                if (toPlayer.sqrMagnitude > 0.001f)
                    motor.RotateToward(toPlayer);
            }

            return;
        }

        // ===== NORMAL AI (Mobile) =====
        // Locomotion owners (high → low), one writer per frame:
        // While still in detect hysteresis (enter notice / exit disengage) → Chase wins.
        // Only after leaving detect: ReturnToPatrol / breadcrumbs / last-seen / patrol.
        // Alert / defend / attack already returned above.

        bool hasLos = player != null
            && EnemyNavigation.HasLineOfSight(transform.position, player.position, transform, player);
        bool insideNotice = InsideNoticeShape(player.position, dist);

        // Player crumbs keep recording on the player; this is the enemy last-seen trail.
        if (seesPlayer && hasLos)
        {
            investigatingLastSeen = false;
            lastSeenWaitTimer = 0f;
            RecordSighting(player.position);
        }

        if (!followPlayerBreadcrumbs)
        {
            ClearLostDetectBreadcrumbGrace();
            StopFollowingPlayerBreadcrumbs();
        }

        // Edge: left notice cone after being discovered → short exclusive breadcrumb pursue.
        // Only arms once chase hysteresis has also dropped (seesPlayer false).
        if (followPlayerBreadcrumbs
            && !seesPlayer
            && wasInsideNoticeShape && !insideNotice && (chasing || followingPlayerBreadcrumbs))
        {
            float grace = Mathf.Max(0f, breadcrumbPursueAfterLostDuration);
            if (grace > 0f)
                lostDetectBreadcrumbUntil = EnemyClock.time + grace;
        }

        if (insideNotice || seesPlayer)
            lostDetectBreadcrumbUntil = 0f;

        wasInsideNoticeShape = insideNotice;

        // ===== DETECT HYSTERESIS: CHASE AUTHORITY =====
        // Enter: InsideNoticeShape (detect front/back). Exit: disengageDistance (UpdateChase).
        // While seesPlayer, nothing else owns the motor — no leash peel, home return,
        // last-seen investigate, or player-breadcrumb pursue.
        if (seesPlayer)
        {
            if (returningToPatrol)
                returningToPatrol = false;
            ClearLostDetectBreadcrumbGrace();
            StopFollowingPlayerBreadcrumbs();
            investigatingLastSeen = false;
        }
        else if (alwaysDetectPlayer && player != null)
        {
            if (returningToPatrol)
            {
                returningToPatrol = false;
                chasing = true;
            }
            ClearLostDetectBreadcrumbGrace();
            StopFollowingPlayerBreadcrumbs();
        }

        // Leash / return only after leaving detect. Never interrupt an active chase.
        if (!seesPlayer
            && !alwaysDetectPlayer
            && returningToPatrol)
        {
            LocomotionOwner = "ReturnToPatrol";
            lostDetectBreadcrumbUntil = 0f;
            TickReturnToPatrol();
            return;
        }

        // Away from home: drop own footsteps for a walkable return path later.
        if (useHomeTrail && (chasing || followingPlayerBreadcrumbs || investigatingLastSeen
            || EnemyClock.time < lostDetectBreadcrumbUntil || IsBeyondPatrolLeash()))
            RecordHomeTrailStep();

        bool lostDetectPursue = followPlayerBreadcrumbs
            && !seesPlayer
            && EnemyClock.time < lostDetectBreadcrumbUntil;

        // Exclusive: left detect, follow player breadcrumbs only (no strafe / reactions move).
        if (lostDetectPursue)
        {
            LocomotionOwner = "Breadcrumbs";
            approachStuck = 0f;
            strafing = false;
            investigatingLastSeen = false;
            UnregisterSurroundIfAny();

            if (patrol != null)
                patrol.OnPatrolPaused();

            if (chaseSpeed > 0f)
                motor.activeSpeedOverride = chaseSpeed;
            else
                motor.activeSpeedOverride = -1f;

            TickLostDetectBreadcrumbPursue();
            return;
        }

        if (!seesPlayer)
        {
            approachStuck = 0f;
            UnregisterSurroundIfAny();

            // Lost detect range: finish the trail / last-seen before resuming patrol.
            if (hasLastKnown)
            {
                LocomotionOwner = "LastSeenTrail";
                if (chaseSpeed > 0f)
                    motor.activeSpeedOverride = chaseSpeed;
                else
                    motor.activeSpeedOverride = -1f;

                TickFollowLastSeenTrail(lostPlayer: true);
                return;
            }

            investigatingLastSeen = false;
            StopFollowingPlayerBreadcrumbs();

            // Far from home with footsteps → retrace instead of NavMesh-cutting walls.
            Vector3 homeDelta = transform.position - GetPatrolHome();
            homeDelta.y = 0f;
            if (!alwaysDetectPlayer
                && useHomeTrail && homeTrailCount > 0
                && homeDelta.magnitude > Mathf.Max(2f, patrol != null ? patrol.arriveDistance * 3f : 2f))
            {
                LocomotionOwner = "ReturnToPatrol";
                BeginReturnToPatrol();
                TickReturnToPatrol();
                return;
            }

            LocomotionOwner = "Patrol";
            motor.activeSpeedOverride = patrolSpeed;
            if (patrol != null && patrol.HasRoute)
                patrol.Tick(transform, motor);
            else
                motor.Stop();
            return;
        }

        // Inside chase/disengage → engaging. Tell patrol so it knows to restart later.
        returningToPatrol = false;
        if (patrol != null)
            patrol.OnPatrolPaused();

        if (surroundPlayer && lastRegisteredPlayer != player)
        {
            EnemySurroundGroup.Register(player, this);
            lastRegisteredPlayer = player;
        }

        if (chaseSpeed > 0f)
            motor.activeSpeedOverride = chaseSpeed;
        else
            motor.activeSpeedOverride = -1f;

        bool holding = reactions != null && (reactions.CloseActive ? reactions.WantsCloseHold : reactions.WantsHold);
        bool steppingBack = reactions != null && (reactions.CloseActive ? reactions.WantsCloseStepBack : reactions.WantsStepBack);
        float orbit = EngageBand();

        if (openingRushing && (EnemyClock.time >= openingRushUntil || holding || steppingBack))
            EndOpeningRush();

        // Close-range owners only while still inside notice — outside notice we already
        // handled lost-detect breadcrumbs above.
        if (insideNotice)
        {
            if (openingRushing)
            {
                LocomotionOwner = "OpeningRush";
                strafing = false;
                TickOpeningRushApproach();
                return;
            }

            if (holding)
            {
                LocomotionOwner = "Reaction: Hold";
                if (!strafing)
                    BeginStrafe();

                ApplyStrafeSpeed(true);
                LooseStrafe(player.position, orbit);
                return;
            }

            if (steppingBack)
            {
                LocomotionOwner = "Reaction: StepBack";
                strafing = false;
                float backTo = stopDistance + reactions.StepBackDistance;
                if (dist >= backTo)
                {
                    motor.Stop();
                    EnemyNavigation.ResetPath(motor);
                    return;
                }

                Vector3 away = transform.position - player.position;
                away.y = 0f;
                ApplyStrafeSpeed(false);
                if (EnemyNavigation.TrySteer(motor, transform.position, transform.position + away.normalized * 2f, out Vector3 backDir))
                    motor.SetMoveDirection(backDir);
                else if (EnemyNavigation.TryUnblockedDir(motor, transform.position, away.normalized, out backDir))
                    motor.SetMoveDirection(backDir);
                else
                    motor.Stop();
                return;
            }

            if (strafing && InOrbit(dist))
            {
                LocomotionOwner = "Strafe";
                ApplyStrafeSpeed(false);
                LooseStrafe(player.position, orbit);
                return;
            }

            if (dist <= orbit)
            {
                LocomotionOwner = "Strafe";
                if (!strafing)
                    BeginStrafe();

                ApplyStrafeSpeed(false);
                LooseStrafe(player.position, orbit);
                return;
            }
        }

        // Outside orbit (or outside notice cone but still inside disengage):
        // chase the live player. Breadcrumbs / last-seen must not own the motor here.
        LocomotionOwner = "Chase";
        strafing = false;
        ApproachChaseTarget(orbit);
    }

    void UnregisterSurroundIfAny()
    {
        if (lastRegisteredPlayer == null)
            return;
        EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);
        lastRegisteredPlayer = null;
    }

    /// <summary>
    /// Exclusive motor owner after leaving detect: player breadcrumbs only.
    /// </summary>
    void TickLostDetectBreadcrumbPursue()
    {
        if (!followingPlayerBreadcrumbs)
        {
            followingPlayerBreadcrumbs = true;
            breadcrumbFollowSeq = -1;
            breadcrumbReleaseTimer = 0f;
        }

        if (!TryGetBreadcrumbSteerTarget(out Vector3 crumb))
        {
            // No more crumbs — end grace and let next frame go investigate/patrol.
            lostDetectBreadcrumbUntil = 0f;
            StopFollowingPlayerBreadcrumbs();
            motor.Stop();
            return;
        }

        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, crumb);
        if (EnemyNavigation.UsesFallback(status))
            ApproachWithoutNavMesh(crumb);
    }

    void ApproachChaseTarget(float orbit)
    {
        Vector3 liveTarget = player.position;
        if (surroundPlayer)
            liveTarget += EnemySurroundGroup.GetSurroundOffset(player, this, orbit);

        float distToPlayer = FlatDistance(transform.position, player.position);
        UpdateBreadcrumbFollowState(distToPlayer, liveTarget);

        Vector3 targetPos = liveTarget;
        bool usingCrumbs = false;

        // Sticky crumb mode owns the steer target — never blend with live chase.
        if (followingPlayerBreadcrumbs)
        {
            if (TryGetBreadcrumbSteerTarget(out Vector3 crumb))
            {
                targetPos = crumb;
                usingCrumbs = true;
            }
            else
            {
                // Trail empty: drop sticky and fall through to live chase.
                StopFollowingPlayerBreadcrumbs();
            }
        }

        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, targetPos);

        // BattleRing (and any scene without a bake): still close on surround slots
        // with physics probes so we can enter the strafe band.
        if (EnemyNavigation.UsesFallback(status))
        {
            ApproachWithoutNavMesh(targetPos);
            return;
        }

        // Judge the goal, not the path's current heading: rounding a corner is still
        // closing in. Only sidestepping to a slot beside the player slows down.
        if (EnemyNavigation.IsMoving(status) && MoveIsStrafe(targetPos - transform.position))
            ApplyStrafeSpeed(false);

        TickNavProgress(status);
    }

    /// <summary>
    /// Stuck tracking for agent-driven moves. Moving counts only if the body actually
    /// advances; Pending / Arrived are legitimate pauses, Invalid counts as stuck.
    /// </summary>
    void TickNavProgress(EnemyNavigation.NavStatus status)
    {
        switch (status)
        {
            case EnemyNavigation.NavStatus.Pending:
            case EnemyNavigation.NavStatus.Arrived:
                TickApproachStuck(false);
                break;
            default:
                TickApproachStuck(true);
                break;
        }
    }

    void UpdateBreadcrumbFollowState(float distToPlayer, Vector3 liveTarget)
    {
        if (!followPlayerBreadcrumbs)
        {
            if (followingPlayerBreadcrumbs)
                StopFollowingPlayerBreadcrumbs();
            return;
        }

        bool wantEnter = ShouldEnterBreadcrumbFollow(distToPlayer, liveTarget);

        if (!followingPlayerBreadcrumbs)
        {
            breadcrumbReleaseTimer = 0f;
            if (!wantEnter)
                return;

            var trail = PlayerBreadcrumbTrail.Resolve(player);
            if (trail == null || trail.Count <= 0)
                return;

            followingPlayerBreadcrumbs = true;
            breadcrumbFollowSeq = -1; // pick closest to last-seen on first query
            return;
        }

        // Sticky exit: must be close AND clear for a hold time.
        if (CanReleaseBreadcrumbFollow(distToPlayer, liveTarget))
        {
            breadcrumbReleaseTimer += EnemyClock.deltaTime;
            if (breadcrumbReleaseTimer >= Mathf.Max(0.05f, breadcrumbReleaseHold))
                StopFollowingPlayerBreadcrumbs();
        }
        else
        {
            breadcrumbReleaseTimer = 0f;
        }
    }

    bool ShouldEnterBreadcrumbFollow(float distToPlayer, Vector3 liveTarget)
    {
        if (distToPlayer >= Mathf.Max(0.5f, breadcrumbFollowDistance))
            return true;

        if (!breadcrumbFollowWhenOccluded)
            return false;

        return EnemyNavigation.IsGeometryBlocked(
            transform.position,
            liveTarget,
            transform,
            player);
    }

    bool CanReleaseBreadcrumbFollow(float distToPlayer, Vector3 liveTarget)
    {
        float releaseDist = Mathf.Max(0.5f, breadcrumbFollowDistance)
            * Mathf.Clamp(breadcrumbReleaseDistanceScale, 0.3f, 1f);

        if (distToPlayer > releaseDist)
            return false;

        // Still blocked by geometry — keep crumbs.
        if (breadcrumbFollowWhenOccluded
            && EnemyNavigation.IsGeometryBlocked(
                transform.position,
                liveTarget,
                transform,
                player))
            return false;

        return true;
    }

    bool TryGetBreadcrumbSteerTarget(out Vector3 crumb)
    {
        crumb = default;
        var trail = PlayerBreadcrumbTrail.Resolve(player);
        if (trail == null || trail.Count <= 0)
            return false;

        Vector3 lastSeenHint = player.position;
        if (TryGetNewestTrailPoint(out Vector3 seen))
            lastSeenHint = seen;

        // Advance early so we don't pause on each dot before picking the next.
        float arrive = Mathf.Max(0.9f, lastSeenArriveDistance * 1.75f);
        if (trail.TryGetFollowTarget(
            ref breadcrumbFollowSeq,
            transform.position,
            lastSeenHint,
            arrive,
            out crumb))
            return true;

        // Caught up to the tip: keep steering to the newest crumb (not the live body).
        if (trail.TryGetBySeq(trail.LatestSeq, out crumb))
        {
            trail.SetDebugFocusSeq(trail.LatestSeq);
            return true;
        }

        return false;
    }

    void StopFollowingPlayerBreadcrumbs()
    {
        followingPlayerBreadcrumbs = false;
        breadcrumbFollowSeq = -1;
        breadcrumbReleaseTimer = 0f;
        if (PlayerBreadcrumbTrail.Instance != null)
            PlayerBreadcrumbTrail.Instance.SetDebugFocusSeq(-1);
    }

    void ClearLostDetectBreadcrumbGrace()
    {
        lostDetectBreadcrumbUntil = 0f;
    }

    /// <summary>
    /// Explicit fallback for scenes / agents without a usable NavMesh only
    /// (NavStatus NoNavMesh / OffNavMesh). Never used for pending or partial paths.
    /// </summary>
    void ApproachWithoutNavMesh(Vector3 targetPos)
    {
        EnemyNavigationDebug.For(motor)?.RecordFallback("ApproachWithoutNavMesh");

        Vector3 flat = targetPos - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.0001f)
        {
            motor.Stop();
            TickApproachStuck(false);
            return;
        }

        if (EnemyNavigation.TryUnblockedDir(motor, transform.position, flat.normalized, out Vector3 moveDir))
        {
            TickApproachStuck(false);
            if (MoveIsStrafe(flat))
                ApplyStrafeSpeed(false);
            motor.SetMoveDirection(moveDir);
        }
        else
        {
            motor.Stop();
            TickApproachStuck(true);
        }
    }

    void RecordSighting(Vector3 worldPos)
    {
        EnemyNavigation.SnapToNavMesh(worldPos, out Vector3 point);

        hasLastKnown = true;
        investigatingLastSeen = false;

        if (EnemyClock.time < nextTrailRecordTime && trailCount > 0)
        {
            // Still refresh the newest crumb so it tracks the visible player.
            int last = (trailHead - 1 + TrailCapacity) % TrailCapacity;
            sightTrail[last] = point;
            return;
        }

        nextTrailRecordTime = EnemyClock.time + Mathf.Max(0.05f, trailRecordInterval);
        sightTrail[trailHead] = point;
        trailHead = (trailHead + 1) % TrailCapacity;
        if (trailCount < TrailCapacity)
            trailCount++;
    }

    bool TryGetNewestTrailPoint(out Vector3 point)
    {
        point = default;
        if (!hasLastKnown || trailCount <= 0)
            return false;

        int last = (trailHead - 1 + TrailCapacity) % TrailCapacity;
        point = sightTrail[last];
        return true;
    }

    void PopNewestTrailPoint()
    {
        if (trailCount <= 0)
        {
            hasLastKnown = false;
            return;
        }

        trailHead = (trailHead - 1 + TrailCapacity) % TrailCapacity;
        trailCount--;
        if (trailCount <= 0)
            hasLastKnown = false;
    }

    void ClearLastSeen()
    {
        hasLastKnown = false;
        investigatingLastSeen = false;
        trailCount = 0;
        trailHead = 0;
        lastSeenWaitTimer = 0f;
        nextTrailRecordTime = 0f;
        ClearLostDetectBreadcrumbGrace();
        StopFollowingPlayerBreadcrumbs();
    }

    void TickFollowLastSeenTrail(bool lostPlayer)
    {
        investigatingLastSeen = true;

        if (!TryGetNewestTrailPoint(out Vector3 goal))
        {
            ClearLastSeen();
            if (lostPlayer)
            {
                motor.activeSpeedOverride = patrolSpeed;
                if (patrol != null && patrol.HasRoute)
                    patrol.Tick(transform, motor);
                else
                    motor.Stop();
                return;
            }

            // Still detecting the player through a wall with an empty trail —
            // fall back to corner pathing toward the live position.
            if (player != null)
                ApproachByPathCorners(player.position);
            else
                motor.Stop();
            return;
        }

        Vector3 toGoal = goal - transform.position;
        toGoal.y = 0f;
        if (toGoal.magnitude <= Mathf.Max(0.35f, lastSeenArriveDistance))
        {
            motor.Stop();
            EnemyNavigation.ResetPath(motor);

            // Reacquired visibility at the crumb — drop investigate and let chase resume.
            if (!lostPlayer && player != null
                && EnemyNavigation.HasLineOfSight(transform.position, player.position, transform, player))
            {
                lastSeenWaitTimer = 0f;
                investigatingLastSeen = false;
                return;
            }

            lastSeenWaitTimer += EnemyClock.deltaTime;
            if (lastSeenWaitTimer < Mathf.Max(0.05f, lastSeenWait))
                return;

            lastSeenWaitTimer = 0f;
            PopNewestTrailPoint();

            // Finished the trail with no reacquire → go home.
            if (!hasLastKnown && lostPlayer && !alwaysDetectPlayer)
            {
                investigatingLastSeen = false;
                BeginReturnToPatrol();
            }
            return;
        }

        lastSeenWaitTimer = 0f;
        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, goal);
        if (EnemyNavigation.UsesFallback(status))
        {
            ApproachWithoutNavMesh(goal);
            return;
        }

        // Invalid, or the agent reached the end of a partial path short of the crumb:
        // this crumb can't be reached — skip it.
        if (status == EnemyNavigation.NavStatus.Invalid || status == EnemyNavigation.NavStatus.Arrived)
        {
            TickApproachStuck(true);
            PopNewestTrailPoint();
            motor.Stop();
            return;
        }

        TickNavProgress(status);
    }

    /// <summary>Detecting the player through a wall with no trail: let the agent path to the live position.</summary>
    void ApproachByPathCorners(Vector3 worldGoal)
    {
        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, worldGoal);
        if (EnemyNavigation.UsesFallback(status))
        {
            ApproachWithoutNavMesh(worldGoal);
            return;
        }

        TickNavProgress(status);
    }

    Vector3 GetPatrolHome()
    {
        if (patrolHome != null)
            return patrolHome.position;
        if (patrol != null && patrol.HasRoute)
            return patrol.GetHomePosition();
        return spawnHome;
    }

    bool IsBeyondPatrolLeash()
    {
        if (patrolLeashRadius <= 0.01f)
            return false;

        Vector3 home = GetPatrolHome();
        Vector3 delta = transform.position - home;
        delta.y = 0f;
        return delta.magnitude > patrolLeashRadius;
    }

    void TryBeginOpeningRushOnSpot()
    {
        if (engageStyle != EngageStyle.Push)
            return;
        if (player == null || motor == null || motor.moveType == EnemyMotor.EnemyMoveType.Fixed)
            return;
        if (!UsesMelee)
            return;
        if (openingRushing)
            return;

        if (!EnemySurroundGroup.TryClaimOpeningRush(player, this))
            return;

        openingRushing = true;
        openingRushUntil = EnemyClock.time + Mathf.Max(0.35f, openingRushMaxTime);
        strafing = false;
    }

    public void NotifyOpeningRushStrike()
    {
        // First committed swing ends the rush; afterward they join the orbit.
        EndOpeningRush();
    }

    void EndOpeningRush()
    {
        if (!openingRushing)
            return;

        openingRushing = false;
        if (player != null)
            EnemySurroundGroup.ReleaseOpeningRush(player, this);
    }

    void TickOpeningRushApproach()
    {
        if (player == null)
        {
            EndOpeningRush();
            motor.Stop();
            return;
        }

        // In strike range: stop pressing into the player while cooldown/scheduler
        // denies the swing. Still face them so the hit connects when it fires.
        float dist = FlatDistance(player.position, transform.position);
        float strikeRange = MeleeRange(melee);
        if (dist <= strikeRange)
        {
            TickApproachStuck(false);
            motor.Stop();
            Vector3 face = player.position - transform.position;
            face.y = 0f;
            if (face.sqrMagnitude > 0.001f)
                motor.RotateToward(face);
            return;
        }

        // Straight at the body — no surround offset during the opener.
        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, player.position);
        if (EnemyNavigation.UsesFallback(status))
        {
            ApproachWithoutNavMesh(player.position);
            return;
        }

        TickNavProgress(status);
    }

    void BeginReturnToPatrol()
    {
        if (returningToPatrol)
            return;

        // Never peel off to home while still inside detect hysteresis.
        if (player != null)
        {
            if (alwaysDetectPlayer)
                return;
            float d = FlatDistance(player.position, transform.position);
            if (UpdateChase(player.position, d))
                return;
        }

        returningToPatrol = true;
        chasing = false;
        strafing = false;
        approachStuck = 0f;
        homeTrailStuck = 0f;
        homeTrailStuckPos = transform.position;
        ClearLostDetectBreadcrumbGrace();
        EndOpeningRush();
        ClearLastSeen();
        StopFollowingPlayerBreadcrumbs();

        // Drop a crumb at the turn-around point, then follow newest → oldest.
        if (useHomeTrail)
        {
            RecordHomeTrailStep(force: true);
            homeTrailFollowRemaining = homeTrailCount;
        }
        else
            homeTrailFollowRemaining = 0;

        if (lastRegisteredPlayer != null)
        {
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);
            lastRegisteredPlayer = null;
        }

        if (patrol != null && patrol.HasRoute)
            patrol.RequestNearestOnResume();
    }

    void TickReturnToPatrol()
    {
        // Faster walk home; patrolSpeed resumes once returningToPatrol clears.
        motor.activeSpeedOverride = GetReturnToPatrolSpeed();

        // Re-detect during return: drop leash return and re-engage.
        if (player != null)
        {
            float d = FlatDistance(player.position, transform.position);
            bool canReengage = alwaysDetectPlayer
                || (InsideNoticeShape(player.position, d) && !IsBeyondPatrolLeash());
            if (canReengage)
            {
                returningToPatrol = false;
                chasing = true;
                // Keep home trail — may leave again and need the path back.
                return;
            }
        }

        // 1) Retrace own footsteps (known-walkable) before any NavMesh shortcut.
        if (useHomeTrail && homeTrailFollowRemaining > 0)
        {
            if (TickHomeTrailReturn())
                return;
        }

        // 2) Trail done / empty → nearest patrol waypoint or home point.
        if (patrol != null && patrol.HasRoute)
        {
            patrol.Tick(transform, motor);

            Vector3 home = GetPatrolHome();
            Vector3 delta = transform.position - home;
            delta.y = 0f;
            if (delta.magnitude <= Mathf.Max(1.25f, patrol.arriveDistance * 2f))
                FinishReturnToPatrol();
            return;
        }

        Vector3 homePoint = GetPatrolHome();
        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, homePoint);
        if (EnemyNavigation.UsesFallback(status))
        {
            if (EnemyNavigation.TryUnblockedDir(motor, transform.position, homePoint - transform.position, out Vector3 dir))
                motor.SetMoveDirection(dir);
            else
            {
                motor.Stop();
                FinishReturnToPatrol();
            }
            return;
        }

        if (status == EnemyNavigation.NavStatus.Invalid || status == EnemyNavigation.NavStatus.Arrived)
        {
            motor.Stop();
            FinishReturnToPatrol();
        }
    }

    void FinishReturnToPatrol()
    {
        returningToPatrol = false;
        ClearHomeTrail();
        motor.activeSpeedOverride = patrolSpeed;
    }

    void RecordHomeTrailStep(bool force = false)
    {
        if (!useHomeTrail)
            return;

        Vector3 pos = transform.position;
        float minMove = Mathf.Max(0.15f, homeTrailMinMove);

        if (homeTrailCount > 0)
        {
            int last = (homeTrailHead - 1 + HomeTrailCapacity) % HomeTrailCapacity;
            Vector3 delta = pos - homeTrail[last];
            delta.y = 0f;
            if (delta.magnitude < minMove && !force)
                return;
        }

        if (!force && EnemyClock.time < nextHomeTrailRecordTime && homeTrailCount > 0)
            return;

        nextHomeTrailRecordTime = EnemyClock.time + Mathf.Max(0.1f, homeTrailRecordInterval);
        homeTrail[homeTrailHead] = pos;
        homeTrailHead = (homeTrailHead + 1) % HomeTrailCapacity;
        if (homeTrailCount < HomeTrailCapacity)
            homeTrailCount++;
    }

    bool TryGetHomeTrailTarget(out Vector3 target)
    {
        target = default;
        if (homeTrailFollowRemaining <= 0 || homeTrailCount <= 0)
            return false;

        // Remaining N → index of the Nth-newest crumb.
        int age = homeTrailFollowRemaining; // 1 = newest
        int idx = (homeTrailHead - age + HomeTrailCapacity * 2) % HomeTrailCapacity;
        target = homeTrail[idx];
        return true;
    }

    void AdvanceHomeTrailTarget()
    {
        if (homeTrailFollowRemaining > 0)
            homeTrailFollowRemaining--;
    }

    /// <summary>
    /// Walk reverse along recorded footsteps; the agent paths crumb to crumb.
    /// Returns true while still owning the motor this frame.
    /// </summary>
    bool TickHomeTrailReturn()
    {
        float arrive = Mathf.Max(0.4f, homeTrailArriveDistance);

        // Skip crumbs we're already standing on / past.
        int guard = 0;
        while (guard++ < HomeTrailCapacity + 2 && TryGetHomeTrailTarget(out Vector3 skip))
        {
            Vector3 d = skip - transform.position;
            d.y = 0f;
            if (d.magnitude > arrive)
                break;
            AdvanceHomeTrailTarget();
        }

        if (!TryGetHomeTrailTarget(out Vector3 crumb))
        {
            homeTrailFollowRemaining = 0;
            return false;
        }

        // Near home already — drop the rest of the trail and resume patrol.
        Vector3 toHome = GetPatrolHome() - transform.position;
        toHome.y = 0f;
        if (toHome.magnitude <= Mathf.Max(1.25f, patrol != null ? patrol.arriveDistance * 2f : 1.25f))
        {
            FinishReturnToPatrol();
            motor.Stop();
            return true;
        }

        EnemyNavigation.NavStatus status = EnemyNavigation.TryNavigate(motor, crumb);
        if (EnemyNavigation.IsMoving(status) || status == EnemyNavigation.NavStatus.Pending)
        {
            TickHomeTrailStuck(moved: true);
            return true;
        }

        // Agent at the end of its path short of this crumb: the crumb is unreachable, skip it.
        if (status == EnemyNavigation.NavStatus.Arrived)
        {
            AdvanceHomeTrailTarget();
            return true;
        }

        // No usable NavMesh: direct step toward the crumb (already walked once).
        Vector3 toCrumb = crumb - transform.position;
        toCrumb.y = 0f;
        if (EnemyNavigation.UsesFallback(status)
            && toCrumb.sqrMagnitude > 0.0001f
            && EnemyNavigation.TryUnblockedDir(motor, transform.position, toCrumb.normalized, out Vector3 slid))
        {
            EnemyNavigationDebug.For(motor)?.RecordFallback("HomeTrail direct step (no NavMesh)");
            motor.SetMoveDirection(slid);
            TickHomeTrailStuck(moved: true);
            return true;
        }

        motor.Stop();
        TickHomeTrailStuck(moved: false);
        return true;
    }

    void TickHomeTrailStuck(bool moved)
    {
        Vector3 delta = transform.position - homeTrailStuckPos;
        delta.y = 0f;
        if (moved && delta.magnitude > 0.18f)
        {
            homeTrailStuckPos = transform.position;
            homeTrailStuck = 0f;
            return;
        }

        homeTrailStuck += EnemyClock.deltaTime;
        if (homeTrailStuck < 0.55f)
            return;

        // Stuck on a crumb → skip to an older one (further toward home).
        homeTrailStuck = 0f;
        homeTrailStuckPos = transform.position;
        AdvanceHomeTrailTarget();
        if (homeTrailFollowRemaining > 0)
            AdvanceHomeTrailTarget(); // skip an extra if still jammed
    }

    void ClearHomeTrail()
    {
        homeTrailCount = 0;
        homeTrailHead = 0;
        homeTrailFollowRemaining = 0;
        nextHomeTrailRecordTime = 0f;
        homeTrailStuck = 0f;
    }

    float GetReturnToPatrolSpeed()
    {
        if (returnToPatrolSpeed > 0f)
            return returnToPatrolSpeed;
        if (chaseSpeed > 0f)
            return chaseSpeed;
        return Mathf.Max(patrolSpeed * 1.5f, 0.1f);
    }

    void TickApproachStuck(bool stuckNow)
    {
        if (!stuckNow)
        {
            approachStuck = 0f;
            approachStuckPos = transform.position;
            return;
        }

        Vector3 delta = transform.position - approachStuckPos;
        delta.y = 0f;
        if (delta.magnitude > 0.2f)
        {
            approachStuckPos = transform.position;
            approachStuck = 0f;
            return;
        }

        approachStuck += EnemyClock.deltaTime;
        if (approachStuck < 0.85f)
            return;

        approachStuck = 0f;

        // Still in detect hysteresis → chase keeps priority. With a NavMesh, drop the
        // path and let the agent plan again (at most once per stuck window) instead of
        // shoving at the player; physics probing is only for scenes without one.
        if (player != null && (alwaysDetectPlayer || chasing))
        {
            if (EnemyNavigation.HasAgent(motor))
            {
                EnemyNavigation.ForceRepath(motor);
                EnemyNavigationDebug.For(motor)?.RecordFallback("Stuck: ForceRepath");
            }
            else
                ApproachWithoutNavMesh(player.position);
            return;
        }

        // Left detect and stuck while trying to close a non-chase goal: go home.
        if (!alwaysDetectPlayer)
            BeginReturnToPatrol();
    }

    /// <summary>
    /// Closing in stays at chase speed. Sidesteps, backing away, and orbiting a slot do not.
    /// Same cap for AI orbit and reaction Hold. Hold can go slower still when the
    /// chart's hold fraction is below Strafe Speed.
    /// </summary>
    float StrafeScale(bool holding)
    {
        float scale = strafeSpeedScale;
        if (holding && reactions != null)
            scale = Mathf.Min(scale, reactions.HoldStrafeSpeed);
        return Mathf.Clamp(scale, 0.1f, 1f);
    }

    void ApplyStrafeSpeed(bool holding)
    {
        float scale = StrafeScale(holding);
        // Keep the motor's sideways cap in sync; GetActiveSpeed uses the min of both.
        motor.speedScale = scale;
        motor.strafeSpeedMultiplier = scale;
    }

    bool MoveIsStrafe(Vector3 moveDir)
    {
        moveDir.y = 0f;
        if (moveDir.sqrMagnitude < 0.0001f || player == null)
            return false;

        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.0001f)
            return false;

        return Vector3.Dot(moveDir.normalized, toPlayer.normalized) < 0.45f;
    }

    bool UpdateChase(Vector3 playerPos, float dist)
    {
        if (alwaysDetectPlayer)
        {
            chasing = true;
            allyCallActive = false;
            return true;
        }

        if (allyCallActive && EnemyClock.time >= allyCallUntil)
            allyCallActive = false;

        if (!chasing)
        {
            if (InsideNoticeShape(playerPos, dist))
                chasing = true;
        }
        else if (dist > disengageDistance)
        {
            // Ally-call keeps pursuit alive a bit past normal disengage so hallway
            // partners can close in from outside their own notice cone.
            if (!(allyCallActive && EnemyClock.time < allyCallUntil))
            {
                chasing = false;
                allyCallActive = false;
            }
        }

        if (allyCallActive && InsideNoticeShape(playerPos, dist))
            allyCallActive = false;

        return chasing;
    }

    void BroadcastDetectionToAllies()
    {
        if (!broadcastDetection || player == null || IsCombatSuspended)
            return;

        float radius = Mathf.Max(0.5f, detectionShareRadius);
        float r2 = radius * radius;
        Vector3 origin = transform.position;

        for (int i = 0; i < All.Count; i++)
        {
            EnemyAI other = All[i];
            if (other == null || other == this || !other.isActiveAndEnabled)
                continue;
            if (!other.shareDetection || other.IsCombatSuspended)
                continue;

            Vector3 delta = other.transform.position - origin;
            delta.y = 0f;
            if (delta.sqrMagnitude > r2)
                continue;

            other.ReceiveAllyDetection(this, player);
        }
    }

    /// <summary>
    /// Another enemy in range spotted the player. Join the chase without needing
    /// our own notice cone — unless Share Detection is off (indifferent).
    /// </summary>
    public void ReceiveAllyDetection(EnemyAI source, Transform spottedPlayer)
    {
        if (!shareDetection || IsCombatSuspended || spottedPlayer == null)
            return;
        if (source == null || source == this)
            return;
        if (chasing || returningToPatrol || isAlerting)
            return;
        if (motor != null && motor.moveType == EnemyMotor.EnemyMoveType.Fixed)
            return;

        player = spottedPlayer;
        PropagatePlayerToCombat();

        chasing = true;
        allyCallActive = true;
        allyCallUntil = EnemyClock.time + Mathf.Max(0.5f, allyCallDuration);
        returningToPatrol = false;
        sawPlayerLastFrame = true;

        // Seed a last-seen crumb so they path toward the fight without LOS yet.
        RecordSighting(spottedPlayer.position);
        if (source != null)
            RecordSighting(source.transform.position);

        if (useAlert && !isAlerting && EnemyClock.time >= nextAlertAllowedTime)
            StartAlert(alertDuration * allyCallAlertScale);

        // Push openers may still claim the single rush if nobody has it yet.
        TryBeginOpeningRushOnSpot();
    }

    void BeginStrafe()
    {
        strafing = true;
        strafeSign = Random.value < 0.5f ? -1f : 1f;
        // Prefer the orbit direction that opens space from the nearest ally.
        if (preferSeparation && player != null)
            strafeSign = PreferOpenStrafeSign(player.position, strafeSign);
        strafePhase = Random.Range(0f, Mathf.PI * 2f);
        strafeFlipAt = 0f;
        strafeStuck = 0f;
    }

    void LooseStrafe(Vector3 playerPos, float radius)
    {
        Vector3 toPlayer = playerPos - transform.position;
        toPlayer.y = 0f;
        float d = toPlayer.magnitude;
        Vector3 radial = d > 0.05f ? toPlayer / d : transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, radial) * strafeSign;

        if (EnemyClock.time >= strafeFlipAt && ShouldFlipStrafe(side))
        {
            strafeSign = -strafeSign;
            strafeFlipAt = EnemyClock.time + 0.45f;
            strafeStuck = 0f;
            side = -side;
        }

        // Stay on the orbit. A wide breathe used to walk them out of range,
        // and the approach would pull them straight back in.
        float breathe = Mathf.Sin(EnemyClock.time * 0.35f + strafePhase);
        float preferred = radius * Mathf.Lerp(0.94f, 1.02f, (breathe + 1f) * 0.5f);
        float inward = Mathf.Clamp((d - preferred) * 0.4f, -0.25f, 0.45f);
        // Side-weighted orbit: less radial shove so they don't skate into the player.
        Vector3 move = side * 1.15f + radial * inward;

        // Soft pack spacing: only inside the comfort bubble, mostly along the orbit.
        Vector3 separate = SeparationSteer(radial, side);
        if (separate.sqrMagnitude > 0.0001f)
            move += separate;

        if (move.sqrMagnitude < 0.0001f)
        {
            motor.Stop();
            EnemyNavigation.ResetPath(motor);
            return;
        }

        if (EnemyNavigation.TryUnblockedDir(motor, transform.position, move.normalized, out Vector3 clear))
            move = clear;
        else if (EnemyNavigation.TryUnblockedDir(motor, transform.position, -side, out clear))
        {
            strafeSign = -strafeSign;
            move = clear;
        }
        else
        {
            motor.Stop();
            EnemyNavigation.ResetPath(motor);
            return;
        }

        motor.SetMoveAndFacing(move, radial);
        EnemyNavigation.ResetPath(motor);
    }

    float PreferOpenStrafeSign(Vector3 playerPos, float fallbackSign)
    {
        Vector3 toPlayer = playerPos - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.0001f)
            return fallbackSign;

        Vector3 radial = toPlayer.normalized;
        Vector3 left = Vector3.Cross(Vector3.up, radial);
        Vector3 right = -left;
        float leftClear = NeighborClearanceAlong(left);
        float rightClear = NeighborClearanceAlong(right);
        if (Mathf.Abs(leftClear - rightClear) < 0.15f)
            return fallbackSign;
        return leftClear > rightClear ? 1f : -1f;
    }

    float NeighborClearanceAlong(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
            return 0f;
        dir.Normalize();

        float best = separationComfort;
        for (int i = 0; i < All.Count; i++)
        {
            EnemyAI other = All[i];
            if (!IsSeparationPeer(other))
                continue;

            Vector3 delta = other.transform.position - transform.position;
            delta.y = 0f;
            float ahead = Vector3.Dot(delta, dir);
            if (ahead <= 0.05f)
                continue;

            float lateral = (delta - dir * ahead).magnitude;
            if (lateral > separationComfort * 0.85f)
                continue;

            best = Mathf.Min(best, ahead);
        }

        return best;
    }

    /// <summary>
    /// Soft away-from-allies steer used only while orbiting. Zero outside the
    /// comfort cushion so packs can share a side of the ring without fighting.
    /// </summary>
    Vector3 SeparationSteer(Vector3 radial, Vector3 side)
    {
        if (!preferSeparation || separationWeight <= 0.01f)
            return Vector3.zero;

        float comfort = Mathf.Max(0.25f, separationComfort);
        float comfortSq = comfort * comfort;
        float selfRadius = motor.BodyRadius;
        Vector3 sum = Vector3.zero;
        int hits = 0;

        for (int i = 0; i < All.Count; i++)
        {
            EnemyAI other = All[i];
            if (!IsSeparationPeer(other))
                continue;

            Vector3 delta = transform.position - other.transform.position;
            delta.y = 0f;
            float distSq = delta.sqrMagnitude;
            if (distSq < 0.0001f || distSq >= comfortSq)
                continue;

            float dist = Mathf.Sqrt(distSq);
            // 0 at the edge of the bubble, 1 when the bodies touch. Colliders never let
            // the centers meet, so ramping down to zero distance would barely push.
            float contact = selfRadius + other.motor.BodyRadius;
            float t = Mathf.InverseLerp(comfort, contact, dist);
            t *= t; // gentle until they are nearly touching

            Vector3 away = delta / dist;
            // Keep the push mostly tangential so they slide apart on the orbit
            // instead of abandoning the ring or diving into the player.
            float alongSide = Vector3.Dot(away, side.normalized);
            float alongRadial = Vector3.Dot(away, radial);
            // Toward the player (positive radial) is heavily damped.
            if (alongRadial > 0f)
                alongRadial *= 0.2f;

            Vector3 steered = side.normalized * alongSide + radial * alongRadial;
            if (steered.sqrMagnitude < 0.0001f)
            {
                steered = away - radial * Mathf.Max(0f, Vector3.Dot(away, radial));
                if (steered.sqrMagnitude < 0.0001f)
                    continue;
            }

            sum += steered.normalized * t;
            hits++;
        }

        if (hits == 0 || sum.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        return Vector3.ClampMagnitude(sum, 1f) * separationWeight;
    }

    bool IsSeparationPeer(EnemyAI other)
    {
        if (other == null || other == this || !other.isActiveAndEnabled)
            return false;
        if (!other.preferSeparation)
            return false;
        if (other.IsCombatSuspended || other.motor == null)
            return false;
        if (other.motor.moveType == EnemyMotor.EnemyMoveType.Fixed)
            return false;
        // Only space out from allies that are also in the fight — not patrol bodies.
        if (!other.chasing && !other.strafing && !other.openingRushing)
            return false;
        if (player != null && other.player != null && other.player != player)
            return false;
        return true;
    }

    bool ShouldFlipStrafe(Vector3 side)
    {
        side.y = 0f;
        if (side.sqrMagnitude < 0.0001f)
            return false;
        side.Normalize();

        // Already grinding against something: turn around even if the probe misses.
        if (motor.GetSpeed() < 0.2f)
        {
            strafeStuck += EnemyClock.deltaTime;
            if (strafeStuck > 0.2f && !StrafeBlocked(-side))
                return true;
        }
        else
        {
            strafeStuck = 0f;
        }

        return StrafeBlocked(side) && !StrafeBlocked(-side);
    }

    bool StrafeBlocked(Vector3 dir)
    {
        float body = 0.35f;
        if (motor.controller != null)
        {
            float scale = Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
            body = motor.controller.radius * scale + 0.12f;
        }

        Vector3 origin = transform.position + Vector3.up * 0.45f + dir * body;
        int count = Physics.RaycastNonAlloc(origin, dir, StrafeHits, 0.55f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform hit = StrafeHits[i].transform;
            if (hit == null || hit == transform || hit.IsChildOf(transform))
                continue;
            if (player != null && (hit == player || hit.IsChildOf(player)))
                continue;
            return true;
        }

        return false;
    }

    static readonly RaycastHit[] StrafeHits = new RaycastHit[8];

    bool InsideNoticeShape(Vector3 playerPos, float dist)
    {
        if (alwaysDetectPlayer)
            return true;

        Vector3 to = playerPos - transform.position;
        to.y = 0f;
        if (to.sqrMagnitude < 0.0001f)
            return true;

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f)
            fwd = Vector3.forward;

        bool inFront = Vector3.Dot(fwd.normalized, to.normalized) >= 0f;
        float range = inFront ? detectDistance : detectBackDistance;
        return dist <= range;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    void OnValidate()
    {
        detectDistance = Mathf.Max(0.1f, detectDistance);
        detectBackDistance = Mathf.Clamp(detectBackDistance, 0.1f, detectDistance);
        disengageDistance = Mathf.Max(detectDistance, disengageDistance);
        patrolLeashRadius = Mathf.Max(0f, patrolLeashRadius);

        EnemyReactionChart chart = GetComponent<EnemyReactionChart>();
        if (chart != null)
            chart.RefreshShares();
    }

    void OnDrawGizmosSelected()
    {
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f)
            fwd = Vector3.forward;
        fwd.Normalize();

        Gizmos.color = new Color(1f, 0.45f, 0.2f, 0.9f);
        DrawArc(origin, fwd, detectDistance, -90f, 90f);
        Gizmos.color = new Color(0.3f, 0.75f, 1f, 0.9f);
        DrawArc(origin, fwd, detectBackDistance, 90f, 270f);
        Gizmos.color = new Color(1f, 0.9f, 0.25f, 0.35f);
        DrawArc(origin, fwd, Mathf.Max(detectDistance, disengageDistance), 0f, 360f);

        if (patrolLeashRadius > 0.01f)
        {
            Vector3 home = Application.isPlaying ? GetPatrolHome() : (
                patrolHome != null ? patrolHome.position :
                (patrol != null && patrol.HasRoute ? patrol.GetHomePosition() : transform.position));
            Gizmos.color = new Color(0.2f, 1f, 0.45f, 0.35f);
            DrawArc(home, Vector3.forward, patrolLeashRadius, 0f, 360f);
        }
    }

    static void DrawArc(Vector3 origin, Vector3 forward, float radius, float fromDeg, float toDeg)
    {
        const int seg = 24;
        float span = toDeg - fromDeg;
        Vector3 prev = origin + (Quaternion.AngleAxis(fromDeg, Vector3.up) * forward) * radius;
        for (int i = 1; i <= seg; i++)
        {
            float ang = fromDeg + span * (i / (float)seg);
            Vector3 next = origin + (Quaternion.AngleAxis(ang, Vector3.up) * forward) * radius;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }

    /// <summary>
    /// True when this guard absorbs a hit from sourceWorldPosition.
    /// MeleeHitbox and EnemyHealth both call this, so a block is decided in one place.
    /// Front uses the facing captured when this guard started, not the current sprite facing.
    /// </summary>
    public bool BlocksAttackFrom(Vector3 sourceWorldPosition)
    {
        if (!isDefending)
            return false;

        if (defendCoverage == DefendCoverage.AllDirections)
            return true;

        Vector3 fwd = defendFacing;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f)
            fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f)
            return true;

        Vector3 from = sourceWorldPosition - transform.position;
        from.y = 0f;
        if (from.sqrMagnitude < 0.001f)
            return true;

        return Vector3.Dot(fwd.normalized, from.normalized) > 0f;
    }

    public Vector3 DefendFacing => defendFacing.sqrMagnitude > 0.001f ? defendFacing : transform.forward;

    void OnDisable()
    {
        All.Remove(this);

        if (isDefending)
            EndDefense();

        StopBlockShake();

        chasing = false;
        allyCallActive = false;
        EndOpeningRush();
        if (lastRegisteredPlayer != null)
        {
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);
            lastRegisteredPlayer = null;
        }
    }

    void OnDestroy()
    {
        All.Remove(this);
        if (lastRegisteredPlayer != null)
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);
    }

    void StartAlert(float duration)
    {
        if (!useAlert)
        {
            ApplyAlertIconVisibility(forceHide: true);
            return;
        }

        ResolveAlertIcon();
        isAlerting = true;
        alertEndTime = EnemyClock.time + Mathf.Max(0f, duration);

        bool showIcon = alertDuration > 0.01f && duration > 0.01f;
        ApplyAlertIconVisibility(forceHide: !showIcon);
    }

    void EndAlert()
    {
        isAlerting = false;
        nextAlertAllowedTime = EnemyClock.time + reAlertGracePeriod;
        ApplyAlertIconVisibility(forceHide: true);
    }

    /// <summary>A hit was blocked. Jitters the sprite. Real damage does not call this.</summary>
    public void NotifyBlockedHit()
    {
        if (!isDefending || animator == null)
            return;

        if (blockShakeRoutine != null)
            StopCoroutine(blockShakeRoutine);

        blockShakeRoutine = StartCoroutine(BlockShake());
    }

    IEnumerator BlockShake()
    {
        Transform body = animator.transform;
        if (!blockShakeHasRest)
        {
            blockShakeRestLocal = body.localPosition;
            blockShakeHasRest = true;
        }

        float duration = Mathf.Max(0.01f, blockShakeDuration);
        float distance = Mathf.Max(0f, blockShakeDistance);
        float t = 0f;

        while (t < duration)
        {
            t += EnemyClock.deltaTime;
            float damp = 1f - Mathf.Clamp01(t / duration);
            Vector2 offset = Random.insideUnitCircle * distance * damp;
            body.localPosition = blockShakeRestLocal + new Vector3(offset.x, offset.y, 0f);
            yield return null;
        }

        body.localPosition = blockShakeRestLocal;
        blockShakeHasRest = false;
        blockShakeRoutine = null;
    }

    void StopBlockShake()
    {
        if (blockShakeRoutine != null)
        {
            StopCoroutine(blockShakeRoutine);
            blockShakeRoutine = null;
        }

        if (blockShakeHasRest && animator != null)
            animator.transform.localPosition = blockShakeRestLocal;

        blockShakeHasRest = false;
    }

    /// <summary>
    /// A hit that got through the guard ends it so the hurt reaction can play.
    /// The same swing does not raise the guard again.
    /// </summary>
    public void BreakDefense()
    {
        if (reactions != null)
            reactions.CancelReaction();

        if (isDefending)
            EndDefense();
    }

    void StartDefense()
    {
        isDefending = true;
        defendTimer = defendDuration;

        // Consume the chart roll so EndDefense cannot immediately re-arm the same Defend.
        if (reactions != null)
            reactions.ConsumeDefend();

        Vector3 facing = transform.forward;
        facing.y = 0f;
        defendFacing = facing.sqrMagnitude > 0.001f ? facing.normalized : Vector3.forward;
        HoldDefendFacing();

        if (animator)
            animator.SetBool("isDefending", true);
    }

    void EndDefense()
    {
        isDefending = false;

        if (motor != null)
            motor.lockFacing = false;

        if (animator)
            animator.SetBool("isDefending", false);
    }

    /// <summary>
    /// Keeps the root yaw on the direction chosen for this guard.
    /// The sprite still billboards. DefendFacing only picks which defend pose plays.
    /// The next StartDefense captures a new direction.
    /// </summary>
    void HoldDefendFacing()
    {
        if (motor == null)
            return;

        motor.Stop();
        motor.lockFacing = true;
        motor.ForceFacing(defendFacing);
    }
}
