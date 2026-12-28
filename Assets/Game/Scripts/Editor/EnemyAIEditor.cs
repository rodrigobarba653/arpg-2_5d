using UnityEditor;
using UnityEngine;

/// <summary>
/// Shows the module that is active right now, the speed every movement really uses
/// (fallbacks and strafe scale already applied), and only the settings that count
/// with the current toggles.
/// </summary>
[CustomEditor(typeof(EnemyAI))]
public class EnemyAIEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EnemyAI ai = (EnemyAI)target;

        if (Application.isPlaying)
            DrawActiveNow(ai);

        SerializedProperty iterator = serializedObject.GetIterator();
        bool enterChildren = true;
        while (iterator.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (!IsUsed(ai, iterator.name))
                continue;

            EditorGUILayout.PropertyField(iterator, true);

            if (iterator.name == "strafeSpeedScale")
                DrawSpeedTable(ai);
        }

        serializedObject.ApplyModifiedProperties();
    }

    /// <summary>False for settings that do nothing with the current toggles.</summary>
    static bool IsUsed(EnemyAI ai, string field)
    {
        switch (field)
        {
            case "alertIcon":
            case "alertDuration":
            case "reAlertGracePeriod":
                return ai.useAlert;

            case "detectionShareRadius":
                return ai.broadcastDetection;
            case "allyCallDuration":
                return ai.shareDetection;
            case "allyCallAlertScale":
                return ai.shareDetection && ai.useAlert;

            case "openingRushMaxTime":
                return ai.engageStyle == EnemyAI.EngageStyle.Push;
            case "openingRushAlertScale":
                return ai.engageStyle == EnemyAI.EngageStyle.Push && ai.useAlert;

            case "separationComfort":
            case "separationWeight":
                return ai.preferSeparation;

            case "breadcrumbFollowDistance":
            case "breadcrumbFollowWhenOccluded":
            case "breadcrumbReleaseDistanceScale":
            case "breadcrumbReleaseHold":
            case "breadcrumbPursueAfterLostDuration":
                return ai.followPlayerBreadcrumbs;

            case "homeTrailRecordInterval":
            case "homeTrailMinMove":
            case "homeTrailArriveDistance":
                return ai.useHomeTrail;

            case "defendCoverage":
            case "defendDuration":
            case "blockShakeDuration":
            case "blockShakeDistance":
                return ai.canDefend;

            case "meleeCloseDistance":
                return ai.meleeAttack == EnemyAI.MeleeAttackMode.OnlyWhenClose;
            case "longRangeFire":
                return ai.longRangeAttacker;
            case "shootTimedFromAfar":
                return ai.longRangeAttacker && !ai.ClosesIn;
            case "hybridEngage":
                return ai.CanMixRangeAndMelee;
            case "closeInMeleeShare":
                return ai.ClosesIn;

            default:
                return true;
        }
    }

    static void DrawActiveNow(EnemyAI ai)
    {
        EnemyReactionChart chart = ai.GetComponent<EnemyReactionChart>();
        EnemyMotor motor = ai.motor;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Active Now", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Movement", ai.ActiveMovementLabel);
            EditorGUILayout.LabelField("Reaction", chart != null ? chart.ActiveReaction : "No chart");
            if (motor != null)
            {
                EditorGUILayout.LabelField("Speed", SpeedText(SourceName(ai, ai.ActiveSpeedSource), motor.TopSpeed, motor.ActiveSpeedScale));
                EditorGUILayout.LabelField("Moving At", motor.GetSpeed().ToString("0.00") + " u/s");
            }
        }
    }

    static void DrawSpeedTable(EnemyAI ai)
    {
        EnemyReactionChart chart = ai.GetComponent<EnemyReactionChart>();
        float chase = ai.ResolveSpeed(EnemyAI.SpeedSource.Chase);
        string chaseName = SourceName(ai, EnemyAI.SpeedSource.Chase);
        float hold = chart != null ? Mathf.Min(ai.strafeSpeedScale, chart.holdStrafeSpeed) : ai.strafeSpeedScale;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Speeds In Use", EditorStyles.boldLabel);
            if (ai.motor != null && ai.motor.moveType == EnemyMotor.EnemyMoveType.Fixed)
            {
                EditorGUILayout.LabelField("Fixed enemy: it never moves.");
                return;
            }

            Row(ai, EnemyAI.SpeedSource.Patrol, "Patrol");
            Row(ai, EnemyAI.SpeedSource.Chase, "Chase, Opening Rush, Player Lost");
            Row(ai, EnemyAI.SpeedSource.ReturnToPatrol, "Return To Patrol");
            EditorGUILayout.LabelField("Strafe, Step Back", SpeedText(chaseName, chase, Mathf.Clamp(ai.strafeSpeedScale, 0.1f, 1f)));
            EditorGUILayout.LabelField("Hold", SpeedText(chaseName, chase, Mathf.Clamp(hold, 0.1f, 1f)));
        }
    }

    static void Row(EnemyAI ai, EnemyAI.SpeedSource source, string label)
    {
        EditorGUILayout.LabelField(label, SpeedText(SourceName(ai, source), ai.ResolveSpeed(source), 1f));
    }

    static string SpeedText(string source, float top, float scale)
    {
        return scale < 0.999f
            ? $"{top * scale:0.00} u/s  ({source} {top:0.##} × {scale:0.00})"
            : $"{top:0.00} u/s  ({source})";
    }

    /// <summary>The field that really provides the number, after fallbacks.</summary>
    static string SourceName(EnemyAI ai, EnemyAI.SpeedSource source)
    {
        const string MoveSpeed = "Enemy Motor: Move Speed";
        switch (source)
        {
            case EnemyAI.SpeedSource.Patrol:
                return ai.patrolSpeed > 0f ? "Patrol Speed" : MoveSpeed;
            case EnemyAI.SpeedSource.Chase:
                return ai.chaseSpeed > 0f ? "Chase Speed" : MoveSpeed;
            case EnemyAI.SpeedSource.ReturnToPatrol:
                if (ai.returnToPatrolSpeed > 0f)
                    return "Return To Patrol Speed";
                return ai.chaseSpeed > 0f ? "Chase Speed" : "Patrol Speed × " + EnemyAI.ReturnSpeedOverPatrol;
            default:
                return MoveSpeed;
        }
    }
}
