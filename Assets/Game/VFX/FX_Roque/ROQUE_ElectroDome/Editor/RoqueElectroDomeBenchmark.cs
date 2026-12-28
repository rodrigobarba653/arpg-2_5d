using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
namespace ROQUE.ElectroDome.Editor
{
    internal static class RoqueElectroDomeBenchmark
    {
        static RoqueElectroDomeEmitter emitter;
        static bool running;
        static string output;
        static int lastFrame, pass, cycle;
        static float start, length;
        static RoqueElectroDomeInstance first, second;
        static ProfilerRecorder draws, allocations;
        static readonly FrameTiming[] timing=new FrameTiming[1];
        struct Sample
        {
            public int pass,cycle,frame,width,height,vertices,particles,lights;
            public double cpu,gpu;
            public long draws,gc,allocated;
            public string stage;
        }
        static readonly List<Sample> rows=new List<Sample>(16384);
        static string metadata,device,quality;
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        internal static bool Running => running;
        internal static void Start(RoqueElectroDomeEmitter source)
        {
            if(running || !EditorApplication.isPlaying || !source || !source.Working || !source.quality || source.speed<=0) return;
            output=EditorUtility.SaveFilePanel("Save frame samples","", "ElectroDome-frames","csv");
            if(string.IsNullOrEmpty(output)) return;
            emitter=source;
            rows.Clear(); metadata=Application.unityVersion; device=Cell(SystemInfo.graphicsDeviceName); quality=Cell(emitter.quality.name);
            draws=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);
            allocations=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
            length=source.Working.Duration/Mathf.Max(.001f,source.speed*(source.useResonance ? source.Working.resonance.speed : 1))+.16f; pass=-1; cycle=0; lastFrame=-1;
            start=Time.time; running=true;
            EditorApplication.update+=Tick; EditorApplication.playModeStateChanged+=Mode;
            AssemblyReloadEvents.beforeAssemblyReload+=Cancel;
        }
        static void Mode(PlayModeStateChange mode) { if(mode==PlayModeStateChange.ExitingPlayMode) Cancel(); }
        static void Cancel() => Finish(false);
        static string Cell(string value) => "\""+value.Replace("\"","'")+"\"";
        static void Fire()
        {
            if(pass<=0) return;
            Vector3 pos=emitter.GetContact(out var normal);
            first=emitter.Spawn(pos,normal,emitter.Working,emitter.power,false,253+cycle);
            if(pass==2) second=emitter.Spawn(pos+Vector3.right*.85f,normal,emitter.Working,emitter.power,false,253+cycle+1);
            if(!first || (pass==2 && !second)) { Debug.LogWarning("ElectroDome benchmark stopped: emitter pool, distance or scene budget rejected an impact."); Cancel(); }
        }
        static bool Live(RoqueElectroDomeInstance item) => item && item.gameObject.activeSelf;
        static string Phase(RoqueElectroDomeInstance fx)
        {
            if(!Live(fx)) return "rest";
            var t=fx.Profile.timing;
            if(fx.Clock>=t.rupture.y) return "residual";
            if(fx.Clock>=t.rupture.x) return "rupture";
            if(fx.Clock>=t.containment.x) return "peak";
            if(fx.Clock>=t.formation.x) return "formation";
            if(fx.Clock>=t.ignition.y) return "ground";
            return "ignition";
        }
        static void Tick()
        {
            if(!running) return;
            if(!emitter || !emitter.isActiveAndEnabled || !Application.isPlaying) { Cancel(); return; }
            if(Time.frameCount==lastFrame || EditorApplication.isPaused) return;
            lastFrame=Time.frameCount;
            if(Time.time-start>=length)
            {
                if(pass<0 || ++cycle>=4) { pass++; cycle=0; }
                if(pass>2) { Finish(true); return; }
                start=Time.time; Fire(); if(!running) return;
            }
            if(pass<0) return;
            FrameTimingManager.CaptureFrameTimings(); bool valid=FrameTimingManager.GetLatestTimings(1,timing)>0;
            int vertices=0,particles=0,lights=0;
            if(Live(first)) { vertices+=first.VertexCount; particles+=first.ParticleCount; lights+=first.ActiveLights; }
            if(Live(second)) { vertices+=second.VertexCount; particles+=second.ParticleCount; lights+=second.ActiveLights; }
            rows.Add(new Sample {pass=pass,cycle=cycle,frame=lastFrame,width=Screen.width,height=Screen.height,
                cpu=valid && timing[0].cpuFrameTime>0 ? timing[0].cpuFrameTime : -1,
                gpu=valid && timing[0].gpuFrameTime>0 ? timing[0].gpuFrameTime : -1,
                draws=draws.Valid ? draws.LastValue : -1,gc=allocations.Valid ? allocations.LastValue : -1,
                vertices=vertices,particles=particles,lights=lights,stage=Phase(first),allocated=UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()});
        }
        static void Finish(bool save)
        {
            if(!running) return;
            running=false; EditorApplication.update-=Tick; EditorApplication.playModeStateChanged-=Mode; AssemblyReloadEvents.beforeAssemblyReload-=Cancel;
            if(Live(first)) first.Release(); if(Live(second)) second.Release(); first=second=null; emitter=null;
            draws.Dispose(); allocations.Dispose();
            if(save)
            {
                using(var file=new StreamWriter(output))
                {
                    file.WriteLine("phase,pass,cycle,frame,unity,width,height,quality,device,cpu_ms,gpu_ms,draw_calls,gc_bytes,fx_vertices,fx_particles,fx_lights,stage,total_allocated_bytes");
                    foreach(var row in rows) file.WriteLine(string.Format(Invariant,"{0},{1},{2},{3},{4},{5},{6},{7},{8},{9:F4},{10:F4},{11},{12},{13},{14},{15},{16},{17}",
                        row.pass==0 ? "baseline" : (row.pass==1 ? "one" : "overlap"),row.pass,row.cycle,row.frame,metadata,
                        row.width,row.height,quality,device,row.cpu,row.gpu,row.draws,row.gc,row.vertices,row.particles,row.lights,row.stage,row.allocated));
                }
                Debug.Log("ElectroDome frame samples saved to "+output);
            }
            rows.Clear();
        }
        [MenuItem("Tools/Roque/ElectroDome/Measure selected emitter in Play Mode")]
        static void Selected()
        {
            var source=Selection.activeGameObject ? Selection.activeGameObject.GetComponent<RoqueElectroDomeEmitter>() : null;
            if(!Application.isPlaying || !source) { Debug.LogWarning("Enter Play Mode and select the ElectroDome emitter to measure."); return; }
            Start(source);
        }
    }
}
