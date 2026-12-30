using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds a hologram map (floor grid + low walls) of the open scene for <see cref="ShowImageAction"/>.
/// The baked NavMesh says where the level is; the meshes under each room's "Floor" object
/// complete the parts covered by props. Props and interactables are not part of it.
/// Run it again after baking a changed level: the same assets are updated.
/// </summary>
public static class LevelMapMeshBuilder
{
    const string Folder = "Assets/Game/Art/Models/LevelMaps";
    const string MaterialPath = Folder + "/M_HologramMap.mat";

    const float Cell = 1f;
    const float GridSize = 5f;
    const float WallHeight = 4f;
    // Rooms above and below this height are outlined apart, so a floor can cross over another.
    const float FloorSplit = -6.8f;
    const int CloseCells = 2;
    const int HeightSpreadCells = 12;
    const float MaxStep = 1.5f;
    const string FloorParent = "Floor";
    const int SmallHoleCells = 90;
    const int SmallIslandCells = 200;

    [MenuItem("Tools/ARPG/Level Design/Build Level Map From NavMesh")]
    public static void Build()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        NavMeshTriangulation nav = NavMesh.CalculateTriangulation();
        if (nav.vertices.Length == 0)
        {
            Debug.LogWarning("[Level Map] The open scene has no baked NavMesh.");
            return;
        }

        List<Vector3> floors = CollectFloorTriangles();
        var output = new Output();
        AddFloor(nav, floors, float.NegativeInfinity, FloorSplit, output);
        AddFloor(nav, floors, FloorSplit, float.PositiveInfinity, output);
        Save(sceneName, output);
    }

    sealed class Output
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<Color> colors = new List<Color>();
        public readonly List<int> triangles = new List<int>();
        readonly Dictionary<Vector3, int> floorVertices = new Dictionary<Vector3, int>();

        public int Add(Vector3 position, Vector2 uv, Color color)
        {
            vertices.Add(position);
            uvs.Add(uv);
            colors.Add(color);
            return vertices.Count - 1;
        }

        public int AddFloorVertex(Vector3 position, Color color)
        {
            if (!floorVertices.TryGetValue(position, out int index))
            {
                index = Add(position, new Vector2(position.x, position.z) / GridSize, color);
                floorVertices.Add(position, index);
            }
            return index;
        }
    }

    static List<Vector3> CollectFloorTriangles()
    {
        var result = new List<Vector3>();
        foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if (filter.sharedMesh == null || !IsUnderFloor(filter.transform))
                continue;

            Vector3[] vertices = filter.sharedMesh.vertices;
            int[] triangles = filter.sharedMesh.triangles;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = filter.transform.TransformPoint(vertices[i]);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                if (Mathf.Abs(Vector3.Cross(b - a, c - a).normalized.y) < 0.7f)
                    continue;
                result.Add(a);
                result.Add(b);
                result.Add(c);
            }
        }
        return result;
    }

    static bool IsUnderFloor(Transform transform)
    {
        for (Transform t = transform.parent; t != null; t = t.parent)
            if (t.name == FloorParent)
                return true;
        return false;
    }

    static void AddFloor(NavMeshTriangulation nav, List<Vector3> floors, float minY, float maxY, Output output)
    {
        Bounds area = new Bounds(nav.vertices[0], Vector3.zero);
        foreach (Vector3 v in nav.vertices)
            area.Encapsulate(v);

        int margin = CloseCells + 3;
        Vector2 origin = new Vector2(area.min.x, area.min.z) - Vector2.one * margin * Cell;
        int width = Mathf.CeilToInt(area.size.x / Cell) + margin * 2;
        int depth = Mathf.CeilToInt(area.size.z / Cell) + margin * 2;

        var solid = new bool[width, depth];
        var heights = new float[width, depth];
        for (int i = 0; i < nav.indices.Length; i += 3)
            Rasterize(nav.vertices[nav.indices[i]], nav.vertices[nav.indices[i + 1]],
                nav.vertices[nav.indices[i + 2]], minY, maxY, origin, solid, heights, null);

        var near = (float[,])heights.Clone();
        FillHeights(near, HeightSpreadCells);
        for (int i = 0; i < floors.Count; i += 3)
            Rasterize(floors[i], floors[i + 1], floors[i + 2], minY, maxY, origin, solid, heights, near);

        solid = Grow(Grow(solid, CloseCells, true), CloseCells, false);
        FlipSmallRegions(solid, true, SmallIslandCells);
        FlipSmallRegions(solid, false, SmallHoleCells);
        FillHeights(heights, HeightSpreadCells);

        float[,] field = Blur(solid);
        for (int x = 0; x < width - 1; x++)
            for (int z = 0; z < depth - 1; z++)
                AddCell(x, z, origin, field, heights, output);
    }

    static void Rasterize(Vector3 a, Vector3 b, Vector3 c, float minY, float maxY, Vector2 origin,
        bool[,] solid, float[,] heights, float[,] near)
    {
        float middle = (a.y + b.y + c.y) / 3f;
        if (middle < minY || middle >= maxY)
            return;

        float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
        if (Mathf.Abs(area) < 1e-6f)
            return;

        int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x, c.x) - origin.x) / Cell);
        int x1 = Mathf.CeilToInt((Mathf.Max(a.x, b.x, c.x) - origin.x) / Cell);
        int z0 = Mathf.FloorToInt((Mathf.Min(a.z, b.z, c.z) - origin.y) / Cell);
        int z1 = Mathf.CeilToInt((Mathf.Max(a.z, b.z, c.z) - origin.y) / Cell);
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                float px = origin.x + x * Cell;
                float pz = origin.y + z * Cell;
                float u = ((px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z)) / area;
                float v = ((b.x - a.x) * (pz - a.z) - (px - a.x) * (b.z - a.z)) / area;
                if (u < -0.001f || v < -0.001f || u + v > 1.001f)
                    continue;

                float y = a.y + u * (b.y - a.y) + v * (c.y - a.y);
                // Decorative floors far above or below the walkable one are not part of the map.
                if (near != null && (x < 0 || z < 0 || x >= near.GetLength(0) || z >= near.GetLength(1)
                                     || near[x, z] == 0f || Mathf.Abs(near[x, z] - y) > MaxStep))
                    continue;

                // The lowest surface is the floor; the higher one is the top of a prop.
                heights[x, z] = solid[x, z] ? Mathf.Min(heights[x, z], y) : y;
                solid[x, z] = true;
            }
        }
    }

    /// <summary>Grows (or shrinks) the solid cells by a round brush.</summary>
    static bool[,] Grow(bool[,] source, int radius, bool value)
    {
        int width = source.GetLength(0), depth = source.GetLength(1);
        var result = (bool[,])source.Clone();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < depth; z++)
            {
                if (source[x, z] != value)
                    continue;
                for (int dx = -radius; dx <= radius; dx++)
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        int nx = x + dx, nz = z + dz;
                        if (dx * dx + dz * dz <= radius * radius && nx >= 0 && nz >= 0 && nx < width && nz < depth)
                            result[nx, nz] = value;
                    }
            }
        return result;
    }

    static void FlipSmallRegions(bool[,] solid, bool value, int maxCells)
    {
        int width = solid.GetLength(0), depth = solid.GetLength(1);
        var seen = new bool[width, depth];
        var region = new List<Vector2Int>();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < depth; z++)
            {
                if (seen[x, z] || solid[x, z] != value)
                    continue;

                region.Clear();
                region.Add(new Vector2Int(x, z));
                seen[x, z] = true;
                for (int i = 0; i < region.Count; i++)
                    for (int side = 0; side < 4; side++)
                    {
                        int nx = region[i].x + (side == 0 ? 1 : side == 1 ? -1 : 0);
                        int nz = region[i].y + (side == 2 ? 1 : side == 3 ? -1 : 0);
                        if (nx < 0 || nz < 0 || nx >= width || nz >= depth || seen[nx, nz] || solid[nx, nz] != value)
                            continue;
                        seen[nx, nz] = true;
                        region.Add(new Vector2Int(nx, nz));
                    }

                if (region.Count > maxCells)
                    continue;
                foreach (Vector2Int cell in region)
                    solid[cell.x, cell.y] = !value;
            }
    }

    /// <summary>Gives every cell without a height the one of its nearest neighbours, outwards.</summary>
    static void FillHeights(float[,] heights, int cells)
    {
        int width = heights.GetLength(0), depth = heights.GetLength(1);
        for (int pass = 0; pass < cells; pass++)
        {
            var source = (float[,])heights.Clone();
            for (int x = 1; x < width - 1; x++)
                for (int z = 1; z < depth - 1; z++)
                {
                    if (source[x, z] != 0f)
                        continue;
                    float sum = 0f;
                    int count = 0;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            if (source[x + dx, z + dz] != 0f)
                            {
                                sum += source[x + dx, z + dz];
                                count++;
                            }
                    if (count > 0)
                        heights[x, z] = sum / count;
                }
        }
    }

    static float[,] Blur(bool[,] solid)
    {
        int width = solid.GetLength(0), depth = solid.GetLength(1);
        var field = new float[width, depth];
        for (int x = 1; x < width - 1; x++)
            for (int z = 1; z < depth - 1; z++)
            {
                float sum = 0f;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        if (solid[x + dx, z + dz])
                            sum += (dx == 0 ? 2f : 1f) * (dz == 0 ? 2f : 1f);
                field[x, z] = sum / 16f;
            }
        return field;
    }

    /// <summary>One marching squares cell: the floor inside the outline and the wall on it.</summary>
    static void AddCell(int x, int z, Vector2 origin, float[,] field, float[,] heights, Output output)
    {
        const float Edge = 0.5f;
        var polygon = new List<Vector3>(6);
        var onOutline = new List<bool>(6);
        for (int i = 0; i < 4; i++)
        {
            Vector2Int from = Corner(x, z, i);
            Vector2Int to = Corner(x, z, (i + 1) % 4);
            float a = field[from.x, from.y], b = field[to.x, to.y];
            Vector3 p = Point(from, origin, heights), q = Point(to, origin, heights);
            if (a >= Edge)
            {
                polygon.Add(p);
                onOutline.Add(false);
            }
            if (a >= Edge != b >= Edge)
            {
                polygon.Add(Vector3.Lerp(p, q, (Edge - a) / (b - a)));
                onOutline.Add(true);
            }
        }
        if (polygon.Count < 3)
            return;

        var floor = new Color(0.32f, 0.32f, 0.32f, 0.07f);
        int first = output.AddFloorVertex(polygon[0], floor);
        for (int i = 1; i < polygon.Count - 1; i++)
        {
            output.triangles.Add(first);
            output.triangles.Add(output.AddFloorVertex(polygon[i], floor));
            output.triangles.Add(output.AddFloorVertex(polygon[i + 1], floor));
        }

        for (int i = 0; i < polygon.Count; i++)
        {
            int next = (i + 1) % polygon.Count;
            if (onOutline[i] && onOutline[next])
                AddWall(polygon[i], polygon[next], output);
        }
    }

    static void AddWall(Vector3 a, Vector3 b, Output output)
    {
        // V is 0 at the bottom and 1 at the top, so both ends get a line. U never reaches one.
        var bottom = new Color(1f, 1f, 1f, 0.16f);
        var top = new Color(0.55f, 0.55f, 0.55f, 0.02f);
        int first = output.Add(a, new Vector2(0.5f, 0f), bottom);
        output.Add(b, new Vector2(0.5f, 0f), bottom);
        output.Add(b + Vector3.up * WallHeight, new Vector2(0.5f, 1f), top);
        output.Add(a + Vector3.up * WallHeight, new Vector2(0.5f, 1f), top);
        output.triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
    }

    static Vector2Int Corner(int x, int z, int i) =>
        new Vector2Int(x + (i == 1 || i == 2 ? 1 : 0), z + (i >= 2 ? 1 : 0));

    static Vector3 Point(Vector2Int cell, Vector2 origin, float[,] heights) =>
        new Vector3(origin.x + cell.x * Cell, heights[cell.x, cell.y], origin.y + cell.y * Cell);

    static void Save(string sceneName, Output output)
    {
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Game/Art/Models", "LevelMaps");

        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Game/HologramGrid"));
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        string meshPath = $"{Folder}/{sceneName}_Map.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        bool isNew = mesh == null;
        if (isNew)
            mesh = new Mesh();
        mesh.Clear();
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(output.vertices);
        mesh.SetUVs(0, output.uvs);
        mesh.SetColors(output.colors);
        mesh.SetTriangles(output.triangles, 0);
        mesh.RecalculateBounds();
        MeshUtility.Optimize(mesh);
        if (isNew)
            AssetDatabase.CreateAsset(mesh, meshPath);
        EditorUtility.SetDirty(mesh);

        string prefabPath = $"{Folder}/{sceneName}_Map.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
        {
            var root = new GameObject($"{sceneName}_Map", typeof(MeshFilter), typeof(MeshRenderer));
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[Level Map] {prefabPath}: {mesh.vertexCount} vertices, size {mesh.bounds.size}.");
    }
}
