using System;
using UnityEngine;

namespace ROQUE.ElectroDome
{
    [Serializable]
    public sealed class ResonanceSettings
    {
        [Serializable] public class Discharge
        {
            [Min(0)] public float internalNoise = 1, edgeBreakup = 1, turbulence = 1;
            [Range(0,1)] public float coherence = .74f;
            [Min(0)] public float coronaFalloff = 1.2f, groundGain = 1, ignitionGain = 1;
            public bool microFilaments = true;
        }
        [Serializable] public class Field
        {
            [Min(0)] public float emission = 1.65f, front = 1, rear = .36f, flowSpeed = 1;
            [Min(0)] public float warp = .85f, pulse = 1, turbulence = 1, breakup = 1, activity = 1;
        }
        [Serializable] public class Trails
        {
            public bool enabled = true;
            [Range(0,12)] public int count = 4;
            [Min(0)] public float width = .16f, length = 2.2f, lifetime = .43f, taper = .86f;
            public float curvature = .28f, orbitalSpeed = 7.3f, climb = .75f;
            [Min(0)] public float distortion = .36f, emission = 1.4f, trailLength = .48f;
            [Range(0,12)] public int flecks = 4;
            [ColorUsage(true,true)] public Color tint = new Color(.2f,.77f,1);
        }
        [Serializable] public class Rays
        {
            public bool enabled = true;
            [Range(0,32)] public int count = 9;
            [Range(0,360)] public float arc = 360;
            [Min(0)] public float length = 1.75f, width = .024f, lifetime = .11f, acceleration = .62f;
            [Min(0)] public float taper = 1.6f, emission = 2;
            [ColorUsage(true,true)] public Color tint = new Color(.7f,.93f,1);
        }
        [Serializable] public class Air
        {
            public bool enabled = true;
            [Range(0,200)] public int count = 54;
            [Min(0)] public float opacity = .32f, turbulence = .32f, emission = 1, speed = 1;
            [Min(0)] public float scale = 1.3f, dissipation = 1.4f;
            [ColorUsage(true,true)] public Color tint = new Color(.11f,.36f,.92f);
        }
        [Serializable] public class Optics
        {
            public bool stars = true, glitter = true, streaks = true, hotspots = true, fragments = true;
            [Range(0,150)] public int starCount = 29;
            [Range(0,900)] public int glitterCount = 218;
            [Min(0)] public float particleGain = 1.3f, halo = 1, starSize = .18f, streakLength = .036f;
            [Min(0)] public float glow = 1, hotspotGain = 1.15f, starGain = 1.5f;
            [Range(0,1)] public float translucency = .15f;
        }
        [Serializable] public class Response
        {
            [Min(0)] public float holdAfterRupture = .04f, lightTravel = 1;
            [Range(0,1)] public float lightFlicker = .15f;
            [Min(0)] public float spriteFalloff = 2, highlight = 1, maximumBrightness = 3;
            [Range(0,1)] public float preserveColor = .6f;
            [ColorUsage(true,true)] public Color spriteTint = Color.white;
        }
        [Min(0)] public float power = 1, speed = 1;
        [Min(.001f)] public float scale = 1;
        public Discharge discharge = new Discharge();
        public Field field = new Field();
        public Trails ribbons = new Trails();
        public Rays rays = new Rays();
        public Air atmosphere = new Air();
        public Optics optics = new Optics();
        public Response response = new Response();
    }
}
