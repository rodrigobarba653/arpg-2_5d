using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Roque.Earthborn
{
    [Serializable]
    public sealed class SlitShape
    {
        [Range(.32f,2.54f)] public float height=2.54f;
        [Range(-1.05f,1.05f)] public float horizontalOffset;
        [Tooltip("Clamped to fit the plate. Shorten Height to leave space for this offset.")]
        [Range(-1.1f,1.1f)] public float verticalOffset;
        [Range(.2f,3.4f)] public float width=1;
        [Range(0,3.6f)] public float zigzag=1;
        [Range(0,3)] public float jaggedness=1;
        [Range(-.6f,.6f)] public float lean;
        [Range(.1f,1.8f)] public float edgeLift=1;
        [Tooltip("X goes from bottom (0) to top (1). Y moves the seam left or right in local units.")]
        public AnimationCurve bend=AnimationCurve.Linear(0,0,1,0);
        [Tooltip("X is height along the split. Y multiplies its width.")]
        public AnimationCurve opening=AnimationCurve.Linear(0,1,1,1);
    }

    [Serializable]
    public sealed class SlitLighting
    {
        [ColorUsage(false,true)] public Color lightColor=new Color(.92f,.99f,1,1);
        [ColorUsage(false,true)] public Color scatteredColor=new Color(.43f,.84f,.90f,1);
        [Range(0,12)] public float intensity=3.2f;
        [Tooltip("Fills darker sections between the bright pinches.")]
        [Range(0,1)] public float continuousLight=.045f;
        [Tooltip("Bottom to top. Reduce a section to zero to block the light.")]
        public AnimationCurve lightProfile=AnimationCurve.Linear(0,1,1,1);
        [Tooltip("Adds a soft local halo without modifying the global Volume.")]
        [Range(0,1.4f)] public float localBloom=.28f;
        [Range(.15f,2.25f)] public float bloomRadius=1.35f;
        [Range(.47f,3)] public float bloomFalloff=.75f;
        [Range(0,.5f)] public float pulseAmount=.045f;
        [Range(0,2.5f)] public float pulseFrequency=.18f;
    }

    [Serializable]
    public sealed class SlitRays
    {
        [Range(0,1.5f)] public float intensity=.23f;
        [Range(.12f,2.6f)] public float length=1;
        [Range(.25f,2.5f)] public float spread=1;
        [Range(-70,70)] public float angle;
        [Range(.65f,6)] public float softness=1.35f;
        [Range(0,.7f)] public float turbulence=.18f;
        [Range(0,1.5f)] public float driftSpeed=.13f;
    }

    [Serializable]
    public sealed class SlitDust
    {
        [Range(0,252)] public int particlesPerSide=78;
        [ColorUsage(false,true)] public Color color=new Color(.89f,.98f,1,1);
        [Range(0,2)] public float brightness=.48f;
        [Range(.15f,4)] public float size=1;
        [Range(0,4)] public float speed=.68f;
        [Range(0,2)] public float drift=.66f;
        [Range(-2,2)] public float horizontalFlow=.28f;
        [Range(-2,2)] public float verticalFlow=.62f;
    }

    // Mesh layout is shared by edit preview and Play Mode. No changes to scene volumes or lights.
    internal sealed class WallLightLeak : IDisposable
    {
        readonly ROQUE_BreakableWall owner;
        readonly Mesh shell,haze;
        readonly GameObject holder;
        readonly MeshRenderer plate,air;
        readonly MaterialPropertyBlock props=new MaterialPropertyBlock();
        readonly Vector3[] rest,displace,idle,moving;
        readonly Vector3[] baseFX,positions;
        readonly Vector4[] coordA,coordB,outA,outB;
        readonly Color[] surface,lighting,layer,current;
        readonly Vector2[] uv;
        readonly float[] side,widthOffset,height,x,smoothX,gap,energy;
        readonly int[] row,fxrow;
        readonly float[] t,u,shapeX,shapeWidth,shapeY,gain;
        readonly WallPressings.Face front,rear;
        readonly bool preview;
        float power;
        const float H=2.54f;
        static Vector3 V3(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static Vector4 V4(BinaryReader r)=>new Vector4(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static int[] Indices(BinaryReader r)
        {
            var a=new int[r.ReadInt32()];
            for(int i=0;i<a.Length;i++) a[i]=r.ReadInt32();
            return a;
        }
        static Mesh MakeMesh(string label)
        {
            var m=new Mesh {name=label,hideFlags=HideFlags.HideAndDontSave};
            m.MarkDynamic();
            return m;
        }
        int Segment(float y,out float mix)
        {
            int a=0,b=height.Length-1;
            while(b-a>1)
            {
                int c=(a+b)/2;
                if(height[c]>y) b=c; else a=c;
            }
            mix=Mathf.InverseLerp(height[a],height[b],y);
            return a;
        }
        static float Value(float[] a,int j,float f)=>Mathf.LerpUnclamped(a[j],a[j+1],f);
        static float Eval(AnimationCurve curve,float v,float fallback) =>
            curve==null || curve.length==0 ? fallback : curve.Evaluate(v);

        internal WallLightLeak(ROQUE_BreakableWall w,bool edit)
        {
            owner=w;preview=edit;
            front=WallPressings.Basis(w.intact.sharedMesh,true);
            rear=WallPressings.Basis(w.intact.sharedMesh,false);
            using(var r=new BinaryReader(new MemoryStream(w.slitData.bytes,false)))
            {
                if(r.ReadInt32()!=18034) throw new InvalidDataException("Incompatible light leak mesh.");
                int n=r.ReadInt32(),count=r.ReadInt32(),levels=r.ReadInt32();
                height=new float[levels];x=new float[levels];smoothX=new float[levels];
                gap=new float[levels];energy=new float[levels];
                shapeX=new float[levels];shapeWidth=new float[levels];shapeY=new float[levels];gain=new float[levels];
                for(int j=0;j<levels;j++)
                {
                    height[j]=r.ReadSingle();x[j]=r.ReadSingle();smoothX[j]=r.ReadSingle();
                    gap[j]=r.ReadSingle();energy[j]=r.ReadSingle();
                }
                rest=new Vector3[n];displace=new Vector3[n];idle=new Vector3[n];moving=new Vector3[n];
                surface=new Color[n];lighting=new Color[n];uv=new Vector2[n];side=new float[n];
                row=new int[n];t=new float[n];widthOffset=new float[n];
                for(int i=0;i<n;i++)
                {
                    rest[i]=V3(r);displace[i]=V3(r);
                    uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                    side[i]=r.ReadSingle();
                    surface[i]=new Color(r.ReadSingle(),r.ReadSingle(),0,1);
                    widthOffset[i]=r.ReadSingle();
                    row[i]=Segment(rest[i].y,out t[i]);
                }
                shell=MakeMesh("Valcyr | Split steel");
                shell.vertices=rest;shell.subMeshCount=4;
                for(int m=0;m<4;m++) shell.SetTriangles(Indices(r),m,false);
                baseFX=new Vector3[count];positions=new Vector3[count];layer=new Color[count];current=new Color[count];
                coordA=new Vector4[count];coordB=new Vector4[count];outA=new Vector4[count];outB=new Vector4[count];
                fxrow=new int[count];u=new float[count];
                for(int i=0;i<count;i++)
                {
                    baseFX[i]=V3(r);coordA[i]=V4(r);coordB[i]=V4(r);layer[i]=V4(r);
                    float y=layer[i].r<.5f ? baseFX[i].y:layer[i].r<1.5f ? layer[i].a:coordB[i].w;
                    fxrow[i]=Segment(y,out u[i]);
                }
                haze=MakeMesh("Valcyr | Scattered light");
                haze.vertices=baseFX;haze.triangles=Indices(r);
            }
            holder=new GameObject("Idle | Light leak",typeof(MeshFilter),typeof(MeshRenderer));
            if(edit) holder.hideFlags=HideFlags.HideAndDontSave;
            holder.layer=w.gameObject.layer;
            holder.transform.SetParent(w.transform,false);
            holder.GetComponent<MeshFilter>().sharedMesh=shell;
            plate=holder.GetComponent<MeshRenderer>();
            plate.sharedMaterials=new[]{w.steel[0],w.steel[1],w.steel[2],w.slitCore};
            var child=new GameObject("Air shafts and floating dust",typeof(MeshFilter),typeof(MeshRenderer));
            if(edit) child.hideFlags=HideFlags.HideAndDontSave;
            child.layer=holder.layer;
            child.transform.SetParent(holder.transform,false);
            child.GetComponent<MeshFilter>().sharedMesh=haze;
            air=child.GetComponent<MeshRenderer>();
            air.sharedMaterial=w.slitAir;air.shadowCastingMode=ShadowCastingMode.Off;
            air.receiveShadows=false;
            Rebuild();
        }
        internal void Rebuild()
        {
            var s=owner.slitShape;var l=owner.slitLighting;var rays=owner.slitRays;
            float h=Mathf.Clamp(s.height,.32f,H);
            float bottom=Mathf.Clamp((H-h)*.5f+s.verticalOffset,0,H-h);
            for(int j=0;j<height.Length;j++)
            {
                float q=height[j]/H;
                shapeY[j]=j==0 ? 0 : j==height.Length-1 ? H:bottom+h*q;
                shapeX[j]=Mathf.Clamp(s.horizontalOffset+s.lean*(q-.5f)+s.zigzag*smoothX[j]
                    +s.jaggedness*(x[j]-smoothX[j])+Eval(s.bend,q,0),-1.28f,1.28f);
                shapeWidth[j]=Mathf.Clamp(s.width*Eval(s.opening,q,1),.065f,4.3f);
                gain[j]=Mathf.Clamp(Eval(l.lightProfile,q,1),0,3);
            }
            for(int i=0;i<rest.Length;i++)
            {
                int j=row[i];float a=t[i];var p=rest[i];
                if(Mathf.Abs(p.x)<2.095f)
                {
                    p.x+=Value(shapeX,j,a)-Value(x,j,a)+widthOffset[i]*(Value(shapeWidth,j,a)-1);
                    if(Mathf.Abs(p.z)>.12f) p.z=Mathf.Sign(p.z)*(.12f+(Mathf.Abs(p.z)-.12f)*s.edgeLift);
                }
                p.y=Value(shapeY,j,a);idle[i]=p;
                if(side[i]!=0) uv[i]=(side[i]<0 ? front:rear).Map(p.x/4.2f+.5f,p.y/H);
                var c=surface[i];
                if(c.g>0) c.r=Mathf.Lerp(c.r,c.g,l.continuousLight)*Value(gain,j,a);
                lighting[i]=c;
            }
            shell.vertices=idle;shell.uv=uv;shell.colors=lighting;
            shell.RecalculateNormals();shell.RecalculateTangents();
            shell.bounds=new Bounds(new Vector3(0,H*.5f,0),new Vector3(4.3f,H+.2f,1.7f));
            var spin=Quaternion.AngleAxis(rays.angle,Vector3.forward);
            for(int i=0;i<baseFX.Length;i++)
            {
                var p=baseFX[i];var a=coordA[i];var b=coordB[i];var k=layer[i];
                int j=fxrow[i];float f=u[i];float shift=Value(shapeX,j,f)-Value(x,j,f);
                float level=Value(shapeY,j,f);
                float scale=Value(shapeWidth,j,f);
                float bright=Value(gain,j,f);
                if(k.r<.5f)
                {
                    p.x+=shift+a.z*(Value(gap,j,f)*(scale-1)+a.x*(l.bloomRadius-1));
                    p.y=level;
                    p.z=k.b*(.124f+(Mathf.Abs(p.z)-.124f)*s.edgeLift);
                    k.g*=bright;
                }
                else if(k.r<1.5f)
                {
                    Vector3 start=a,dir=b;
                    Vector3 off=p-start;
                    float along=Mathf.Clamp01(Vector3.Dot(off,dir)/dir.sqrMagnitude);
                    var radial=off-dir*along;
                    start.x+=shift;start.y+=level-k.a;
                    float near=Mathf.Clamp(Mathf.Sqrt(scale),.35f,1.65f);
                    p=start+spin*(dir*along*rays.length+radial*Mathf.Lerp(near,rays.spread,along));
                    dir=spin*dir*rays.length;
                    a=new Vector4(start.x,start.y,start.z,a.w*near);
                    b=new Vector4(dir.x,dir.y,dir.z,b.w*rays.spread);
                    k.g*=bright;
                }
                else
                {
                    Vector3 origin=new Vector3(Value(x,j,f),b.w,k.a*.132f);
                    Vector3 off=p-origin;
                    Vector3 axis=b;
                    float along=Mathf.Clamp01(Vector3.Dot(off,axis)/axis.sqrMagnitude);
                    p=origin+new Vector3(shift,level-b.w,0)+spin*(axis*along*rays.length+(off-axis*along)*rays.spread);
                    k.g*=bright;
                }
                positions[i]=p;outA[i]=a;outB[i]=b;current[i]=k;
            }
            haze.vertices=positions;haze.SetUVs(0,outA);haze.SetUVs(1,outB);haze.colors=current;
            var bounds=haze.bounds;bounds.Expand(1.6f);haze.bounds=bounds;
            power=l.intensity;
            var d=owner.slitDust;
            props.SetColor("_Core",l.lightColor);
            props.SetColor("_Mist",l.scatteredColor);
            props.SetColor("_Speck",d.color);
            props.SetVector("_Breath",new Vector4(l.pulseAmount,l.pulseFrequency,0,0));
            props.SetVector("_Glow",new Vector4(l.localBloom,l.bloomFalloff,0,1));
            props.SetVector("_Shaft",new Vector4(rays.intensity,rays.softness,rays.turbulence,rays.driftSpeed));
            props.SetVector("_Dust",new Vector4(d.particlesPerSide/252f,d.size,d.speed,d.brightness));
            props.SetVector("_Wind",new Vector4(d.horizontalFlow,d.verticalFlow,d.drift,0));
            SetPower(1);
        }
        void SetPower(float scale)
        {
            props.SetFloat("_Power",power*scale);
            plate.SetPropertyBlock(props,3);
            air.SetPropertyBlock(props);
        }
        internal void Show(bool on)
        {
            holder.SetActive(on);
            if(!on) return;
            shell.SetVertices(idle,0,idle.Length,MeshUpdateFlags.DontRecalculateBounds);
            SetPower(1);
        }
        internal void Fold(float f,bool reverse)
        {
            for(int i=0;i<moving.Length;i++)
            {
                var d=displace[i];if(reverse) d.z=-d.z;
                moving[i]=idle[i]+f*d;
            }
            shell.SetVertices(moving,0,moving.Length,MeshUpdateFlags.DontRecalculateBounds);
            SetPower((1-f)*(1+.62f*Mathf.Sin(f*Mathf.PI)));
        }
        public void Dispose()
        {
            if(preview)
            {
                if(holder) Object.DestroyImmediate(holder);
                if(shell) Object.DestroyImmediate(shell);
                if(haze) Object.DestroyImmediate(haze);
            }
            else
            {
                if(holder) Object.Destroy(holder);
                if(shell) Object.Destroy(shell);
                if(haze) Object.Destroy(haze);
            }
        }
    }
}
