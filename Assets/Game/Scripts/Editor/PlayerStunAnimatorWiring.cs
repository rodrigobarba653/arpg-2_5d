#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Builds editable Jyn-Stun-* / Jyn-StunCombat-* clips from Hurt / Jump / Roll
/// (recipe from Jyn-Stun-Down). StunCombat uses WEAPON sheets on WeaponBody.
/// Hurt clips are never modified.
///
/// Per direction (10 keys @ 10 fps):
/// 1-2 Hurt, 3 Jump frame 11, 4-9 Roll frame 6 (hold), 10 Jump frame 1.
/// </summary>
public static class PlayerStunAnimatorWiring
{
    const string JynController = "Assets/Game/Animations/Ax/JynPlayer.controller";
    const string AxController = "Assets/Game/Animations/Ax/AxPlayer.controller";
    const string JynSpriteFolder = "Assets/Game/Animations/Jyn/Jyn-Sprite";
    const string JynStunBlendTree = "Assets/Game/Animations/Jyn/BlendTree/Jyn-Stun.asset";
    const string JynStunCombatBlendTree = "Assets/Game/Animations/Jyn/BlendTree/Jyn-StunCombat.asset";
    const string JynHurtBlendTree = "Assets/Game/Animations/Jyn/BlendTree/Jyn-Hurt.asset";
    const string HurtSheet = "Assets/Game/Animations/Jyn/Jyn-Sprite/Jyn-Hurt.png";
    const string JumpSheet = "Assets/Game/Animations/Jyn/Jyn-Sprite/Jyn-Jump.png";
    const string RollSheet = "Assets/Game/Animations/Jyn/Jyn-Sprite/Jyn-Roll.png";
    const string WeaponHurtSheet = "Assets/Game/Animations/Jyn/Jyn-Sprite/JynWEAPON-Hurt.png";
    const string WeaponJumpSheet = "Assets/Game/Animations/Jyn/Jyn-Sprite/JynWEAPON-Jump.png";
    const string WeaponRollSheet = "Assets/Game/Animations/Jyn/Jyn-Sprite/JynWEAPON-Roll.png";

    // Sheet row order (matches Hurt_0..Hurt_7).
    static readonly string[] Directions =
    {
        "Down", "DownLeft", "Left", "UpLeft", "Up", "UpRight", "Right", "DownRight"
    };

    const int JumpFramesPerDir = 12;
    const int WeaponJumpFramesPerDir = 7;
    const int RollFramesPerDir = 7;

    [MenuItem("Tools/TOM/Player/Rebuild Jyn-Stun + StunCombat Clips")]
    public static void RebuildJynStunClipsMenu()
    {
        RebuildJynStunClipsFromSheets(combat: false);
        RebuildJynStunClipsFromSheets(combat: true);
        WireStunStatesToStunBlendTrees(JynController);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(
            "[StunAnimator] Jyn-Stun-* + Jyn-StunCombat-* rebuilt. " +
            "Stun → Jyn-Stun, StunCombat → Jyn-StunCombat (WEAPON on WeaponBody).");
    }

    [MenuItem("Tools/TOM/Player/Wire Jyn Stun States → Stun / StunCombat Blends")]
    public static void WireJynStunToStunBlendMenu()
    {
        WireStunStatesToStunBlendTrees(JynController);
        AssetDatabase.SaveAssets();
        Debug.Log("[StunAnimator] Jyn Stun → Jyn-Stun, StunCombat → Jyn-StunCombat.");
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

    static void RebuildJynStunClipsFromSheets(bool combat)
    {
        var hurtTree = AssetDatabase.LoadAssetAtPath<BlendTree>(JynHurtBlendTree);
        if (hurtTree == null)
        {
            Debug.LogError($"[StunAnimator] Missing Hurt blend tree: {JynHurtBlendTree}");
            return;
        }

        var hurtSprites = LoadSheetSprites(HurtSheet);
        var jumpSprites = LoadSheetSprites(JumpSheet);
        var rollSprites = LoadSheetSprites(RollSheet);
        var weaponHurtSprites = LoadSheetSprites(WeaponHurtSheet);
        var weaponJumpSprites = combat ? LoadSheetSprites(WeaponJumpSheet) : null;
        var weaponRollSprites = combat ? LoadSheetSprites(WeaponRollSheet) : null;
        if (hurtSprites.Length < Directions.Length
            || jumpSprites.Length < Directions.Length * JumpFramesPerDir
            || rollSprites.Length < Directions.Length * RollFramesPerDir
            || weaponHurtSprites.Length < Directions.Length
            || (combat && (weaponJumpSprites.Length < Directions.Length * WeaponJumpFramesPerDir
                           || weaponRollSprites.Length < Directions.Length * RollFramesPerDir)))
        {
            Debug.LogError("[StunAnimator] Sprite sheet frame counts do not match expected layout.");
            return;
        }

        string prefix = combat ? "Jyn-StunCombat" : "Jyn-Stun";
        string treePath = combat ? JynStunCombatBlendTree : JynStunBlendTree;
        var stunMotions = new Motion[Directions.Length];
        for (int i = 0; i < Directions.Length; i++)
        {
            string dir = Directions[i];
            string stunPath = $"{JynSpriteFolder}/{prefix}-{dir}.anim";

            Sprite hurt = hurtSprites[i];
            Sprite jump11 = jumpSprites[i * JumpFramesPerDir + 11];
            Sprite jump1 = jumpSprites[i * JumpFramesPerDir + 0];
            Sprite roll6 = rollSprites[i * RollFramesPerDir + 5];

            Sprite[] weaponFrames;
            if (combat)
            {
                // WEAPON-Jump only has 7 frames/dir — use last frame for body Jump 11.
                Sprite wHurt = weaponHurtSprites[i];
                Sprite wJump11 = weaponJumpSprites[i * WeaponJumpFramesPerDir + 6];
                Sprite wJump1 = weaponJumpSprites[i * WeaponJumpFramesPerDir + 0];
                Sprite wRoll6 = weaponRollSprites[i * RollFramesPerDir + 5];
                weaponFrames = new[]
                {
                    wHurt, wHurt, wJump11, wRoll6, wRoll6, wRoll6, wRoll6, wRoll6, wRoll6, wJump1
                };
            }
            else
            {
                Sprite weapon = weaponHurtSprites[i];
                weaponFrames = new[]
                {
                    weapon, weapon, weapon, weapon, weapon, weapon, weapon, weapon, weapon, weapon
                };
            }

            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(stunPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = $"{prefix}-{dir}", frameRate = 10f };
                AssetDatabase.CreateAsset(clip, stunPath);
            }

            clip.name = $"{prefix}-{dir}";
            clip.frameRate = 10f;
            clip.ClearCurves();

            var body = new ObjectReferenceKeyframe[10];
            Sprite[] bodyFrames =
            {
                hurt, hurt, jump11, roll6, roll6, roll6, roll6, roll6, roll6, jump1
            };
            for (int k = 0; k < bodyFrames.Length; k++)
                body[k] = new ObjectReferenceKeyframe { time = k * 0.1f, value = bodyFrames[k] };

            var weaponKeys = new ObjectReferenceKeyframe[10];
            for (int k = 0; k < weaponKeys.Length; k++)
                weaponKeys[k] = new ObjectReferenceKeyframe { time = k * 0.1f, value = weaponFrames[k] };

            var bodyBinding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            var weaponBinding = EditorCurveBinding.PPtrCurve("WeaponBody", typeof(SpriteRenderer), "m_Sprite");
            AnimationUtility.SetObjectReferenceCurve(clip, bodyBinding, body);
            AnimationUtility.SetObjectReferenceCurve(clip, weaponBinding, weaponKeys);

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            settings.stopTime = 1f;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            EditorUtility.SetDirty(clip);
            stunMotions[i] = clip;
        }

        var stunTree = AssetDatabase.LoadAssetAtPath<BlendTree>(treePath);
        if (stunTree == null)
        {
            stunTree = new BlendTree { name = prefix };
            AssetDatabase.CreateAsset(stunTree, treePath);
        }

        stunTree.name = prefix;
        stunTree.blendType = hurtTree.blendType;
        stunTree.blendParameter = hurtTree.blendParameter;
        stunTree.blendParameterY = hurtTree.blendParameterY;
        stunTree.useAutomaticThresholds = hurtTree.useAutomaticThresholds;

        var so = new SerializedObject(stunTree);
        var children = so.FindProperty("m_Childs");
        children.ClearArray();
        so.ApplyModifiedPropertiesWithoutUndo();

        var hurtChildren = hurtTree.children;
        for (int i = 0; i < hurtChildren.Length; i++)
        {
            Motion motion = stunMotions[0];
            string hurtName = hurtChildren[i].motion != null ? hurtChildren[i].motion.name : "";
            for (int d = 0; d < Directions.Length; d++)
            {
                if (hurtName.IndexOf(Directions[d], System.StringComparison.Ordinal) >= 0)
                {
                    motion = stunMotions[d];
                    break;
                }
            }

            stunTree.AddChild(motion, hurtChildren[i].position);
            var kids = stunTree.children;
            kids[kids.Length - 1].threshold = hurtChildren[i].threshold;
            kids[kids.Length - 1].timeScale = hurtChildren[i].timeScale;
            kids[kids.Length - 1].cycleOffset = hurtChildren[i].cycleOffset;
            kids[kids.Length - 1].mirror = hurtChildren[i].mirror;
            stunTree.children = kids;
        }

        EditorUtility.SetDirty(stunTree);
        Debug.Log($"[StunAnimator] Wrote {Directions.Length} {prefix}-* clips + {treePath}");
    }

    static Sprite[] LoadSheetSprites(string assetPath)
    {
        var assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        var list = new System.Collections.Generic.List<Sprite>();
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite s)
                list.Add(s);
        }

        list.Sort((a, b) =>
        {
            int ai = ExtractTrailingInt(a.name);
            int bi = ExtractTrailingInt(b.name);
            return ai.CompareTo(bi);
        });
        return list.ToArray();
    }

    static int ExtractTrailingInt(string name)
    {
        int i = name.Length - 1;
        while (i >= 0 && char.IsDigit(name[i]))
            i--;
        if (i == name.Length - 1)
            return 0;
        return int.TryParse(name.Substring(i + 1), out int n) ? n : 0;
    }

    static void WireStunStatesToStunBlendTrees(string controllerPath)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        var stunTree = AssetDatabase.LoadAssetAtPath<BlendTree>(JynStunBlendTree);
        var stunCombatTree = AssetDatabase.LoadAssetAtPath<BlendTree>(JynStunCombatBlendTree);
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

        if (hurtCombat != null && stunCombatTree != null)
        {
            var stunCombat = FindOrCreateState(sm, "StunCombat", new Vector3(-380f, -200f, 0f));
            stunCombat.motion = stunCombatTree;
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
