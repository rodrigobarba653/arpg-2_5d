using System.Collections.Generic;
using Unity.Cinemachine;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Prepares and bakes occlusion culling for the open level, so renderers hidden behind floors and
/// walls are not drawn. It only edits the two occlusion static flags; nothing is moved or removed.
///
/// Run it again after moving, adding or deleting scenery: the baked data describes the old layout.
/// Not eligible:
///  - Anything that can move, animate or be driven by a script or event: no flags at all.
///  - Transparent / alpha clipped renderers and the ones CameraObstructionFade fades: never occluders.
///  - Anything the camera can pass through: never an occluder. The camera sees out of a mesh from
///    the inside (back faces are culled) but the bake treats that mesh as solid.
/// </summary>
public static class LevelOcclusionBaker
{
    const string MenuRoot = "Tools/ARPG/Occlusion/";

    const float SmallestOccluder = 2.5f;
    const float SmallestHole = 0.15f;
    const float BackfaceThreshold = 100f;

    const float CellSize = 0.5f;
    const int HorizontalMargin = 1;
    const int MarginBelow = 1;
    const int MarginAbove = 5; // 2.5 m: jumps, ladders and props the player can stand on
    const float EventCameraRadius = 25f; // an event offset only applies around its trigger

    const StaticEditorFlags Occluder = StaticEditorFlags.OccluderStatic;
    const StaticEditorFlags Occludee = StaticEditorFlags.OccludeeStatic;

    /// <summary>Scripts that never move or toggle the renderers under them at runtime.</summary>
    static readonly HashSet<string> InertScripts = new HashSet<string>
    {
        "NavMeshModifier", "NavMeshSurface", "LODBackupComponent", "LODGeneratorHelper",
        "ProBuilderMesh", "ProBuilderShape", "UniversalAdditionalLightData",
    };

    [MenuItem(MenuRoot + "Prepare And Bake Open Level")]
    public static void PrepareAndBake()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[LevelOcclusionBaker] Exit Play Mode first.");
            return;
        }

        Debug.Log(ApplyFlags());
        StaticOcclusionCulling.smallestOccluder = SmallestOccluder;
        StaticOcclusionCulling.smallestHole = SmallestHole;
        StaticOcclusionCulling.backfaceThreshold = BackfaceThreshold;
        StaticOcclusionCulling.GenerateInBackground();
    }

    /// <summary>Sets the occlusion flags of every renderer in the open scene. Returns a summary.</summary>
    public static string ApplyFlags()
    {
        HashSet<Transform> driven = CollectScriptReferences();
        HashSet<Vector3Int> cameraCells = CollectCameraCells();
        int fadeMask = CollectFadeMask();
        var geometry = new Dictionary<Mesh, MeshGeometry>();

        int occluders = 0, occludees = 0, dynamic = 0, seeThrough = 0, cameraPath = 0, changed = 0;
        var wanted = new Dictionary<GameObject, StaticEditorFlags>();

        foreach (Renderer r in FindAll<Renderer>())
        {
            StaticEditorFlags flags = 0;
            if (!(r is MeshRenderer) || CanMove(r.transform, driven))
            {
                dynamic++;
            }
            else
            {
                flags |= Occludee;
                occludees++;
                if (IsSeeThrough(r) || IsInLayers(r.transform, fadeMask))
                    seeThrough++;
                else if (CameraEnters(r, cameraCells, geometry))
                    cameraPath++;
                else
                {
                    flags |= Occluder;
                    occluders++;
                }
            }

            wanted[r.gameObject] = wanted.TryGetValue(r.gameObject, out var other) ? other & flags : flags;
        }

        foreach (var pair in wanted)
        {
            StaticEditorFlags current = GameObjectUtility.GetStaticEditorFlags(pair.Key);
            StaticEditorFlags next = (current & ~(Occluder | Occludee)) | pair.Value;
            if ((current & (Occluder | Occludee)) == pair.Value)
                continue;
            GameObjectUtility.SetStaticEditorFlags(pair.Key, next);
            changed++;
        }

        if (changed > 0)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        return $"[LevelOcclusionBaker] occludees={occludees} occluders={occluders} " +
               $"not occluders: seeThrough={seeThrough} cameraPath={cameraPath}; dynamic={dynamic}; changed={changed}";
    }

    static T[] FindAll<T>() where T : Object =>
        Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);

    /// <summary>Scene objects any gameplay script points at: events and doors move or toggle them.</summary>
    static HashSet<Transform> CollectScriptReferences()
    {
        var found = new HashSet<Transform>();
        foreach (MonoBehaviour script in FindAll<MonoBehaviour>())
        {
            if (script == null || InertScripts.Contains(script.GetType().Name))
                continue;

            SerializedProperty it = new SerializedObject(script).GetIterator();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.name == "m_GameObject")
                    continue;

                Transform t = null;
                if (it.objectReferenceValue is GameObject go) t = go.transform;
                else if (it.objectReferenceValue is Component c) t = c.transform;
                if (t != null && t.gameObject.scene.IsValid())
                    found.Add(t);
            }
        }
        return found;
    }

    static bool CanMove(Transform t, HashSet<Transform> driven)
    {
        for (; t != null; t = t.parent)
        {
            // The scenery root is only referenced as a container, never moved.
            if (driven.Contains(t) && t.parent != null)
                return true;

            foreach (Component c in t.GetComponents<Component>())
            {
                if (c is Animator || c is Animation || c is Rigidbody)
                    return true;
                if (c is MonoBehaviour && !InertScripts.Contains(c.GetType().Name))
                    return true;
            }
        }
        return false;
    }

    static bool IsSeeThrough(Renderer r)
    {
        if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
            return true;
        foreach (Material m in r.sharedMaterials)
            if (m == null || m.renderQueue >= (int)RenderQueue.AlphaTest)
                return true;
        return false;
    }

    static int CollectFadeMask()
    {
        int mask = 0;
        foreach (CameraObstructionFade fade in FindAll<CameraObstructionFade>())
            mask |= fade.obstructionMask.value;
        return mask;
    }

    static bool IsInLayers(Transform t, int mask)
    {
        for (; t != null; t = t.parent)
            if ((mask >> t.gameObject.layer & 1) == 1)
                return true;
        return false;
    }

    // ---- Camera volume -------------------------------------------------------------------

    /// <summary>Grid cells the camera can occupy: the walkable area plus every follow offset in use.</summary>
    static HashSet<Vector3Int> CollectCameraCells()
    {
        NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
        var walkable = new List<Vector3>();
        float step = CellSize * 0.7f;
        for (int i = 0; i < mesh.indices.Length; i += 3)
            Sample(mesh.vertices[mesh.indices[i]], mesh.vertices[mesh.indices[i + 1]],
                mesh.vertices[mesh.indices[i + 2]], step, walkable);

        var path = new HashSet<Vector3Int>();
        foreach (CinemachineFollow follow in FindAll<CinemachineFollow>())
            foreach (Vector3 p in walkable)
                path.Add(ToCell(p + follow.FollowOffset));

        foreach (EventRunner runner in FindAll<EventRunner>())
        {
            Vector3 center = runner.transform.position;
            foreach (Vector3 offset in CollectFollowOffsets(runner))
                foreach (Vector3 p in walkable)
                    if ((p - center).sqrMagnitude < EventCameraRadius * EventCameraRadius)
                        path.Add(ToCell(p + offset));
        }

        foreach (CameraShotMarker marker in FindAll<CameraShotMarker>())
            path.Add(ToCell(marker.transform.position));

        var cells = new HashSet<Vector3Int>();
        foreach (Vector3Int cell in path)
            for (int x = -HorizontalMargin; x <= HorizontalMargin; x++)
            for (int z = -HorizontalMargin; z <= HorizontalMargin; z++)
            for (int y = -MarginBelow; y <= MarginAbove; y++)
                cells.Add(cell + new Vector3Int(x, y, z));
        return cells;
    }

    static List<Vector3> CollectFollowOffsets(EventRunner runner)
    {
        var offsets = new List<Vector3>();
        SerializedProperty it = new SerializedObject(runner).GetIterator();
        while (it.Next(true))
            if (it.propertyType == SerializedPropertyType.Vector3 && it.name == "followOffset" &&
                it.vector3Value != Vector3.zero && !offsets.Contains(it.vector3Value))
                offsets.Add(it.vector3Value);
        return offsets;
    }

    static void Sample(Vector3 a, Vector3 b, Vector3 c, float step, List<Vector3> points)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / step));
        int k = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, c) / step));
        for (int i = 0; i <= n; i++)
        for (int j = 0; j <= k; j++)
        {
            float u = (float)i / n, v = (float)j / k;
            if (u + v <= 1.0001f)
                points.Add(a + (b - a) * u + (c - a) * v);
        }
    }

    static Vector3Int ToCell(Vector3 p) => Vector3Int.FloorToInt(p / CellSize);

    // ---- Mesh against camera volume --------------------------------------------------------

    sealed class MeshGeometry
    {
        public Vector3[] vertices;
        public int[] triangles;
    }

    /// <summary>True if the camera can cross the surface of the mesh or end up inside its volume.</summary>
    static bool CameraEnters(Renderer r, HashSet<Vector3Int> cells, Dictionary<Mesh, MeshGeometry> cache)
    {
        List<Vector3Int> inBounds = CellsInBounds(r.bounds, cells);
        if (inBounds.Count == 0)
            return false;

        MeshFilter filter = r.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null)
            return true;

        MeshGeometry g = Read(filter.sharedMesh, cache);
        Matrix4x4 toWorld = r.transform.localToWorldMatrix;
        var world = new Vector3[g.vertices.Length];
        for (int i = 0; i < world.Length; i++)
            world[i] = toWorld.MultiplyPoint3x4(g.vertices[i]);

        var points = new List<Vector3>();
        var columns = new Dictionary<Vector2Int, List<Vector2>>(); // x = height, y = +1 / -1 facing
        for (int i = 0; i < g.triangles.Length; i += 3)
        {
            Vector3 a = world[g.triangles[i]], b = world[g.triangles[i + 1]], c = world[g.triangles[i + 2]];
            points.Clear();
            Sample(a, b, c, CellSize * 0.5f, points);
            foreach (Vector3 p in points)
                if (cells.Contains(ToCell(p)))
                    return true;
            AddCrossings(a, b, c, columns);
        }

        foreach (Vector3Int cell in inBounds)
        {
            if (!columns.TryGetValue(new Vector2Int(cell.x, cell.z), out List<Vector2> crossings))
                continue;
            float height = (cell.y + 0.5f) * CellSize, winding = 0f;
            foreach (Vector2 crossing in crossings)
                if (crossing.x > height)
                    winding += crossing.y;
            if (winding != 0f)
                return true;
        }
        return false;
    }

    static List<Vector3Int> CellsInBounds(Bounds bounds, HashSet<Vector3Int> cells)
    {
        var found = new List<Vector3Int>();
        Vector3Int min = ToCell(bounds.min), max = ToCell(bounds.max);
        for (int x = min.x; x <= max.x; x++)
        for (int y = min.y; y <= max.y; y++)
        for (int z = min.z; z <= max.z; z++)
        {
            var cell = new Vector3Int(x, y, z);
            if (cells.Contains(cell))
                found.Add(cell);
        }
        return found;
    }

    /// <summary>Records where the vertical line through each cell column crosses the triangle.</summary>
    static void AddCrossings(Vector3 a, Vector3 b, Vector3 c, Dictionary<Vector2Int, List<Vector2>> columns)
    {
        float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
        if (Mathf.Abs(area) < 1e-8f)
            return;

        int minX = Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x) / CellSize);
        int maxX = Mathf.FloorToInt(Mathf.Max(a.x, b.x, c.x) / CellSize);
        int minZ = Mathf.FloorToInt(Mathf.Min(a.z, b.z, c.z) / CellSize);
        int maxZ = Mathf.FloorToInt(Mathf.Max(a.z, b.z, c.z) / CellSize);
        for (int x = minX; x <= maxX; x++)
        for (int z = minZ; z <= maxZ; z++)
        {
            float px = (x + 0.5f) * CellSize, pz = (z + 0.5f) * CellSize;
            float u = ((px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z)) / area;
            float v = ((b.x - a.x) * (pz - a.z) - (px - a.x) * (b.z - a.z)) / area;
            if (u < 0f || v < 0f || u + v >= 1f)
                continue;

            var key = new Vector2Int(x, z);
            if (!columns.TryGetValue(key, out List<Vector2> list))
                columns[key] = list = new List<Vector2>();
            list.Add(new Vector2(a.y + (b.y - a.y) * u + (c.y - a.y) * v, Mathf.Sign(area)));
        }
    }

    static MeshGeometry Read(Mesh mesh, Dictionary<Mesh, MeshGeometry> cache)
    {
        if (cache.TryGetValue(mesh, out MeshGeometry geometry))
            return geometry;

        // Also works for meshes imported without Read/Write.
        using (Mesh.MeshDataArray array = MeshUtility.AcquireReadOnlyMeshData(mesh))
        {
            Mesh.MeshData data = array[0];
            var triangles = new List<int>();
            using (var vertices = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp))
            {
                data.GetVertices(vertices);
                for (int s = 0; s < data.subMeshCount; s++)
                {
                    SubMeshDescriptor sub = data.GetSubMesh(s);
                    if (sub.topology != MeshTopology.Triangles)
                        continue;
                    using (var indices = new NativeArray<int>(sub.indexCount, Allocator.Temp))
                    {
                        data.GetIndices(indices, s);
                        triangles.AddRange(indices.ToArray());
                    }
                }
                geometry = new MeshGeometry { vertices = vertices.ToArray(), triangles = triangles.ToArray() };
            }
        }
        cache[mesh] = geometry;
        return geometry;
    }
}
