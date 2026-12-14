using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ROQUE.ElectroDome
{
    // Mesh particles carry connected channels. The impact owns every buffer and reuses it across replays.
    internal sealed class ResonanceRenderer
    {
        internal const string Folder = "RoqueElectroDomeV2/";
        readonly Transform root;
        readonly ParticleSystem channels, shell, glow, sparks, air;
        readonly Mesh strips;
        readonly List<Vector3> vertices = new List<Vector3>(8192);
        readonly List<Vector3> normals = new List<Vector3>(8192);
        readonly List<Vector2> uv = new List<Vector2>(8192);
        readonly List<Color32> colors = new List<Color32>(8192);
        readonly List<int> indices = new List<int>(24576);
        readonly ParticleSystem.Particle[] singleton = new ParticleSystem.Particle[1];
        readonly ParticleSystem.Particle[] glints = new ParticleSystem.Particle[1536];
        readonly ParticleSystem.Particle[] mist = new ParticleSystem.Particle[256];
        readonly ParticleSystem.Particle[] streak = new ParticleSystem.Particle[1024];
        readonly Vector3[] curve = new Vector3[129];
        readonly Vector3[] emitters = new Vector3[4];
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock film = new MaterialPropertyBlock();
        readonly ParticleSystemRenderer channelRenderer, shellRenderer, glowRenderer, airRenderer, streakRenderer;
        readonly Vector4[] sources = new Vector4[4];
        readonly Mesh surface;
        Vector3 localCamera;
        RoqueElectroDomeProfile art;
        RoqueElectroDomeField field;
        ResonanceSettings look;
        int glowCount, mistCount, streakCount, limit, faces;
        float time, formation, rupture, release, density, tail, randomPhase;
        bool gentle;
        public int ParticleCount => glowCount + mistCount + streakCount + faces;
        public int VertexCount => vertices.Count + (shellRenderer.enabled ? surface.vertexCount : 0);
        public ResonanceRenderer(Transform parent, Mesh sphere)
        {
            root = parent;
            surface = sphere;
            strips = new Mesh { name = "Resonance paths", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            strips.MarkDynamic();
            channels = Make("Channels",1, out channelRenderer, strips);
            shell = Make("Plasma",1, out shellRenderer, surface);
            glow = Make("Diffraction",glints.Length, out glowRenderer);
            air = Make("Atmosphere",mist.Length, out airRenderer);
            sparks = Make("Streaks",streak.Length, out streakRenderer);
            streakRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            streakRenderer.lengthScale = 1;
            streakRenderer.cameraVelocityScale = 0;
        }
        ParticleSystem Make(string name,int max,out ParticleSystemRenderer renderer,Mesh mesh = null)
        {
            var obj = new GameObject("Resonance " + name) { hideFlags = root.gameObject.hideFlags, layer = root.gameObject.layer };
            obj.transform.SetParent(root,false);
            var ps = obj.AddComponent<ParticleSystem>();
            ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = max;
            main.startSize3D = true;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = mesh ? ParticleSystemRenderMode.Mesh : ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 1;
            renderer.sharedMaterial = Resources.Load<Material>(Folder + name);
            if(mesh)
            {
                renderer.mesh = mesh;
                renderer.alignment = ParticleSystemRenderSpace.Local;
                renderer.enableGPUInstancing = false;
                renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                    ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV });
            }
            return ps;
        }
        static void Ready(ParticleSystem ps,bool enable)
        {
            ps.gameObject.SetActive(enable);
            if(!enable) return;
            ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Play(false);
            ps.Pause(false);
        }
        public void Enable(bool enable)
        {
            Ready(channels,enable); Ready(shell,enable); Ready(glow,enable); Ready(air,enable); Ready(sparks,enable);
        }
        static float Hash(float seed) => Mathf.Repeat(Mathf.Sin(seed*17.138f + 3.73f)*7919.45f,1);
        static float Envelope(float t,float a,float b) => Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-a)/Mathf.Max(.001f,b-a)));
        static ParticleSystem.Particle Point(Vector3 p, Color c,float size,float angle)
        {
            return new ParticleSystem.Particle {
                position=p, startColor=c, startSize3D=Vector3.one*size, startLifetime=3, remainingLifetime=2,
                rotation=angle, randomSeed=13
            };
        }
        void Single(ParticleSystem ps,Vector3 dims)
        {
            var point = Point(Vector3.zero,Color.white,1,0);
            point.startSize3D = dims;
            singleton[0] = point;
            ps.SetParticles(singleton,1);
            faces++;
        }
        // UV.x is signed transverse position. Vertex color stores channel class, temporal energy, local width and spark seed.
        void Strip(Vector3[] line,int count,int kind,float span,float gain,float seed,float cut = 1,float taper = .8f)
        {
            if(count < 2 || gain < .002f || span <= 0 || cut <= 0) return;
            int last = Mathf.Min(count-1,Mathf.CeilToInt((count-1)*cut));
            int begin = vertices.Count;
            Vector3 previous = Vector3.zero;
            float pathLength = 0;
            for(int j=0;j<=last;j++)
            {
                float u = j/(float)(count-1);
                Vector3 center = line[j];
                if(j==last && cut<1) center=Vector3.Lerp(line[j-1],center,cut*(count-1)-(j-1));
                Vector3 tangent = line[Mathf.Min(last,j+1)] - line[Mathf.Max(0,j-1)];
                Vector3 side = Vector3.Cross(tangent,localCamera-center).normalized;
                if(side.sqrMagnitude<.1f) side = j==0 ? Vector3.right : previous;
                if(j>0 && Vector3.Dot(previous,side)<0) side = -side;
                previous = side;
                if(j>0) pathLength += Vector3.Distance(center,line[j-1]);
                float w = .88f + .12f*Mathf.Sin(23*u+seed+time*7);
                if(kind==3) w*=Mathf.Pow(Mathf.Max(.004f,Mathf.Sin(Mathf.PI*u)),taper);
                if(kind==4) w*=Mathf.Pow(1-u,taper);
                if(kind==1) w*=1-.82f*u;
                float alive = 1;
                if(kind<2 && rupture>0)
                {
                    float threshold = 1 - Mathf.Clamp01(art.arcs.breakup)*(.43f+.42f*Mathf.Sin(seed+u*14));
                    alive = 1-Mathf.SmoothStep(0,1,rupture/Mathf.Max(.04f,threshold));
                }
                var packed = new Color32((byte)(kind*40),(byte)(255*Mathf.Clamp01(gain*alive*.25f)),(byte)(255*Mathf.Clamp01(w)),(byte)(Hash(seed)*255));
                Vector3 offset = side*span*.5f;
                vertices.Add(center-offset); vertices.Add(center+offset);
                Vector3 normal=(localCamera-center).normalized;
                normals.Add(normal); normals.Add(normal);
                colors.Add(packed); colors.Add(packed);
                float v = kind>=3 ? u : pathLength;
                uv.Add(new Vector2(kind*4-1,v)); uv.Add(new Vector2(kind*4+1,v));
                if(j==0) continue;
                int k = begin+(j-1)*2;
                indices.Add(k); indices.Add(k+1); indices.Add(k+2);
                indices.Add(k+2); indices.Add(k+1); indices.Add(k+3);
            }
        }
        public void Channel(Vector3[] path,float growth,int depth,float width,float seed,float energy)
        {
            bool branch = depth>0;
            float local = .5f+.5f*Mathf.Sin(seed*14+time*art.arcs.frequency*.71f);
            float heat = gentle ? .8f : Mathf.Lerp(.18f,1.13f,Mathf.SmoothStep(0,1,local));
            float span = Mathf.Max(art.arcs.coronaWidth*2.3f,art.arcs.bodyWidth*3.4f)*width;
            float gain = energy*heat*(branch ? .49f : 1.12f);
            Strip(path,path.Length,branch ? 1 : 0,span,gain,seed,growth);
            if(!branch && look.discharge.microFilaments && growth>.25f && Hash(seed)>.48f)
            {
                int n = path.Length;
                for(int j=0;j<n;j++)
                {
                    float u=j/(float)(n-1);
                    Vector3 side = Vector3.Cross(path[Mathf.Min(n-1,j+1)]-path[Mathf.Max(0,j-1)],Vector3.up).normalized;
                    curve[j] = path[j]+side*(.055f*Mathf.Sin(u*18+seed+time*8)*Mathf.Sin(Mathf.PI*u));
                }
                Strip(curve,n,1,span*.29f,gain*.32f,seed+1,growth);
            }
        }
        public void Filament(Vector3 a,Vector3 b,Vector3 c,float energy)
        {
            curve[0]=a; curve[1]=b; curve[2]=c;
            Strip(curve,3,1,.062f,energy,3);
        }
        void Ground(int samples)
        {
            var g=art.ground;
            for(int wave=-1;wave<Mathf.Clamp(g.waves,1,6);wave++)
            {
                var window=wave<0 ? art.timing.rupture : art.timing.ground;
                float progress=DomeTiming.Progress(time,window);
                float radius=field.Wave(time,wave);
                if(radius<.02f || progress>=1 || progress<=0) continue;
                float gain=Envelope(time,window.x,window.y)*look.discharge.groundGain*(wave<0 ? 1.7f : 1);
                for(int j=0;j<=samples;j++)
                {
                    float a=j*Mathf.PI*2/samples;
                    curve[j]=field.GroundPoint(a,radius,wave)+Vector3.up*.028f;
                }
                Strip(curve,samples+1,2,g.bandWidth*6,gain,wave+randomPhase);
                for(int j=0;j<12;j++)
                {
                    float a=j*2.39996f+randomPhase+wave*.85f;
                    var center=field.GroundPoint(a,radius,wave);
                    float strength=gain*(.55f+.43f*Mathf.Sin(a*3+time*28));
                    Haze(center,.75f+radius*.15f,art.ground.tint,strength*.42f,a);
                    if(j%3==0 && look.optics.hotspots) Star(center,.24f,art.ground.tint,strength,a);
                    for(int k=0;k<8;k++)
                    {
                        float u=k/7f;
                        float turn=.046f*Mathf.Sin(k*2+a)+u*.13f;
                        curve[k]=field.GroundPoint(a+turn,radius*(1-u*.24f),wave)+Vector3.up*.019f;
                    }
                    Strip(curve,8,1,g.bandWidth*2.4f,strength,a);
                }
            }
        }
        void Footprint()
        {
            if(formation<=0 || rupture>=.65f) return;
            float sustain=formation*(1-Mathf.SmoothStep(0,1,rupture/.65f));
            for(int lobe=0;lobe<5;lobe++)
            {
                float start=1.256637f*lobe+time*1.84f+randomPhase;
                for(int j=0;j<=24;j++)
                {
                    float u=j/24f;
                    float angle=start+u*1.13f;
                    float radius=art.shape.radius*(.986f+.018f*Mathf.Sin(7*angle-8*time));
                    curve[j]=field.GroundPoint(angle,radius,0)+Vector3.up*(.025f+.045f*Mathf.Sin(u*Mathf.PI));
                }
                Strip(curve,25,2,.26f,sustain*look.discharge.groundGain*.46f,start);
            }
        }
        void Crown()
        {
            if(formation<.52f || rupture>=.5f) return;
            float phase=Mathf.Clamp01((formation-.52f)/.48f)*(1-rupture*2);
            Vector3 crown=field.Sample(0,Mathf.Clamp01(formation));
            float gain=phase*look.optics.hotspotGain;
            if(look.optics.hotspots)
            {
                Star(crown,1.23f,art.arcs.core,gain*2.3f,.01f);
                Haze(crown,2.44f,art.arcs.body,gain*.8f,randomPhase);
            }
            Burst(crown,art.timing.formation.y,1.58f,randomPhase+2);
            if(!look.optics.glitter) return;
            int count=Mathf.Min(100,Mathf.RoundToInt(look.optics.glitterCount*.34f*density));
            for(int i=0;i<count;i++)
            {
                float u=Mathf.Repeat(Hash(i+4)+time*(.38f+.55f*Hash(i+3)),1);
                float a=i*2.39996f+u*.58f;
                float radius=(.1f+u*1.4f)*Hash(i+7);
                Vector3 pos=crown+new Vector3(radius*Mathf.Cos(a),u*1.86f,radius*Mathf.Sin(a));
                Star(pos,.032f+.074f*Hash(i+17),art.arcs.body,phase*(1-u)*1.7f,i);
            }
        }
        void RibbonLayer()
        {
            var s=look.ribbons;
            if(!s.enabled || time<art.timing.formation.x || rupture>=1) return;
            for(int i=0;i<Mathf.Clamp(s.count,0,12);i++)
            {
                float seed=randomPhase+i*2.39996f;
                float age=(time-art.timing.formation.x-i*.046f)/Mathf.Max(.01f,s.lifetime);
                if(age<0 || age>=1) continue;
                float energy=Mathf.Sin(Mathf.PI*age)*s.emission*(1-rupture);
                int steps=36;
                for(int j=0;j<=steps;j++)
                {
                    float u=j/(float)steps;
                    float a=seed+time*s.orbitalSpeed*(i%2==0 ? 1 : -.78f)+s.length*(u-1)*(1+s.trailLength)+rupture*2;
                    float h=Mathf.Clamp01(.06f+age*s.climb*(.34f+.66f*Hash(seed))+s.curvature*Mathf.Sin(a+seed)*u);
                    float radius=art.shape.radius*Mathf.Sqrt(1-h*h)*(1+.085f*Mathf.Sin(3*a+seed)*s.distortion)+release;
                    curve[j]=new Vector3(Mathf.Cos(a)*radius*art.shape.footprint.x,
                        .04f+h*art.shape.height+release*.38f,Mathf.Sin(a)*radius*art.shape.footprint.y);
                }
                Strip(curve,steps+1,3,s.width,energy,seed,1,s.taper);
                for(int k=0;k<Mathf.Clamp(s.flecks,0,12);k++)
                {
                    int point=steps-1-(k*3)%steps;
                    Star(curve[point]+Vector3.up*(.14f*Hash(seed+k)),.07f,s.tint,.45f*energy,seed+k);
                }
            }
        }
        void Burst(Vector3 origin,float onset,float size,float seed)
        {
            var r=look.rays;
            if(!r.enabled) return;
            float u=(time-onset)/Mathf.Max(.001f,r.lifetime);
            if(u<0 || u>=1) return;
            float gain=r.emission*(1-u)*(gentle ? .45f : 1);
            Star(origin,.84f*size,r.tint,gain,seed);
            int count=Mathf.Clamp(r.count,0,32);
            for(int i=0;i<count;i++)
            {
                float h=Hash(seed+i);
                float a=(i+h*.7f)*Mathf.Deg2Rad*r.arc/count+seed;
                Vector3 direction=new Vector3(Mathf.Cos(a),.14f+.94f*Hash(i+14),Mathf.Sin(a)).normalized;
                float length=r.length*size*(.36f+.9f*h)*Mathf.Pow(.16f+u,r.acceleration);
                for(int j=0;j<6;j++) curve[j]=origin+direction*(length*j/5);
                Strip(curve,6,4,r.width*7,gain*(.43f+.57f*h),seed+i,1,r.taper);
            }
        }
        void Star(Vector3 position,float size,Color color,float power,float seed)
        {
            if(glowCount>=limit || power<.005f || size<=0) return;
            color.a=Mathf.Clamp01(power*.55f);
            glints[glowCount++]=Point(position,color,size,seed*73f+time*9);
        }
        void Haze(Vector3 position,float size,Color color,float opacity,float seed)
        {
            if(!look.atmosphere.enabled || mistCount>=mist.Length || opacity<.002f) return;
            color.a=Mathf.Clamp01(opacity);
            mist[mistCount++]=Point(position,color,size,seed*49f+time*19);
        }
        public void PlasmaShard(Vector3 pos,Vector3 velocity,float size,Color tint,float age,float phase)
        {
            if(mistCount>=mist.Length || age>.86f) return;
            float amount=(1-age)*tint.a;
            Color color=Color.Lerp(tint,art.arcs.branch,.28f+.22f*Mathf.Sin(phase));
            color.a=amount;
            var shard=Point(pos,color,size*(5.5f+2*Mathf.Sin(phase)),phase*34+age*136);
            shard.startSize3D=new Vector3(shard.startSize3D.x,shard.startSize3D.y*(.42f+.025f*velocity.magnitude),1);
            mist[mistCount++]=shard;
        }
        public void Trail(Vector3 pos,Vector3 velocity,float size,Color color)
        {
            if(!look.optics.streaks || streakCount>=streak.Length || velocity.sqrMagnitude<.25f) return;
            var particle=Point(pos,color,size*1.4f,0);
            particle.velocity=velocity;
            streak[streakCount++]=particle;
        }
        void Cloud()
        {
            var s=look.atmosphere;
            var o=look.optics;
            float age=time-art.timing.ground.x;
            if(age<=0 || tail<=0) return;
            float size=Mathf.Lerp(field.Wave(time,0),art.shape.radius,formation);
            int fog=s.enabled ? Mathf.RoundToInt(Mathf.Clamp(s.count,0,200)*density) : 0;
            int stars=o.stars ? Mathf.RoundToInt(Mathf.Clamp(o.starCount,0,150)*density) : 0;
            int glitter=o.glitter ? Mathf.RoundToInt(Mathf.Clamp(o.glitterCount,0,900)*density) : 0;
            var rng=new DomeRandom((int)(randomPhase*3001));
            for(int i=0;i<fog+stars+glitter;i++)
            {
                Vector3 dir=rng.Unit();
                dir.y=Mathf.Abs(dir.y);
                float depth=.4f+.67f*rng.Next();
                float phase=rng.Next()*6.283185f;
                float drift=rng.Next();
                float heat=.5f+.5f*Mathf.Sin(phase+time*(7+drift*6));
                float fade=Mathf.Clamp01(tail*(1+drift*2)-drift*.35f);
                float arrival=Mathf.Clamp01((release/Mathf.Max(.01f,art.shape.finalRadius-art.shape.radius)-drift*.28f)/.72f);
                float expansion=Mathf.SmoothStep(0,1,arrival)*(art.shape.finalRadius-art.shape.radius);
                Vector3 pos=dir*(size*depth+expansion*(.61f+.65f*drift));
                pos.y=dir.y*art.shape.height*formation*depth+release*dir.y*.54f+.08f;
                pos+=new Vector3(Mathf.Sin(phase+age*s.speed),age*(.16f+drift*.34f),Mathf.Cos(phase+age*s.speed))*s.turbulence;
                if(i<fog)
                {
                    float proximity=1/(1+(pos-emitters[i%4]).sqrMagnitude);
                    float opacity=s.opacity*(.25f+heat*.39f+proximity)*Mathf.Pow(fade,s.dissipation);
                    Haze(pos,s.scale*(.54f+depth),s.tint,opacity*Mathf.Clamp01(age*7),phase);
                }
                else if(i<fog+stars)
                {
                    float pulse=gentle ? .46f : Mathf.Pow(heat,5);
                    Star(pos,o.starSize*(.64f+drift),Color.Lerp(art.arcs.body,art.arcs.core,depth*.82f),o.starGain*fade*pulse,phase);
                }
                else Star(pos,.024f+.044f*drift,art.arcs.body,fade*(.12f+heat*.66f),phase);
            }
        }
        public void StartFrame(RoqueElectroDomeInstance fx,RoqueElectroDomeField fieldState,float seconds,Vector3[] hotspots)
        {
            field=fieldState;
            art=fx.Profile;
            look=art.resonance;
            gentle=fx.Gentle;
            randomPhase=field.phaseSeed;
            time=seconds;
            localCamera=fx.TargetCamera ? root.InverseTransformPoint(fx.TargetCamera.transform.position) : Vector3.back*12;
            formation=DomeTiming.Progress(time,art.timing.formation);
            rupture=DomeTiming.Progress(time,art.timing.rupture);
            release=rupture>0 ? field.Wave(time,-1)-art.shape.radius : 0;
            tail=1-DomeTiming.Progress(time,art.timing.residual);
            density=Mathf.Clamp01(fx.Quality.populationScale);
            limit=Mathf.Min(glints.Length,Mathf.Max(12,fx.Quality.particles/2));
            glowCount=mistCount=streakCount=faces=0;
            vertices.Clear(); normals.Clear(); indices.Clear(); uv.Clear(); colors.Clear();
            for(int i=0;i<4;i++)
            {
                emitters[i]=hotspots[i];
                Vector3 w=root.TransformPoint(hotspots[i]);
                sources[i]=new Vector4(w.x,w.y,w.z,Mathf.Max(.01f,art.shape.radius*root.lossyScale.x));
            }
            var mask=fx.Layers;
            var tm=art.timing;
            if((mask&DomeLayers.Ignition)!=0)
            {
                float flash=time<tm.ignition.x ? 0 : 1-DomeTiming.Progress(time,tm.ignition);
                var center=Vector3.up*.11f;
                float gain=look.discharge.ignitionGain*(gentle ? .55f : 1);
                if(flash>0)
                {
                    Star(center,art.shape.ignitionRadius*5,art.arcs.core,flash*gain*2,randomPhase);
                    Haze(center,art.shape.ignitionRadius*7,art.arcs.body,flash*gain,randomPhase);
                    for(int j=0;j<11;j++)
                    {
                        float a=j*2.39996f+randomPhase;
                        for(int k=0;k<7;k++)
                        {
                            float u=k/6f;
                            curve[k]=field.GroundPoint(a+.22f*Mathf.Sin(k*7+a),art.shape.ignitionRadius*u*(3-1.6f*flash),0);
                        }
                        Strip(curve,7,0,.2f,flash*gain,a);
                    }
                }
                Burst(center,tm.ignition.x,1.2f,randomPhase);
            }
            if((mask&DomeLayers.Ground)!=0)
            {
                Ground(Mathf.Clamp(fx.Quality.segments*3,36,128));
                Footprint();
            }
            field.ResonancePaths(this,time,mask);
            if((mask&DomeLayers.Currents)!=0) RibbonLayer();
            if((mask&DomeLayers.Particles)!=0)
            {
                Cloud();
                Crown();
                Burst(hotspots[2],tm.rupture.x,1.6f,randomPhase+5);
                if(look.optics.hotspots && formation>0 && rupture<1)
                    for(int i=0;i<4;i++)
                    {
                        float strength=formation*(1-rupture)*look.optics.hotspotGain;
                        Star(hotspots[i],.54f,art.arcs.core,strength,i);
                        Haze(hotspots[i],1.64f,art.arcs.body,strength*.7f,i);
                    }
            }
        }
        public void Finish(RoqueElectroDomeInstance fx,float power,float depthFade,bool opaque)
        {
            float normalized=Mathf.Clamp01(time/Mathf.Max(.001f,art.timing.rupture.y));
            float dim=Mathf.Pow(2,-fx.Exposure);
            float coronaCompensation=Mathf.LerpUnclamped(1,dim,art.cinematic.coronaCompensation*.22f);
            var arc=art.arcs;
            var opt=look.optics;
            var dis=look.discharge;
            float emission=power*arc.emission.Evaluate(normalized);
            properties.Clear();
            properties.SetColor("_Core",arc.core);
            properties.SetColor("_Body",arc.body);
            properties.SetColor("_Branch",arc.branch);
            properties.SetColor("_Front",art.ground.tint);
            properties.SetColor("_Ribbon",look.ribbons.tint);
            properties.SetColor("_Ray",look.rays.tint);
            float span=Mathf.Max(.001f,Mathf.Max(arc.coronaWidth*2.3f,arc.bodyWidth*3.4f));
            properties.SetVector("_Bands",new Vector4(arc.coreWidth/span,arc.bodyWidth/span,arc.coronaWidth/span,dis.coronaFalloff));
            properties.SetVector("_Energy",new Vector4(arc.coreEmission*emission,arc.bodyEmission*emission,
                arc.coronaEmission*arc.corona.Evaluate(normalized)*opt.glow*emission*coronaCompensation,1-opt.translucency));
            properties.SetVector("_Motion",new Vector4(time,arc.pulseSpeed,arc.pulseLength,gentle ? .25f : 1));
            properties.SetVector("_Storm",new Vector4(dis.internalNoise,dis.edgeBreakup,dis.turbulence,dis.coherence));
            properties.SetVector("_PixelStyle",new Vector4(art.quantization,Mathf.Max(.0001f,art.worldGrid),Mathf.Max(2,art.colorSteps),0));
            Vector3 focus=root.TransformPoint(0,art.shape.height*.35f,0);
            properties.SetVector("_Silhouette",new Vector4(focus.x,focus.y,focus.z,art.shape.height*root.lossyScale.x));
            properties.SetFloat("_EDDepthFade",depthFade);
            channelRenderer.SetPropertyBlock(properties);
            channelRenderer.enabled=indices.Count>0;
            if(channelRenderer.enabled)
            {
                strips.Clear();
                strips.SetVertices(vertices);
                strips.SetNormals(normals);
                strips.SetUVs(0,uv);
                strips.SetColors(colors);
                strips.SetTriangles(indices,0,true);
                channelRenderer.localBounds=strips.bounds;
                Single(channels,Vector3.one);
            }
            properties.SetVector("_Optics",new Vector4(time,opt.particleGain*power,opt.halo,opt.glow));
            glowRenderer.SetPropertyBlock(properties);
            streakRenderer.SetPropertyBlock(properties);
            streakRenderer.velocityScale=opt.streakLength;
            properties.SetVector("_Optics",new Vector4(time,look.atmosphere.emission*power,opt.halo,opt.glow));
            airRenderer.SetPropertyBlock(properties);
            glow.SetParticles(glints,glowCount);
            air.SetParticles(mist,mistCount);
            sparks.SetParticles(streak,streakCount);
            var s=art.membrane;
            var f=look.field;
            shellRenderer.enabled=s.enabled && fx.Quality.membrane && (fx.Layers&DomeLayers.Membrane)!=0 && formation>0 && rupture<1 && s.opacity>0;
            if(!shellRenderer.enabled) return;
            float r=art.shape.radius*art.shape.radiusCurve.Evaluate(formation)+release;
            float h=art.shape.height*art.shape.heightCurve.Evaluate(formation)+release*.68f;
            var dims=new Vector3(r*art.shape.footprint.x,h,r*art.shape.footprint.y);
            film.SetMatrix("_FieldFromWorld",Matrix4x4.Scale(new Vector3(1/Mathf.Max(.001f,dims.x),1/Mathf.Max(.001f,dims.y),1/Mathf.Max(.001f,dims.z)))*root.worldToLocalMatrix);
            film.SetVectorArray("_Electrodes",sources);
            film.SetColor("_Body",arc.body);
            film.SetColor("_Branch",arc.branch);
            film.SetVector("_Film",new Vector4(s.opacity*(1-opt.translucency),s.fresnel,s.noiseScale,s.iridescence));
            film.SetVector("_FilmMotion",new Vector4(time*f.flowSpeed,art.shape.fullSphere ? 1 : 0,
                opaque && fx.Quality.distortion && s.distortion ? s.distortionStrength : 0,rupture));
            film.SetVector("_Surface",new Vector4(f.emission*power,f.front,f.rear,formation));
            film.SetVector("_Pattern",new Vector4(f.warp,f.turbulence,f.breakup,f.activity));
            film.SetFloat("_PulseGain",f.pulse);
            film.SetFloat("_EDDepthFade",depthFade);
            shellRenderer.localBounds=new Bounds(Vector3.zero,dims*3.6f);
            shellRenderer.SetPropertyBlock(film);
            Single(shell,dims);
        }
        public void Dispose() => RoqueElectroDomeInstance.DisposeOwned(strips);
    }
}
