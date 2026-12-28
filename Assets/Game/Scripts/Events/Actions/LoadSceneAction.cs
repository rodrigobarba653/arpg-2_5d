using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Continues the game in another scene, behind the loading screen. The party, inventory and
/// WorldState carry over. This must be the last action: the runner is unloaded with its scene.
/// </summary>
[System.Serializable]
public class LoadSceneAction : EventAction
{
    [Tooltip("Exact name of the scene. It must be in Build Settings.")]
    public string sceneName = "";

    public override string DisplayName =>
        string.IsNullOrEmpty(sceneName) ? "Load Scene (?)" : $"Load Scene '{sceneName}'";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"[LoadSceneAction] Scene '{sceneName}' is not in Build Settings.",
                           ctx != null ? ctx.Runner : null);
            yield break;
        }

        // The load happens at the end of this frame, so the event still completes and is recorded.
        LoadingScreen.Ensure().BeginTransition();
        SceneManager.LoadScene(sceneName);
    }
}
