using UnityEngine;
using Random = UnityEngine.Random;

namespace Roque.Earthborn
{
    internal sealed class WallEffects
    {
        readonly ROQUE_BreakableWall wall;
        readonly Transform frame;
        readonly ParticleSystem jet,seams,cloud,roll,motes,sparks,chips;
        readonly ParticleSystem[] all;
        Mesh chipMesh;
        static readonly Vector3[] firstSeams={
            new Vector3(-.675f,1.04f,.04f),new Vector3(.105f,1.13f,.26f),
            new Vector3(.69f,1.28f,.02f),new Vector3(-.38f,.68f,.066f),
            new Vector3(.24f,1.49f,.094f)};
        static readonly Vector3[] rim={
            new Vector3(-.68f,1.31f,-.12f),new Vector3(.69f,.93f,-.15f),
            new Vector3(.2f,1.56f,-.03f),new Vector3(-.33f,.68f,-.11f)};
        static readonly Vector3[] split={
            new Vector3(-1.36f,.37f,-.12f),new Vector3(1.39f,.91f,-.1f),
            new Vector3(-1.37f,1.61f,-.12f),new Vector3(1.38f,1.86f,-.12f),
            new Vector3(-.71f,2.21f,-.14f),new Vector3(.46f,2.22f,-.12f)};

        public WallEffects(ROQUE_BreakableWall owner)
        {
            wall=owner;frame=owner.transform;
            jet=Build("Pressure jets",0,100,.49f,1.31f,.52f,3.4f);
            seams=Build("Seam leaks",1,112,.18f,1.15f,.28f,2.7f);
            cloud=Build("Suspension",0,86,.32f,1.32f,.35f,1.75f);
            roll=Build("Floor roll",1,60,.18f,1.46f,.2f,2.15f);
            motes=Build("Steel fines",2,250,.74f,.44f,.34f,.73f);
            sparks=Build("Hot burrs",3,172,1,.12f,0,0);
            chips=Build("Cold slivers",4,124,1,.72f,0,0);
            all=new[]{jet,seams,cloud,roll,motes,sparks,chips};
            var hot=sparks.GetComponent<ParticleSystemRenderer>();
            hot.renderMode=ParticleSystemRenderMode.Stretch;
            hot.velocityScale=.017f;hot.lengthScale=1.8f;
            var cold=chips.GetComponent<ParticleSystemRenderer>();
            cold.renderMode=ParticleSystemRenderMode.Mesh;
            cold.sharedMaterial=owner.steel[2];
            var rr=roll.GetComponent<ParticleSystemRenderer>();
            rr.renderMode=ParticleSystemRenderMode.HorizontalBillboard;
            Gravity(sparks,1.06f);
            Gravity(chips,1.18f);
            Gravity(motes,.025f);
        }
        public void SetChip(Mesh mesh)
        {
            // ParticleSystemRenderer only accepts meshes with exactly one submesh;
            // steel pieces are authored with 3 (one per material).
            var flat=FlattenForParticles(mesh);
            if(chipMesh!=null && chipMesh!=flat) UnityEngine.Object.Destroy(chipMesh);
            chipMesh=flat;
            chips.GetComponent<ParticleSystemRenderer>().mesh=flat;
        }
        static Mesh FlattenForParticles(Mesh source)
        {
            if(source==null) return null;
            if(source.subMeshCount<=1) return source;
            var flat=new Mesh{name=source.name+" | particle"};
            flat.vertices=source.vertices;
            flat.uv=source.uv;
            flat.normals=source.normals;
            flat.tangents=source.tangents;
            var tris=new System.Collections.Generic.List<int>(source.triangles.Length);
            for(int i=0;i<source.subMeshCount;i++)
                tris.AddRange(source.GetTriangles(i));
            flat.SetTriangles(tris,0,false);
            flat.RecalculateBounds();
            flat.UploadMeshData(true);
            return flat;
        }
        static void Gravity(ParticleSystem ps,float g) { var m=ps.main;m.gravityModifier=g; }
        ParticleSystem Build(string title,int mat,int limit,float start,float end,float swirl,float drag)
        {
            var go=new GameObject(title);
            go.layer=wall.gameObject.layer;
            go.transform.SetParent(frame,false);
            go.transform.localPosition=Vector3.up*1.15f;
            var ps=go.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var m=ps.main;
            m.playOnAwake=false; m.loop=false; m.duration=10;
            m.maxParticles=limit; m.simulationSpace=ParticleSystemSimulationSpace.World;
            m.scalingMode=ParticleSystemScalingMode.Shape;
            m.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var shape=ps.shape;shape.enabled=false;
            var emission=ps.emission;emission.enabled=false;
            var r=go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial=wall.fxMaterials[Mathf.Min(3,mat)];
            r.sortMode=ParticleSystemSortMode.Distance;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;r.maxParticleSize=1.7f;
            var size=ps.sizeOverLifetime;size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(
                new Keyframe(0,start,0,mat<2 ? 2.9f:0),new Keyframe(.47f,Mathf.Lerp(start,end,.78f)),
                new Keyframe(.91f,end),new Keyframe(1,mat<2 ? end:0)));
            var colors=ps.colorOverLifetime; colors.enabled=true;
            Gradient ramp=new Gradient();
            var first=mat==3 ? new Color(1,.91f,.58f):Color.white;
            var last=mat==3 ? new Color(1,.13f,.014f):new Color(.77f,.8f,.85f);
            ramp.SetKeys(new[]{new GradientColorKey(first,0),new GradientColorKey(last,.78f)},
                new[]{new GradientAlphaKey(mat<2 ? .44f:1,0),new GradientAlphaKey(1,.088f),
                      new GradientAlphaKey(mat<2 ? .63f:1,.45f),new GradientAlphaKey(.13f,.82f),
                      new GradientAlphaKey(0,1)});
            colors.color=ramp;
            if(mat<2)
            {
                var sheet=ps.textureSheetAnimation;sheet.enabled=true;
                sheet.mode=ParticleSystemAnimationMode.Grid;
                sheet.numTilesX=4;sheet.numTilesY=4;
                sheet.animation=ParticleSystemAnimationType.WholeSheet;
                sheet.frameOverTime=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,0,1,.999f));
                sheet.cycleCount=1;
            }
            if(swirl>0)
            {
                var noise=ps.noise;noise.enabled=true;
                noise.quality=ParticleSystemNoiseQuality.Medium;
                noise.strength=swirl;noise.frequency=1.34f;noise.scrollSpeed=.65f;
                noise.octaveCount=2;noise.damping=true;
                var brake=ps.limitVelocityOverLifetime;brake.enabled=true;brake.limit=100;
                brake.drag=drag;brake.multiplyDragByParticleSize=false;brake.multiplyDragByParticleVelocity=false;
            }
            if(mat!=3)
            {
                var rot=ps.rotationOverLifetime;rot.enabled=true;
                float speed=mat==4 ? 17f:.93f;
                rot.z=new ParticleSystem.MinMaxCurve(-speed,speed);
                if(mat==4) {rot.separateAxes=true;rot.x=rot.z;rot.y=rot.z;}
            }
            return ps;
        }
        static float R(float a,float b)=>Random.Range(a,b);
        static int Count(int n,float gain)=>Mathf.RoundToInt(gain*n);
        void Emit(ParticleSystem p,Vector3 x,Vector3 v,float size,float life,Color tint)
        {
            if(!p.isPlaying) p.Play(false);
            var e=new ParticleSystem.EmitParams{
                position=x,velocity=v*wall.Scale,startSize=size*wall.Scale,startLifetime=life,
                startColor=tint,rotation=p==sparks ? 0:R(0,360),applyShapeToPosition=false
            };
            p.Emit(e,1);
        }
        static Color Dust(float alpha)
        {
            return Color.Lerp(new Color(.47f,.48f,.49f,alpha),new Color(.81f,.73f,.61f,alpha),R(.22f,.94f));
        }
        public void Punch(Vector3 point,Vector3 d,int s)
        {
            float strength=s==3 ? wall.finalDustIntensity:wall.impactDustIntensity;
            float time=s==3 ? wall.finalDustDissipationTime:wall.impactDustLifetime;
            if(s==3) {foreach(var p in all) p.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);}
            for(int i=0;i<Count(8+s*5,strength);i++)
            {
                var v=d*(i%4==0 ? R(2,5):-R(2.2f,6.1f))+Random.insideUnitSphere*2.6f;
                Emit(jet,point,v,R(.35f,.73f)*(.65f+.34f*s),time*R(.26f,.66f),Dust(R(.46f,.82f)));
            }
            Flash(point,d,s,11*s);
        }
        void Flash(Vector3 p,Vector3 d,int s,int amount)
        {
            for(int i=0;i<Count(amount,wall.sparkIntensity);i++)
            {
                var v=(Random.onUnitSphere+Vector3.up*.41f+d*R(-.78f,.37f))*R(1.9f,5+s*1.46f);
                Emit(sparks,p,v,R(.009f,.027f),R(.096f,.37f),Color.white);
            }
            for(int i=0;i<Count(amount/2,wall.debrisQuantity);i++)
                Emit(chips,p,(Random.onUnitSphere+Vector3.up*.35f+d*.55f)*R(1,4+s),R(.06f,.28f),R(.19f,.53f),Color.white);
        }
        public void Rupture(Vector3 p,Vector3 d,int s,bool back)
        {
            bool final=s==3;
            float time=final ? wall.finalDustDissipationTime:wall.impactDustLifetime;
            float strength=final ? wall.finalDustIntensity:wall.impactDustIntensity;
            Vector3[] sites=final ? split:s==1 ? firstSeams:rim;
            foreach(var h in sites)
            {
                var local=h;if(back) local.z=-local.z;
                var x=frame.TransformPoint(local);
                for(int i=0;i<Count(3+s,strength);i++)
                    Emit(seams,x,Random.insideUnitSphere*1.1f-d*R(.9f,3.6f),R(.29f,.69f)*(.58f+.29f*s),
                         R(.28f,.64f)*time,Dust(R(.33f,.73f)));
                Flash(x,d,s,s*2);
            }
            int n=Count(final ? 38:s*6,strength);
            for(int i=0;i<n;i++)
            {
                var x=final ? frame.TransformPoint(new Vector3(R(-1.31f,1.31f),R(.19f,2.15f),R(-.29f,.31f))) :
                        p+Random.insideUnitSphere*(.21f*s*wall.Scale);
                var v=Random.insideUnitSphere*(final ? 1.27f:.69f)+Vector3.up*.44f+d*R(-1.37f,1.1f);
                Emit(cloud,x,v,final ? R(1.39f,2.53f):R(.59f,.94f)*s,
                     time*(i==0 ? 1:R(.53f,.96f)),Dust(final ? R(.58f,.91f):R(.29f,.53f)));
            }
            if(final)
            {
                for(int i=0;i<Count(22,strength);i++)
                {
                    float a=R(0,Mathf.PI*2);
                    var v=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                    var x=frame.TransformPoint(new Vector3(R(-1,1),.15f,R(-.42f,.42f)));
                    Emit(roll,x,v*R(1.2f,4.8f),R(.93f,2.23f),time*R(.37f,.82f),Dust(.63f));
                    Emit(jet,x,v*R(2.1f,5.8f)+Vector3.up*.35f,R(.57f,1.18f),time*R(.31f,.62f),Dust(.64f));
                }
            }
            for(int i=0;i<Count(s*34,strength);i++)
                Emit(motes,p+Random.insideUnitSphere*(.28f*s*wall.Scale),Random.insideUnitSphere*1.67f+Vector3.up*.31f,
                     R(.009f,.031f),time*R(.51f,1),Dust(R(.35f,.87f)));
        }
        public void Clear()
        {
            foreach(var p in all) if(p) p.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
