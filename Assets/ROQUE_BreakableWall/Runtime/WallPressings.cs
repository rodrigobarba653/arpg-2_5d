using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Roque.Earthborn
{
    // Vertex tracks are authored in wall space. Detached panels use the exact
    // positions, UVs and indices of their last attached frame.
    internal sealed class WallPressings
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
        static readonly Dictionary<(TextAsset, Mesh, bool), WallPressings> cache =
            new Dictionary<(TextAsset, Mesh, bool), WallPressings>();
        (TextAsset, Mesh, bool) key;

        internal static WallPressings Acquire(TextAsset data, Mesh cube, bool reverse)
        {
            var k = (data, cube, reverse);
            if (!cache.TryGetValue(k,out var set))
            {
                set = new WallPressings(data,cube,reverse);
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

        internal struct Face
        {
            public Vector2 origin, x, y;
            public Vector2 Map(float u,float v) => origin + x*u + y*v;
        }
        // Read the actual cube's local +Y and -Y UV bases before rotating it upright.
        internal static Face Basis(Mesh cube,bool top)
        {
            Face basis = new Face { x=Vector2.right, y=top ? Vector2.up:Vector2.down,
                                   origin=top ? Vector2.zero:Vector2.up };
            if (!cube || !cube.isReadable) return basis;
            var pos=cube.vertices;
            var normals=cube.normals;
            var tex=cube.uv;
            var c=new Vector2[4];
            int mask=0;
            for(int i=0;i<pos.Length && i<normals.Length && i<tex.Length;i++)
            {
                if(normals[i].y*(top ? 1:-1)<.99f) continue;
                int id=(pos[i].x>0 ? 1:0)+(pos[i].z>0 ? 2:0);
                c[id]=tex[i]; mask|=1<<id;
            }
            if(mask==15) basis=new Face { origin=c[0],x=c[1]-c[0],y=c[2]-c[0] };
            return basis;
        }
        WallPressings(TextAsset asset, Mesh cube, bool back)
        {
            reversed=back;
            var front=Basis(cube,true);
            var rear=Basis(cube,false);
            var track=new List<Vector3>[7];
            for(int i=0;i<7;i++) track[i]=new List<Vector3>(38000);
            var tex=new List<Vector2>(38000);
            var idx=new List<int>[3,3];
            for(int a=0;a<3;a++) for(int b=0;b<3;b++) idx[a,b]=new List<int>();
            using(var r=new BinaryReader(new MemoryStream(asset.bytes,false)))
            {
                if(r.ReadInt32()!=73517) throw new InvalidDataException("Unsupported Roque pressing data");
                int count=r.ReadInt32();
                for(int part=0;part<count;part++)
                {
                    int drop=r.ReadInt32(), n=r.ReadInt32(), offset=tex.Count;
                    var map=new Vector2[n];
                    for(int i=0;i<n;i++)
                    {
                        float u=r.ReadSingle(),v=r.ReadSingle(),s=r.ReadSingle()*(back ? -1:1);
                        map[i]=s==0 ? new Vector2(u,v):(s<0 ? front:rear).Map(u,v);
                    }
                    if(drop!=9) tex.AddRange(map);
                    Vector3[] cut=null;
                    for(int f=0;f<(drop==9 ? 1:7);f++)
                    {
                        var points=new Vector3[n];
                        for(int i=0;i<n;i++) points[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()*(back ? -1:1));
                        if(drop!=9) track[f].AddRange(points);
                        if(drop==9 || f==2*drop-1) cut=points;
                    }
                    int[][] indices=new int[3][];
                    for(int m=0;m<3;m++)
                    {
                        var ids=new int[r.ReadInt32()];
                        for(int j=0;j<ids.Length;j++) ids[j]=r.ReadInt32();
                        if(back) Array.Reverse(ids);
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
