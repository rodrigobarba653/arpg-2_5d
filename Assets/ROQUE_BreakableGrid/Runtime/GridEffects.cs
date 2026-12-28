using UnityEngine;
using Random = UnityEngine.Random;

namespace Roque.Earthborn
{
    internal sealed class GridEffects
    {
        readonly ROQUE_BreakableGrid grid;
        readonly Transform frame;
        readonly ParticleSystem jet,seams,cloud,roll,motes,sparks,chips;
        readonly ParticleSystem[] all;
        Mesh chipMesh;
        // Position jets on individual louver mouths, the edges of the liner and the sill fasteners.
        static readonly Vector3[] firstSeams={
            new Vector3(-.48f,-.13f,-.39f),new Vector3(.32f,.14f,-.39f),
            new Vector3(.51f,-.32f,-.38f),new Vector3(-.41f,.37f,-.39f)};
        static readonly Vector3[] rim={
            new Vector3(-.51f,-.33f,-.34f),new Vector3(.43f,-.31f,-.35f),
            new Vector3(-.74f,-.078f,-.31f),new Vector3(.55f,.11f,-.32f),
            new Vector3(-.47f,.41f,-.32f),new Vector3(.41f,.44f,-.32f)};
        static readonly Vector3[] split={
            new Vector3(-1.36f,-.69f,-.23f),new Vector3(1.37f,-.56f,-.22f),
            new Vector3(-1.36f,.63f,-.31f),new Vector3(1.37f,.77f,-.29f),
            new Vector3(-.53f,-.87f,-.29f),new Vector3(.43f,-.84f,-.26f)};

        public GridEffects(ROQUE_BreakableGrid owner)
        {
            grid=owner;frame=owner.Frame;
            jet=Build("Pressure jets",0,100,.49f,1.31f,.52f,3.4f);
            seams=Build("Louver mouth jets",1,112,.18f,1.15f,.28f,2.7f);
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
            go.layer=grid.gameObject.layer;
            go.transform.SetParent(frame,false);
            go.transform.localPosition=Vector3.up*.13f;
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
            r.sharedMaterial=grid.fxMaterials[Mathf.Min(3,mat)];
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
                position=x,velocity=v*grid.Scale,startSize=size*grid.Scale,startLifetime=life,
                startColor=tint,rotation=p==sparks ? 0:R(0,360),applyShapeToPosition=false
            };
            p.Emit(e,1);
        }
        static Color Dust(float alpha)
        {
            return Color.Lerp(new Color(.43f,.49f,.56f,alpha),new Color(.79f,.76f,.69f,alpha),R(.22f,.94f));
        }
        public void Punch(Vector3 point,Vector3 d,int s)
        {
            float strength=s==3 ? grid.finalDustIntensity:grid.impactDustIntensity;
            float time=s==3 ? grid.finalDustDissipationTime:grid.impactDustLifetime;
            if(s==3) {foreach(var p in all) p.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);}
            for(int i=0;i<Count(8+s*5,strength);i++)
            {
                var v=d*(i%4==0 ? R(2,5):-R(2.2f,6.1f))+Random.insideUnitSphere*2.6f;
                Emit(jet,point,v,R(.28f,.59f)*(.65f+.34f*s),time*R(.26f,.66f),Dust(R(.46f,.82f)));
            }
            Flash(point,d,s,9*s);
        }
        void Flash(Vector3 p,Vector3 d,int s,int amount)
        {
            for(int i=0;i<Count(amount,grid.sparkIntensity);i++)
            {
                var v=(Random.onUnitSphere+Vector3.up*.41f+d*R(-.78f,.37f))*R(1.9f,5+s*1.46f);
                Emit(sparks,p,v,R(.008f,.021f),R(.096f,.37f),Color.white);
            }
            for(int i=0;i<Count(amount/2,grid.debrisQuantity);i++)
                Emit(chips,p,(Random.onUnitSphere+Vector3.up*.35f+d*.55f)*R(1,4+s),R(.06f,.28f),R(.19f,.53f),Color.white);
        }
        public void Rupture(Vector3 p,Vector3 d,int s,bool back)
        {
            bool final=s==3;
            float time=final ? grid.finalDustDissipationTime:grid.impactDustLifetime;
            float strength=final ? grid.finalDustIntensity:grid.impactDustIntensity;
            Vector3[] sites=final ? split:s==1 ? firstSeams:rim;
            foreach(var h in sites)
            {
                var local=h;if(back) local.z=-.06f;
                var x=frame.TransformPoint(local);
                for(int i=0;i<Count(4+s,strength);i++)
                {
                    var slit=x+frame.right*(grid.Scale*R(-.137f,.137f));
                    var airflow=-d*R(1.72f,4.84f)+frame.right*R(-.65f,.65f)
                                 +Vector3.up*(back ? .37f:-.66f)+Random.insideUnitSphere*.41f;
                    Emit(seams,slit,airflow,R(.19f,.48f)*(.63f+.29f*s),
                         R(.32f,.74f)*time,Dust(R(.42f,.77f)));
                }
                Flash(x,d,s,s*2);
            }
            int n=Count(final ? 38:s*6,strength);
            for(int i=0;i<n;i++)
            {
                var x=final ? frame.TransformPoint(new Vector3(R(-1.22f,1.22f),R(-.78f,.96f),R(-.4f,.15f))) :
                        p+Random.insideUnitSphere*(.21f*s*grid.Scale);
                var v=Random.insideUnitSphere*(final ? 1.27f:.69f)+Vector3.up*.44f+d*R(-1.37f,1.1f);
                Emit(cloud,x,v,final ? R(1.21f,2.08f):R(.47f,.75f)*s,
                     time*(i==0 ? 1:R(.53f,.96f)),Dust(final ? R(.58f,.91f):R(.29f,.53f)));
            }
            if(final)
            {
                for(int i=0;i<Count(22,strength);i++)
                {
                    float a=R(0,Mathf.PI*2);
                    var v=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                    var x=frame.TransformPoint(new Vector3(R(-1,1),-.91f,R(-.42f,.2f)));
                    Emit(roll,x,v*R(1.2f,4.8f),R(.85f,1.8f),time*R(.37f,.82f),Dust(.63f));
                    Emit(jet,x,v*R(2.1f,5.8f)+Vector3.up*.35f,R(.57f,1.18f),time*R(.31f,.62f),Dust(.64f));
                }
            }
            for(int i=0;i<Count(s*34,strength);i++)
                Emit(motes,p+Random.insideUnitSphere*(.28f*s*grid.Scale),Random.insideUnitSphere*1.67f+Vector3.up*.31f,
                     R(.009f,.031f),time*R(.51f,1),Dust(R(.35f,.87f)));
        }
        public void Clear()
        {
            foreach(var p in all) if(p) p.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
