#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds PlayerStatusPoseSet assets from the 6th frame (index 5) of each
/// directional Roll clip — Jyn and Ax.
/// </summary>
public static class PlayerStatusPoseSetBuilder
{
    // Sprite-sheet frame 6 within each direction strip (Jyn-Roll_6, _13, …),
    // which is keyframe index 6 on each 7-frame Roll clip — not index 5.
    const int FrameIndex = 6;

    static readonly string[] DirNames =
    {
        "Down", "DownLeft", "Left", "UpLeft", "Up", "UpRight", "Right", "DownRight"
    };

    [MenuItem("Tools/TOM/Player/Build Status Pose Sets (Roll Frame 6)")]
    public static void Build()
    {
        string outDir = "Assets/Game/Data/PlayerStatus";
        if (!AssetDatabase.IsValidFolder("Assets/Game/Data"))
            AssetDatabase.CreateFolder("Assets/Game", "Data");
        if (!AssetDatabase.IsValidFolder(outDir))
            AssetDatabase.CreateFolder("Assets/Game/Data", "PlayerStatus");

        BuildOne(
            "StatusPoseSet_Jyn",
            outDir,
            "Assets/Game/Animations/Jyn/Jyn-Sprite",
            "Jyn-Roll");

        BuildOne(
            "StatusPoseSet_Ax",
            outDir,
            "Assets/Game/Animations/Ax/Ax-Roll",
            "Ax-Roll");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[StatusPoseSet] Built Jyn + Ax pose sets from Roll frame 6.");
    }

    static void BuildOne(string assetName, string outDir, string animFolder, string clipPrefix)
    {
        string assetPath = $"{outDir}/{assetName}.asset";
        var set = AssetDatabase.LoadAssetAtPath<PlayerStatusPoseSet>(assetPath);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<PlayerStatusPoseSet>();
            AssetDatabase.CreateAsset(set, assetPath);
        }

        if (set.directions == null || set.directions.Length != 8)
            set.directions = new Sprite[8];

        for (int i = 0; i < DirNames.Length; i++)
        {
            string clipPath = $"{animFolder}/{clipPrefix}_{DirNames[i]}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                Debug.LogWarning($"[StatusPoseSet] Missing clip: {clipPath}");
                continue;
            }

            Sprite sprite = ExtractFrame(clip, FrameIndex);
            if (sprite == null)
            {
                Debug.LogWarning($"[StatusPoseSet] No sprite at frame {FrameIndex} in {clipPath}");
                continue;
            }

            set.directions[i] = sprite;
        }

        EditorUtility.SetDirty(set);
    }

    static Sprite ExtractFrame(AnimationClip clip, int frameIndex)
    {
        var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
        for (int b = 0; b < bindings.Length; b++)
        {
            var binding = bindings[b];
            if (binding.type != typeof(SpriteRenderer))
                continue;
            // Body curve has empty path; WeaponBody is ignored.
            if (!string.IsNullOrEmpty(binding.path))
                continue;

            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
            if (keys == null || keys.Length <= frameIndex)
                continue;

            return keys[frameIndex].value as Sprite;
        }

        return null;
    }
}
#endif
