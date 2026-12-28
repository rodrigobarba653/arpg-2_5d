using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Rebakes every NavMeshSurface in the open scene(s) using each Surface's own
/// Inspector settings — the Surface is the single source of truth. Only when a
/// scene has no Surface at all does this create one with the ground-nav defaults.
/// </summary>
public static class EnemyNavMeshBakeUtility
{
    const float DefaultMinRegionArea = 0.5f;
    const float DefaultVoxelSize = 0.05f;

    /// <summary>
    /// Level geometry layers for ground navigation (TOM uses colliders separate from
    /// visual meshes). Enemy / Player / UI layers stay out so agents never bake themselves.
    /// </summary>
    static readonly string[] DefaultGeometryLayers = { "Default", "Walkable", "CameraTransparent" };

    [MenuItem("Tools/ARPG/AI/Bake NavMesh Surfaces In Open Scenes", false, 160)]
    public static void BakeOpenScenes()
    {
        int surfaces = 0;
        int baked = 0;
        int cleared = 0;
        int created = 0;
        var report = new System.Text.StringBuilder();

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
                report.AppendLine(Describe(surface));
                if (BakeOne(surface, bakeFolder, ref cleared))
                    baked++;
                surfaces++;
            }

            if (inScene == 0 && scene == active)
            {
                NavMeshSurface createdSurface = CreateSurface(scene);
                created++;
                surfaces++;
                report.AppendLine(Describe(createdSurface));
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
            report +
            "\nSave the scene (Cmd+S). In Play Mode, enemy NavMeshAgent.isOnNavMesh should be true.";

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
        ApplyGroundNavDefaults(surface);
        EditorUtility.SetDirty(surface);
        EditorUtility.SetDirty(go);
        return surface;
    }

    /// <summary>Only for a freshly created Surface. Existing Surfaces keep their Inspector values.</summary>
    static void ApplyGroundNavDefaults(NavMeshSurface surface)
    {
        surface.agentTypeID = 0; // Humanoid
        surface.collectObjects = CollectObjects.All;
        surface.layerMask = LayerMask.GetMask(DefaultGeometryLayers);
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.defaultArea = 0; // Walkable
        surface.ignoreNavMeshAgent = true;
        surface.ignoreNavMeshObstacle = true;
        // Keep thin door strips — default 2 often deletes them.
        surface.minRegionArea = DefaultMinRegionArea;
        surface.overrideVoxelSize = true;
        surface.voxelSize = DefaultVoxelSize;
    }

    static string Describe(NavMeshSurface surface)
    {
        NavMeshBuildSettings settings = surface.GetBuildSettings();
        string warn = surface.useGeometry != NavMeshCollectGeometry.PhysicsColliders
            ? "  WARNING: Use Geometry is not Physics Colliders.\n"
            : "";
        return
            $"[{surface.gameObject.name}] agent={NavMesh.GetSettingsNameFromID(surface.agentTypeID)} " +
            $"radius={settings.agentRadius:0.###} height={settings.agentHeight:0.###} " +
            $"geometry={surface.useGeometry} layers={LayerMaskNames(surface.layerMask)} " +
            $"voxel={(surface.overrideVoxelSize ? surface.voxelSize.ToString("0.###") : "auto")}\n" + warn;
    }

    static string LayerMaskNames(LayerMask mask)
    {
        if (mask.value == ~0)
            return "Everything";
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 32; i++)
        {
            if ((mask.value & (1 << i)) == 0)
                continue;
            string n = LayerMask.LayerToName(i);
            if (sb.Length > 0)
                sb.Append(',');
            sb.Append(string.IsNullOrEmpty(n) ? i.ToString() : n);
        }
        return sb.Length > 0 ? sb.ToString() : "Nothing";
    }

    static bool BakeOne(NavMeshSurface surface, string bakeFolder, ref int cleared)
    {
        Undo.RecordObject(surface, "Bake NavMesh Surface");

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
