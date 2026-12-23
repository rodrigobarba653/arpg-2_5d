#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Wires PlayerStatusEffects onto Ax/Jyn prefabs with default status VFX
/// (swappable in the Inspector anytime). Stun pose comes from the animator.
/// </summary>
public static class PlayerStatusEffectsSetup
{
    const string JynPrefab = "Assets/Game/Prefabs/Player/Jyn (PlayerPrefab).prefab";
    const string AxPrefab = "Assets/Game/Prefabs/Player/Ax (PlayerPrefab).prefab";
    const string ElectroVfx = "Assets/Third Party/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Electric/CFXR Electrified_STATUS.prefab";
    const string ElectroVfxFallback = "Assets/CFXR Electrified 3.prefab";
    const string BurnVfx = "Assets/Third Party/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Fire/CFXR Fire.prefab";

    [MenuItem("Tools/TOM/Player/Wire Status Effects On Ax + Jyn Prefabs")]
    public static void WirePrefabs()
    {
        var electro = AssetDatabase.LoadAssetAtPath<GameObject>(ElectroVfx);
        if (electro == null)
            electro = AssetDatabase.LoadAssetAtPath<GameObject>(ElectroVfxFallback);
        var burn = AssetDatabase.LoadAssetAtPath<GameObject>(BurnVfx);

        WireOne(JynPrefab, electro, burn);
        WireOne(AxPrefab, electro, burn);

        AssetDatabase.SaveAssets();
        Debug.Log("[PlayerStatusEffects] Wired Ax + Jyn prefabs. VFX slots are Inspector-swappable.");
    }

    static void WireOne(string prefabPath, GameObject electro, GameObject burn)
    {
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var status = root.GetComponent<PlayerStatusEffects>();
            if (status == null)
                status = root.AddComponent<PlayerStatusEffects>();

            if (status.electrocute == null)
                status.electrocute = new PlayerStatusEffects.Profile();
            status.electrocute.type = DamageType.Electrocute;
            if (status.electrocute.hurtLeadIn < 0f)
                status.electrocute.hurtLeadIn = 0.05f;
            if (status.electrocute.duration < 0.8f)
                status.electrocute.duration = 0.85f;
            status.electrocute.flashColor = new Color(0.25f, 0.55f, 1f, 1f);
            status.electrocute.flashStrength = 1f;
            status.electrocute.flickerInterval = 0.05f;
            status.electrocute.vfxPrefab = electro;
            status.electrocute.vfxWorldOffset = new Vector3(0f, 1.1f, 0f);
            status.electrocute.vfxWorldScale = 0.55f;

            if (status.steamBurn == null)
                status.steamBurn = new PlayerStatusEffects.Profile();
            status.steamBurn.type = DamageType.SteamBurn;
            if (status.steamBurn.hurtLeadIn < 0f)
                status.steamBurn.hurtLeadIn = 0.05f;
            if (status.steamBurn.duration < 0.8f)
                status.steamBurn.duration = 0.85f;
            status.steamBurn.flashColor = new Color(1f, 0.12f, 0.08f, 1f);
            status.steamBurn.flashStrength = 1f;
            status.steamBurn.flickerInterval = 0.05f;
            status.steamBurn.vfxPrefab = burn;
            status.steamBurn.vfxWorldOffset = new Vector3(0f, 1.0f, 0f);
            status.steamBurn.vfxWorldScale = 0.45f;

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
