#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Copies Hurt / HurtCombat into Stun / StunCombat on Jyn + Ax controllers.
/// Stun holds via IsStunned bool (no exit-time) so status effects can freeze on Hurt art.
/// </summary>
public static class PlayerStunAnimatorWiring
{
    const string JynController = "Assets/Game/Animations/Ax/JynPlayer.controller";
    const string AxController = "Assets/Game/Animations/Ax/AxPlayer.controller";

    [MenuItem("Tools/TOM/Player/Wire Stun States (Copy Hurt)")]
    public static void WireMenu()
    {
        WireController(JynController);
        WireController(AxController);
        AssetDatabase.SaveAssets();
        Debug.Log("[StunAnimator] Wired Stun/StunCombat on JynPlayer + AxPlayer.");
    }

    /// <summary>Batch entry: Unity -batchmode -executeMethod PlayerStunAnimatorWiring.WireAndQuit</summary>
    public static void WireAndQuit()
    {
        try
        {
            WireMenu();
        }
        finally
        {
            EditorApplication.Exit(0);
        }
    }

    static void WireController(string path)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller == null)
        {
            Debug.LogError($"[StunAnimator] Missing controller: {path}");
            return;
        }

        EnsureBool(controller, "IsStunned", false);
        EnsureTrigger(controller, "Stun");

        var sm = controller.layers[0].stateMachine;
        var hurt = FindState(sm, "Hurt");
        var hurtCombat = FindState(sm, "HurtCombat");
        var idle = FindState(sm, "Idle");
        var combatIdle = FindState(sm, "CombatIdle");

        if (hurt == null)
        {
            Debug.LogError($"[StunAnimator] No Hurt state in {path}");
            return;
        }

        var stun = FindOrCreateState(sm, "Stun", new Vector3(-150f, -200f, 0f));
        stun.motion = hurt.motion;
        stun.speed = 0f; // freeze on Hurt pose
        stun.writeDefaultValues = hurt.writeDefaultValues;
        ClearTransitions(stun);

        // Exit only when IsStunned turns off.
        if (idle != null)
        {
            var exit = stun.AddTransition(idle);
            exit.hasExitTime = false;
            exit.duration = 0f;
            exit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsStunned");
        }

        // Any State → Stun (non-combat), mirrors Hit → Hurt.
        EnsureAnyStateTransition(sm, stun, needCombat: false);

        if (hurtCombat != null)
        {
            var stunCombat = FindOrCreateState(sm, "StunCombat", new Vector3(-380f, -200f, 0f));
            stunCombat.motion = hurtCombat.motion;
            stunCombat.speed = 0f;
            stunCombat.writeDefaultValues = hurtCombat.writeDefaultValues;
            ClearTransitions(stunCombat);

            if (combatIdle != null)
            {
                var exit = stunCombat.AddTransition(combatIdle);
                exit.hasExitTime = false;
                exit.duration = 0f;
                exit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsStunned");
            }

            EnsureAnyStateTransition(sm, stunCombat, needCombat: true);
        }

        EditorUtility.SetDirty(controller);
        Debug.Log($"[StunAnimator] Updated {path}");
    }

    static void EnsureBool(AnimatorController controller, string name, bool defaultValue)
    {
        foreach (var p in controller.parameters)
        {
            if (p.name == name)
                return;
        }

        controller.AddParameter(name, AnimatorControllerParameterType.Bool);
        // defaultValue can't be set easily on existing; SetBool in code handles runtime.
    }

    static void EnsureTrigger(AnimatorController controller, string name)
    {
        foreach (var p in controller.parameters)
        {
            if (p.name == name)
                return;
        }

        controller.AddParameter(name, AnimatorControllerParameterType.Trigger);
    }

    static AnimatorState FindState(AnimatorStateMachine sm, string name)
    {
        foreach (var child in sm.states)
        {
            if (child.state != null && child.state.name == name)
                return child.state;
        }

        return null;
    }

    static AnimatorState FindOrCreateState(AnimatorStateMachine sm, string name, Vector3 position)
    {
        var existing = FindState(sm, name);
        if (existing != null)
            return existing;
        return sm.AddState(name, position);
    }

    static void ClearTransitions(AnimatorState state)
    {
        var transitions = state.transitions;
        for (int i = transitions.Length - 1; i >= 0; i--)
            state.RemoveTransition(transitions[i]);
    }

    static void EnsureAnyStateTransition(AnimatorStateMachine sm, AnimatorState dst, bool needCombat)
    {
        foreach (var t in sm.anyStateTransitions)
        {
            if (t.destinationState != dst)
                continue;

            // Already wired to this state — refresh conditions.
            while (t.conditions.Length > 0)
                t.RemoveCondition(t.conditions[0]);

            t.AddCondition(AnimatorConditionMode.If, 0f, "Stun");
            t.AddCondition(
                needCombat ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot,
                0f,
                "InCombat");
            t.hasExitTime = false;
            t.duration = 0f;
            t.canTransitionToSelf = true;
            return;
        }

        var nt = sm.AddAnyStateTransition(dst);
        nt.hasExitTime = false;
        nt.duration = 0f;
        nt.canTransitionToSelf = true;
        nt.AddCondition(AnimatorConditionMode.If, 0f, "Stun");
        nt.AddCondition(
            needCombat ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot,
            0f,
            "InCombat");
    }
}
#endif
