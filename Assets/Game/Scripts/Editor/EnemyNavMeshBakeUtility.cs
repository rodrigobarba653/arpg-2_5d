using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Rebakes every NavMeshSurface in the open scene(s). If the scene has none
/// (common after a reload / lost component), creates one and bakes it.
/// </summary>
public static class EnemyNavMeshBakeUtility
{
    const float DefaultMinRegionArea = 0.5f;
    const float VoxelsPerRadius = 4f;

    [MenuItem("Tools/ARPG/AI/Bake NavMesh Surfaces In Open Scenes", false, 160)]
    public static void BakeOpenScenes()
    {
        int surfaces = 0;
        int baked = 0;
        int cleared = 0;
        int created = 0;

        // Prefer the focused scene so "create if missing" lands where you're editing.
        Scene active = EditorSceneManager.GetActiveScene();
        if (!active.IsValid() || !active.isLoaded)
        {
            EditorUtility.DisplayDialog(
                "NavMesh Bake",
                "No active loaded scene.\n\nOpen Valcyr_B1_Final (or your level) and run again.",
                "OK");
            return;
        }

        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded || !scene.IsValid())
                continue;
            if (string.IsNullOrEmpty(scene.path))
                continue; // skip untitled / preview

            EnsureBakeFolder(scene, out string bakeFolder);

            NavMeshSurface[] found = Object.FindObjectsByType<NavMeshSurface>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            int inScene = 0;
            for (int i = 0; i < found.Length; i++)
            {
                NavMeshSurface surface = found[i];
                if (surface == null || surface.gameObject.scene != scene)
                    continue;

                inScene++;
                if (BakeOne(surface, bakeFolder, ref cleared))
                    baked++;
                surfaces++;
            }

            // Active scene with zero surfaces → create one (Valcyr lost its component).
            if (inScene == 0 && scene == active)
            {
                NavMeshSurface createdSurface = CreateSurface(scene);
                created++;
                surfaces++;
                if (BakeOne(createdSurface, bakeFolder, ref cleared))
                    baked++;
            }

            EditorSceneManager.MarkSceneDirty(scene);
        }

        AssetDatabase.SaveAssets();

        var tri = NavMesh.CalculateTriangulation();
        int verts = tri.vertices != null ? tri.vertices.Length : 0;

        string msg =
            $"Active scene: {active.name}\n" +
            $"Surfaces found: {surfaces}\n" +
            $"Created missing: {created}\n" +
            $"Baked OK: {baked}\n" +
            $"Cleared broken data: {cleared}\n" +
            $"NavMesh vertices now: {verts}\n\n" +
            "Save the scene (Cmd+S). In Play Mode, enemy NavMeshAgent.isOnNavMesh should be true.";

        if (surfaces == 0)
        {
            msg =
                "Still no NavMeshSurface to bake.\n\n" +
                "Open the level scene (e.g. Valcyr_B1_Final) as the active scene and run again.\n" +
                "Untitled / Preview scenes are skipped.";
        }

        Debug.Log("[EnemyNavMesh] " + msg.Replace('\n', ' '));
        EditorUtility.DisplayDialog("NavMesh Bake", msg, "OK");
    }

    static NavMeshSurface CreateSurface(Scene scene)
    {
        var go = new GameObject("NavMesh Surface");
        Undo.RegisterCreatedObjectUndo(go, "Create NavMesh Surface");
        if (go.scene != scene)
            SceneManager.MoveGameObjectToScene(go, scene);

        NavMeshSurface surface = Undo.AddComponent<NavMeshSurface>(go);
        ConfigureForEnemyBake(surface);
        EditorUtility.SetDirty(surface);
        EditorUtility.SetDirty(go);
        return surface;
    }

    static void ConfigureForEnemyBake(NavMeshSurface surface)
    {
        surface.agentTypeID = 0; // Humanoid
        surface.collectObjects = CollectObjects.All;
        surface.layerMask = ~0;
        surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
        surface.defaultArea = 0; // Walkable
        surface.ignoreNavMeshAgent = true;
        surface.ignoreNavMeshObstacle = true;
        // Keep thin door strips — default 2 often deletes them.
        surface.minRegionArea = DefaultMinRegionArea;

        float radius = 0.2f;
        int count = NavMesh.GetSettingsCount();
        for (int i = 0; i < count; i++)
        {
            NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(i);
            if (settings.agentTypeID == surface.agentTypeID)
            {
                radius = Mathf.Max(0.05f, settings.agentRadius);
                break;
            }
        }

        surface.overrideVoxelSize = true;
        surface.voxelSize = Mathf.Max(0.03f, radius / VoxelsPerRadius);
    }

    static bool BakeOne(NavMeshSurface surface, string bakeFolder, ref int cleared)
    {
        Undo.RecordObject(surface, "Bake NavMesh Surface");
        ConfigureForEnemyBake(surface);

        if (surface.navMeshData == null)
        {
            surface.RemoveData();
            cleared++;
        }
        else
        {
            string dataPath = AssetDatabase.GetAssetPath(surface.navMeshData);
            if (string.IsNullOrEmpty(dataPath))
            {
                surface.RemoveData();
                cleared++;
            }
        }

        surface.BuildNavMesh();

        if (surface.navMeshData == null)
            return false;

        string assetPath = AssetDatabase.GetAssetPath(surface.navMeshData);
        if (string.IsNullOrEmpty(assetPath))
        {
            string safeName = Sanitize(surface.gameObject.name);
            assetPath = $"{bakeFolder}/NavMesh-{safeName}.asset".Replace('\\', '/');
            assetPath = AssetDatabase.GenerateUniqueAssetPath(assetPath);
            AssetDatabase.CreateAsset(surface.navMeshData, assetPath);
        }

        EditorUtility.SetDirty(surface.navMeshData);
        EditorUtility.SetDirty(surface);
        return true;
    }

    static void EnsureBakeFolder(Scene scene, out string bakeFolder)
    {
        string sceneDir = Path.GetDirectoryName(scene.path);
        if (string.IsNullOrEmpty(sceneDir))
            sceneDir = "Assets";

        bakeFolder = Path.Combine(sceneDir, Path.GetFileNameWithoutExtension(scene.path) + "_NavMesh");
        if (AssetDatabase.IsValidFolder(bakeFolder))
            return;

        string parent = sceneDir.Replace('\\', '/');
        string leaf = Path.GetFileName(bakeFolder);
        if (!AssetDatabase.IsValidFolder(parent))
            parent = "Assets";
        AssetDatabase.CreateFolder(parent, leaf);
    }

    static string Sanitize(string name)
    {
        if (string.IsNullOrEmpty(name))
            return "Surface";
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }
}
