using UnityEngine;

/// <summary>
/// Designer chart for how this enemy answers the player's intent.
/// Each row is 10 points split across Press, Step Back, and Hold.
/// Defend shows when this enemy can defend. Shoot shows when it is a long-range attacker.
/// First contact / rush is owned by EnemyAI Engage Style (Push / Orbit), not this chart.
/// A long-range enemy that keeps its distance and can also swing gets a second block for when the player steps in.
/// Close In does not use that block. Inside the punch it rolls melee or shot. A reaction still cancels an attack that has not started, and a started attack finishes before the reaction plays.
/// </summary>
public class EnemyReactionChart : MonoBehaviour
{
    public enum Preset
    {
        Custom,
        Aggressive,
        Cautious,
        Punisher
    }

    public enum Reaction
    {
        Press,
        StepBack,
        Hold,
        Defend,
        Shoot
    }

    public enum CloseReaction
    {
        Melee,
        Hold,
        StepBack,
        MeleeAndStepBack,
        Shoot
    }

    [System.Serializable]
    public struct Row
    {
        [Range(0, 10)] public int press;
        [Range(0, 10)] public int stepBack;
        [Range(0, 10)] public int hold;
        [Range(0, 10)] public int defend;
        [Range(0, 10)] public int shoot;
    }

    [System.Serializable]
    public struct CloseRow
    {
        [Range(0, 10)] public int melee;
        [Range(0, 10)] public int hold;
        [Range(0, 10)] public int stepBack;
        [Range(0, 10)] public int meleeAndStepBack;
        [Range(0, 10)] public int shoot;
    }

    [Tooltip("Fills the rows. Editing a number switches this to Custom.")]
    public Preset preset = Preset.Cautious;

    [Header("Rows (each sums to 10)")]
    [Tooltip("Player started a combo on this enemy.")]
    public Row swingAtMe = new Row { press = 1, stepBack = 7, hold = 2 };

    [Tooltip("Player's combo just ended.")]
    public Row comboEnded = new Row { press = 6, stepBack = 2, hold = 2 };

    [Tooltip("Player is swinging at a different enemy.")]
    public Row swingAtOther = new Row { press = 2, stepBack = 2, hold = 6 };

    [Tooltip("Player just cast a spell.")]
    public Row casting = new Row { press = 4, stepBack = 4, hold = 2 };

    [Header("Timing")]
    [Tooltip("How long a Press, Step Back, Hold, or Shoot lasts after a combo ends or a cast. " +
             "A reaction to a swing lasts until that combo ends. Hold strafes instead of standing still. " +
             "Press still waits on this enemy's own attack cooldown. Shoot allows a ranged shot the same way, still on that cooldown.")]
    public float responseWindow = 1f;

    [Tooltip("Extra distance past stop range that Step Back opens.")]
    public float stepBackDistance = 1.25f;

    [Tooltip("Hold sidestep speed as a fraction of chase speed. If Enemy AI's Strafe Speed is slower, that one is used instead.")]
    [Range(0.15f, 1f)]
    public float holdStrafeSpeed = 0.55f;

    [Tooltip("Keep Distance only. Rolled once when the player steps into the punch. Close In ignores this and rolls melee or shot from Close In Melee Share.")]
    public CloseRow playerGetsClose = new CloseRow { melee = 4, hold = 2, stepBack = 2, meleeAndStepBack = 2 };

    [SerializeField, HideInInspector] Preset appliedPreset = Preset.Cautious;

    EnemyHealth health;
    EnemyAI ai;
    EnemyCombatController melee;
    EnemyRangedCombatController ranged;

    bool hasReaction;
    Reaction reaction;
    bool tiedToSwing;
    float reactionUntil;
    int rolledSwingId = -1;
    int tickedFrame = -1;

    bool hasClose;
    CloseReaction closeReaction;
    bool wasClose;

    /// <summary>Distance to the player at which a Step Back ends.</summary>
    public float StepBackUntil => ai.stopDistance + stepBackDistance;
    public float HoldStrafeSpeed => holdStrafeSpeed;
    public bool AllowsAttack => !hasReaction || reaction == Reaction.Press;
    public bool WantsStepBack => !CloseActive && hasReaction && reaction == Reaction.StepBack;
    public bool WantsHold => !CloseActive && hasReaction && reaction == Reaction.Hold;
    public bool WantsDefend => hasReaction && reaction == Reaction.Defend;
    public bool WantsShoot => !CloseActive && hasReaction && reaction == Reaction.Shoot;

    /// <summary>No reaction, Press, or Shoot. Hold, Step Back, and Defend wait.</summary>
    public bool AllowsRangedAttack =>
        !hasReaction
        || reaction == Reaction.Press
        || reaction == Reaction.Shoot;

    public bool CloseActive => ShowsCloseModule && hasClose;
    public bool WantsCloseMelee => CloseActive && (closeReaction == CloseReaction.Melee || closeReaction == CloseReaction.MeleeAndStepBack);
    public bool WantsCloseHold => CloseActive && closeReaction == CloseReaction.Hold;
    public bool WantsCloseStepBack => CloseActive && (closeReaction == CloseReaction.StepBack || closeReaction == CloseReaction.MeleeAndStepBack);
    public bool WantsCloseShoot => CloseActive && closeReaction == CloseReaction.Shoot;

    /// <summary>What the body does, whichever row (matrix or close range) asked for it.</summary>
    public bool MoveHold => WantsHold || WantsCloseHold;
    public bool MoveStepBack => WantsStepBack || WantsCloseStepBack;

    /// <summary>Reaction in charge right now, for the Inspector and the debug gizmo.</summary>
    public string ActiveReaction
    {
        get
        {
            if (WantsDefend)
                return Reaction.Defend.ToString();
            if (CloseActive)
                return "Close range: " + closeReaction;
            return hasReaction ? reaction.ToString() : "None";
        }
    }

    public bool ShowsDefend => Brain != null && ai.canDefend;
    public bool ShowsShoot => Brain != null && ai.ReactiveShooter;
    public bool ShowsCloseModule => Brain != null && ai.CanMixRangeAndMelee;

    /// <summary>Resolved on demand: the Inspector asks before Awake runs.</summary>
    EnemyAI Brain
    {
        get
        {
            if (ai == null)
                ai = GetComponent<EnemyAI>();
            return ai;
        }
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        ai = GetComponent<EnemyAI>();
        melee = GetComponent<EnemyCombatController>();
        ranged = GetComponent<EnemyRangedCombatController>();
    }

    void Update()
    {
        Tick();
    }

    /// <summary>Safe to call from combat and movement. Samples once per frame.</summary>
    public void Tick()
    {
        if (HitStopperManager.Frozen)
            return;

        if (tickedFrame == Time.frameCount)
            return;
        tickedFrame = Time.frameCount;

        PlayerIntentSignals.Frame frame = PlayerIntentSignals.Current;
        if (frame.player == null || health == null || health.IsDead)
        {
            CancelReaction();
            return;
        }

        float dist = Vector3.Distance(transform.position, frame.player.position);
        float notice = ai != null ? ai.detectDistance : 6f;
        float keep = ai != null ? Mathf.Max(notice, ai.disengageDistance) : notice;
        bool inRange = ai != null && ai.IsChasing ? dist <= keep : dist <= notice;

        if (inRange && frame.swinging)
        {
            if (rolledSwingId != frame.swingId)
            {
                rolledSwingId = frame.swingId;
                float reach = 2f;
                if (ai != null && melee != null && ai.UsesMelee)
                    reach = ai.MeleeRange(melee);
                else if (ai != null && ai.longRangeAttacker && ranged != null)
                    reach = ranged.attackDistance;
                else if (melee != null)
                    reach = melee.attackDistance;
                bool atMe = frame.comboTarget == health
                    || (frame.comboTarget == null && dist <= reach);
                Commit(Roll(atMe ? swingAtMe : swingAtOther), untilSwingEnds: true);
            }
        }
        else if (!frame.swinging)
        {
            rolledSwingId = -1;
        }

        if (inRange && frame.comboEnded)
            Commit(Roll(comboEnded), untilSwingEnds: false);

        if (inRange && frame.castStarted)
            Commit(Roll(casting), untilSwingEnds: false);

        UpdateClose(dist);

        // A started shot or swing finishes first. If the player's swing ends
        // during that attack, keep the reaction and play it once the attack ends.
        if (hasReaction && tiedToSwing && !frame.swinging && ai != null && ai.AttackCommitted())
        {
            tiedToSwing = false;
            reactionUntil = EnemyClock.time + Mathf.Max(0.05f, responseWindow);
        }

        if (ai != null && ai.AttackCommitted() && hasReaction && !tiedToSwing)
            reactionUntil = Mathf.Max(reactionUntil, EnemyClock.time + Mathf.Max(0.05f, responseWindow));

        if (hasReaction && !tiedToSwing && EnemyClock.time >= reactionUntil)
            CancelReaction();

        if (hasReaction && tiedToSwing && !frame.swinging)
            CancelReaction();
    }

    void Commit(Reaction next, bool untilSwingEnds)
    {
        hasReaction = true;
        reaction = next;
        tiedToSwing = untilSwingEnds;
        reactionUntil = untilSwingEnds ? 0f : EnemyClock.time + Mathf.Max(0.05f, responseWindow);
    }

    void UpdateClose(float dist)
    {
        // Close In mixes the dash and the shot itself. This row is only for Keep Distance.
        if (!ShowsCloseModule || ai == null || ai.ClosesIn)
        {
            ClearClose();
            wasClose = false;
            return;
        }

        float closeRange = ai.MeleeRange(melee);

        // Enter at punch range; leave with hysteresis so the edge does not re-roll.
        bool closeNow = wasClose || hasClose
            ? dist <= EnemyAI.PunchExitRange(closeRange)
            : dist <= closeRange;

        // Step Back / Melee+StepBack stay latched until the opened gap is reached.
        if (hasClose && (closeReaction == CloseReaction.StepBack || closeReaction == CloseReaction.MeleeAndStepBack))
        {
            if (dist < StepBackUntil)
                closeNow = true;
        }

        if (!closeNow)
            ClearClose();
        else if (!wasClose)
            CommitClose(RollClose(playerGetsClose));

        wasClose = closeNow;
    }

    void CommitClose(CloseReaction next)
    {
        hasClose = true;
        closeReaction = next;
    }

    void ClearClose()
    {
        hasClose = false;
    }

    /// <summary>
    /// Clears a Defend roll after the guard starts so the same reaction cannot re-fire.
    /// Leaves close-range rolls alone.
    /// </summary>
    public void ConsumeDefend()
    {
        if (!hasReaction || reaction != Reaction.Defend)
            return;

        hasReaction = false;
        tiedToSwing = false;
    }

    CloseReaction RollClose(CloseRow row)
    {
        int meleeShare = row.melee;
        int hold = row.hold;
        int step = row.stepBack;
        int both = row.meleeAndStepBack;
        int shoot = row.shoot;
        int total = Mathf.Max(1, meleeShare + hold + step + both + shoot);
        int roll = Random.Range(0, total);
        if (roll < meleeShare)
            return CloseReaction.Melee;
        if (roll < meleeShare + hold)
            return CloseReaction.Hold;
        if (roll < meleeShare + hold + step)
            return CloseReaction.StepBack;
        if (roll < meleeShare + hold + step + both)
            return CloseReaction.MeleeAndStepBack;
        return CloseReaction.Shoot;
    }

    public void CancelReaction()
    {
        hasReaction = false;
        tiedToSwing = false;
        ClearClose();
        wasClose = false;
    }

    Reaction Roll(Row row)
    {
        bool showDefend = ShowsDefend;
        bool showShoot = ShowsShoot;
        int defend = showDefend ? row.defend : 0;
        int shoot = showShoot ? row.shoot : 0;
        int hold = row.hold + (showDefend ? 0 : row.defend) + (showShoot ? 0 : row.shoot);
        int total = Mathf.Max(1, row.press + row.stepBack + hold + shoot + defend);
        int roll = Random.Range(0, total);
        if (roll < row.press)
            return Reaction.Press;
        if (roll < row.press + row.stepBack)
            return Reaction.StepBack;
        if (roll < row.press + row.stepBack + hold)
            return Reaction.Hold;
        if (roll < row.press + row.stepBack + hold + shoot)
            return Reaction.Shoot;
        return showDefend ? Reaction.Defend : Reaction.Hold;
    }

    void OnValidate()
    {
        if (preset != appliedPreset)
        {
            if (preset != Preset.Custom)
                ApplyPreset(preset);
            appliedPreset = preset;
        }
        else if (preset != Preset.Custom && !Matches(preset))
        {
            preset = Preset.Custom;
            appliedPreset = Preset.Custom;
        }

        RefreshShares();
    }

    public void RefreshShares()
    {
        bool showDefend = ShowsDefend;
        bool showShoot = ShowsShoot;
        Normalize(ref swingAtMe, showDefend, showShoot);
        Normalize(ref comboEnded, showDefend, showShoot);
        Normalize(ref swingAtOther, showDefend, showShoot);
        Normalize(ref casting, showDefend, showShoot);
        if (ShowsCloseModule)
            NormalizeClose(ref playerGetsClose);
    }

    /// <summary>The preset table. Columns: Press, Step Back, Hold.</summary>
    static bool TryGetPreset(Preset which, out Row atMe, out Row ended, out Row atOther, out Row cast)
    {
        switch (which)
        {
            case Preset.Aggressive:
                atMe = RowOf(7, 1, 2); ended = RowOf(8, 0, 2); atOther = RowOf(6, 1, 3); cast = RowOf(8, 0, 2);
                return true;
            case Preset.Cautious:
                atMe = RowOf(1, 7, 2); ended = RowOf(6, 2, 2); atOther = RowOf(2, 2, 6); cast = RowOf(4, 4, 2);
                return true;
            case Preset.Punisher:
                atMe = RowOf(1, 2, 7); ended = RowOf(5, 2, 3); atOther = RowOf(8, 0, 2); cast = RowOf(8, 1, 1);
                return true;
            default:
                atMe = ended = atOther = cast = default;
                return false;
        }
    }

    void ApplyPreset(Preset next)
    {
        if (!TryGetPreset(next, out Row atMe, out Row ended, out Row atOther, out Row cast))
            return;

        swingAtMe = atMe;
        comboEnded = ended;
        swingAtOther = atOther;
        casting = cast;
    }

    bool Matches(Preset next)
    {
        return !TryGetPreset(next, out Row atMe, out Row ended, out Row atOther, out Row cast)
            || (Same(swingAtMe, atMe) && Same(comboEnded, ended) && Same(swingAtOther, atOther) && Same(casting, cast));
    }

    static bool Same(Row x, Row y)
    {
        return x.press == y.press && x.stepBack == y.stepBack && x.hold == y.hold && x.defend == y.defend && x.shoot == y.shoot;
    }

    static Row RowOf(int press, int stepBack, int hold)
    {
        return new Row { press = press, stepBack = stepBack, hold = hold, defend = 0 };
    }

    /// <summary>
    /// Writes one slice and keeps the row at 10.
    /// Extra points come out of Hold first. Points given up go back to Hold,
    /// unless Hold itself was lowered, in which case they go to Defend.
    /// </summary>
    public static void SetShare(ref Row row, int edited, int value, bool showDefend, bool showShoot)
    {
        value = Mathf.Clamp(value, 0, 10);
        int[] points =
        {
            row.press,
            row.stepBack,
            row.hold,
            showDefend ? row.defend : 0,
            showShoot ? row.shoot : 0
        };
        if (edited < 0 || edited > 4)
            return;
        if ((edited == 3 && !showDefend) || (edited == 4 && !showShoot))
            return;

        points[edited] = value;
        if (!showDefend)
            points[3] = 0;
        if (!showShoot)
            points[4] = 0;

        int sum = points[0] + points[1] + points[2] + points[3] + points[4];
        int[] trimOrder = { 2, 3, 4, 1, 0 };
        for (int n = 0; n < trimOrder.Length && sum > 10; n++)
        {
            int i = trimOrder[n];
            if (i == edited || (!showDefend && i == 3) || (!showShoot && i == 4) || points[i] <= 0)
                continue;
            int take = Mathf.Min(points[i], sum - 10);
            points[i] -= take;
            sum -= take;
        }

        if (sum > 10)
            points[edited] -= sum - 10;

        if (sum < 10)
        {
            int fill = 2;
            if (edited == 2 && showDefend)
                fill = 3;
            else if (edited == 2 && showShoot)
                fill = 4;
            points[fill] += 10 - sum;
        }

        row.press = points[0];
        row.stepBack = points[1];
        row.hold = points[2];
        row.defend = points[3];
        row.shoot = points[4];
    }

    public static void SetCloseShare(ref CloseRow row, int edited, int value)
    {
        value = Mathf.Clamp(value, 0, 10);
        int[] points = { row.melee, row.hold, row.stepBack, row.meleeAndStepBack, row.shoot };
        if (edited < 0 || edited > 4)
            return;

        points[edited] = value;
        int sum = points[0] + points[1] + points[2] + points[3] + points[4];
        int[] trimOrder = { 1, 2, 3, 4, 0 };
        for (int n = 0; n < trimOrder.Length && sum > 10; n++)
        {
            int i = trimOrder[n];
            if (i == edited || points[i] <= 0)
                continue;
            int take = Mathf.Min(points[i], sum - 10);
            points[i] -= take;
            sum -= take;
        }

        if (sum > 10)
            points[edited] -= sum - 10;
        if (sum < 10)
            points[edited == 1 ? 2 : 1] += 10 - sum;

        row.melee = points[0];
        row.hold = points[1];
        row.stepBack = points[2];
        row.meleeAndStepBack = points[3];
        row.shoot = points[4];
    }

    static void Normalize(ref Row row, bool showDefend, bool showShoot)
    {
        row.press = Mathf.Clamp(row.press, 0, 10);
        row.stepBack = Mathf.Clamp(row.stepBack, 0, 10);
        row.hold = Mathf.Clamp(row.hold, 0, 10);
        row.defend = showDefend ? Mathf.Clamp(row.defend, 0, 10) : 0;
        row.shoot = showShoot ? Mathf.Clamp(row.shoot, 0, 10) : 0;

        int sum = row.press + row.stepBack + row.hold + row.defend + row.shoot;
        if (sum == 10)
            return;

        if (sum > 10)
        {
            int excess = sum - 10;
            int hold = row.hold;
            int defend = row.defend;
            int shoot = row.shoot;
            int step = row.stepBack;
            int press = row.press;
            Trim(ref hold, ref excess);
            Trim(ref defend, ref excess);
            Trim(ref shoot, ref excess);
            Trim(ref step, ref excess);
            Trim(ref press, ref excess);
            row.hold = hold;
            row.defend = defend;
            row.shoot = shoot;
            row.stepBack = step;
            row.press = press;
            return;
        }

        if (showDefend)
            row.defend += 10 - sum;
        else
            row.hold += 10 - sum;
    }

    static void NormalizeClose(ref CloseRow row)
    {
        int sum = row.melee + row.hold + row.stepBack + row.meleeAndStepBack + row.shoot;
        if (sum == 0)
        {
            row = new CloseRow { melee = 4, hold = 2, stepBack = 2, meleeAndStepBack = 2 };
            return;
        }

        if (sum == 10)
            return;

        SetCloseShare(ref row, 1, row.hold);
    }

    static void Trim(ref int points, ref int excess)
    {
        if (excess <= 0 || points <= 0)
            return;
        int take = Mathf.Min(points, excess);
        points -= take;
        excess -= take;
    }
}
