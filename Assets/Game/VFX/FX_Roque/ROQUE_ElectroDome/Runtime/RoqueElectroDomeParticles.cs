using UnityEngine;
using UnityEngine.Rendering;
namespace ROQUE.ElectroDome
{
    internal sealed class RoqueElectroDomeParticles
    {
        struct Mote
        {
            public Vector3 pos, velocity;
            public float age, life, size, phase;
            public int kind, fronts;
        }
        ResonanceRenderer resonance;
        Material motesMaterial, dustMaterial;
        readonly ParticleSystem hot, dust;
        readonly ParticleSystemRenderer hotRenderer,dustRenderer;
        readonly MaterialPropertyBlock hotBlock=new MaterialPropertyBlock(), dustBlock=new MaterialPropertyBlock();
        static readonly int Gain=Shader.PropertyToID("_ParticleGain"), Soft=Shader.PropertyToID("_EDDepthFade");
        readonly DomePopulation[] populations=new DomePopulation[6];
        readonly int[] emitted=new int[6];
        Mote[] live;
        ParticleSystem.Particle[] hotBuffer,dustBuffer;
        int count, capacity;
        public int Count => count;
        DomeRandom random;
        RoqueElectroDomeProfile p;
        RoqueElectroDomeQuality q;
        RoqueElectroDomeGround ground;
        RoqueElectroDomeField field;
        public RoqueElectroDomeParticles(Transform root)
        {
            hot=Create(root,"Current fragments"); dust=Create(root,"Pressure dust"); hotRenderer=hot.GetComponent<ParticleSystemRenderer>(); dustRenderer=dust.GetComponent<ParticleSystemRenderer>();
        }
        static ParticleSystem Create(Transform root,string name)
        {
            var go=new GameObject(name); go.hideFlags=root.gameObject.hideFlags; go.layer=root.gameObject.layer; go.transform.SetParent(root,false);
            var ps=go.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main; main.playOnAwake=false; main.loop=false; main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.scalingMode=ParticleSystemScalingMode.Hierarchy;
            var emission=ps.emission; emission.enabled=false;
            var renderer=ps.GetComponent<ParticleSystemRenderer>(); renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false; renderer.renderMode=ParticleSystemRenderMode.Billboard;
            renderer.maxParticleSize=.3f;
            return ps;
        }
        public void Reset(RoqueElectroDomeProfile profile,RoqueElectroDomeQuality budget,RoqueElectroDomeGround terrain,RoqueElectroDomeField paths,int seed,ResonanceRenderer v2)
        {
            resonance=v2; p=profile; q=budget; ground=terrain; field=paths; random=new DomeRandom(seed+373);
            capacity=Mathf.Clamp(q.particles,32,4096); count=0;
            if(live==null || live.Length<capacity)
            {
                live=new Mote[capacity]; hotBuffer=new ParticleSystem.Particle[capacity]; dustBuffer=new ParticleSystem.Particle[capacity];
            }
            populations[0]=p.impact; populations[1]=p.wave; populations[2]=p.surface;
            populations[3]=p.fragments; populations[4]=p.embers; populations[5]=p.dust.motes;
            System.Array.Clear(emitted,0,emitted.Length);
            if(v2!=null && !motesMaterial)
            {
                motesMaterial=Resources.Load<Material>(ResonanceRenderer.Folder+"Motes");
                dustMaterial=Resources.Load<Material>(ResonanceRenderer.Folder+"Dust");
            }
            Configure(hot,v2!=null ? motesMaterial : p.sparks,capacity);
            Configure(dust,v2!=null ? dustMaterial : p.smoke,capacity);
        }
        static void Configure(ParticleSystem system,Material material,int max)
        {
            system.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=system.main; main.maxParticles=max;
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial=material;
            system.Play(false); system.Pause(false);
        }
        void Emit(int kind,float t,float dt)
        {
            if(count>=capacity) return;
            var spec=populations[kind]; float a=random.Next()*6.283185f;
            var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            var pos=Vector3.zero; var inherited=Vector3.zero;
            switch(kind)
            {
                case 0: pos=radial*p.shape.ignitionRadius*random.Next(); pos.y=ground.Height(pos.x,pos.z); break;
                case 1: int w=(int)(random.Next()*Mathf.Clamp(p.ground.waves,1,6)); pos=field.GroundPoint(a,field.Wave(t,w),w); break;
                case 2: case 3: case 4:
                    field.ChooseSource(t,ref random,out float path,out float u);
                    pos=field.Sample(path,u);
                    if(kind>=3) inherited=Vector3.ClampMagnitude((pos-field.Sample(path,u,true))/Mathf.Max(.001f,dt),30);
                    if(resonance!=null && kind==3 && p.membrane.enabled && q.membrane && random.Next()<.32f)
                    {
                        Vector3 normal=random.Unit();
                        normal.y=Mathf.Abs(normal.y);
                        float release=field.Wave(t,-1)-p.shape.radius;
                        float previous=field.Wave(t-dt,-1)-p.shape.radius;
                        Vector3 stride=new Vector3(normal.x*p.shape.footprint.x,normal.y*.68f,normal.z*p.shape.footprint.y);
                        pos=new Vector3(normal.x*p.shape.radius*p.shape.footprint.x,normal.y*p.shape.height,
                            normal.z*p.shape.radius*p.shape.footprint.y)+stride*release;
                        inherited=stride*((release-previous)/Mathf.Max(.001f,dt));
                    }
                    radial=pos.normalized; break;
                case 5: pos=radial*Mathf.Sqrt(random.Next())*p.shape.radius*p.dust.spread;
                    pos.y=ground.Height(pos.x,pos.z)+random.Next()*.08f; break;
            }
            if(kind==3) inherited*=p.direction.ruptureViolence;
            live[count++]=new Mote { kind=kind,pos=pos,velocity=inherited+radial*(spec.speed*random.Next())+Vector3.up*spec.lift*random.Next(),
                size=Mathf.Lerp(spec.size.x,spec.size.y,random.Next()),life=Mathf.Max(.02f,Mathf.Lerp(spec.lifetime.x,spec.lifetime.y,random.Next())),phase=a };
        }
        void Population(int kind,float fraction,float t,float dt,bool enabled)
        {
            if(!enabled || !populations[kind].enabled) return;
            int target=Mathf.Min(capacity,Mathf.RoundToInt(populations[kind].count*(kind==4 ? p.direction.residualMagic : 1)*q.populationScale*Mathf.Clamp01(fraction)));
            while(emitted[kind]<target) { Emit(kind,t,dt); emitted[kind]++; }
        }
        public void Tick(float t,float dt,DomeLayers layers)
        {
            var times=p.timing;
            bool sparks=(layers&DomeLayers.Particles)!=0;
            Population(5,1,t,dt,(layers&DomeLayers.Dust)!=0);
            Population(0,t>=times.ignition.x ? 1 : 0,t,dt,sparks);
            Population(1,DomeTiming.Progress(t,times.ground),t,dt,sparks);
            Population(2,DomeTiming.Progress(t,new Vector2(times.formation.x,times.rupture.x)),t,dt,sparks);
            Population(3,DomeTiming.Progress(t,times.rupture),t,dt,sparks && (resonance==null || p.resonance.optics.fragments));
            Population(4,DomeTiming.Progress(t,new Vector2(Mathf.Min(times.residual.x,times.rupture.y-.001f),times.rupture.y)),t,dt,sparks);
            for(int i=count-1;i>=0;i--)
            {
                var m=live[i]; m.age+=dt;
                if(m.age>=m.life) { live[i]=live[--count]; continue; }
                var spec=populations[m.kind];
                if(m.kind==5) ApplyFronts(ref m,t,dt);
                float k=m.phase+m.age*3.1f;
                var curl=new Vector3(Mathf.Sin(k+m.pos.z),Mathf.Cos(k*.7f+m.pos.x),Mathf.Sin(k*1.3f-m.pos.x));
                m.velocity=(m.velocity+(curl*spec.turbulence*(1-m.age/m.life)+Vector3.up*spec.gravity)*dt)/(1+Mathf.Max(0,spec.drag)*dt);
                m.pos+=m.velocity*dt;
                if(m.kind==5 && p.dust.groundCollision)
                {
                    float floor=ground.Height(m.pos.x,m.pos.z);
                    if(m.pos.y<floor) { m.pos.y=floor; m.velocity.y=Mathf.Max(0,m.velocity.y); }
                }
                live[i]=m;
            }
        }
        void ApplyFronts(ref Mote m,float t,float dt)
        {
            float angle=Mathf.Atan2(m.pos.z,m.pos.x);
            var radial=new Vector3(m.pos.x,0,m.pos.z); float dist=radial.magnitude;
            var before=m.pos-m.velocity*dt;
            float lastDist=new Vector2(before.x,before.z).magnitude;
            for(int w=-1;w<Mathf.Clamp(p.ground.waves,1,6);w++)
            {
                int bit=1<<(w+1);
                var window=w<0 ? p.timing.rupture : p.timing.ground;
                if((m.fronts&bit)!=0 || t<window.x || t-dt>window.y) continue;
                float contour=field.Contour(angle,w);
                float left=field.Wave(t-dt,w)*contour, right=field.Wave(t,w)*contour;
                float band=Mathf.Max(.001f,p.ground.pressureThickness*.5f);
                if(right<=left || lastDist<left-band || dist>right+band) continue;
                m.fronts|=bit;
                float strength=p.direction.dustReactivity*p.dust.impulse.Evaluate(Mathf.Clamp01(dist/Mathf.Max(.01f,p.shape.finalRadius)))*(w<0 ? p.dust.secondaryImpulse : 1f/(w+1));
                m.velocity+=(radial.normalized*p.dust.radialImpulse+Vector3.up*p.dust.verticalImpulse)*strength;
            }
        }
        public void Render(float compensation,float light,Vector3 hotspot,bool gentle,float fadeDistance,float t)
        {
            int h=0,d=0;
            float headroom=1;
            for(int j=0;j<5;j++) headroom=Mathf.Max(headroom,populations[j].color.maxColorComponent);
            if(resonance!=null)
            {
                var opt=p.resonance.optics;
                hotBlock.SetVector("_Optics",new Vector4(t,opt.particleGain,opt.halo,opt.glow));
                dustBlock.SetVector("_Optics",new Vector4(t,1,1,1));
            }
            hotBlock.SetFloat(Gain,headroom*compensation); hotBlock.SetFloat(Soft,fadeDistance); hotRenderer.SetPropertyBlock(hotBlock);
            dustBlock.SetFloat(Gain,1); dustBlock.SetFloat(Soft,fadeDistance); dustRenderer.SetPropertyBlock(dustBlock);
            for(int i=0;i<count;i++)
            {
                var m=live[i]; var spec=populations[m.kind]; float u=m.age/m.life;
                Color tint=spec.color;
                float flicker=gentle ? 1 : .86f+.14f*Mathf.Sin(m.phase*18+m.age*19);
                if(m.kind==5)
                {
                    tint=Color.Lerp(tint,p.arcs.body,Mathf.Clamp01(light*p.dust.electricalLight/(1+(m.pos-hotspot).sqrMagnitude)));
                    tint.a*=p.dust.opacity;
                }
                else tint*=flicker/headroom;
                tint.a=Mathf.Clamp01((m.kind==5 ? tint.a : 1)*spec.fade.Evaluate(u));
                var part=new ParticleSystem.Particle { position=m.pos,velocity=m.velocity,startSize=m.size*spec.sizeOverLife.Evaluate(u),startColor=tint,
                    rotation=m.phase*57.3f+m.age*21,startLifetime=m.life,remainingLifetime=m.life-m.age,randomSeed=(uint)(1+m.phase*10000) };
                if(resonance!=null)
                {
                    if(m.kind==0 || m.kind==1 || m.kind==3) resonance.Trail(m.pos,m.velocity,part.startSize,tint);
                    float size=part.startSize;
                    if(m.kind==3) resonance.PlasmaShard(m.pos,m.velocity,size,tint,u,m.phase);
                    if(m.kind==5) part.startSize=size*1.85f;
                    else
                    {
                        part.startSize=size*(m.kind==4 ? 2.3f : 1.65f);
                        float pulse=gentle ? 0 : Mathf.Pow(.5f+.5f*Mathf.Sin(m.phase*13+t*23),6);
                        Color hotColor=Color.Lerp(tint,p.arcs.core,.54f*pulse);
                        hotColor.a=tint.a;
                        part.startColor=hotColor;
                    }
                }
                if(m.kind==5) dustBuffer[d++]=part; else hotBuffer[h++]=part;
            }
            hot.SetParticles(hotBuffer,h); dust.SetParticles(dustBuffer,d);
        }
        public int DustVectors(Vector3[] points,Vector3[] velocities)
        {
            int n=0, limit=Mathf.Min(points.Length,velocities.Length);
            for(int i=0;i<count && n<limit;i++)
                if(live[i].kind==5 && live[i].fronts!=0) { points[n]=live[i].pos; velocities[n++]=live[i].velocity; }
            return n;
        }
        public void Micro(DomeRibbonBatch batch,float t)
        {
            if(!p.microArcs || t<p.timing.residual.x || t>p.timing.residual.y) return;
            int drawn=0,limit=Mathf.Clamp(q.microArcs,0,24);
            for(int i=0;i<count && drawn<limit;i++)
            {
                var a=live[i]; if(a.kind!=4 || Mathf.Sin(a.phase+t*11)<.65f) continue;
                for(int j=i+1;j<Mathf.Min(count,i+9);j++)
                {
                    var b=live[j]; if(b.kind!=4 || (a.pos-b.pos).sqrMagnitude>p.microReach*p.microReach) continue;
                    var mid=(a.pos+b.pos)*.5f+Vector3.up*.033f;
                    float e=.35f*(1-a.age/a.life);
                    if(resonance!=null) resonance.Filament(a.pos,mid,b.pos,e);
                    else { batch.Edge(a.pos,mid,.3f,e,1,0,.5f); batch.Edge(mid,b.pos,.22f,e,1,.5f,1); }
                    drawn++; break;
                }
            }
        }
    }
}
