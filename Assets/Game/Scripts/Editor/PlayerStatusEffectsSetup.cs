#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Wires PlayerStatusEffects onto Ax/Jyn prefabs with Roll-frame-6 pose sets
/// and default CFXR VFX (swappable in the Inspector anytime).
/// </summary>
public static class PlayerStatusEffectsSetup
{
    const string JynPrefab = "Assets/Game/Prefabs/Player/Jyn (PlayerPrefab).prefab";
    const string AxPrefab = "Assets/Game/Prefabs/Player/Ax (PlayerPrefab).prefab";
    const string JynPose = "Assets/Game/Data/PlayerStatus/StatusPoseSet_Jyn.asset";
    const string AxPose = "Assets/Game/Data/PlayerStatus/StatusPoseSet_Ax.asset";
    const string ElectroVfx = "Assets/Third Party/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Electric/CFXR Electrified 3.prefab";
    const string BurnVfx = "Assets/Third Party/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Fire/CFXR Fire.prefab";

    [MenuItem("Tools/TOM/Player/Wire Status Effects On Ax + Jyn Prefabs")]
    public static void WirePrefabs()
    {
        PlayerStatusPoseSetBuilder.Build();

        var electro = AssetDatabase.LoadAssetAtPath<GameObject>(ElectroVfx);
        var burn = AssetDatabase.LoadAssetAtPath<GameObject>(BurnVfx);
        var jynPose = AssetDatabase.LoadAssetAtPath<PlayerStatusPoseSet>(JynPose);
        var axPose = AssetDatabase.LoadAssetAtPath<PlayerStatusPoseSet>(AxPose);

        WireOne(JynPrefab, jynPose, electro, burn);
        WireOne(AxPrefab, axPose, electro, burn);

        AssetDatabase.SaveAssets();
        Debug.Log("[PlayerStatusEffects] Wired Ax + Jyn prefabs. VFX slots are Inspector-swappable.");
    }

    static void WireOne(string prefabPath, PlayerStatusPoseSet pose, GameObject electro, GameObject burn)
    {
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var status = root.GetComponent<PlayerStatusEffects>();
            if (status == null)
                status = root.AddComponent<PlayerStatusEffects>();

            status.poseSet = pose;

            if (status.electrocute == null)
                status.electrocute = new PlayerStatusEffects.Profile();
            status.electrocute.type = DamageType.Electrocute;
            if (status.electrocute.hurtLeadIn <= 0f)
                status.electrocute.hurtLeadIn = 0.3f;
            if (status.electrocute.duration <= 0f)
                status.electrocute.duration = 0.4f;
            status.electrocute.vfxPrefab = electro;
            status.electrocute.vfxWorldOffset = new Vector3(0f, 1.1f, 0f);
            status.electrocute.vfxWorldScale = 0.55f;

            if (status.burn == null)
                status.burn = new PlayerStatusEffects.Profile();
            status.burn.type = DamageType.Burn;
            if (status.burn.hurtLeadIn <= 0f)
                status.burn.hurtLeadIn = 0.3f;
            if (status.burn.duration <= 0f)
                status.burn.duration = 0.4f;
            status.burn.vfxPrefab = burn;
            status.burn.vfxWorldOffset = new Vector3(0f, 1.1f, 0f);
            status.burn.vfxWorldScale = 0.55f;

            EditorUtility.SetDirty(status);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
#endif
