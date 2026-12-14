using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Profiling;
namespace ROQUE.ElectroDome
{
    public sealed class RoqueElectroDomeInstance : MonoBehaviour
    {
        static readonly ProfilerMarker Simulation=new ProfilerMarker("ROQUE.ElectroDome.Simulate");
        static readonly ProfilerMarker Draw=new ProfilerMarker("ROQUE.ElectroDome.Geometry");
        public const float Step=1f/60;
        public RoqueElectroDomeProfile Profile {get;private set;}
        public RoqueElectroDomeQuality Quality {get;private set;}
        public Camera TargetCamera {get;private set;}
        public float Clock {get;private set;}
        public float Duration => Profile.Duration;
        public bool manual;
        public bool Resonance { get; private set; }
        ResonanceRenderer resonance;
        public int VertexCount => Resonance ? resonance.VertexCount : (batch==null ? 0 : batch.Vertices);
        public int ParticleCount => particles==null ? 0 : particles.Count + (Resonance ? resonance.ParticleCount : 0);
        public int ActiveLights {get;private set;}
        public float Exposure {get;private set;}
        public float SpriteEnergy {get;private set;}
        public Color HotColor {get;private set;}
        public Vector3 HotWorld(int index) => transform.TransformPoint(hotspots[index%hotspots.Length]);
        public int GetDustVectors(Vector3[] points,Vector3[] velocities) => particles.DustVectors(points,velocities);
        public Vector3 GroundFront(float angle,int wave) => transform.TransformPoint(field.GroundPoint(angle,field.Wave(Clock,wave),wave));
        public float FrontRadius => field.Wave(Clock,0);
        public DomeLayers Layers {get;private set;}
        public bool Gentle {get;private set;}
        public event System.Action<int> PhaseStarted;
        bool reduceDark;
        int seed, tick;
        Vector3 previousEye;
        void LateUpdate()
        {
            if(!Resonance || !manual || !TargetCamera) return;
            if((TargetCamera.transform.position-previousEye).sqrMagnitude>.000001f) RenderFrame();
        }
        float speed,power;
        readonly Vector3[] hotspots=new Vector3[8];
        readonly Light[] lights=new Light[8];
        readonly RoqueElectroDomeGround ground=new RoqueElectroDomeGround();
        readonly RoqueElectroDomeField field=new RoqueElectroDomeField();
        RoqueElectroDomeParticles particles;
        DomeRibbonBatch batch;
        MeshRenderer arcs,skin;
        Mesh filmMesh;
        MaterialPropertyBlock block,filmBlock;
        static readonly int Core=Shader.PropertyToID("_Core"),Body=Shader.PropertyToID("_Body"),Branch=Shader.PropertyToID("_Branch"),Front=Shader.PropertyToID("_Front"),
            Widths=Shader.PropertyToID("_Widths"),Energy=Shader.PropertyToID("_Energy"),Pulse=Shader.PropertyToID("_Pulse"),Style=Shader.PropertyToID("_Style"),
            Film=Shader.PropertyToID("_Film"),FilmMotion=Shader.PropertyToID("_FilmMotion");
        GameObject Child(string label)
        {
            var child=new GameObject(label); child.hideFlags=gameObject.hideFlags; child.layer=gameObject.layer;
            child.transform.SetParent(transform,false); return child;
        }
        void Setup()
        {
            if(batch!=null) return;
            var go=Child("Arc ribbons"); batch=new DomeRibbonBatch(go.AddComponent<MeshFilter>()); arcs=go.AddComponent<MeshRenderer>();
            var film=Child("Ionization"); filmMesh=MakeFilm(); film.AddComponent<MeshFilter>().sharedMesh=filmMesh; skin=film.AddComponent<MeshRenderer>();
            arcs.shadowCastingMode=skin.shadowCastingMode=ShadowCastingMode.Off; arcs.receiveShadows=skin.receiveShadows=false;
            particles=new RoqueElectroDomeParticles(transform);
            block=new MaterialPropertyBlock(); filmBlock=new MaterialPropertyBlock();
        }
        static Mesh MakeFilm()
        {
            const int rings=18,sides=48;
            var v=new Vector3[(rings+1)*(sides+1)]; var idx=new int[rings*sides*6]; int k=0;
            for(int y=0;y<=rings;y++) for(int x=0;x<=sides;x++)
            {
                int i=y*(sides+1)+x; float a=x*6.283185f/sides,b=(y/(float)rings-.5f)*Mathf.PI;
                v[i]=new Vector3(Mathf.Cos(a)*Mathf.Cos(b),Mathf.Sin(b),Mathf.Sin(a)*Mathf.Cos(b));
                if(x==sides || y==rings) continue;
                idx[k++]=i; idx[k++]=i+sides+1; idx[k++]=i+1; idx[k++]=i+1; idx[k++]=i+sides+1; idx[k++]=i+sides+2;
            }
            var mesh=new Mesh {name="Ionization field",hideFlags=HideFlags.DontSave}; mesh.vertices=v; mesh.normals=v; mesh.triangles=idx; return mesh;
        }
        public void Begin(RoqueElectroDomeProfile profile,RoqueElectroDomeQuality budget,Camera camera,int randomSeed,float rate,float intensity,
            DomeLayers layers,bool gentle,bool reducedDarkness,bool external,bool useResonance=false)
        {
            Profile=profile; Quality=budget; TargetCamera=camera; seed=randomSeed; speed=Mathf.Max(0,rate); power=Mathf.Max(0,intensity);
            PhaseStarted=null; Layers=layers; Gentle=gentle; reduceDark=reducedDarkness; manual=external;
            Setup(); arcs.sharedMaterial=profile.ribbons; skin.sharedMaterial=profile.film;
            Resonance=useResonance;
            if(Resonance && resonance==null) resonance=new ResonanceRenderer(transform,filmMesh);
            arcs.enabled=!Resonance;
            skin.enabled=false;
            gameObject.SetActive(true);
            resonance?.Enable(Resonance);
            ResetSimulation(); RoqueElectroDomeLighting.Register(this); RenderFrame();
        }
        void ResetSimulation()
        {
            Clock=0; tick=0;
            ground.Prepare(transform,Profile); field.Build(Profile,Quality,seed,ground,Resonance); field.Evaluate(0);
            particles.Reset(Profile,Quality,ground,field,seed,Resonance ? resonance : null); particles.Tick(0,0,Layers);
        }
        public void Seek(float seconds)
        {
            float target=Mathf.Clamp(seconds,0,Duration); int goal=target>=Duration ? Mathf.CeilToInt(target/Step)+1 : Mathf.FloorToInt(target/Step+.0001f);
            using(Simulation.Auto())
            {
                if(goal<tick) ResetSimulation();
                while(tick<goal) { tick++; float t=tick*Step; if(t<=Profile.timing.rupture.y+Step) field.Evaluate(t); particles.Tick(t,Step,Layers); }
                Clock=target;
            }
            RenderFrame();
        }
        public void SeekNormalized(float position) => Seek(Mathf.Clamp01(position)*Duration);
        void Update()
        {
            if(manual || !Application.isPlaying || Profile==null) return;
            float previous=Clock;
            Seek(Clock+Time.deltaTime*speed);
            if(PhaseStarted!=null)
            {
                var w=Profile.timing;
                Notify(0,w.ignition.x,previous); Notify(1,w.ground.x,previous); Notify(2,w.formation.x,previous);
                Notify(3,w.containment.x,previous); Notify(4,w.rupture.x,previous); Notify(5,w.residual.x,previous);
            }
            if(Clock>=Duration) Release();
        }
        void Notify(int phase,float start,float previous)
        {
            if((previous<start || (previous==0 && start==0 && Clock>0)) && Clock>=start) PhaseStarted?.Invoke(phase);
        }
        void RenderFrame()
        {
            var p=Profile; var tm=p.timing; float t=tick*Step;
            float ignition=t<tm.ignition.x ? 0 : 1-DomeTiming.Progress(t,tm.ignition);
            float form=DomeTiming.Progress(t,tm.formation),peak=DomeTiming.Progress(t,tm.containment),rupture=DomeTiming.Progress(t,tm.rupture);
            float groundPulse=t<tm.ground.x ? 0 : Mathf.Sin(Mathf.PI*DomeTiming.Progress(t,tm.ground));
            float storm=form*(1-rupture)*(.78f+.22f*Mathf.Sin(Mathf.PI*peak));
            float energy=Mathf.Max(ignition,Mathf.Max(groundPulse*.72f,storm))+Mathf.Sin(Mathf.PI*rupture)*.8f;
            float tail=t<tm.residual.x ? 0 : (1-DomeTiming.Progress(t,tm.residual))*.09f;
            energy=Mathf.Max(energy,tail)*power;
            var cinema=p.cinematic;
            float hold=Resonance ? p.resonance.response.holdAfterRupture : 0;
            float dark=Mathf.Clamp01((t-tm.ignition.x)/Mathf.Max(.001f,cinema.attack))*(1-Mathf.Clamp01((t-tm.rupture.x-hold)/Mathf.Max(.001f,cinema.recovery)));
            Exposure=cinema.enabled && (Resonance ? TargetCamera!=null : RoqueElectroDomeLighting.CanExpose(TargetCamera)) && (Layers&DomeLayers.Exposure)!=0 ? -Mathf.Min(Mathf.Min(5,Mathf.Abs(cinema.maximumEV)),Mathf.Abs(cinema.offsetEV)*Mathf.Clamp01(cinema.darkness)*cinema.response.Evaluate(dark)*(reduceDark ? .25f : 1)) : 0;
            float gain=Mathf.Pow(2,-Exposure);
            float normalized=Mathf.Clamp01(t/Mathf.Max(.001f,tm.rupture.y));
            bool hasCamera=TargetCamera && TargetCamera.TryGetComponent<UniversalAdditionalCameraData>(out _);
            var cameraData=hasCamera ? TargetCamera.GetUniversalAdditionalCameraData() : null;
            float fadeDistance=cameraData && cameraData.requiresDepthTexture ? Mathf.Max(0,p.softIntersection) : 0;
            bool opaque=cameraData && cameraData.requiresColorTexture;
            if(!Resonance)
            {
                float raw=power*p.arcs.emission.Evaluate(normalized);
                block.SetColor(Core,p.arcs.core); block.SetColor(Body,p.arcs.body); block.SetColor(Branch,p.arcs.branch); block.SetColor(Front,p.ground.tint);
                block.SetVector(Widths,new Vector4(p.arcs.coreWidth,p.arcs.bodyWidth,p.arcs.coronaWidth,0));
                float arcGain=Mathf.LerpUnclamped(1,gain,cinema.arcCompensation);
                block.SetVector(Energy,new Vector4(p.arcs.coreEmission*raw*arcGain,p.arcs.bodyEmission*raw*arcGain,p.arcs.coronaEmission*raw*Mathf.Sqrt(p.direction.elegance)*p.arcs.corona.Evaluate(normalized)*Mathf.LerpUnclamped(1,gain,cinema.coronaCompensation),0));
                block.SetVector(Pulse,new Vector4(t,p.arcs.pulseSpeed,p.arcs.pulseLength,Gentle ? .09f : .55f));
                block.SetVector(Style,new Vector4(p.quantization,p.worldGrid,Mathf.Max(2,p.colorSteps),0)); arcs.SetPropertyBlock(block);
                using(Draw.Auto())
                {
                    batch.Clear(); field.Draw(batch,t,Layers); particles.Micro(batch,t);
                    float extent=Mathf.Abs(p.shape.finalRadius)+Mathf.Abs(p.shape.radius)+Mathf.Abs(p.shape.height)+p.shape.ruptureBias.magnitude*Mathf.Abs(p.shape.finalRadius-p.shape.radius);
                    batch.Upload(Mathf.Max(1,extent)*4*Mathf.Max(1,Mathf.Max(p.shape.footprint.x,p.shape.footprint.y)));
                }
                var s=p.membrane;
                skin.enabled=s.enabled && Quality.membrane && (Layers&DomeLayers.Membrane)!=0 && form>0 && rupture<.97f;
                if(skin.enabled)
                {
                    float r=Mathf.Lerp(p.shape.radius*p.shape.radiusCurve.Evaluate(form),p.shape.finalRadius,p.shape.expansion.Evaluate(rupture));
                    skin.transform.localScale=new Vector3(r*p.shape.footprint.x,p.shape.height*p.shape.heightCurve.Evaluate(form)*(1+rupture*.65f),r*p.shape.footprint.y);
                    filmBlock.SetColor(Body,p.arcs.body*power); filmBlock.SetColor(Branch,p.arcs.branch*power);
                    filmBlock.SetVector(Film,new Vector4(s.opacity*form*(1-rupture),s.fresnel,s.noiseScale,s.iridescence));
                    filmBlock.SetFloat("_EDDepthFade",fadeDistance);
                    filmBlock.SetVector(FilmMotion,new Vector4(t,p.shape.fullSphere ? 1 : 0,s.distortion && Quality.distortion && opaque ? s.distortionStrength : 0,rupture)); skin.SetPropertyBlock(filmBlock);
                }
            }
            var l=p.lighting;
            Color hotColor = l.color.Evaluate(normalized) * p.arcs.body;
            hotColor.a = 1f;
            HotColor = hotColor;
            int n=RoqueElectroDomeLighting.LightBudget(this); float range=Mathf.Max(.01f,l.range*l.radius.Evaluate(normalized)*transform.lossyScale.x);
            bool illuminate=(Layers&DomeLayers.Lights)!=0;
            float brightness=energy*l.energy.Evaluate(normalized)*Mathf.LerpUnclamped(1,gain,cinema.lightCompensation);
            SpriteEnergy=l.sprites && illuminate ? brightness*l.spriteIntensity : 0; ActiveLights=0;
            float travel=Resonance ? p.resonance.response.lightTravel : 1;
            float flicker=Resonance ? Mathf.Clamp01(p.resonance.response.lightFlicker) : .14f;
            for(int i=0;i<8;i++)
            {
                float f=Mathf.Repeat(i*.381966f+t*.47f+field.phaseSeed,.999f);
                // Track a stable meridian; travel is continuous along it.
                float path=Mathf.Repeat(i*.381966f+field.phaseSeed,.999f);
                var target=field.Sample(path,(.5f+.45f*Mathf.Sin(t*4*travel+i))*form);
                if(Resonance && i==0) target=field.Sample(0,form);
                var front=field.GroundPoint(i*2.39996f+field.phaseSeed+t*.5f,field.Wave(t,rupture>0 ? -1 : 0),0);
                target=Vector3.Lerp(front,target,form*(1-rupture)); target.y+=.15f+.16f*f;
                hotspots[i]=target;
                if(i>=n || !illuminate || !l.environment || brightness<.004f) { if(lights[i]) lights[i].enabled=false; continue; }
                if(!lights[i]) { lights[i]=Child("Electrical hotspot").AddComponent<Light>(); lights[i].type=LightType.Point; }
                var light=lights[i]; light.enabled=true; light.transform.localPosition=target;
                light.intensity=l.intensity*brightness*Mathf.Max(0,1-flicker+flicker*Mathf.Sin(i+t*(Gentle ? 2 : 12)))/Mathf.Sqrt(Mathf.Max(1,n));
                light.color=HotColor; light.range=range; light.shadows=l.shadows ? LightShadows.Soft : LightShadows.None; light.renderingLayerMask=unchecked((int)l.renderingLayers); ActiveLights++;
            }
            if(Resonance)
            {
                if(TargetCamera) previousEye=TargetCamera.transform.position;
                using(Draw.Auto()) resonance.StartFrame(this,field,t,hotspots);
            }
            particles.Render(Mathf.LerpUnclamped(1,gain,cinema.particleCompensation)*power,illuminate ? energy*Mathf.LerpUnclamped(1,gain,cinema.lightCompensation) : 0,hotspots[0],Gentle,fadeDistance,t);
            if(Resonance)
            {
                using(Draw.Auto())
                {
                    particles.Micro(null,t);
                    resonance.Finish(this,power*Mathf.LerpUnclamped(1,gain,cinema.arcCompensation*.23f),fadeDistance,opaque);
                }
            }
        }
        public void Release() { if(gameObject.activeSelf) gameObject.SetActive(false); }
        void OnDisable() { RoqueElectroDomeLighting.Unregister(this); Exposure=0; SpriteEnergy=0; PhaseStarted=null; }
        public static void DisposeOwned(Object obj)
        {
            if(!obj) return;
            if(Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
        }
        void OnDestroy() { resonance?.Dispose(); if(batch!=null) DisposeOwned(batch.mesh); DisposeOwned(filmMesh); }
    }
}
