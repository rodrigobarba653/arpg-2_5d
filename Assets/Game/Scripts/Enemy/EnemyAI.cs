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

    public enum EngageStyle
    {
        [InspectorName("Orbit (strafe first)")]
        Orbit,
        [InspectorName("Push (opening rush)")]
        Push
    }

    public enum DefendCoverage
    {
        Front,
        AllDirections
    }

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

    public enum LongRangeFireMode
    {
        [InspectorName("Timed")]
        Timed,
        [InspectorName("Timed+Reactive")]
        Reactive
    }

    [Header("Behavior")]
    [Tooltip("If true, this enemy only walks its EnemyPatrol route. Never notices, " +
             "chases, or attacks the player. Use for ambient NPCs (e.g. a Soldier that just paces).")]
    public bool patrolOnly;

    [Tooltip("If true, this enemy always knows where the player is: no notice cone, " +
             "no disengage distance. Toggle per enemy in the Inspector.")]
    public bool alwaysDetectPlayer;

    [Header("Detection")]
    [Tooltip("Notice range in the front half. The back half uses Detect Back Distance.")]
    public float detectDistance = 6f;

    [Tooltip("Notice range in the back half. Kept shorter than the front so the enemy is easier to approach from behind.")]
    public float detectBackDistance = 3f;

    [Tooltip("After the enemy has noticed the player, they keep chasing until the player is this far away.")]
    public float disengageDistance = 12f;

    [Header("Detection: Alert")]
    [Tooltip("If true, the enemy freezes and shows alertIcon for alertDuration seconds the first time the player enters detectDistance.")]
    public bool useAlert = true;

    [Tooltip("Child GameObject (usually a '!' sprite) shown during the alert.")]
    public GameObject alertIcon;

    public float alertDuration = 1f;

    [Tooltip("Grace time after losing sight before another alert can fire (prevents flicker at the edge of detect range).")]
    public float reAlertGracePeriod = 0.5f;

    [Tooltip("Time after losing sight (and finishing any combat action) before the enemy " +
             "returns to non-combat anims (Idle / Move).")]
    public float combatExitDelay = 3f;

    [Header("Detection: Allies")]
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

    [Header("Speeds")]
    [Tooltip("Speed while walking the route, with no player in sight.")]
    public float patrolSpeed = 1.5f;

    [Tooltip("Speed while chasing, rushing, or searching for the player. 0 = Move Speed on Enemy Motor.")]
    public float chaseSpeed = 0f;

    [Tooltip("Speed while returning home to the patrol route. 0 = chaseSpeed if set, else patrolSpeed × 1.5. " +
             "When the route resumes, patrolSpeed applies again.")]
    public float returnToPatrolSpeed = 0f;

    [Tooltip("Fraction of chase speed when the enemy is not closing in. That covers circling a surround slot, the hold sidestep, and stepping away.")]
    [Range(0.1f, 1f)]
    public float strafeSpeedScale = 0.25f;

    [Header("Movement: Around The Player")]
    [Tooltip("Orbit radius. The enemy only approaches until it reaches this, then strafes here and the attack countdown starts. A reaction takes over before that countdown fires.")]
    public float stopDistance = 1.5f;

    [Tooltip("If true, this enemy takes a slot on a circle around the player " +
             "(shared with every other engaging enemy of the same target) " +
             "instead of pathing straight to the player's exact position. " +
             "Stops enemies from stacking on top of each other when several " +
             "are chasing at once. Disable for enemies that should always " +
             "approach head-on (e.g. a solo boss).")]
    public bool surroundPlayer = true;

    [Tooltip("Orbit: approach a surround slot, then strafe before attacking. " +
             "Push: on first detect, one enemy is allowed to rush the player and swing ASAP; " +
             "other pushers wait in surround so they don't all charge together.")]
    public EngageStyle engageStyle = EngageStyle.Orbit;

    [Tooltip("How long the opening rush may last before falling back to surround/strafe.")]
    public float openingRushMaxTime = 2.2f;

    [Tooltip("Alert duration multiplier while claiming an opening rush (Push only).")]
    [Range(0f, 1f)]
    public float openingRushAlertScale = 0.3f;

    [Header("Movement: Spacing Between Allies")]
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

    [Header("Movement: Player Lost")]
    [Tooltip("How close the enemy must get to a last-seen / trail point before taking the next one.")]
    public float lastSeenArriveDistance = 0.7f;

    [Tooltip("Seconds to wait on the final last-seen point before giving up and returning to patrol.")]
    public float lastSeenWait = 0.55f;

    [Tooltip("How often a breadcrumb is dropped while the player is visible.")]
    public float trailRecordInterval = 0.2f;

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

    [Header("Movement: Return To Patrol")]
    [Tooltip("Max planar distance from the patrol home (waypoint centroid, or spawn) " +
             "while chasing. Beyond this the enemy abandons the chase and returns. " +
             "0 disables the leash.")]
    public float patrolLeashRadius = 18f;

    [Tooltip("Optional override for the leash center. Empty = waypoint centroid, else spawn position.")]
    public Transform patrolHome;

    [Tooltip("While away from patrol, remember own footsteps and walk them back on return. Only used where there is no NavMesh; with one, the agent plans the way home.")]
    public bool useHomeTrail = true;

    [Tooltip("Seconds between home-trail crumbs while chasing / investigating.")]
    public float homeTrailRecordInterval = 0.35f;

    [Tooltip("Minimum planar move before a new home crumb is stored.")]
    public float homeTrailMinMove = 0.45f;

    [Tooltip("How close to a home crumb before advancing to the previous one on the way back.")]
    public float homeTrailArriveDistance = 0.85f;

    [Header("Attacks: Melee")]
    [Tooltip("Yes swings at the melee attack distance. Only When Close swings inside Melee Close Distance. No never swings.")]
    public MeleeAttackMode meleeAttack = MeleeAttackMode.Yes;

    [Tooltip("Swing range when Melee Attack is Only When Close.")]
    public float meleeCloseDistance = 1.5f;

    [Header("Attacks: Long Range")]
    [Tooltip("Shows the ranged attack and the directional shoot point. Mobile or Fixed stays on the motor.")]
    public bool longRangeAttacker;

    [Tooltip("Both modes shoot only after reaching the orbit, on cooldown. A Hold, Step Back, or Defend cancels a shot that has not started. Timed+Reactive also rolls Shoot on the chart.")]
    public LongRangeFireMode longRangeFire = LongRangeFireMode.Timed;

    [Tooltip("Keep Distance only. The timed attack is also a shot while the player is outside the orbit, within the shot's Attack Distance and in sight. Off shoots on a timer only from the orbit.")]
    public bool shootTimedFromAfar;

    [Tooltip("Used when this enemy shoots and can also swing. Keep Distance holds the shoot orbit and melees only if the close reaction says so. Close In chases, shoots every attack while the player is outside the punch, and inside the punch rolls melee or shot from Close In Melee Share.")]
    public HybridEngage hybridEngage = HybridEngage.KeepDistance;

    [Tooltip("Close In only. Out of every 10 attacks while the player is inside the punch, this many are melee. The rest are shots. Outside the punch every attack is a shot.")]
    [Range(0, 10)]
    public int closeInMeleeShare = 7;

    [Header("Defense")]
    [Tooltip("Shows Defend on the reaction chart. A Defend roll raises the guard. Off, and that column is hidden and its points fold back into Hold.")]
    public bool canDefend = true;

    [Tooltip("Front blocks the half in front of the direction they set the guard. All Directions blocks a hit from anywhere.")]
    public DefendCoverage defendCoverage = DefendCoverage.Front;

    public float defendDuration = 1.5f;

    [Tooltip("How long the sprite jitters when a hit is blocked.")]
    public float blockShakeDuration = 0.22f;

    [Tooltip("How far the sprite jitters, in local units, when a hit is blocked.")]
    public float blockShakeDistance = 0.24f;

    // ---------- Runtime state (shown live by the Inspector, never saved) ----------

    /// <summary>What the body is doing. Exactly one per frame, set by the branch that owns the motor.</summary>
    public enum Movement
    {
        None,
        PatrolOnly,
        EventHold,
        Alert,
        AlertRush,
        Attack,
        Defend,
        Fixed,
        ReturnToPatrol,
        Breadcrumbs,
        LastSeenTrail,
        Patrol,
        OpeningRush,
        ReactionHold,
        ReactionStepBack,
        Strafe,
        Chase
    }

    /// <summary>Which setting the current top speed comes from.</summary>
    public enum SpeedSource
    {
        MotorMoveSpeed,
        Patrol,
        Chase,
        ReturnToPatrol
    }

    public Movement ActiveMovement { get; private set; }
    public SpeedSource ActiveSpeedSource { get; private set; }

    [System.NonSerialized] public bool isDefending;
    [System.NonSerialized] public bool isAlerting;
    [System.NonSerialized] public bool isInCombat;

    public bool IsChasing => chasing;
    public bool IsReturningToPatrol => returningToPatrol;
    public bool IsStrafing => strafing;

    /// <summary>
    /// Going after the player at full chase speed: chase, opening rush, breadcrumbs, last seen.
    /// Patrol, strafe, stepping back and the way home walk.
    /// </summary>
    public bool IsRunning => ActiveSpeedSource == SpeedSource.Chase && motor != null && !motor.IsStrafeSpeed;

    public bool IsOpeningRushing => openingRushing;

    /// <summary>True while patrol-only or an event is holding combat off.</summary>
    public bool IsCombatSuspended => patrolOnly || IsHeldByEvent;

    /// <summary>Held on its own (Reveal Object) or with every enemy (an event with Stops Enemies).</summary>
    public bool IsHeldByEvent => combatHeldByEvent || GameplayLock.IsLocked(GameplayLockChannels.Enemies);

    static readonly List<EnemyAI> All = new List<EnemyAI>(32);

    Animator animator;
    EnemyCombatController melee;
    EnemyRangedCombatController ranged;
    EnemyPatrol patrol;
    EnemyReactionChart reactions;

    /// <summary>
    /// Set by EventRunner actions (Reveal Enemies). Skips notice/chase/attack while held;
    /// motor gravity still runs so they can fall into the scene.
    /// </summary>
    bool combatHeldByEvent;
    float eventAlertUntil = -1f;
    bool skipNextAlert;

    // Detection
    bool chasing;
    bool sawPlayerLastFrame;
    bool wasInsideNoticeShape;
    bool allyCallActive;
    float allyCallUntil;
    float alertEndTime;
    float nextAlertAllowedTime;
    float exitCombatAt;

    // Around the player
    Transform lastRegisteredPlayer; // who we're currently registered with in EnemySurroundGroup
    bool openingRushing;
    float openingRushUntil;
    bool strafing;
    float strafeSign = 1f;
    float strafePhase;
    float strafeFlipAt;
    float strafeStuck;
    float approachStuck;
    Vector3 approachStuckPos;

    // Close In roll
    bool hasCloseChoice;
    bool closeChoiceIsMelee;

    // Defense
    float defendTimer;
    Vector3 defendFacing;
    Coroutine blockShakeRoutine;
    Vector3 blockShakeRestLocal;
    bool blockShakeHasRest;

    // Player lost
    bool investigatingLastSeen;
    float nextTrailRecordTime;
    float lastSeenWaitTimer;
    int breadcrumbFollowSeq = -1; // cursor into PlayerBreadcrumbTrail, only advances forward
    bool followingPlayerBreadcrumbs;
    float breadcrumbReleaseTimer;
    float lostDetectBreadcrumbUntil;

    // Return to patrol
    Vector3 spawnHome;
    bool returningToPatrol;
    float nextHomeTrailRecordTime;
    int homeTrailAge; // crumb being walked to on return: 1 = newest, homeTrail.Count = closest to home
    float homeTrailStuck;
    Vector3 homeTrailStuckPos;

    // Where the player was seen, newest first out.
    readonly PositionTrail sightTrail = new PositionTrail(10);

    // Own footsteps while away from patrol, walked back in reverse on return.
    readonly PositionTrail homeTrail = new PositionTrail(40);

    // ---------- Tuning shared by several branches (not per enemy) ----------

    /// <summary>Return speed over Patrol Speed when Return To Patrol Speed and Chase Speed are both 0.</summary>
    public const float ReturnSpeedOverPatrol = 1.5f;

    /// <summary>Extra room past the orbit ring before a strafing enemy counts as outside it.</summary>
    const float OrbitExitScale = 1.35f;
    const float OrbitExitPadding = 0.25f;
    const float OrbitEnterPadding = 0.2f;

    /// <summary>Extra room past the punch before "close" ends, so the edge does not flicker.</summary>
    const float PunchExitScale = 1.25f;
    const float PunchExitPadding = 0.15f;

    /// <summary>Strafe: how much is sideways, and how far the ring breathes in and out.</summary>
    const float StrafeSideWeight = 1.15f;
    const float StrafeRingMin = 0.94f;
    const float StrafeRingMax = 1.02f;
    const float StrafeBreatheRate = 0.35f;
    const float StrafeFlipCooldown = 0.45f;
    const float StrafeStuckTime = 0.2f;

    /// <summary>Below this alignment with the player, a move counts as a sidestep and slows down.</summary>
    const float ClosingInDot = 0.45f;

    /// <summary>Step Back asks the agent for a point this far behind.</summary>
    const float StepBackProbe = 2f;

    /// <summary>Chasing without advancing: seconds before planning again, and what counts as advancing.</summary>
    const float ApproachStuckTime = 0.85f;
    const float ApproachStuckMove = 0.2f;

    /// <summary>The same, while walking back over its own footsteps.</summary>
    const float HomeTrailStuckTime = 0.55f;
    const float HomeTrailStuckMove = 0.18f;

    /// <summary>Without a route, this close to the spawn point counts as home.</summary>
    const float HomeRadius = 1.25f;

    // ---------- Weapon questions shared with the attack controllers and the chart ----------

    public bool ReactiveShooter => longRangeAttacker && longRangeFire == LongRangeFireMode.Reactive;

    public bool UsesMelee => meleeAttack != MeleeAttackMode.No;

    public bool CanMixRangeAndMelee => longRangeAttacker && UsesMelee;

    public bool ClosesIn => CanMixRangeAndMelee && hybridEngage == HybridEngage.CloseIn;

    /// <summary>Close In already shoots on a timer from any distance.</summary>
    public bool TimedShotFromAfar => longRangeAttacker && shootTimedFromAfar && !ClosesIn;

    public float MeleeRange(EnemyCombatController combat)
    {
        if (meleeAttack == MeleeAttackMode.OnlyWhenClose)
            return meleeCloseDistance;

        return combat != null ? combat.attackDistance : meleeCloseDistance;
    }

    /// <summary>Distance at which an enemy that was inside punch range counts as out of it.</summary>
    public static float PunchExitRange(float range) => range * PunchExitScale + PunchExitPadding;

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
        if (strafing && dist <= r * OrbitExitScale + OrbitExitPadding)
            return true;
        return dist <= r + OrbitEnterPadding;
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

        // Latch the roll past the punch edge so a 0.05 m bob does not drop melee.
        if (hasCloseChoice)
        {
            if (dist > PunchExitRange(range))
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

    /// <summary>EventRunner hold: clear chase state and stop planar move; gravity still applies.</summary>
    public void SetCombatHeldByEvent(bool held)
    {
        combatHeldByEvent = held;
        if (!held)
            return;

        ResetEngagement();
        sawPlayerLastFrame = false;

        if (motor != null)
        {
            ResetSpeed();
            motor.Stop();
        }
    }

    /// <summary>Shows the "!" for a while during an event hold. Only the icon: it does not notice the player.</summary>
    public void ShowEventAlert(float seconds)
    {
        eventAlertUntil = Time.time + Mathf.Max(0f, seconds);
    }

    /// <summary>
    /// From now on this enemy knows where the player is at any distance. It attacks as soon as
    /// nothing holds it, without the spotting pause.
    /// </summary>
    public void EngagePlayer()
    {
        patrolOnly = false;
        alwaysDetectPlayer = true;
        skipNextAlert = true;
    }

    /// <summary>Forget the fight: no chase, strafe, rush, ally call, trails or surround slot.</summary>
    void ResetEngagement()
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
        UnregisterSurroundIfAny();
    }

    /// <summary>Drop whatever was under way, so no strike or guard stays up during the event.</summary>
    void BeginEventHold()
    {
        sawPlayerLastFrame = false;

        if (melee != null)
            melee.CancelAttack();
        if (ranged != null)
            ranged.CancelAttack();
        if (isDefending)
            EndDefense();
    }

    void TickEventCombatHold()
    {
        ResetEngagement();

        if (isAlerting)
            EndAlert();
        else
            SetAlertIcon(Time.time < eventAlertUntil);

        if (motor != null)
            motor.Stop();
    }

    void TickPatrolOnly()
    {
        ResetEngagement();

        if (motor != null)
            PatrolOrStand();
    }

    /// <summary>Walk the route at Patrol Speed, or stand still without one.</summary>
    void PatrolOrStand()
    {
        SetSpeed(SpeedSource.Patrol);

        if (patrol != null && patrol.HasRoute)
            patrol.Tick(transform, motor);
        else
            motor.Stop();
    }

    // ---------- Speed: the only place that decides how fast this enemy moves ----------

    /// <summary>Units per second each speed setting resolves to, fallbacks included.</summary>
    public float ResolveSpeed(SpeedSource source)
    {
        float baseSpeed = motor != null ? motor.moveSpeed : 0f;
        switch (source)
        {
            case SpeedSource.Patrol:
                return patrolSpeed > 0f ? patrolSpeed : baseSpeed;
            case SpeedSource.Chase:
                return chaseSpeed > 0f ? chaseSpeed : baseSpeed;
            case SpeedSource.ReturnToPatrol:
                if (returnToPatrolSpeed > 0f)
                    return returnToPatrolSpeed;
                return chaseSpeed > 0f ? chaseSpeed : Mathf.Max(patrolSpeed * ReturnSpeedOverPatrol, 0.1f);
            default:
                return baseSpeed;
        }
    }

    void SetSpeed(SpeedSource source)
    {
        ActiveSpeedSource = source;
        motor.SetSpeed(ResolveSpeed(source));
    }

    void ResetSpeed()
    {
        ActiveSpeedSource = SpeedSource.MotorMoveSpeed;
        motor.ResetSpeed(strafeSpeedScale);
    }

    /// <summary>
    /// Closing in stays at chase speed. Sidesteps, backing away, and orbiting a slot do not.
    /// Same cap for AI orbit and reaction Hold. Hold can go slower still when the
    /// chart's hold fraction is below Strafe Speed.
    /// </summary>
    public float StrafeScale(bool holding)
    {
        float scale = strafeSpeedScale;
        if (holding && reactions != null)
            scale = Mathf.Min(scale, reactions.holdStrafeSpeed);
        return Mathf.Clamp(scale, 0.1f, 1f);
    }

    void ApplyStrafeSpeed(bool holding = false)
    {
        motor.SetStrafeScale(StrafeScale(holding));
    }

    /// <summary>What moves the body right now. Knockback, hit stun and leaps win over the AI.</summary>
    public string ActiveMovementLabel
    {
        get
        {
            if (motor != null)
            {
                if (motor.suppressLocomotion) return "Leap (motor suppressed)";
                if (motor.IsInKnockback()) return "Knockback";
                if (motor.IsInHitStun()) return "Hit Stun";
                if (motor.IsMovementLocked()) return "Movement Lock";
            }
            return ActiveMovement.ToString();
        }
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
        spawnHome = motor != null ? motor.FeetPosition : transform.position;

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

        const string IconName = "EnemyDetection";
        Transform found = transform.Find(IconName);
        for (int i = 0; found == null && i < transform.childCount; i++)
            found = transform.GetChild(i).Find(IconName);

        if (found != null)
            alertIcon = found.gameObject;
    }

    void ApplyAlertIconVisibility(bool forceHide)
    {
        SetAlertIcon(!forceHide && useAlert && isAlerting);
    }

    void SetAlertIcon(bool show)
    {
        if (alertIcon != null && alertIcon.activeSelf != show)
            alertIcon.SetActive(show);
    }

    /// <summary>The weapons aim at the same player as the brain.</summary>
    void PropagatePlayerToCombat()
    {
        if (player == null) return;

        if (melee != null)
            melee.player = player;

        if (ranged != null)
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

        // Fresh each AI tick; the branch that moves sets its speed below.
        // Motor.Move already ran this frame on last frame's value.
        if (motor != null)
            ResetSpeed();

        // Event reveal / cinematic hold: idle (and fall), no notice or attack.
        // An enemy dropped into the scene also waits until it lands, or it would walk in the air.
        if (IsHeldByEvent || (motor != null && motor.IsDropping))
        {
            if (ActiveMovement != Movement.EventHold)
                BeginEventHold();

            ActiveMovement = Movement.EventHold;
            TickEventCombatHold();
            return;
        }

        // Ambient walker: ignore the player completely.
        if (patrolOnly)
        {
            ActiveMovement = Movement.PatrolOnly;
            TickPatrolOnly();
            return;
        }

        // Prefer the active party member every tick (swap must not leave a stale Transform).
        Transform resolvedPlayer = ResolvePlayerTransform();
        if (resolvedPlayer != null && resolvedPlayer != player)
        {
            player = resolvedPlayer;
            PropagatePlayerToCombat();
        }

        if (!player)
        {
            ActiveMovement = Movement.PatrolOnly;
            TickPatrolOnly();
            return;
        }

        if (lastRegisteredPlayer != null && lastRegisteredPlayer != player)
            EnemySurroundGroup.Unregister(lastRegisteredPlayer, this);

        float dist = EnemyNavigation.FlatDistance(player.position, transform.position);
        TickCloseInMix(dist);
        bool seesPlayer = UpdateChase(player.position, dist);

        // ===== COMBAT STATE =====
        bool combatActionActive =
            isAlerting ||
            isDefending ||
            AttackCommitted();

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

        if (justSpotted && skipNextAlert)
        {
            skipNextAlert = false;
            ApplyAlertIconVisibility(forceHide: true);
        }
        else if (useAlert && justSpotted && !isAlerting && EnemyClock.time >= nextAlertAllowedTime)
        {
            float scale = openingRushing ? openingRushAlertScale : 1f;
            StartAlert(alertDuration * scale);
        }

        if (isAlerting)
        {
            // Push rushers keep closing during a short alert instead of freezing.
            if (openingRushing && motor != null && motor.moveType != EnemyMotor.EnemyMoveType.Fixed)
            {
                ActiveMovement = Movement.AlertRush;
                SetSpeed(SpeedSource.Chase);
                TickOpeningRushApproach();
            }
            else
            {
                ActiveMovement = Movement.Alert;
                motor.Stop();
            }

            // Even while alerting, Fixed enemies snap to look at the player.
            if (motor != null && motor.moveType == EnemyMotor.EnemyMoveType.Fixed && seesPlayer)
                motor.RotateToward(player.position - transform.position);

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
            ActiveMovement = Movement.Attack;
            motor.Stop();
            return;
        }

        // While the guard is up, hold still and do not roll again, including the
        // frame it ends. The chart samples again on the next frame.
        if (isDefending)
        {
            ActiveMovement = Movement.Defend;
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
            ActiveMovement = Movement.Fixed;
            motor.Stop();

            if (seesPlayer)
                motor.RotateToward(player.position - transform.position);

            return;
        }

        // ===== NORMAL AI (Mobile) =====
        // Locomotion owners (high → low), one writer per frame:
        // While still in detect hysteresis (enter notice / exit disengage) → Chase wins.
        // Only after leaving detect: ReturnToPatrol / breadcrumbs / last-seen / patrol.
        // Alert / defend / attack already returned above.

        bool hasLos = EnemyNavigation.HasLineOfSight(transform.position, player.position, transform, player);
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
        // (Always Detect Player counts as seeing, so it never reaches the lost branches.)
        if (seesPlayer)
        {
            returningToPatrol = false;
            ClearLostDetectBreadcrumbGrace();
            StopFollowingPlayerBreadcrumbs();
            investigatingLastSeen = false;
        }

        // Leash / return only after leaving detect. Never interrupt an active chase.
        if (!seesPlayer && returningToPatrol)
        {
            ActiveMovement = Movement.ReturnToPatrol;
            lostDetectBreadcrumbUntil = 0f;
            TickReturnToPatrol();
            return;
        }

        // Away from home: drop own footsteps for a walkable return path later.
        if (useHomeTrail && (chasing || followingPlayerBreadcrumbs || investigatingLastSeen
            || EnemyClock.time < lostDetectBreadcrumbUntil))
            RecordHomeTrailStep();

        bool lostDetectPursue = followPlayerBreadcrumbs
            && !seesPlayer
            && EnemyClock.time < lostDetectBreadcrumbUntil;

        // Exclusive: left detect, follow player breadcrumbs only (no strafe / reactions move).
        if (lostDetectPursue)
        {
            ActiveMovement = Movement.Breadcrumbs;
            approachStuck = 0f;
            strafing = false;
            investigatingLastSeen = false;
            UnregisterSurroundIfAny();

            if (patrol != null)
                patrol.OnPatrolPaused();

            SetSpeed(SpeedSource.Chase);

            TickLostDetectBreadcrumbPursue();
            return;
        }

        if (!seesPlayer)
        {
            approachStuck = 0f;
            UnregisterSurroundIfAny();

            // Lost detect range: finish the trail / last-seen before resuming patrol.
            if (sightTrail.Count > 0)
            {
                ActiveMovement = Movement.LastSeenTrail;
                SetSpeed(SpeedSource.Chase);

                TickFollowLastSeenTrail();
                return;
            }

            investigatingLastSeen = false;
            StopFollowingPlayerBreadcrumbs();

            // Footsteps left from a chase: not back on the route yet.
            if (useHomeTrail && homeTrail.Count > 0)
            {
                ActiveMovement = Movement.ReturnToPatrol;
                BeginReturnToPatrol();
                TickReturnToPatrol();
                return;
            }

            ActiveMovement = Movement.Patrol;
            PatrolOrStand();
            return;
        }

        // Inside chase/disengage → engaging. Tell patrol so it knows to restart later.
        if (patrol != null)
            patrol.OnPatrolPaused();

        if (surroundPlayer && lastRegisteredPlayer != player)
        {
            EnemySurroundGroup.Register(player, this);
            lastRegisteredPlayer = player;
        }

        SetSpeed(SpeedSource.Chase);

        bool holding = reactions != null && reactions.MoveHold;
        bool steppingBack = reactions != null && reactions.MoveStepBack;
        float orbit = EngageBand();

        if (openingRushing && (EnemyClock.time >= openingRushUntil || holding || steppingBack))
            EndOpeningRush();

        // Close-range owners only while still inside notice — outside notice we already
        // handled lost-detect breadcrumbs above.
        if (insideNotice)
        {
            if (openingRushing)
            {
                ActiveMovement = Movement.OpeningRush;
                strafing = false;
                TickOpeningRushApproach();
                return;
            }

            if (holding)
            {
                ActiveMovement = Movement.ReactionHold;
                if (!strafing)
                    BeginStrafe();

                ApplyStrafeSpeed(holding: true);
                LooseStrafe(player.position, orbit);
                return;
            }

            if (steppingBack)
            {
                ActiveMovement = Movement.ReactionStepBack;
                strafing = false;
                if (dist >= reactions.StepBackUntil)
                {
                    motor.Stop();
                    EnemyNavigation.ResetPath(motor);
                    return;
                }

                Vector3 away = transform.position - player.position;
                away.y = 0f;
                ApplyStrafeSpeed();
                if (EnemyNavigation.TrySteer(motor, transform.position, motor.FeetPosition + away.normalized * StepBackProbe, out Vector3 backDir))
                    motor.SetMoveDirection(backDir);
                else if (EnemyNavigation.TryUnblockedDir(motor, transform.position, away.normalized, out backDir))
                    motor.SetMoveDirection(backDir);
                else
                    motor.Stop();
                return;
            }

            if (dist <= orbit || (strafing && InOrbit(dist)))
            {
                ActiveMovement = Movement.Strafe;
                if (!strafing)
                    BeginStrafe();

                ApplyStrafeSpeed();
                LooseStrafe(player.position, orbit);
                return;
            }
        }

        // Outside orbit (or outside notice cone but still inside disengage):
        // chase the live player. Breadcrumbs / last-seen must not own the motor here.
        ActiveMovement = Movement.Chase;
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

        float distToPlayer = EnemyNavigation.FlatDistance(transform.position, player.position);
        UpdateBreadcrumbFollowState(distToPlayer, liveTarget);

        Vector3 targetPos = liveTarget;

        // Sticky crumb mode owns the steer target — never blend with live chase.
        if (followingPlayerBreadcrumbs)
        {
            if (TryGetBreadcrumbSteerTarget(out Vector3 crumb))
            {
                targetPos = crumb;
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
            ApplyStrafeSpeed();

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

        Vector3 lastSeenHint = sightTrail.Count > 0 ? sightTrail.FromNewest(1) : player.position;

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
                ApplyStrafeSpeed();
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

        investigatingLastSeen = false;

        // Between recordings the newest point still follows the visible player.
        if (EnemyClock.time < nextTrailRecordTime && sightTrail.Count > 0)
        {
            sightTrail.MoveNewest(point);
            return;
        }

        nextTrailRecordTime = EnemyClock.time + Mathf.Max(0.05f, trailRecordInterval);
        sightTrail.Add(point);
    }

    void ClearLastSeen()
    {
        investigatingLastSeen = false;
        sightTrail.Clear();
        lastSeenWaitTimer = 0f;
        nextTrailRecordTime = 0f;
        ClearLostDetectBreadcrumbGrace();
        StopFollowingPlayerBreadcrumbs();
    }

    /// <summary>
    /// Walk to where the player was last seen, wait there once, then go home.
    /// Older sightings are only used when the newest cannot be reached.
    /// </summary>
    void TickFollowLastSeenTrail()
    {
        investigatingLastSeen = true;

        Vector3 goal = sightTrail.FromNewest(1);
        if (EnemyNavigation.FlatDistance(goal, transform.position) <= Mathf.Max(0.35f, lastSeenArriveDistance))
        {
            motor.Stop();
            EnemyNavigation.ResetPath(motor);

            lastSeenWaitTimer += EnemyClock.deltaTime;
            if (lastSeenWaitTimer < Mathf.Max(0.05f, lastSeenWait))
                return;

            ClearLastSeen();
            BeginReturnToPatrol();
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
            sightTrail.RemoveNewest();
            motor.Stop();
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

        return DistanceToHome() > patrolLeashRadius;
    }

    float DistanceToHome() => EnemyNavigation.FlatDistance(transform.position, GetPatrolHome());

    /// <summary>
    /// With a route, home is any of its waypoints: the centroid can sit inside a wall or off
    /// the NavMesh, so it only centers the leash. Without one, home is the spawn point.
    /// </summary>
    bool IsBackHome() => patrol != null && patrol.HasRoute
        ? patrol.IsOnRoute
        : DistanceToHome() <= HomeRadius;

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
        float dist = EnemyNavigation.FlatDistance(player.position, transform.position);
        float strikeRange = MeleeRange(melee);
        if (dist <= strikeRange)
        {
            TickApproachStuck(false);
            motor.Stop();
            motor.RotateToward(player.position - transform.position);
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
            if (UpdateChase(player.position, EnemyNavigation.FlatDistance(player.position, transform.position)))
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
            homeTrailAge = 1;
        }

        UnregisterSurroundIfAny();

        if (patrol != null && patrol.HasRoute)
            patrol.RequestNearestOnResume();
    }

    void TickReturnToPatrol()
    {
        // Faster walk home; patrolSpeed resumes once returningToPatrol clears.
        SetSpeed(SpeedSource.ReturnToPatrol);

        // Re-detect during return: drop leash return and re-engage.
        if (player != null)
        {
            float d = EnemyNavigation.FlatDistance(player.position, transform.position);
            if (InsideNoticeShape(player.position, d) && !IsBeyondPatrolLeash())
            {
                returningToPatrol = false;
                chasing = true;
                // Keep home trail — may leave again and need the path back.
                return;
            }
        }

        // Without a NavMesh nothing can plan the way back: retrace own footsteps first.
        if (useHomeTrail && !EnemyNavigation.HasAgent(motor) && TickHomeTrailReturn())
            return;

        // Nearest reachable waypoint; the route takes over from there.
        if (patrol != null && patrol.HasRoute)
        {
            patrol.Tick(transform, motor);

            if (IsBackHome())
                FinishReturnToPatrol();
            return;
        }

        if (IsBackHome())
        {
            motor.Stop();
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
        SetSpeed(SpeedSource.Patrol);
    }

    void RecordHomeTrailStep(bool force = false)
    {
        if (!useHomeTrail)
            return;

        Vector3 pos = transform.position;
        float minMove = Mathf.Max(0.15f, homeTrailMinMove);

        if (!force && homeTrail.Count > 0
            && EnemyNavigation.FlatDistance(pos, homeTrail.FromNewest(1)) < minMove)
            return;

        if (!force && EnemyClock.time < nextHomeTrailRecordTime && homeTrail.Count > 0)
            return;

        nextHomeTrailRecordTime = EnemyClock.time + Mathf.Max(0.1f, homeTrailRecordInterval);
        homeTrail.Add(pos);
    }

    bool TryGetHomeTrailTarget(out Vector3 target)
    {
        target = default;
        if (homeTrailAge < 1 || homeTrailAge > homeTrail.Count)
            return false;

        target = homeTrail.FromNewest(homeTrailAge);
        return true;
    }

    void AdvanceHomeTrailTarget() => homeTrailAge++;

    /// <summary>
    /// Walk back over recorded footsteps, newest to oldest, where there is no NavMesh.
    /// Returns true while still owning the motor this frame.
    /// </summary>
    bool TickHomeTrailReturn()
    {
        float arrive = Mathf.Max(0.4f, homeTrailArriveDistance);

        // Skip crumbs we're already standing on / past.
        int guard = 0;
        while (guard++ < homeTrail.Capacity + 2 && TryGetHomeTrailTarget(out Vector3 skip))
        {
            if (EnemyNavigation.FlatDistance(skip, transform.position) > arrive)
                break;
            AdvanceHomeTrailTarget();
        }

        if (!TryGetHomeTrailTarget(out Vector3 crumb))
            return false;

        // Direct step toward the crumb (already walked once).
        Vector3 toCrumb = crumb - transform.position;
        toCrumb.y = 0f;
        if (toCrumb.sqrMagnitude > 0.0001f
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
        if (moved && EnemyNavigation.FlatDistance(transform.position, homeTrailStuckPos) > HomeTrailStuckMove)
        {
            homeTrailStuckPos = transform.position;
            homeTrailStuck = 0f;
            return;
        }

        homeTrailStuck += EnemyClock.deltaTime;
        if (homeTrailStuck < HomeTrailStuckTime)
            return;

        // Stuck on a crumb → skip to an older one (further toward home).
        homeTrailStuck = 0f;
        homeTrailStuckPos = transform.position;
        AdvanceHomeTrailTarget();
        AdvanceHomeTrailTarget(); // skip an extra if still jammed
    }

    void ClearHomeTrail()
    {
        homeTrail.Clear();
        homeTrailAge = 0;
        nextHomeTrailRecordTime = 0f;
        homeTrailStuck = 0f;
    }

    void TickApproachStuck(bool stuckNow)
    {
        if (!stuckNow)
        {
            approachStuck = 0f;
            approachStuckPos = transform.position;
            return;
        }

        if (EnemyNavigation.FlatDistance(transform.position, approachStuckPos) > ApproachStuckMove)
        {
            approachStuckPos = transform.position;
            approachStuck = 0f;
            return;
        }

        approachStuck += EnemyClock.deltaTime;
        if (approachStuck < ApproachStuckTime)
            return;

        approachStuck = 0f;

        // Still in detect hysteresis → chase keeps priority. With a NavMesh, drop the
        // path and let the agent plan again (at most once per stuck window) instead of
        // shoving at the player; physics probing is only for scenes without one.
        if (player != null && (alwaysDetectPlayer || chasing))
        {
            if (EnemyNavigation.HasAgent(motor))
            {
                EnemyNavigation.ResetPath(motor);
                EnemyNavigationDebug.For(motor)?.RecordFallback("Stuck: repath");
            }
            else
                ApproachWithoutNavMesh(player.position);
            return;
        }

        // Left detect and stuck while trying to close a non-chase goal: go home.
        BeginReturnToPatrol();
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

        return Vector3.Dot(moveDir.normalized, toPlayer.normalized) < ClosingInDot;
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
            if (!allyCallActive)
                chasing = false;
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
        RecordSighting(source.transform.position);

        if (skipNextAlert)
            skipNextAlert = false;
        else if (useAlert && EnemyClock.time >= nextAlertAllowedTime)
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
            strafeFlipAt = EnemyClock.time + StrafeFlipCooldown;
            strafeStuck = 0f;
            side = -side;
        }

        // Stay on the orbit. A wide breathe used to walk them out of range,
        // and the approach would pull them straight back in.
        float breathe = Mathf.Sin(EnemyClock.time * StrafeBreatheRate + strafePhase);
        float preferred = radius * Mathf.Lerp(StrafeRingMin, StrafeRingMax, (breathe + 1f) * 0.5f);
        float inward = Mathf.Clamp((d - preferred) * 0.4f, -0.25f, 0.45f);
        // Side-weighted orbit: less radial shove so they don't skate into the player.
        Vector3 move = side * StrafeSideWeight + radial * inward;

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
            if (strafeStuck > StrafeStuckTime && !StrafeBlocked(-side))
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
            body = motor.BodyRadius + 0.12f;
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
        UnregisterSurroundIfAny();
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
