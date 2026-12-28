using System;
using UnityEngine;

namespace ROQUE.ElectroDome
{
    [Flags] public enum DomeLayers { Ignition=1, Ground=2, Currents=4, Branches=8, Membrane=16, Particles=32, Dust=64, Lights=128, Exposure=256, All=511 }
    [Serializable] public class DomeDirection
    {
        [Min(0)] public float violence=1, complexity=1, elegance=1, instability=1, ruptureViolence=1, residualMagic=1, dustReactivity=1;
    }
    [Serializable] public class DomeTiming
    {
        public Vector2 ignition = new Vector2(0,.08f), ground = new Vector2(.04f,.23f);
        public Vector2 formation = new Vector2(.14f,.48f), containment = new Vector2(.42f,.70f);
        public Vector2 rupture = new Vector2(.65f,1.08f), residual = new Vector2(.95f,2.4f);
        public static float Progress(float t, Vector2 w) => Mathf.Clamp01((t-w.x)/Mathf.Max(.001f,w.y-w.x));
        public float End => Mathf.Max(Mathf.Max(residual.y,rupture.y),Mathf.Max(Mathf.Max(formation.y,ground.y),Mathf.Max(containment.y,ignition.y)));
    }
    [Serializable] public class DomeShape
    {
        public float radius=3.5f, height=3, finalRadius=6.5f, ignitionRadius=.32f;
        public Vector2 footprint=Vector2.one;
        public float twist=.58f, asymmetry=.09f, breathing=.04f;
        public bool fullSphere;
        public Vector3 ruptureBias;
        public AnimationCurve radiusCurve=AnimationCurve.EaseInOut(0,.78f,1,1), heightCurve=AnimationCurve.EaseInOut(0,.12f,1,1), expansion=AnimationCurve.EaseInOut(0,0,1,1);
    }
    [Serializable] public class DomeArcs
    {
        [Min(1)] public int primary=32, branches=88;
        [Range(0,3)] public int branchDepth=2;
        public float branchLength=.28f, jaggedness=.065f, vibration=.028f, frequency=16;
        public float coreWidth=.021f, bodyWidth=.055f, coronaWidth=.19f;
        public float coreEmission=4, bodyEmission=2.4f, coronaEmission=.52f;
        public float pulseSpeed=2.8f, pulseLength=.18f, instability=1, breakup=.58f;
        public AnimationCurve density=AnimationCurve.EaseInOut(0,.12f,1,1), emission=AnimationCurve.Linear(0,1,1,.85f), corona=AnimationCurve.Linear(0,.7f,1,1);
        [ColorUsage(true,true)] public Color core=new Color(.9f,1,1), body=new Color(.12f,.64f,1), branch=new Color(.56f,.29f,1);
    }
    [Serializable] public class DomeGround
    {
        [Range(1,6)] public int waves=3;
        public float spacing=.19f, bandWidth=.065f, irregularity=.045f, pressureThickness=.32f;
        public AnimationCurve travel=AnimationCurve.EaseInOut(0,0,1,1);
        [ColorUsage(true,true)] public Color tint=new Color(.22f,.75f,1);
        public bool conform;
        public LayerMask mask=~0;
        [Range(3,25)] public int grid=11;
        public float castRange=3, clearance=.028f;
    }
    [Serializable] public class DomeSkin
    {
        public bool enabled=true, distortion;
        [Range(0,1)] public float opacity=.028f;
        public float fresnel=3.3f, noiseScale=12, iridescence=.38f, distortionStrength=.002f;
    }
    [Serializable] public class DomePopulation
    {
        public bool enabled=true;
        [Min(0)] public int count=48;
        public Vector2 lifetime=new Vector2(.18f,.62f), size=new Vector2(.02f,.07f);
        public float speed=2, lift=1.2f, drag=1.5f, turbulence=.4f, gravity=-1;
        [ColorUsage(true,true)] public Color color=Color.white;
        public AnimationCurve fade=AnimationCurve.EaseInOut(0,1,1,0), sizeOverLife=AnimationCurve.Linear(0,1,1,.35f);
    }
    [Serializable] public class DomeDust
    {
        public DomePopulation motes=new DomePopulation();
        public float radialImpulse=3.6f, verticalImpulse=1.3f, secondaryImpulse=1.4f, opacity=.28f, electricalLight=.85f, spread=1.32f;
        public bool groundCollision=true;
        public AnimationCurve impulse=AnimationCurve.Linear(0,1,1,.45f);
    }
    [Serializable] public class DomeLights
    {
        public bool environment=true, sprites=true, shadows;
        public float intensity=3.5f, range=4.5f, spriteIntensity=2.5f, spriteRim=.65f;
        public uint renderingLayers=1;
        public AnimationCurve energy=AnimationCurve.Linear(0,1,1,.8f), radius=AnimationCurve.Linear(0,.6f,1,1);
        public Gradient color=new Gradient();
    }
    [Serializable] public class DomeCinema
    {
        public bool enabled=true;
        [Range(0,1)] public float darkness=1;
        [Range(-5,0)] public float offsetEV=-1.3f;
        public float maximumEV=2, attack=.12f, recovery=.65f;
        [Range(0,1)] public float ambientMultiplier=.65f, directionalMultiplier=.75f;
        public AnimationCurve response=AnimationCurve.EaseInOut(0,0,1,1);
        public float arcCompensation=.6f, coronaCompensation=.3f, particleCompensation=.4f, lightCompensation=.5f;
    }
    [CreateAssetMenu(menuName="Roque/ElectroDome/Art profile")]
    public class RoqueElectroDomeProfile : ScriptableObject
    {
        public DomeDirection direction=new DomeDirection();
        public ResonanceSettings resonance = new ResonanceSettings();
        public DomeTiming timing=new DomeTiming();
        public DomeShape shape=new DomeShape();
        public DomeGround ground=new DomeGround();
        public DomeArcs arcs=new DomeArcs();
        public DomeSkin membrane=new DomeSkin();
        public DomePopulation impact=new DomePopulation(), wave=new DomePopulation(), surface=new DomePopulation(), fragments=new DomePopulation(), embers=new DomePopulation();
        public DomeDust dust=new DomeDust();
        public bool microArcs=true;
        public float microReach=.65f, softIntersection=.16f;
        public DomeLights lighting=new DomeLights();
        public DomeCinema cinematic=new DomeCinema();
        [Range(0,1)] public float quantization=.15f;
        public float worldGrid=.016f;
        public int colorSteps=18;
        public Material ribbons, sparks, smoke, film;
        static bool ValidNumber(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        static bool Window(Vector2 v) => ValidNumber(v.x) && ValidNumber(v.y) && v.x>=0 && v.y>v.x;
        public string ValidationError()
        {
            if(!ribbons || !sparks || !smoke || !film) return "Assign the four ElectroDome materials.";
            if(!Window(timing.ignition) || !Window(timing.ground) || !Window(timing.formation) ||
                !Window(timing.containment) || !Window(timing.rupture) || !Window(timing.residual))
                return "Each phase needs finite start and end times, with end after start.";
            if(timing.formation.x>=timing.rupture.x) return "Formation must begin before rupture.";
            if(!ValidNumber(shape.radius) || !ValidNumber(shape.finalRadius) || !ValidNumber(shape.height) ||
                shape.radius<=0 || shape.finalRadius<shape.radius || shape.height<=0) return "Check positive field dimensions and outward rupture radius.";
            if(!ValidNumber(Duration)) return "Check particle lifetimes and the cinematic recovery time.";
            return null;
        }
        public float Duration
        {
            get
            {
                float end=Mathf.Max(timing.End,timing.rupture.x+cinematic.recovery+resonance.response.holdAfterRupture);
                if(impact.enabled) end=Mathf.Max(end,timing.ignition.y+impact.lifetime.y);
                if(wave.enabled) end=Mathf.Max(end,timing.ground.y+wave.lifetime.y);
                if(surface.enabled) end=Mathf.Max(end,timing.rupture.x+surface.lifetime.y);
                if(fragments.enabled) end=Mathf.Max(end,timing.rupture.y+fragments.lifetime.y);
                if(embers.enabled) end=Mathf.Max(end,timing.rupture.y+embers.lifetime.y);
                if(dust.motes.enabled) end=Mathf.Max(end,dust.motes.lifetime.y);
                return end;
            }
        }
    }
}
