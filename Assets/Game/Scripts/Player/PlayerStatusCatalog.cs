using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Default pose sets + VFX for Electrocute/SteamBurn. Lives in Resources so runtime
/// can fill empty PlayerStatusEffects slots without relying on the Wire menu.
/// </summary>
[CreateAssetMenu(menuName = "TOM/Player/Status Catalog", fileName = "PlayerStatusCatalog")]
public class PlayerStatusCatalog : ScriptableObject
{
    public const string ResourcesPath = "PlayerStatus/PlayerStatusCatalog";

    public PlayerStatusPoseSet jynPose;
    public PlayerStatusPoseSet axPose;
    public GameObject electrocuteVfx;
    [FormerlySerializedAs("burnVfx")]
    public GameObject steamBurnVfx;

    static PlayerStatusCatalog cached;

    public static PlayerStatusCatalog Get()
    {
        if (cached != null)
            return cached;
        cached = Resources.Load<PlayerStatusCatalog>(ResourcesPath);
        return cached;
    }

    public PlayerStatusPoseSet PoseFor(string objectName)
    {
        if (!string.IsNullOrEmpty(objectName) && objectName.IndexOf("Ax", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return axPose != null ? axPose : jynPose;
        return jynPose != null ? jynPose : axPose;
    }
}
