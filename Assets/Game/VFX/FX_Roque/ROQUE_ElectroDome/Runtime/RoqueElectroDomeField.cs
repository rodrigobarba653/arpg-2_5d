using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ROQUE.ElectroDome
{
    internal sealed class DomeRibbonBatch
    {
        readonly List<Vector3> points=new List<Vector3>(), directions=new List<Vector3>();
        readonly List<Vector4> attributes=new List<Vector4>();
        readonly List<Color> colors=new List<Color>();
        readonly List<int> triangles=new List<int>();
        public readonly Mesh mesh;
        public int Vertices => points.Count;
        public DomeRibbonBatch(MeshFilter filter)
        {
            mesh=new Mesh { name="ElectroDome currents",indexFormat=IndexFormat.UInt32,hideFlags=HideFlags.DontSave };
            mesh.MarkDynamic(); filter.sharedMesh=mesh;
        }
        public void Clear() { points.Clear(); directions.Clear(); attributes.Clear(); colors.Clear(); triangles.Clear(); }
        // Independent edges also permit individual sections to tear away.
        public void Edge(Vector3 a,Vector3 b,float width,float energy,int layer,float u,float v)
        {
            Vector3 tangent=b-a;
            if(energy<=.001f || tangent.sqrMagnitude<1e-9f) return;
            int i=points.Count;
            points.Add(a); points.Add(a); points.Add(b); points.Add(b);
            var color=new Color(energy,energy,energy,1);
            for(int k=0;k<4;k++) { directions.Add(tangent); colors.Add(color); }
            attributes.Add(new Vector4(-1,u,width,layer)); attributes.Add(new Vector4(1,u,width,layer));
            attributes.Add(new Vector4(-1,v,width,layer)); attributes.Add(new Vector4(1,v,width,layer));
            triangles.Add(i); triangles.Add(i+2); triangles.Add(i+1);
            triangles.Add(i+1); triangles.Add(i+2); triangles.Add(i+3);
        }
        public void Upload(float bounds)
        {
            mesh.Clear(true); mesh.SetVertices(points); mesh.SetNormals(directions); mesh.SetUVs(0,attributes); mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0,false); mesh.bounds=new Bounds(Vector3.zero,Vector3.one*bounds);
        }
    }
    internal sealed class RoqueElectroDomeField
    {
        sealed class Path
        {
            public Vector3[] rest,live,previous;
            public int depth, parent, joint;
            public float phase,width,threshold,growth;
        }
        Path[] paths;
        int main;
        bool resonance;
        RoqueElectroDomeProfile p;
        RoqueElectroDomeGround ground;
        public float phaseSeed;
        public void Build(RoqueElectroDomeProfile profile,RoqueElectroDomeQuality q,int seed,RoqueElectroDomeGround terrain,bool useResonance)
        {
            p=profile; ground=terrain; resonance=useResonance; var r=new DomeRandom(seed);
            phaseSeed=r.Next()*20;
            main=Mathf.Clamp(Mathf.Min(Mathf.RoundToInt(p.arcs.primary*p.direction.complexity),q.primary),1,60);
            int forks=p.arcs.branchDepth>0 ? Mathf.Clamp(Mathf.Min(Mathf.RoundToInt(p.arcs.branches*p.direction.complexity),q.branches),0,180) : 0;
            int count=main+forks;
            if(paths==null || paths.Length!=count) paths=new Path[count];
            for(int i=0;i<count;i++)
            {
                var path=paths[i] ?? (paths[i]=new Path());
                path.depth=0; path.phase=r.Next()*6.283f; path.width=Mathf.Lerp(.65f,1.35f,r.Next());
                path.threshold=i==0 ? 0 : r.Next()*.84f; path.growth=0;
                int n=Mathf.Clamp(q.segments,6,64);
                float a=(i+r.Signed()*.39f)*6.283185f/main, turn=r.Signed()*1.7f;
                if(resonance)
                {
                    float cluster=(i%5)*1.256637f+phaseSeed;
                    a=cluster+r.Signed()*.39f;
                    turn*=.54f;
                    path.width*=i%4==0 ? 1.5f : .74f;
                }
                float start=0, end=Mathf.Lerp(.78f,1.53f,r.Next());
                bool crown=resonance && i<main && i%4==0;
                bool cross=i%4==2, interior=!resonance && i%9==6;
                if(crown) end=Mathf.PI*.5f;
                if(cross) { start=r.Next()*1.12f; end=start+r.Signed()*.27f; turn+=turn<0 ? -.85f : .85f; }
                Vector3 anchor=Vector3.zero, reach=Vector3.zero;
                if(i>=main)
                {
                    int parent=(int)(r.Next()*i);
                    if(paths[parent].depth>=p.arcs.branchDepth) parent=(int)(r.Next()*main);
                    path.parent=parent; path.depth=paths[parent].depth+1;
                    var parentPoints=paths[parent].rest;
                    path.joint=Mathf.Clamp((int)(Mathf.Lerp(.16f,.83f,r.Next())*(parentPoints.Length-1)),0,parentPoints.Length-1);
                    anchor=parentPoints[path.joint];
                    reach=r.Unit()*p.arcs.branchLength*Mathf.Lerp(.65f,1.5f,r.Next())/path.depth;
                    n=Mathf.Max(4,n/(path.depth+1)); path.threshold=paths[parent].threshold;
                }
                if(path.rest==null || path.rest.Length!=n+1) { path.rest=new Vector3[n+1]; path.live=new Vector3[n+1]; path.previous=new Vector3[n+1]; }
                for(int j=0;j<=n;j++)
                {
                    float u=j/(float)n;
                    float ang=a+u*turn+p.shape.twist*p.direction.elegance*Mathf.Sin(u*4.1f+path.phase)*u;
                    float lat=Mathf.Lerp(start,end,u)+Mathf.Sin(u*7+path.phase)*u*.08f;
                    if(crown) lat=Mathf.Lerp(start,end,u)+Mathf.Sin(u*7+path.phase)*u*(1-u)*.14f;
                    if(p.shape.fullSphere && !cross) lat=Mathf.Lerp(-1.25f,end,u);
                    float rim=Mathf.Cos(lat)*(1+p.shape.asymmetry*Mathf.Sin(ang*3+phaseSeed));
                    if(interior) rim*=1-.56f*Mathf.Sin(u*Mathf.PI);
                    var pos=new Vector3(Mathf.Cos(ang)*rim,Mathf.Sin(lat),Mathf.Sin(ang)*rim);
                    if(path.depth>0) pos=anchor+reach*u+Vector3.up*Mathf.Sin(Mathf.PI*u)*.065f;
                    path.rest[j]=pos;
                }
                if(crown)
                    path.rest[n]=Vector3.up;
                if(resonance && i>=main && i%4==0)
                {
                    var destination=paths[(i+3)%main].rest;
                    Vector3 endpoint=destination[Mathf.Clamp(path.joint,0,destination.Length-1)];
                    if((endpoint-anchor).sqrMagnitude<.43f)
                        for(int j=1;j<=n;j++) path.rest[j]=Vector3.Lerp(anchor,endpoint,j/(float)n);
                }
                float rough=p.arcs.jaggedness*p.direction.violence/(1+path.depth*.6f);
                Fracture(path.rest,0,n,rough,ref r);
                for(int j=1;j<n;j++) path.rest[j]+=r.Unit()*rough*.32f;
            }
        }
        static void Fracture(Vector3[] line,int from,int to,float amplitude,ref DomeRandom r)
        {
            if(to-from<2) return;
            int mid=(from+to)/2;
            Vector3 displacement=r.Unit()*amplitude;
            for(int j=from+1;j<to;j++)
            {
                float w=j<=mid ? (j-from)/(float)(mid-from) : (to-j)/(float)(to-mid);
                line[j]+=displacement*w;
            }
            Fracture(line,from,mid,amplitude*.60f,ref r); Fracture(line,mid,to,amplitude*.60f,ref r);
        }
        public float Wave(float time,int index)
        {
            bool final=index<0;
            float u=DomeTiming.Progress(time,final ? p.timing.rupture : p.timing.ground);
            if(final) return Mathf.Lerp(p.shape.radius,p.shape.finalRadius,p.shape.expansion.Evaluate(Mathf.Pow(u,1/Mathf.Max(.1f,p.direction.ruptureViolence))));
            float delay=Mathf.Clamp(p.ground.spacing,0,.9f/Mathf.Max(1,p.ground.waves-1))*index;
            u=Mathf.Clamp01((u-delay)/(1-delay));
            return Mathf.Lerp(0,p.shape.radius,p.ground.travel.Evaluate(u))*(1-.055f*index);
        }
        public float Contour(float angle,int index) => 1+p.ground.irregularity*(Mathf.Sin(angle*7+phaseSeed+index)+.45f*Mathf.Sin(angle*17-index));
        public Vector3 GroundPoint(float angle,float radius,int index)
        {
            float r=radius*Contour(angle,index),x=Mathf.Cos(angle)*r,z=Mathf.Sin(angle)*r;
            return new Vector3(x,ground.Height(x,z),z);
        }
        public void Evaluate(float t)
        {
            float frozen=Mathf.Min(t,p.timing.rupture.x);
            float form=DomeTiming.Progress(frozen,p.timing.formation), release=DomeTiming.Progress(t,p.timing.rupture);
            float rad=p.shape.radius*p.shape.radiusCurve.Evaluate(form),height=p.shape.height*p.shape.heightCurve.Evaluate(form);
            float expand=p.shape.expansion.Evaluate(Mathf.Pow(release,1/Mathf.Max(.1f,p.direction.ruptureViolence)))*(p.shape.finalRadius-p.shape.radius);
            for(int i=0;i<paths.Length;i++)
            {
                var path=paths[i];
                for(int j=0;j<path.rest.Length;j++)
                {
                    Vector3 v=path.rest[j]; float u=j/(float)(path.rest.Length-1);
                    float k=v.x*8.3f+v.z*6.7f+v.y*3.4f+phaseSeed;
                    float wobble=Mathf.Sin(k+frozen*p.arcs.frequency)*p.arcs.vibration*p.arcs.instability*p.direction.instability;
                    float radius=rad*(1+wobble+p.shape.breathing*Mathf.Sin(9*frozen+k*.37f));
                    Vector3 point=new Vector3(v.x*radius*p.shape.footprint.x,v.y*height,v.z*radius*p.shape.footprint.y);
                    point+=point.normalized*expand*(1+.22f*Mathf.Sin(k*1.8f))+p.shape.ruptureBias*(expand*u);
                    if(resonance && j!=0 && j!=path.rest.Length-1)
                    {
                        float phase=path.phase+j*2.39996f;
                        float churn=frozen*(7+24*(1-p.resonance.discharge.coherence));
                        float amplitude=p.arcs.vibration*p.direction.instability*p.arcs.instability*p.resonance.discharge.turbulence;
                        point+=new Vector3(Mathf.Sin(churn+phase),Mathf.Cos(churn*1.37f-phase),Mathf.Sin(churn*.69f+2*phase))*amplitude;
                    }
                    if(resonance && path.depth>0 && j==0) point=paths[path.parent].live[path.joint];
                    float floor=ground.Height(point.x,point.z);
                    if(!resonance || path.depth==0 || j!=0) point.y+=floor*(1-Mathf.Clamp01(v.y));
                    if(!p.shape.fullSphere) point.y=Mathf.Max(floor,point.y);
                    path.previous[j]=path.live[j]; path.live[j]=point;
                }
            }
        }
        public void ChooseSource(float t,ref DomeRandom random,out float pathChoice,out float u)
        {
            float form=DomeTiming.Progress(t,p.timing.formation);
            float density=p.arcs.density.Evaluate(form);
            int index=(int)(random.Next()*main);
            for(int k=0;k<main;k++)
            {
                if(paths[index].threshold<=density) break;
                index=(index+1)%main;
            }
            pathChoice=(index+.5f)/main;
            float delay=paths[index].threshold*.48f;
            u=random.Next()*Mathf.Clamp01((form-delay)/Mathf.Max(.001f,1-delay));
        }
        public Vector3 Sample(float pathFraction,float u,bool previous=false)
        {
            var path=paths[Mathf.Clamp((int)(pathFraction*main),0,main-1)];
            var line=previous ? path.previous : path.live;
            float k=Mathf.Clamp01(u)*(line.Length-1); int j=Mathf.Min((int)k,line.Length-2);
            return Vector3.Lerp(line[j],line[j+1],k-j);
        }
        public void ResonancePaths(ResonanceRenderer renderer,float t,DomeLayers mask)
        {
            float form=DomeTiming.Progress(t,p.timing.formation);
            if(form<=0 || t>=p.timing.rupture.y) return;
            float density=p.arcs.density.Evaluate(form);
            for(int i=0;i<paths.Length;i++)
            {
                var path=paths[i];
                float delay=path.threshold*.48f;
                float growth=Mathf.Clamp01((form-delay)/(1-delay));
                if(path.depth>0)
                {
                    var parent=paths[path.parent];
                    float attach=path.joint/(float)(parent.live.Length-1);
                    growth=Mathf.Min(growth,Mathf.Clamp01((parent.growth-attach)/Mathf.Max(.04f,1-attach)));
                }
                path.growth=growth;
                var layer=path.depth==0 ? DomeLayers.Currents : DomeLayers.Branches;
                if((mask&layer)==0 || density<path.threshold) continue;
                float energy=Mathf.Clamp01((density-path.threshold)*12+.1f);
                renderer.Channel(path.live,growth,path.depth,path.width/(1+path.depth*.87f),path.phase,energy);
            }
        }
        public void Draw(DomeRibbonBatch batch,float t,DomeLayers layers)
        {
            float flash=DomeTiming.Progress(t,p.timing.ignition), form=DomeTiming.Progress(t,p.timing.formation), release=DomeTiming.Progress(t,p.timing.rupture);
            if(t>=p.timing.ignition.x && flash<1 && (layers&DomeLayers.Ignition)!=0)
                for(int i=0;i<14;i++)
                {
                    float a=i*2.39996f+phaseSeed;
                    var root=GroundPoint(a,.015f,0); var knee=GroundPoint(a+.22f,p.shape.ignitionRadius*(.3f+flash),0);
                    batch.Edge(root,knee,1.7f,(1-flash)*2,0,0,.5f);
                    batch.Edge(knee,GroundPoint(a,p.shape.ignitionRadius*(.6f+flash*2),0),.75f,1-flash,2,.5f,1);
                }
            if((layers&DomeLayers.Ground)!=0)
                for(int w=-1;w<Mathf.Clamp(p.ground.waves,1,6);w++)
                {
                    Vector2 window=w<0 ? p.timing.rupture : p.timing.ground;
                    float u=DomeTiming.Progress(t,window);
                    if(u<=0 || u>=1) continue;
                    float radius=Wave(t,w); var prev=GroundPoint(0,radius,w);
                    for(int j=1;j<=96;j++)
                    {
                        float a=j*(6.283185f/96);
                        var next=GroundPoint(a,radius,w);
                        batch.Edge(prev,next,p.ground.bandWidth/Mathf.Max(.001f,p.arcs.bodyWidth),Mathf.Sin(Mathf.PI*u)*(.78f+.22f*Mathf.Sin(a*11+t*24)),2,j/96f,(j+1)/96f);
                        prev=next;
                    }
                }
            if(form<=0 || release>=1) return;
            float density=p.arcs.density.Evaluate(form);
            for(int i=0;i<paths.Length;i++)
            {
                var path=paths[i];
                float growth=Mathf.Clamp01((form-path.threshold*.48f)/Mathf.Max(.01f,1-path.threshold*.48f));
                if(path.depth>0)
                {
                    var parent=paths[path.parent];
                    float attach=path.joint/(float)(parent.live.Length-1);
                    growth=Mathf.Min(growth,Mathf.Clamp01((parent.growth-attach)/Mathf.Max(.04f,1-attach)));
                }
                path.growth=growth;
                if((layers&(path.depth==0 ? DomeLayers.Currents : DomeLayers.Branches))==0 || density<path.threshold) continue;
                int n=path.live.Length-1;
                float width=path.width/(1+path.depth*1.5f);
                for(int j=0;j<n && j<growth*n;j++)
                {
                    float u=j/(float)n;
                    float region=.5f+.5f*Mathf.Sin(u*15+path.phase*2+i);
                    float death=Mathf.Lerp(1,Mathf.Lerp(.22f,1,region),Mathf.Clamp01(p.arcs.breakup));
                    float fade=1-Mathf.SmoothStep(0,1,release/death);
                    float tip=Mathf.Min(1,growth*n-j);
                    batch.Edge(path.live[j],Vector3.Lerp(path.live[j],path.live[j+1],tip),width*(1-.37f*u)*(.9f+.19f*Mathf.Sin(path.phase+u*17)),fade*Mathf.Min(1,(density-path.threshold)*12+.1f),path.depth==0 ? 0 : 1,u+path.phase,u+path.phase+tip/n);
                }
            }
        }
    }
}
