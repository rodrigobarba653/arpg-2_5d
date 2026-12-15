using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Roque.Earthborn
{
    // Vertex tracks are authored in grid space. Detached panels use the exact
    // positions, UVs and indices of their last attached frame.
    internal sealed class GridLouvers
    {
        internal sealed class Piece
        {
            internal Mesh mesh;
            internal Vector3 origin;
            internal int release;
        }

        internal readonly List<Piece> fragments = new List<Piece>();
        internal readonly List<Piece> loose = new List<Piece>();
        internal readonly Vector3[][] poses = new Vector3[7][];
        internal readonly Vector2[] uv;
        internal readonly int[][][] faces = new int[3][][];
        internal bool reversed;
        int users;
        // Cache by source assets and orientation across Unity 6 versions.
        static readonly Dictionary<(TextAsset, Mesh, bool), GridLouvers> cache =
            new Dictionary<(TextAsset, Mesh, bool), GridLouvers>();
        (TextAsset, Mesh, bool) key;

        internal static GridLouvers Acquire(TextAsset data, Mesh source, bool reverse)
        {
            var k = (data, source, reverse);
            if (!cache.TryGetValue(k,out var set))
            {
                set = new GridLouvers(data,source,reverse);
                set.key = k;
                cache.Add(k,set);
            }
            set.users++;
            return set;
        }
        internal void Release()
        {
            if (--users != 0) return;
            cache.Remove(key);
            foreach (var p in fragments) Object.Destroy(p.mesh);
            foreach (var p in loose) Object.Destroy(p.mesh);
        }

        GridLouvers(TextAsset asset, Mesh source, bool back)
        {
            reversed=back;
            var track=new List<Vector3>[7];
            for(int i=0;i<7;i++) track[i]=new List<Vector3>(22000);
            var tex=new List<Vector2>(22000);
            var idx=new List<int>[3,3];
            for(int a=0;a<3;a++) for(int b=0;b<3;b++) idx[a,b]=new List<int>();
            using(var r=new BinaryReader(new MemoryStream(asset.bytes,false)))
            {
                if(r.ReadInt32()!=73518) throw new InvalidDataException("Unsupported Roque pressing data");
                int count=r.ReadInt32();
                for(int part=0;part<count;part++)
                {
                    int drop=r.ReadInt32(), n=r.ReadInt32(), offset=tex.Count;
                    var map=new Vector2[n];
                    for(int i=0;i<n;i++)
                    {
                        map[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                        r.ReadSingle(); // reserved for finish masks
                    }
                    if(drop!=9) tex.AddRange(map);
                    Vector3[] cut=null,rest=null;
                    for(int f=0;f<(drop==9 ? 1:7);f++)
                    {
                        var points=new Vector3[n];
                        for(int i=0;i<n;i++)
                        {
                            var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                            // Keep the angled blades and pivot side in their original locations.
                            // For rear impacts reverse only displacement from rest.
                            if(back && f>0) p.z=2*rest[i].z-p.z;
                            points[i]=p;
                        }
                        if(f==0) rest=points;
                        if(drop!=9) track[f].AddRange(points);
                        if(drop==9 || f==2*drop-1) cut=points;
                    }
                    int[][] indices=new int[3][];
                    for(int m=0;m<3;m++)
                    {
                        var ids=new int[r.ReadInt32()];
                        for(int j=0;j<ids.Length;j++) ids[j]=r.ReadInt32();
                        indices[m]=ids;
                        if(drop==9) continue;
                        foreach(int id in ids)
                        {
                            idx[0,m].Add(offset+id);
                            if(drop!=2) idx[1,m].Add(offset+id);
                            if(drop==0) idx[2,m].Add(offset+id);
                        }
                    }
                    if(cut==null) continue;
                    var bounds=new Bounds(cut[0],Vector3.zero);
                    foreach(var v in cut) bounds.Encapsulate(v);
                    for(int i=0;i<n;i++) cut[i]-=bounds.center;
                    var piece=new Piece { release=drop,origin=bounds.center,mesh=new Mesh {name="Steel "+part} };
                    Initialize(piece.mesh,cut,map,indices);
                    if(drop!=9) piece.mesh.UploadMeshData(true);
                    (drop==9 ? loose:fragments).Add(piece);
                }
            }
            uv=tex.ToArray();
            for(int i=0;i<7;i++) poses[i]=track[i].ToArray();
            for(int a=0;a<3;a++)
            {
                faces[a]=new int[3][];
                for(int b=0;b<3;b++) faces[a][b]=idx[a,b].ToArray();
            }
        }
        internal static void SetFaces(Mesh mesh,int[][] triangles)
        {
            mesh.subMeshCount=3;
            for(int m=0;m<3;m++) mesh.SetTriangles(triangles[m],m,false);
        }
        internal static void Initialize(Mesh mesh,Vector3[] vertices,Vector2[] tex,int[][] triangles)
        {
            mesh.vertices=vertices;
            mesh.uv=tex;
            SetFaces(mesh,triangles);
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
        }
    }
}
