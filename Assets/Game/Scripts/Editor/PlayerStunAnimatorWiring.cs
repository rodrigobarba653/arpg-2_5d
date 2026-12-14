#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Builds editable Jyn-Stun-* clips as copies of Jyn-Hurt_* (Hurt is never modified),
/// wires BlendTree Jyn-Stun, and points Stun / StunCombat states at that tree only.
/// </summary>
public static class PlayerStunAnimatorWiring
{
    const string JynController = "Assets/Game/Animations/Ax/JynPlayer.controller";
    const string AxController = "Assets/Game/Animations/Ax/AxPlayer.controller";
    const string JynSpriteFolder = "Assets/Game/Animations/Jyn/Jyn-Sprite";
    const string JynStunBlendTree = "Assets/Game/Animations/Jyn/BlendTree/Jyn-Stun.asset";
    const string JynHurtBlendTree = "Assets/Game/Animations/Jyn/BlendTree/Jyn-Hurt.asset";

    static readonly string[] Directions =
    {
        "Down", "DownLeft", "DownRight", "Left", "Right", "Up", "UpLeft", "UpRight"
    };

    [MenuItem("Tools/TOM/Player/Rebuild Jyn-Stun Clips From Hurt (Hurt untouched)")]
    public static void RebuildJynStunClipsMenu()
    {
        RebuildJynStunClipsFromHurt();
        WireStunStatesToStunBlendTree(JynController, JynStunBlendTree);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(
            "[StunAnimator] Jyn-Stun-* clips rebuilt. " +
            "Stun/StunCombat → Jyn-Stun blend (full anim on Electrocute/Burn). " +
            "Hurt was not modified.");
    }

    [MenuItem("Tools/TOM/Player/Wire Jyn Stun States → Jyn-Stun Blend")]
    public static void WireJynStunToStunBlendMenu()
    {
        WireStunStatesToStunBlendTree(JynController, JynStunBlendTree);
        AssetDatabase.SaveAssets();
        Debug.Log("[StunAnimator] Jyn Stun/StunCombat → Jyn-Stun blend tree.");
    }

    [MenuItem("Tools/TOM/Player/Wire Stun States Only (Keep Existing Motions)")]
    public static void WireStatesOnlyMenu()
    {
        WireControllerStatesOnly(JynController);
        WireControllerStatesOnly(AxController);
        AssetDatabase.SaveAssets();
        Debug.Log("[StunAnimator] Re-wired Stun transitions on Jyn + Ax. Motions left as-is.");
    }

    public static void WireAndQuit()
    {
        try
        {
            RebuildJynStunClipsMenu();
            WireControllerStatesOnly(AxController);
        }
        finally
        {
            EditorApplication.Exit(0);
        }
    }

    static void RebuildJynStunClipsFromHurt()
    {
        // Hurt blend tree defines child order / positions — copy structure, swap motions.
        var hurtTree = AssetDatabase.LoadAssetAtPath<BlendTree>(JynHurtBlendTree);
        if (hurtTree == null)
        {
            Debug.LogError($"[StunAnimator] Missing Hurt blend tree: {JynHurtBlendTree}");
            return;
        }

        var stunMotions = new Motion[Directions.Length];
        for (int i = 0; i < Directions.Length; i++)
        {
            string dir = Directions[i];
            string hurtPath = $"{JynSpriteFolder}/Jyn-Hurt_{dir}.anim";
            string stunPath = $"{JynSpriteFolder}/Jyn-Stun-{dir}.anim";

            var hurtClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(hurtPath);
            if (hurtClip == null)
            {
                Debug.LogError($"[StunAnimator] Missing Hurt clip: {hurtPath}");
                return;
            }

            // Independent editable copy. Never overwrite Hurt.
            if (File.Exists(stunPath))
                AssetDatabase.DeleteAsset(stunPath);

            if (!AssetDatabase.CopyAsset(hurtPath, stunPath))
            {
                Debug.LogError($"[StunAnimator] CopyAsset failed: {hurtPath} → {stunPath}");
                return;
            }

            var stunClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(stunPath);
            if (stunClip == null)
            {
                Debug.LogError($"[StunAnimator] Stun clip missing after copy: {stunPath}");
                return;
            }

            stunClip.name = $"Jyn-Stun-{dir}";
            EditorUtility.SetDirty(stunClip);
            stunMotions[i] = stunClip;
        }

        var stunTree = AssetDatabase.LoadAssetAtPath<BlendTree>(JynStunBlendTree);
        if (stunTree == null)
        {
            stunTree = new BlendTree { name = "Jyn-Stun" };
            AssetDatabase.CreateAsset(stunTree, JynStunBlendTree);
        }

        stunTree.name = "Jyn-Stun";
        stunTree.blendType = hurtTree.blendType;
        stunTree.blendParameter = hurtTree.blendParameter;
        stunTree.blendParameterY = hurtTree.blendParameterY;
        stunTree.useAutomaticThresholds = hurtTree.useAutomaticThresholds;

        // Clear children then rebuild from Hurt layout + Stun clips.
        var so = new SerializedObject(stunTree);
        var children = so.FindProperty("m_Childs");
        children.ClearArray();
        so.ApplyModifiedPropertiesWithoutUndo();

        var hurtChildren = hurtTree.children;
        for (int i = 0; i < hurtChildren.Length && i < stunMotions.Length; i++)
        {
            stunTree.AddChild(stunMotions[i], hurtChildren[i].position);
            var kids = stunTree.children;
            kids[i].threshold = hurtChildren[i].threshold;
            kids[i].timeScale = hurtChildren[i].timeScale;
            kids[i].cycleOffset = hurtChildren[i].cycleOffset;
            kids[i].mirror = hurtChildren[i].mirror;
            stunTree.children = kids;
        }

        EditorUtility.SetDirty(stunTree);
        Debug.Log($"[StunAnimator] Wrote {Directions.Length} Jyn-Stun-* clips + {JynStunBlendTree}");
    }

    static void WireStunStatesToStunBlendTree(string controllerPath, string stunBlendTreePath)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        var stunTree = AssetDatabase.LoadAssetAtPath<BlendTree>(stunBlendTreePath);
        if (controller == null || stunTree == null)
        {
            Debug.LogError($"[StunAnimator] Missing controller or stun tree.");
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
            Debug.LogError($"[StunAnimator] No Hurt state in {controllerPath}");
            return;
        }

        // Never assign hurt.motion to Stun — always the Stun blend tree.
        var stun = FindOrCreateState(sm, "Stun", new Vector3(-150f, -200f, 0f));
        stun.motion = stunTree;
        stun.speed = 1f;
        stun.writeDefaultValues = hurt.writeDefaultValues;
        ClearTransitions(stun);
        if (idle != null)
        {
            var exit = stun.AddTransition(idle);
            exit.hasExitTime = false;
            exit.duration = 0f;
            exit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsStunned");
        }
        EnsureAnyStateTransition(sm, stun, needCombat: false);

        if (hurtCombat != null)
        {
            var stunCombat = FindOrCreateState(sm, "StunCombat", new Vector3(-380f, -200f, 0f));
            stunCombat.motion = stunTree;
            stunCombat.speed = 1f;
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
    }

    /// <summary>Only parameters / transitions — does not change state motions.</summary>
    static void WireControllerStatesOnly(string path)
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
        var stun = FindState(sm, "Stun");
        var stunCombat = FindState(sm, "StunCombat");
        var idle = FindState(sm, "Idle");
        var combatIdle = FindState(sm, "CombatIdle");

        if (stun != null)
        {
            ClearTransitions(stun);
            if (idle != null)
            {
                var exit = stun.AddTransition(idle);
                exit.hasExitTime = false;
                exit.duration = 0f;
                exit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsStunned");
            }
            EnsureAnyStateTransition(sm, stun, needCombat: false);
        }

        if (stunCombat != null)
        {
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
    }

    static void EnsureBool(AnimatorController controller, string name, bool defaultValue)
    {
        foreach (var p in controller.parameters)
        {
            if (p.name == name)
                return;
        }
        controller.AddParameter(name, AnimatorControllerParameterType.Bool);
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
