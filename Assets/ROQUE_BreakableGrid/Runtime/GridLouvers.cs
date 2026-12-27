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
        /// <summary>Position of each vertex on the undamaged face. Keeps the crack attached to the metal.</summary>
        internal readonly Vector2[] surface;
        internal readonly int[][][] faces = new int[3][][];
        // The source only has vanes on the front of this plate. The rear is a mirrored copy.
        const float PlateZ=-.083f;
        // The vent starts already dented: a fraction of the first hit.
        const float InitialDent=.3f;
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
            for(int i=0;i<7;i++) track[i]=new List<Vector3>(44000);
            var tex=new List<Vector2>(44000);
            var idx=new List<int>[3,3];
            for(int a=0;a<3;a++) for(int b=0;b<3;b++) idx[a,b]=new List<int>();
            using(var r=new BinaryReader(new MemoryStream(asset.bytes,false)))
            {
                if(r.ReadInt32()!=73518) throw new InvalidDataException("Unsupported Roque pressing data");
                int count=r.ReadInt32();
                for(int part=0;part<count;part++)
                {
                    int drop=r.ReadInt32(), n=r.ReadInt32();
                    var map=new Vector2[n];
                    for(int i=0;i<n;i++)
                    {
                        map[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                        r.ReadSingle(); // reserved for finish masks
                    }
                    var frames=new Vector3[drop==9 ? 1:7][];
                    for(int f=0;f<frames.Length;f++)
                    {
                        var points=new Vector3[n];
                        for(int i=0;i<n;i++)
                        {
                            var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                            // Keep the angled blades and pivot side in their original locations.
                            // For rear impacts reverse only displacement from rest.
                            if(back && f>0) p.z=2*frames[0][i].z-p.z;
                            points[i]=p;
                        }
                        frames[f]=points;
                    }
                    int[][] indices=new int[3][];
                    for(int m=0;m<3;m++)
                    {
                        indices[m]=new int[r.ReadInt32()];
                        for(int j=0;j<indices[m].Length;j++) indices[m][j]=r.ReadInt32();
                    }
                    Add("Steel "+part);
                    if(drop==9 || IsPlate(frames[0])) continue;
                    Mirror(frames,indices);
                    Add("Steel "+part+" rear");

                    void Add(string label)
                    {
                        int offset=tex.Count;
                        if(drop!=9)
                        {
                            tex.AddRange(map);
                            for(int f=0;f<7;f++) track[f].AddRange(frames[f]);
                            for(int m=0;m<3;m++) foreach(int id in indices[m])
                            {
                                idx[0,m].Add(offset+id);
                                if(drop!=2) idx[1,m].Add(offset+id);
                                if(drop==0) idx[2,m].Add(offset+id);
                            }
                        }
                        if(drop==0) return;
                        var cut=(Vector3[])frames[drop==9 ? 0:2*drop-1].Clone();
                        var bounds=new Bounds(cut[0],Vector3.zero);
                        foreach(var v in cut) bounds.Encapsulate(v);
                        for(int i=0;i<n;i++) cut[i]-=bounds.center;
                        var piece=new Piece { release=drop,origin=bounds.center,mesh=new Mesh {name=label} };
                        Initialize(piece.mesh,cut,map,indices);
                        if(drop!=9) piece.mesh.UploadMeshData(true);
                        (drop==9 ? loose:fragments).Add(piece);
                    }
                }
            }
            uv=tex.ToArray();
            for(int i=0;i<7;i++) poses[i]=track[i].ToArray();
            surface=new Vector2[uv.Length];
            for(int i=0;i<uv.Length;i++)
            {
                surface[i]=poses[0][i];
                poses[0][i]=Vector3.Lerp(poses[0][i],poses[1][i],InitialDent);
            }
            for(int a=0;a<3;a++)
            {
                faces[a]=new int[3][];
                for(int b=0;b<3;b++) faces[a][b]=idx[a,b].ToArray();
            }
        }
        // The flat plate in the middle of the vent.
        static bool IsPlate(Vector3[] rest)
        {
            foreach(var v in rest) if(v.z<PlateZ-.02f || v.z>PlateZ+.02f) return false;
            return true;
        }
        // Reflects the rest shape to the other side of the plate and keeps the movement of every vertex,
        // so both sides bend the same way when the vent is hit.
        static void Mirror(Vector3[][] frames,int[][] indices)
        {
            for(int i=0;i<frames[0].Length;i++)
            {
                float shift=2*(PlateZ-frames[0][i].z);
                foreach(var f in frames) f[i].z+=shift;
            }
            foreach(var ids in indices) Array.Reverse(ids);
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
