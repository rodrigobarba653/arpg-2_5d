using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace ROQUE.ElectroDome
{
    public static class RoqueElectroDomeLighting
    {
        const int MaxSources=12;
        static readonly List<RoqueElectroDomeInstance> requests=new List<RoqueElectroDomeInstance>(12);
        static readonly Vector4[] positions=new Vector4[MaxSources], colors=new Vector4[MaxSources];
        static readonly int Positions=Shader.PropertyToID("_RoqueEDPositions"),Colors=Shader.PropertyToID("_RoqueEDColors"),Count=Shader.PropertyToID("_RoqueEDCount");
        static Volume temporary;
        static Mesh fullscreen;
        static Material exposure;
        static readonly MaterialPropertyBlock sceneBlock=new MaterialPropertyBlock();
        static readonly int SceneMultiplier=Shader.PropertyToID("_SceneMultiplier");

        internal static RoqueElectroDomeInstance Nearest(Vector3 point)
        {
            RoqueElectroDomeInstance best=null;
            float nearest=float.PositiveInfinity;
            foreach(var fx in requests)
            {
                if(!fx || !fx.Resonance || fx.SpriteEnergy<=0) continue;
                float distance=(fx.transform.position-point).sqrMagnitude;
                if(distance>=nearest) continue;
                nearest=distance;
                best=fx;
            }
            return best;
        }
        static void Darken(Camera camera,int layer,float ev)
        {
            if(!exposure) exposure=Resources.Load<Material>(ResonanceRenderer.Folder+"Exposure");
            if(!exposure) return;
            if(!fullscreen)
            {
                fullscreen=new Mesh { name="Resonance scene multiplier",hideFlags=HideFlags.HideAndDontSave };
                fullscreen.vertices=new [] {new Vector3(-1,-1,0),new Vector3(3,-1,0),new Vector3(-1,3,0)};
                fullscreen.triangles=new [] {0,1,2};
            }
            float value=Mathf.Pow(2,Mathf.Clamp(ev,-5,0));
            if(QualitySettings.activeColorSpace==ColorSpace.Gamma) value=Mathf.LinearToGammaSpace(value);
            sceneBlock.SetFloat(SceneMultiplier,value);
            var bounds=new Bounds(camera.transform.position,Vector3.one*camera.farClipPlane*2);
            var rp=new RenderParams(exposure) { camera=camera,layer=layer,worldBounds=bounds,matProps=sceneBlock,
                shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false };
            Graphics.RenderMesh(rp,fullscreen,0,Matrix4x4.identity);
        }
        static VolumeProfile profile;
        static ColorAdjustments adjustments;
        static VolumeStack baseline;
        internal static int Active => requests.Count;
        internal static int LightBudget(RoqueElectroDomeInstance current)
        {
            int left=12;
            foreach(var owner in requests)
            {
                if(!owner || !owner.Profile.lighting.environment || (owner.Layers&DomeLayers.Lights)==0) continue;
                int share=Mathf.Min(left,Mathf.Clamp(owner.Quality.lights,0,8));
                if(owner==current) return share;
                left-=share;
            }
            return 0;
        }
        internal static void Register(RoqueElectroDomeInstance fx)
        {
            if(requests.Contains(fx)) return;
            if(requests.Count==0) { RenderPipelineManager.beginCameraRendering+=BeginCamera; RenderPipelineManager.endCameraRendering+=EndCamera; }
            requests.Add(fx);
        }
        internal static void Unregister(RoqueElectroDomeInstance fx)
        {
            if(!requests.Remove(fx) || requests.Count!=0) return;
            Clear();
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            requests.Clear(); RenderPipelineManager.beginCameraRendering-=BeginCamera; RenderPipelineManager.endCameraRendering-=EndCamera;
            Shader.SetGlobalInteger(Count,0);
            if(temporary) { temporary.weight=0; RoqueElectroDomeInstance.DisposeOwned(temporary.gameObject); }
            if(profile) RoqueElectroDomeInstance.DisposeOwned(profile);
            if(adjustments) RoqueElectroDomeInstance.DisposeOwned(adjustments);
            if(baseline!=null && VolumeManager.instance.isInitialized) VolumeManager.instance.DestroyStack(baseline);
            if(fullscreen) RoqueElectroDomeInstance.DisposeOwned(fullscreen);
            fullscreen=null;
            baseline=null; adjustments=null; temporary=null; profile=null;
        }
        // Optional contract for the game's existing day/night or lighting owner.
        public static Vector2 EnvironmentMultipliers(Camera camera)
        {
            Vector2 value=Vector2.one;
            foreach(var fx in requests)
            {
                if(!fx || fx.TargetCamera!=camera || fx.Exposure>=0) continue;
                var c=fx.Profile.cinematic; float w=Mathf.Clamp01(-fx.Exposure/Mathf.Max(.001f,Mathf.Abs(c.offsetEV)));
                value.x=Mathf.Min(value.x,Mathf.Lerp(1,c.ambientMultiplier,w)); value.y=Mathf.Min(value.y,Mathf.Lerp(1,c.directionalMultiplier,w));
            }
            return value;
        }
        public static bool CanExpose(Camera cam)
        {
            return cam && cam.TryGetComponent<UniversalAdditionalCameraData>(out var data) && data.renderPostProcessing &&
                data.renderType==CameraRenderType.Base && data.volumeLayerMask.value!=0 && data.volumeStack==null &&
                GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset;
        }
        static void BeginCamera(ScriptableRenderContext context,Camera cam)
        {
            if(temporary) temporary.weight=0;
            float ev=0; int n=0; int v2Layer=-1;
            foreach(var fx in requests)
            {
                if(!fx || (cam.cullingMask&(1<<fx.gameObject.layer))==0) continue;
                if(fx.TargetCamera==cam && fx.Exposure<ev)
                {
                    ev=fx.Exposure;
                    v2Layer=fx.Resonance ? fx.gameObject.layer : -1;
                }
                if(fx.TargetCamera && fx.TargetCamera!=cam && (cam.cameraType==CameraType.Preview || fx.TargetCamera.cameraType==CameraType.Preview)) continue;
                if(fx.SpriteEnergy<=0) continue;
                int sources=Mathf.Clamp(fx.Quality.lights,1,4);
                for(int j=0;j<sources && n<MaxSources;j++,n++)
                {
                    Vector3 v=fx.HotWorld(j); float range=fx.Profile.lighting.range*fx.transform.lossyScale.x;
                    positions[n]=new Vector4(v.x,v.y,v.z,Mathf.Max(.01f,range));
                    var color=fx.HotColor*(fx.SpriteEnergy/sources);
                    colors[n]=new Vector4(color.r,color.g,color.b,fx.Profile.lighting.spriteRim);
                }
            }
            Shader.SetGlobalInteger(Count,n);
            if(n>0) { Shader.SetGlobalVectorArray(Positions,positions); Shader.SetGlobalVectorArray(Colors,colors); }
            if(v2Layer>=0 && ev<-.0001f)
            {
                Darken(cam,v2Layer,ev);
                return;
            }
            if(ev>=-.0001f || !cam.TryGetComponent<UniversalAdditionalCameraData>(out var data) || !data.renderPostProcessing || data.renderType!=CameraRenderType.Base) return;
            var manager=VolumeManager.instance;
            if(!manager.isInitialized || data.volumeLayerMask.value==0 || data.volumeStack!=null) return;
            if(!temporary)
            {
                var go=new GameObject("ElectroDome • temporary exposure") {hideFlags=HideFlags.HideAndDontSave};
                temporary=go.AddComponent<Volume>(); temporary.weight=0; temporary.isGlobal=true; temporary.priority=float.MaxValue;
                profile=ScriptableObject.CreateInstance<VolumeProfile>(); profile.hideFlags=HideFlags.HideAndDontSave;
                adjustments=profile.Add<ColorAdjustments>(false); adjustments.postExposure.overrideState=true;
                temporary.sharedProfile=profile; baseline=manager.CreateStack();
            }
            // Keep our own volume at zero during the baseline evaluation, even across overlapping shots.
            int mask=data.volumeLayerMask.value; int layer=0; while((mask&(1<<layer))==0 && layer<31) layer++;
            if(temporary.gameObject.layer!=layer)
            {
                temporary.enabled=false; temporary.gameObject.layer=layer; temporary.enabled=true;
            }
            manager.Update(baseline,data.volumeTrigger ? data.volumeTrigger : cam.transform,data.volumeLayerMask);
            adjustments.postExposure.value=baseline.GetComponent<ColorAdjustments>().postExposure.value+Mathf.Clamp(ev,-5,0); temporary.weight=1;
        }
        static void EndCamera(ScriptableRenderContext context,Camera cam) { if(temporary) temporary.weight=0; Shader.SetGlobalInteger(Count,0); }
    }
}
