using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// While the menu item is checked, Play in Valcyr_B1_Final starts with Jyn next to the Drifter,
/// carrying what the robot fight needs. The choice is saved on this computer only; the scene is not touched.
/// </summary>
[InitializeOnLoad]
static class DrifterFightPlayTest
{
    const string MenuPath = "Tools/TOM/Play Test/Start Next To The Drifter";
    const string PrefKey = "TOM.PlayTest.StartAtDrifter";
    const string SceneName = "Valcyr_B1_Final";
    const string FirstTalkFlag = "ValcyrB1-TheDrifter-FirstTalk";
    const float Distance = 1.8f;
    // PlayTestBootstrapKickstarter resets the party and the inventory during the first frames.
    const int FirstFrame = 10;

    static readonly string[] ItemPaths =
    {
        "Assets/Game/Prefabs/Items/WeaponsPart/Jyn/IndustrialGloveGear.asset",
        "Assets/Game/Prefabs/Items/WeaponsPart/Jyn/GauntletPlate.asset",
    };

    static DrifterFightPlayTest()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem(MenuPath)]
    static void Toggle() => EditorPrefs.SetBool(PrefKey, !EditorPrefs.GetBool(PrefKey));

    [MenuItem(MenuPath, true)]
    static bool Validate()
    {
        Menu.SetChecked(MenuPath, EditorPrefs.GetBool(PrefKey));
        return true;
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        EditorApplication.update -= WaitForParty;
        if (state == PlayModeStateChange.EnteredPlayMode && EditorPrefs.GetBool(PrefKey)
            && SceneManager.GetActiveScene().name == SceneName)
            EditorApplication.update += WaitForParty;
    }

    static void WaitForParty()
    {
        if (Time.frameCount < FirstFrame || Party.Active == null)
            return;

        EditorApplication.update -= WaitForParty;
        Place();
    }

    static void Place()
    {
        Transform drifter = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == "TheDrifter");
        if (drifter == null || !NavMesh.SamplePosition(drifter.position + Vector3.left * Distance,
                out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            Debug.LogWarning("[DrifterFightPlayTest] The Drifter or the floor next to it was not found.");
            return;
        }

        Party.SetActiveByCharacterId("Jyn");
        WorldState.SetFlag(FirstTalkFlag, true);

        foreach (PlayerHealth member in Object.FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None))
        {
            var body = member.GetComponent<CharacterController>();
            bool wasEnabled = body != null && body.enabled;
            if (body != null) body.enabled = false;
            member.transform.position = hit.position + Vector3.up * 0.1f;
            if (body != null) body.enabled = wasEnabled;
        }

        var inventory = Party.Active.GetComponent<PlayerInventory>();
        foreach (string path in ItemPaths)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (inventory != null && item != null && !inventory.HasItem(item))
                inventory.Add(item);
        }

        Debug.Log("[DrifterFightPlayTest] Jyn starts next to the Drifter. Turn it off in " + MenuPath);
    }
}
