using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Reduces the polygon cost of the selected props without touching imported models: gives heavy
/// props that have no LODGroup a generated mesh with Unity Mesh LODs, picked per frame by screen
/// error. The meshes are large files, so use it only where the profiler shows a gain.
/// Meshes whose triangles are smaller than a pixel at gameplay distance also get a lighter base
/// level. Colliders keep the original mesh.
/// </summary>
public static class LevelMeshLodBuilder
{
    const string MenuRoot = "Tools/ARPG/LOD/";
    const string GeneratedRoot = "Assets/Game/Generated/MeshLODs/";
    const string LevelFolder = GeneratedRoot + "Levels";

    const int MinTriangles = 20000;      // a single copy this heavy
    const int MinTotalTriangles = 90000; // or all the selected copies together

    // Closest gameplay view of a prop: 1080 px tall, 41 degree lens, 8 m away.
    const float PixelsPerMeter = 1080f / (2f * 8f * 0.3767f);
    const float MaxTrianglePixels = 2.5f;

    // The simplifier drops whole faces of models made of loose parts. A level is only used while it
    // keeps the surface of the original, measured separately for each side the faces point to.
    const float MinSurfaceKept = 0.97f;

    [MenuItem(MenuRoot + "Add Mesh LODs To Selected Props")]
    public static void AddMeshLodsMenu() => Debug.Log(AddMeshLods(
        Selection.gameObjects.SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true)).Distinct()));

    public static string AddMeshLods(IEnumerable<MeshFilter> filters)
    {
        var users = new Dictionary<Mesh, List<MeshFilter>>();
        foreach (MeshFilter filter in filters)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || mesh.lodCount > 1 || filter.GetComponent<MeshRenderer>() == null ||
                filter.GetComponentInParent<LODGroup>(true) != null || !AssetDatabase.Contains(mesh) ||
                GameObjectUtility.AreStaticEditorFlagsSet(filter.gameObject, StaticEditorFlags.BatchingStatic))
                continue;
            if (!users.TryGetValue(mesh, out List<MeshFilter> list))
                users[mesh] = list = new List<MeshFilter>();
            list.Add(filter);
        }

        string folder = $"{LevelFolder}/{SceneManager.GetActiveScene().name}";
        int built = 0, assigned = 0;
        long before = 0, after = 0;
        foreach (KeyValuePair<Mesh, List<MeshFilter>> pair in users.OrderByDescending(p => (long)Triangles(p.Key) * p.Value.Count))
        {
            int triangles = Triangles(pair.Key);
            if (triangles < MinTriangles && (long)triangles * pair.Value.Count < MinTotalTriangles)
                continue;

            Mesh source = WithMeshLods(pair.Key);
            if (source.lodCount < 2)
                continue;

            int baseLevel = pair.Value.Min(f => InvisibleLevels(source, f.transform));
            Mesh result = baseLevel == 0 ? source : WithMeshLods(Compact(source, baseLevel));
            result.name = pair.Key.name;

            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(pair.Key, out string guid, out long id);
            EnsureFolder(folder);
            result = SaveMesh(result, $"{folder}/{Safe(pair.Key.name)}_{guid.Substring(0, 8)}_{(ulong)id:x}.asset");

            foreach (MeshFilter filter in pair.Value)
            {
                filter.sharedMesh = result;
                PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                assigned++;
            }
            built++;
            before += (long)triangles * pair.Value.Count;
            after += (long)result.GetLod(0, 0).indexCount / 3 * pair.Value.Count;
        }

        AssetDatabase.SaveAssets();
        if (assigned > 0)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        return $"[LevelMeshLodBuilder] {built} meshes, {assigned} props; closest level {before} -> {after} triangles";
    }

    /// <summary>Levels that can be dropped because the triangles left are still about a pixel wide.</summary>
    static int InvisibleLevels(Mesh mesh, Transform t)
    {
        Vector3[] vertices = mesh.vertices;
        int[] indices = mesh.triangles;
        double area = 0;
        for (int i = 0; i < indices.Length; i += 3)
        {
            Vector3 a = t.TransformPoint(vertices[indices[i]]);
            area += Vector3.Cross(t.TransformPoint(vertices[indices[i + 1]]) - a,
                t.TransformPoint(vertices[indices[i + 2]]) - a).magnitude * 0.5;
        }

        double pixels = area * PixelsPerMeter * PixelsPerMeter;
        int level = 0;
        while (level + 1 < Mathf.Min(mesh.lodCount, 4) && pixels / LevelTriangles(mesh, level + 1) <= MaxTrianglePixels)
            level++;
        return level;
    }

    // ---- Mesh helpers ----------------------------------------------------------------------

    /// <summary>A copy with every Mesh LOD level that keeps the shape. LOD 0 is the source as is.</summary>
    static Mesh WithMeshLods(Mesh source)
    {
        Mesh copy = UnityEngine.Object.Instantiate(source);
        MeshLodUtility.GenerateMeshLods(copy, -1);

        int usable = 1;
        float[] original = SurfaceBySide(copy, 0);
        while (usable < copy.lodCount && KeepsSurface(original, SurfaceBySide(copy, usable)))
            usable++;
        if (usable == copy.lodCount)
            return copy;
        if (usable > 1)
        {
            TrimLevels(copy, usable);
            return copy;
        }

        UnityEngine.Object.DestroyImmediate(copy);
        return UnityEngine.Object.Instantiate(source);
    }

    static void TrimLevels(Mesh mesh, int count)
    {
        var ranges = new List<MeshLodRange[]>();
        for (int s = 0; s < mesh.subMeshCount; s++)
            ranges.Add(mesh.GetLods(s).Take(count).ToArray());
        Mesh.LodSelectionCurve curve = mesh.lodSelectionCurve;
        mesh.lodCount = count;
        for (int s = 0; s < ranges.Count; s++)
            mesh.SetLods(ranges[s], s);
        mesh.lodSelectionCurve = curve;
    }

    static bool KeepsSurface(float[] original, float[] level)
    {
        float total = original.Sum();
        for (int side = 0; side < original.Length; side++)
            if (level[side] < original[side] * MinSurfaceKept - total * 0.002f)
                return false;
        return level.Sum() >= total * MinSurfaceKept;
    }

    /// <summary>Area facing each of the six main directions, in mesh space.</summary>
    static float[] SurfaceBySide(Mesh mesh, int level)
    {
        var area = new float[6];
        Vector3[] v = mesh.vertices;
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            int[] t = LevelIndices(mesh, s, level);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]) * 0.5f;
                for (int axis = 0; axis < 3; axis++)
                    area[n[axis] >= 0f ? axis : axis + 3] += Mathf.Abs(n[axis]);
            }
        }
        return area;
    }

    static int[] LevelIndices(Mesh mesh, int subMesh, int level)
    {
        SubMeshDescriptor sub = mesh.GetSubMesh(subMesh);
        MeshLodRange range = mesh.GetLod(subMesh, level);
        var indices = new int[range.indexCount];
        using (Mesh.MeshDataArray array = MeshUtility.AcquireReadOnlyMeshData(mesh))
        {
            Mesh.MeshData data = array[0];
            int start = sub.indexStart + (int)range.indexStart;
            if (data.indexFormat == IndexFormat.UInt16)
            {
                NativeArray<ushort> all = data.GetIndexData<ushort>();
                for (int i = 0; i < indices.Length; i++) indices[i] = sub.baseVertex + all[start + i];
            }
            else
            {
                NativeArray<uint> all = data.GetIndexData<uint>();
                for (int i = 0; i < indices.Length; i++) indices[i] = sub.baseVertex + (int)all[start + i];
            }
        }
        return indices;
    }

    /// <summary>A standalone mesh with one Mesh LOD level and only the vertices that level uses.</summary>
    static Mesh Compact(Mesh source, int level)
    {
        level = Mathf.Min(level, source.lodCount - 1);
        var result = new Mesh { name = source.name };
        using (Mesh.MeshDataArray array = MeshUtility.AcquireReadOnlyMeshData(source))
        {
            Mesh.MeshData data = array[0];
            var remap = new int[data.vertexCount];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;

            var kept = new List<int>();
            var indices = new List<int>();
            var subMeshes = new List<SubMeshDescriptor>();
            for (int s = 0; s < source.subMeshCount; s++)
            {
                SubMeshDescriptor sub = source.GetSubMesh(s);
                int start = indices.Count;
                foreach (int v in LevelIndices(source, s, level))
                {
                    if (remap[v] < 0)
                    {
                        remap[v] = kept.Count;
                        kept.Add(v);
                    }
                    indices.Add(remap[v]);
                }
                subMeshes.Add(new SubMeshDescriptor(start, indices.Count - start, sub.topology));
            }

            result.SetVertexBufferParams(kept.Count, source.GetVertexAttributes());
            for (int stream = 0; stream < source.vertexBufferCount; stream++)
            {
                int stride = source.GetVertexBufferStride(stream);
                NativeArray<byte> from = data.GetVertexData<byte>(stream);
                var to = new NativeArray<byte>(kept.Count * stride, Allocator.Temp);
                for (int i = 0; i < kept.Count; i++)
                    NativeArray<byte>.Copy(from, kept[i] * stride, to, i * stride, stride);
                result.SetVertexBufferData(to, 0, 0, to.Length, stream);
                to.Dispose();
            }

            result.indexFormat = kept.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            result.subMeshCount = subMeshes.Count;
            for (int s = 0; s < subMeshes.Count; s++)
                result.SetIndices(indices.GetRange(subMeshes[s].indexStart, subMeshes[s].indexCount)
                    .ToArray(), subMeshes[s].topology, s, false);
        }
        result.RecalculateBounds();
        return result;
    }

    /// <summary>Rewrites the asset if it exists, so its GUID and the references to it survive.</summary>
    static Mesh SaveMesh(Mesh mesh, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        Rewrite(existing, mesh);
        return existing;
    }

    static void Rewrite(Mesh asset, Mesh content)
    {
        content.name = asset.name;
        EditorUtility.CopySerialized(content, asset);
        EditorUtility.SetDirty(asset);
        UnityEngine.Object.DestroyImmediate(content);

        // CopySerialized leaves the old buffers on the GPU, which draws the mesh with missing faces.
        AssetDatabase.SaveAssetIfDirty(asset);
        AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(asset), ImportAssetOptions.ForceUpdate);
    }

    static int LevelTriangles(Mesh mesh, int level)
    {
        long count = 0;
        for (int s = 0; s < mesh.subMeshCount; s++)
            count += mesh.GetLod(s, level).indexCount;
        return (int)(count / 3);
    }

    static int Triangles(Mesh mesh)
    {
        long count = 0;
        for (int s = 0; s < mesh.subMeshCount; s++)
            if (mesh.GetTopology(s) == MeshTopology.Triangles)
                count += mesh.GetIndexCount(s);
        return (int)(count / 3);
    }

    static string Safe(string name) =>
        new string(name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
