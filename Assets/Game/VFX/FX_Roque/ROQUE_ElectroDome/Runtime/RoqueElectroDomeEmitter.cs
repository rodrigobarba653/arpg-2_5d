using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace ROQUE.ElectroDome
{
    [DisallowMultipleComponent]
    public sealed class RoqueElectroDomeEmitter : MonoBehaviour
    {
        public RoqueElectroDomeProfile profile;
        public bool useResonance=true;
        public RoqueElectroDomeProfile resonanceProfile;
        public bool useOriginalTuning;
        [System.NonSerialized] public bool loopPreview;
        [System.NonSerialized] public float loopGap=.38f;
        [System.NonSerialized] public bool freezePreview;
        [System.NonSerialized] public bool compareOriginal;
        [System.NonSerialized] public float normalizedTime;
        [System.NonSerialized] public bool shortcutEnabled;
        [System.NonSerialized] public KeyCode shortcut=KeyCode.F8;
        [System.NonSerialized] public bool capturing;
        RoqueElectroDomeProfile working, originalSource;
        RoqueElectroDomeInstance preview;
        float wait;
        bool replay;
        Vector3 testPoint, testNormal;
        public RoqueElectroDomeInstance Preview => preview;
        public float TestSpeed => speed*(useResonance && !compareOriginal && working ? working.resonance.speed : 1);
        readonly List<RoqueElectroDomeProfile> retired = new List<RoqueElectroDomeProfile>();
        public RoqueElectroDomeProfile Source
        {
            get
            {
                if(!useResonance || useOriginalTuning) return profile;
                if(resonanceProfile) return resonanceProfile;
                return Resources.Load<RoqueElectroDomeProfile>(ResonanceRenderer.Folder+"JYN Thunder God V2 Resonance");
            }
        }
        public RoqueElectroDomeProfile Working
        {
            get
            {
                var source=Source;
                if(!source || !Application.isPlaying) return source;
                if(!working || originalSource!=source)
                {
                    StopPreview();
                    if(working) retired.Add(working);
                    originalSource=source;
                    working=Instantiate(source);
                    working.hideFlags=HideFlags.HideAndDontSave;
                    working.name=source.name+" (temporary)";
                }
                return working;
            }
        }
        void ReleaseWorking()
        {
            foreach(var previous in retired) RoqueElectroDomeInstance.DisposeOwned(previous);
            retired.Clear();
            RoqueElectroDomeInstance.DisposeOwned(working);
            working=null; originalSource=null;
        }
        void Awake()
        {
            if(!quality) quality=Resources.Load<RoqueElectroDomeQuality>(ResonanceRenderer.Folder+"High V2");
        }
        public void PlayPreview()
        {
            StopPreview();
            var art=Working;
            if(!art || !quality || !isActiveAndEnabled) return;
            testPoint=GetContact(out testNormal);
            normalizedTime=0;
            freezePreview=false;
            replay=true;
            ApplyPreview();
        }
        public void ApplyPreview()
        {
            var art=compareOriginal && profile ? profile : Working;
            if(!art || !quality || !isActiveAndEnabled || !Application.isPlaying) return;
            if(!preview)
            {
                var go=new GameObject("ElectroDome • in-game test") {hideFlags=HideFlags.HideAndDontSave,layer=gameObject.layer};
                go.SetActive(false);
                SceneManager.MoveGameObjectToScene(go,gameObject.scene);
                preview=go.AddComponent<RoqueElectroDomeInstance>();
                testPoint=GetContact(out testNormal);
            }
            if(art.ValidationError()!=null || !art.ribbons || !art.film) { preview.Release(); return; }
            var cam=effectCamera ? effectCamera : Camera.main;
            preview.transform.SetPositionAndRotation(testPoint+testNormal*surfaceOffset,alignToSurface ? Quaternion.FromToRotation(Vector3.up,testNormal) : Quaternion.identity);
            bool v2=useResonance && !compareOriginal;
            preview.transform.localScale=Vector3.one*Mathf.Max(.001f,size*(v2 ? art.resonance.scale : 1));
            preview.Begin(art,quality,cam,seed,TestSpeed,power*(v2 ? art.resonance.power : 1),layers,reducedFlashing,reducedDarkening,true,v2);
            preview.SeekNormalized(normalizedTime);
            replay=true;
            wait=0;
        }
        public void InspectTime(float normalized)
        {
            normalizedTime=Mathf.Clamp01(normalized);
            freezePreview=true;
            if(!preview || !preview.gameObject.activeSelf) ApplyPreview();
            else preview.SeekNormalized(normalizedTime);
        }
        public void StopPreview()
        {
            if(preview) preview.Release();
            replay=false; wait=0; freezePreview=false;
        }
        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if(shortcutEnabled && !capturing && Input.GetKeyDown(shortcut)) PlayPreview();
#endif
            for(int i=retired.Count-1;i>=0;i--)
            {
                bool active=false;
                foreach(var item in pool) if(item && item.gameObject.activeSelf && item.Profile==retired[i]) active=true;
                if(active) continue;
                RoqueElectroDomeInstance.DisposeOwned(retired[i]);
                retired.RemoveAt(i);
            }
            if(!replay || freezePreview || !preview || capturing) return;
            if(!preview.gameObject.activeSelf)
            {
                wait-=Time.unscaledDeltaTime;
                if(wait<=0 && loopPreview) PlayPreview();
                else if(!loopPreview) replay=false;
                return;
            }
            float seconds=preview.Clock+Time.unscaledDeltaTime*Mathf.Max(0,TestSpeed);
            preview.Seek(seconds);
            normalizedTime=preview.Clock/Mathf.Max(.001f,preview.Duration);
            if(preview.Clock>=preview.Duration)
            {
                preview.Release();
                wait=Mathf.Max(.02f,loopGap);
                replay=loopPreview;
            }
        }
        public RoqueElectroDomeQuality quality;
        public Transform impactOrigin;
        public Vector3 localOffset;
        public SpriteRenderer facingSprite;
        public bool groundDetection=true, alignToSurface=true;
        public LayerMask groundMask=~0;
        public float groundDistance=1.6f, surfaceOffset=.012f;
        public Camera effectCamera;
        [Min(.001f)] public float size=1;
        [Min(0)] public float speed=1, power=1;
        public int seed=253;
        public bool varySeed=true, reducedFlashing, reducedDarkening;
        [Range(1,8)] public int poolSize=3;
        public DomeLayers layers=DomeLayers.All;
        public float maximumDistance=85;
        readonly List<RoqueElectroDomeInstance> pool=new List<RoqueElectroDomeInstance>(3);
        readonly int[] recentIDs=new int[16]; int idCount,idCursor,serial,lastFrame=-1;
        /// <summary>The last impact that was spawned. Pooled: reused by later impacts.</summary>
        public RoqueElectroDomeInstance LastInstance { get; private set; }
        public void PlayElectroDome() => TriggerImpact();
        public void TriggerImpact()
        {
            if(lastFrame==Time.frameCount) return;
            Vector3 point=GetContact(out var normal); TriggerImpactAt(point,normal);
        }
        public Vector3 GetContact(out Vector3 normal)
        {
            Transform anchor=impactOrigin ? impactOrigin : transform; var offset=localOffset;
            if(facingSprite && facingSprite.flipX) offset.x=-offset.x;
            Vector3 point=anchor.TransformPoint(offset); normal=Vector3.up;
            if(groundDetection && gameObject.scene.IsValid() && gameObject.scene.GetPhysicsScene().Raycast(point+Vector3.up*groundDistance,-Vector3.up,out var hit,2*groundDistance,groundMask,QueryTriggerInteraction.Ignore))
            { point=hit.point; normal=hit.normal; }
            return point;
        }
        public void TriggerImpactAt(Vector3 hitPosition,Vector3 hitNormal)
        {
            if(lastFrame==Time.frameCount) return;
            if(Spawn(hitPosition,hitNormal,Working,power,false,seed+(varySeed ? serial : 0)))
                lastUnidentifiedFrame=Time.frameCount;
        }
        int lastUnidentifiedFrame=-1;
        public bool TriggerImpactWithId(Vector3 hitPosition,Vector3 hitNormal,int impactID)
        {
            for(int i=0;i<idCount;i++) if(recentIDs[i]==impactID) return false;
            bool alreadyShown=lastUnidentifiedFrame==Time.frameCount;
            if(!alreadyShown && !Spawn(hitPosition,hitNormal,Working,power,false,seed+(varySeed ? serial : 0))) return false;
            lastUnidentifiedFrame=-1;
            recentIDs[idCursor]=impactID; idCursor=(idCursor+1)%recentIDs.Length; idCount=Mathf.Min(idCount+1,recentIDs.Length); return !alreadyShown;
        }
        public RoqueElectroDomeInstance Spawn(Vector3 position,Vector3 normal,RoqueElectroDomeProfile art,float intensity,bool externalTime,int fixedSeed)
        {
            if(!isActiveAndEnabled || !art || !quality || art.ValidationError()!=null) return null;
            Camera cam=effectCamera ? effectCamera : Camera.main;
            if(!externalTime && cam && maximumDistance>0 && (position-cam.transform.position).sqrMagnitude>maximumDistance*maximumDistance) return null;
            RoqueElectroDomeInstance fx=null;
            foreach(var item in pool) if(item && !item.gameObject.activeSelf) { fx=item; break; }
            if(RoqueElectroDomeLighting.Active>=12) return null;
            if(!fx)
            {
                if(pool.Count>=Mathf.Clamp(poolSize,1,8)) return null;
                var go=new GameObject("ROQUE ElectroDome • world impact"); go.hideFlags=gameObject.hideFlags|HideFlags.DontSave;
                go.SetActive(false); SceneManager.MoveGameObjectToScene(go,gameObject.scene);
                fx=go.AddComponent<RoqueElectroDomeInstance>(); pool.Add(fx);
            }
            normal=normal.sqrMagnitude>.00001f ? normal.normalized : Vector3.up;
            fx.gameObject.layer=gameObject.layer;
            fx.transform.SetPositionAndRotation(position+normal*surfaceOffset,alignToSurface ? Quaternion.FromToRotation(Vector3.up,normal) : Quaternion.identity);
            fx.transform.localScale=Vector3.one*Mathf.Max(.001f,size*(useResonance ? art.resonance.scale : 1));
            float rate=speed*(useResonance ? art.resonance.speed : 1);
            if(useResonance) intensity*=art.resonance.power;
            fx.Begin(art,quality,cam,fixedSeed,rate,intensity,layers,reducedFlashing,reducedDarkening,externalTime,useResonance);
            serial++; lastFrame=Time.frameCount; LastInstance=fx; return fx;
        }
        void OnDisable()
        {
            StopPreview();
            StopAllCoroutines();
            capturing=false;
            foreach(var fx in pool) if(fx) fx.Release();
            lastFrame=lastUnidentifiedFrame=-1; idCount=idCursor=0;
        }
        void OnDestroy()
        {
            foreach(var fx in pool) if(fx) RoqueElectroDomeInstance.DisposeOwned(fx.gameObject);
            pool.Clear();
            if(preview) RoqueElectroDomeInstance.DisposeOwned(preview.gameObject);
            ReleaseWorking();
        }
        void OnDrawGizmosSelected()
        {
            var art=Source;
            if(!art) return;
            Vector3 origin=GetContact(out var up); Gizmos.color=Color.cyan; Gizmos.DrawWireSphere(origin,.09f); Gizmos.DrawRay(origin,up*.75f);
            Gizmos.color=new Color(.2f,.7f,1,.45f); Gizmos.DrawWireSphere(origin,art.shape.radius*size);
            Gizmos.color=new Color(.8f,.3f,1,.3f); Gizmos.DrawWireSphere(origin,art.shape.finalRadius*size);
        }
    }
}
