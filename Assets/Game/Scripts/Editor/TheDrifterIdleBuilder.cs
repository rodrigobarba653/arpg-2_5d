#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Rebuilds TheDrifter 8-dir Idle clips, the "Fix" clip, blend tree, and controller via AnimationUtility
/// so sprite PPtr curves are authored the same way as the rest of the project.
/// </summary>
public static class TheDrifterIdleBuilder
{
    const string SheetPath = "Assets/Game/Art/Sprites/TheDrifter/TheDrifter_Idle.png";
    const string AnimFolder = "Assets/Game/Animations/TheDrifter/TheDrifter-Idle";
    const string BlendFolder = "Assets/Game/Animations/TheDrifter/BlendTree";
    const string ControllerPath = "Assets/Game/Animations/TheDrifter/TheDrifter.controller";
    const string BuiltMarker = "Assets/Game/Animations/TheDrifter/.idle_rebuilt";
    const string FixSheetPath = "Assets/Game/Art/Sprites/TheDrifter/TheDrifter_Fix.png";
    const string FixClipPath = "Assets/Game/Animations/TheDrifter/TheDrifter-Fix.anim";
    /// <summary>Animator state played by events (PlayCharacterAnimationAction) while he fixes gear.</summary>
    const string FixStateName = "Fix";
    const float FixFrameSeconds = 0.15f;
    // 3-frame sheet: 0 = crouched, 1 = right elbow up, 2 = left elbow up. Played once.
    static readonly int[] FixSequence = { 0, 1, 0, 2, 0, 1, 0, 1, 0, 2, 0, 2, 1, 0 };
    const int FramesPerDir = 6;
    const int SampleRate = 12;
    const int GridColumns = 7;

    [InitializeOnLoadMethod]
    static void AutoRebuildOnce()
    {
        // Hand-authored YAML clips often import without usable sprite curves.
        // Rebuild once via AnimationUtility after domain reload.
        if (File.Exists(BuiltMarker))
            return;
        EditorApplication.delayCall += () =>
        {
            if (File.Exists(BuiltMarker))
                return;

            Build();
            // Only stamp success when sprite curves actually resolve.
            if (!ClipsNeedRebuild())
                File.WriteAllText(BuiltMarker, "ok");
            else
                Debug.LogWarning("[TheDrifterIdle] Rebuild ran but sprite curves still missing — will retry next domain reload.");
        };
    }

    static bool ClipsNeedRebuild()
    {
        string path = $"{AnimFolder}/TheDrifter-Idle_Down.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
            return true;

        var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
        for (int i = 0; i < bindings.Length; i++)
        {
            if (bindings[i].type != typeof(SpriteRenderer))
                continue;
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, bindings[i]);
            if (keys != null && keys.Length >= FramesPerDir && keys[0].value is Sprite)
                return false;
        }

        return true;
    }

    static readonly string[] DirNames =
    {
        "Down", "DownLeft", "Left", "UpLeft", "Up", "UpRight", "Right", "DownRight"
    };

    static readonly Vector2[] DirPositions =
    {
        new Vector2(0f, -1f),
        new Vector2(-1f, -1f),
        new Vector2(-1f, 0f),
        new Vector2(-1f, 1f),
        new Vector2(0f, 1f),
        new Vector2(1f, 1f),
        new Vector2(1f, 0f),
        new Vector2(1f, -1f),
    };

    [MenuItem("Tools/TOM/TheDrifter/Rebuild Idle Animator")]
    public static void Build()
    {
        EnsureFolder("Assets/Game/Animations");
        EnsureFolder("Assets/Game/Animations/TheDrifter");
        EnsureFolder(AnimFolder);
        EnsureFolder(BlendFolder);

        Sprite[] sprites = LoadSheetSprites(SheetPath);
        if (sprites == null || sprites.Length < DirNames.Length * FramesPerDir)
        {
            Debug.LogError($"[TheDrifterIdle] Expected at least {DirNames.Length * FramesPerDir} sprites in {SheetPath}, got {(sprites == null ? 0 : sprites.Length)}.");
            return;
        }

        var clipPaths = new string[DirNames.Length];
        for (int d = 0; d < DirNames.Length; d++)
        {
            clipPaths[d] = BuildClip(DirNames[d], sprites, d * FramesPerDir);
        }

        string blendPath = BuildBlendTree(clipPaths);
        BuildController(blendPath);
        BuildFix();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[TheDrifterIdle] Rebuilt 8 idle clips + blend tree + controller. Sprites={sprites.Length}.");
    }

    // Batchmode entry: Unity -batchmode -executeMethod TheDrifterIdleBuilder.BuildBatch -quit
    public static void BuildBatch()
    {
        Build();
    }

    static Sprite[] LoadSheetSprites(string sheetPath)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
        var list = new List<Sprite>();
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite s)
                list.Add(s);
        }

        list.Sort((a, b) =>
        {
            int ia = ParseIndex(a.name);
            int ib = ParseIndex(b.name);
            return ia.CompareTo(ib);
        });
        return list.ToArray();
    }

    static int ParseIndex(string name)
    {
        int us = name.LastIndexOf('_');
        if (us < 0) return 0;
        return int.TryParse(name.Substring(us + 1), out int n) ? n : 0;
    }

    static string BuildClip(string dirName, Sprite[] sprites, int startIndex)
    {
        string path = $"{AnimFolder}/TheDrifter-Idle_{dirName}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, path);
        }

        clip.frameRate = SampleRate;
        clip.name = $"TheDrifter-Idle_{dirName}";

        var binding = new EditorCurveBinding
        {
            path = "",
            type = typeof(SpriteRenderer),
            propertyName = "m_Sprite"
        };

        var keys = new ObjectReferenceKeyframe[FramesPerDir];
        float dt = 1f / SampleRate;
        for (int f = 0; f < FramesPerDir; f++)
        {
            keys[f] = new ObjectReferenceKeyframe
            {
                time = f * dt,
                value = sprites[startIndex + f]
            };
        }

        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        EditorUtility.SetDirty(clip);
        return path;
    }

    static string BuildBlendTree(string[] clipPaths)
    {
        string path = $"{BlendFolder}/TheDrifter-Idle.asset";

        // Recreate clean Motion asset holding a BlendTree.
        var existing = AssetDatabase.LoadAssetAtPath<BlendTree>(path);
        if (existing != null)
            AssetDatabase.DeleteAsset(path);

        var tree = new BlendTree
        {
            name = "TheDrifter-Idle",
            blendType = BlendTreeType.FreeformDirectional2D,
            blendParameter = "MoveX",
            blendParameterY = "MoveY",
            useAutomaticThresholds = false
        };

        AssetDatabase.CreateAsset(tree, path);

        var children = new ChildMotion[clipPaths.Length];
        for (int i = 0; i < clipPaths.Length; i++)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPaths[i]);
            children[i] = new ChildMotion
            {
                motion = clip,
                timeScale = 1f,
                position = DirPositions[i],
                threshold = 0f
            };
        }

        tree.children = children;
        EditorUtility.SetDirty(tree);
        return path;
    }

    static void BuildController(string blendPath)
    {
        var blend = AssetDatabase.LoadAssetAtPath<BlendTree>(blendPath);
        if (blend == null)
        {
            Debug.LogError($"[TheDrifterIdle] Missing blend tree at {blendPath}");
            return;
        }

        // Keep existing asset (and its GUID) so the scene Animator reference stays valid.
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

        while (controller.parameters.Length > 0)
            controller.RemoveParameter(0);

        controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
        controller.AddParameter(new AnimatorControllerParameter
        {
            name = "MoveY",
            type = AnimatorControllerParameterType.Float,
            defaultFloat = -1f
        });
        controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        var existing = new List<ChildAnimatorState>(sm.states);
        for (int i = 0; i < existing.Count; i++)
            sm.RemoveState(existing[i].state);

        AnimatorState idle = sm.AddState("Idle", new Vector3(300f, 120f, 0f));
        idle.motion = blend;
        idle.writeDefaultValues = true;
        idle.speed = 1f;
        sm.defaultState = idle;

        EditorUtility.SetDirty(controller);
    }

    /// <summary>Adds (or refreshes) only the "Fix" clip and state, leaving Idle untouched.</summary>
    [MenuItem("Tools/TOM/TheDrifter/Build Fix State")]
    public static void BuildFix()
    {
        Sprite[] sprites = LoadSheetSprites(FixSheetPath);
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (sprites.Length < 3 || controller == null)
        {
            Debug.LogError($"[TheDrifterIdle] Cannot build Fix: sprites={sprites.Length}, controller={controller != null}.");
            return;
        }

        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(FixClipPath);
        if (clip == null)
        {
            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, FixClipPath);
        }

        clip.frameRate = 20f;
        var keys = new ObjectReferenceKeyframe[FixSequence.Length];
        for (int i = 0; i < keys.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i * FixFrameSeconds, value = sprites[FixSequence[i]] };
        AnimationUtility.SetObjectReferenceCurve(clip, new EditorCurveBinding
        {
            path = "",
            type = typeof(SpriteRenderer),
            propertyName = "m_Sprite"
        }, keys);
        EditorUtility.SetDirty(clip);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState fix = null;
        foreach (ChildAnimatorState child in sm.states)
        {
            if (child.state.name == FixStateName)
                fix = child.state;
        }

        if (fix == null)
            fix = sm.AddState(FixStateName, new Vector3(300f, 200f, 0f));
        fix.motion = clip;
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
