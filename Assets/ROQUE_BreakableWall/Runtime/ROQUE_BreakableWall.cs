using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Roque.Earthborn
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ROQUE/Breakable Wall")]
    public sealed class ROQUE_BreakableWall : MonoBehaviour
    {
        [Header("Idle light leak")]
        public bool showSlit=true;
        public SlitShape slitShape=new SlitShape();
        public SlitLighting slitLighting=new SlitLighting();
        public SlitRays slitRays=new SlitRays();
        public SlitDust slitDust=new SlitDust();
        [HideInInspector] public TextAsset slitData;
        [HideInInspector] public Material slitCore, slitAir;
        [Header("Steel")]
        [Tooltip("Multiplier. 1 gives 105, 120 and 145 ms.")] [Range(.4f,2)] public float deformationSpeed=1;
        [Tooltip("Local travel direction through the wall. The first strike sets the dent side.")]
        public Vector3 impactDirection=Vector3.forward;
        [Range(.05f,.8f)] public float minimumHitInterval=.24f;
        [Header("Dust and sparks")]
        [Range(0,2)] public float impactDustIntensity=1;
        [Range(.2f,5)] public float impactDustLifetime=1.15f;
        [Range(0,2)] public float finalDustIntensity=1;
        [Tooltip("Seconds from rupture until the last dust layer clears. Earlier dust is cleared at rupture.")]
        [Range(.35f,8)] public float finalDustDissipationTime=2.65f;
        [Range(0,2)] public float sparkIntensity=1;
        [Header("Fragments")]
        [Range(0,2)] public float debrisQuantity=1;
        [Range(.15f,2)] public float debrisForce=1;
        [Range(.45f,12)] public float debrisLifetime=4.8f;
        [Header("Feedback")]
        [Range(0,1)] public float audioVolume=.83f;
        [Tooltip("Peak displacement in world units. Zero leaves the camera untouched.")]
        [Range(0,.18f)] public float cameraShakeIntensity=0;
        [HideInInspector] public TextAsset pressings;
        [HideInInspector] public MeshFilter intact;
        [HideInInspector] public BoxCollider blocker;
        [HideInInspector] public BoxCollider[] remains;
        [HideInInspector] public GameObject fragmentPrefab;
        [HideInInspector] public Material[] steel;
        [HideInInspector] public Material[] fxMaterials;
        [HideInInspector] public AudioClip[] sounds;

        public int Stage {get; private set;}
        public bool IsOpen => Stage==3 && !blocker.enabled;
        public bool CanHit => isActiveAndEnabled && !animating && Stage<3 && Time.time>=nextHit;
        WallPressings set;
        WallDebris debris;
        WallEffects effects;
        MeshFilter skin;
        Mesh body;
        Vector3[] vertices;
        AudioSource[] voices;
        int hitVoice, bounceVoice;
        bool animating, released;
        Vector3 contact, force, localContact;
        float elapsed, duration, nextHit, shakeTime, shakeEnd;
        Camera shaken;
        Vector3 offset;
        int topology=-1;
        internal float Scale => Mathf.Abs(transform.lossyScale.x);

        WallLightLeak leak;
        bool cueDirty,folding;
        bool UseLeak => showSlit && slitData && slitCore && slitAir;
        void OnValidate() { cueDirty=true; }
        void RefreshIdle()
        {
            cueDirty=false;
            if(UseLeak)
            {
                if(leak==null) leak=new WallLightLeak(this,false);
                else leak.Rebuild();
            }
            leak?.Show(UseLeak);
            intact.gameObject.SetActive(!UseLeak);
        }
#if UNITY_EDITOR
        WallLightLeak preview;
        MeshRenderer original;
        bool wasHidden;
        public void PreviewSlit(bool enable)
        {
            if(!enable || !UseLeak || Application.isPlaying)
            {
                if(preview!=null)
                {
                    if(original) original.forceRenderingOff=wasHidden;
                    preview.Dispose(); preview=null;
                }
                return;
            }
            if(preview==null)
            {
                original=intact.GetComponent<MeshRenderer>();
                wasHidden=original.forceRenderingOff;
                preview=new WallLightLeak(this,true);
                original.forceRenderingOff=true;
            }
            else preview.Rebuild();
        }
#endif
        void Awake()
        {
            var child=new GameObject("Buckled steel",typeof(MeshFilter),typeof(MeshRenderer));
            child.layer=gameObject.layer;
            child.transform.SetParent(transform,false);
            skin=child.GetComponent<MeshFilter>();
            child.GetComponent<MeshRenderer>().sharedMaterials=steel;
            skin.gameObject.SetActive(false);
            Load(impactDirection.z<0);
            effects=new WallEffects(this);
            effects.SetChip(set.loose[6].mesh);
            debris=new WallDebris(this);
            voices=new AudioSource[12];
            for(int i=0;i<voices.Length;i++)
            {
                var g=new GameObject(i<6 ? "Steel voice":"Contact voice");
                g.transform.SetParent(transform,false);
                var a=g.AddComponent<AudioSource>();
                a.playOnAwake=false;
                a.spatialBlend=1;
                a.dopplerLevel=0;
                a.rolloffMode=AudioRolloffMode.Logarithmic;
                a.minDistance=6; a.maxDistance=45;
                a.priority=i<6 ? 80:154;
                voices[i]=a;
            }
            ResetWall();
        }
        void Load(bool reverse)
        {
            if(set!=null && set.reversed==reverse) return;
            set?.Release();
            set=WallPressings.Acquire(pressings,intact.sharedMesh,reverse);
            effects?.SetChip(set.loose[6].mesh);
            if(body==null)
            {
                body=new Mesh {name="ROQUE | Animated steel"};
                body.MarkDynamic();
                skin.sharedMesh=body;
                vertices=new Vector3[set.uv.Length];
            }
            WallPressings.Initialize(body,set.poses[0],set.uv,set.faces[0]);
            body.bounds=new Bounds(new Vector3(0,1.27f,0),new Vector3(4.9f,3.4f,3.4f));
            topology=0;
        }
        public void Hit()
        {
            if(!CanHit || !Application.isPlaying || voices==null) return;
            var d=impactDirection.sqrMagnitude<.0001f ? Vector3.forward:impactDirection.normalized;
            var p=new Vector3(-.077f,1.112f,d.z<0 ? .12f:-.12f);
            if(Stage>0) p.z+=(set.reversed ? -1:1)*(Stage==1 ? .38f:.46f);
            Hit(transform.TransformPoint(p),transform.TransformDirection(d));
        }
        /// <summary>World-space contact and travel direction. Ignored while locked or open.</summary>
        public void Hit(Vector3 impactPosition,Vector3 direction)
        {
            if(!CanHit || !Application.isPlaying || voices==null) return;
            force=direction.sqrMagnitude>.0001f ? direction.normalized:transform.forward;
            if(Stage==0) Load(Vector3.Dot(force,transform.forward)<0);
            contact=impactPosition;
            localContact=transform.InverseTransformPoint(contact);
            Stage++;
            elapsed=0;
            duration=(Stage==1 ? .105f:Stage==2 ? .12f:.145f)/Mathf.Max(.1f,deformationSpeed);
            nextHit=Time.time+Mathf.Max(minimumHitInterval,duration+.035f);
            animating=true;
            released=false;
            folding=Stage==1 && leak!=null && UseLeak;
            intact.gameObject.SetActive(false);
            skin.gameObject.SetActive(!folding);
            if(!folding) leak?.Show(false);
            Pose(0);
            Sound(Stage-1,contact,.68f+Stage*.095f,false);
            effects.Punch(contact,force,Stage);
            if(cameraShakeIntensity>0)
            {
                Unhook();
                shakeTime=Time.time; shakeEnd=shakeTime+.095f+.062f*Stage;
                RenderPipelineManager.beginCameraRendering+=BeforeCamera;
                RenderPipelineManager.endCameraRendering+=AfterCamera;
            }
        }
        void Pose(float t)
        {
            const float hinge=.48f;
            bool past=t>=hinge;
            if(folding)
            {
                if(!past)
                {
                    float f=t/hinge;
                    leak.Fold(f*(1.62f-.62f*f),set.reversed);
                    return;
                }
                folding=false;
                leak.Show(false);
                skin.gameObject.SetActive(true);
            }
            if(past && !released)
            {
                released=true;
                if(Stage==3) SetOpen(true);
                debris.Eject(set,Stage,contact,force);
                effects.Rupture(contact,force,Stage,set.reversed);
                Sound(Stage+2,contact,.48f+.09f*Stage,false);
            }
            int index=Mathf.Max(0,Stage-(past ? 1:2));
            if(index!=topology)
            {
                WallPressings.SetFaces(body,set.faces[index]);
                topology=index;
            }
            int first=2*(Stage-1)+(past ? 1:0);
            float h=past ? (t-hinge)/(1-hinge):t/hinge;
            h=t>=1 ? 1:past ? 1-(1-h)*(1-h):h*(1.62f-.62f*h);
            var a=set.poses[first]; var b=set.poses[first+1];
            // A short local compression wave follows the contact. It settles to
            // zero at the keyed release so the separated pieces still match.
            float wave=(set.reversed ? -1:1)*.083f*Mathf.Sin(Mathf.PI*h);
            for(int i=0;i<vertices.Length;i++)
            {
                Vector3 v=Vector3.LerpUnclamped(a[i],b[i],h);
                float dx=v.x-localContact.x,dy=v.y-localContact.y;
                float r=1-(dx*dx+dy*dy)*4.4f;
                if(r>0) v.z+=wave*r*r;
                vertices[i]=v;
            }
            body.SetVertices(vertices,0,vertices.Length,MeshUpdateFlags.DontRecalculateBounds);
            body.RecalculateNormals();
            body.RecalculateTangents();
        }
        void SetOpen(bool open)
        {
            blocker.enabled=!open;
            foreach(var c in remains) c.enabled=open;
        }
        public void ResetWall()
        {
            if(!Application.isPlaying || voices==null) return;
            animating=false; released=false; nextHit=0; Stage=0;
            SetOpen(false);
            skin.gameObject.SetActive(false);
            folding=false;
            RefreshIdle();
            debris.Clear();
            effects.Clear();
            foreach(var a in voices) a.Stop();
            Unhook();
        }
        internal void Sound(int id,Vector3 point,float level,bool bounce)
        {
            if(audioVolume<=0) return;
            var a=voices[bounce ? 6+(bounceVoice++%6):hitVoice++%6];
            a.transform.position=point;
            a.pitch=Random.Range(.94f,1.055f);
            a.volume=audioVolume*level;
            a.clip=sounds[id];
            a.Play();
        }
        void Update()
        {
            if(cueDirty && Stage==0) RefreshIdle();
            if(animating)
            {
                elapsed+=Time.deltaTime;
                float t=Mathf.Min(1,elapsed/duration);
                Pose(t);
                if(t>=1) animating=false;
            }
            debris.Tick(Time.deltaTime);
            if(shakeEnd>0 && Time.time>=shakeEnd) Unhook();
        }
        void BeforeCamera(ScriptableRenderContext context,Camera cam)
        {
            if(shaken || !cam || cam!=Camera.main || Time.time>=shakeEnd) return;
            float u=Mathf.InverseLerp(shakeTime,shakeEnd,Time.time);
            var kick=new Vector3(Mathf.Sin(u*42),Mathf.Sin(1.5f+u*56),0);
            offset=cam.transform.TransformVector(kick)*(cameraShakeIntensity*(.28f+.24f*Stage)*(1-u)*(1-u));
            cam.transform.position+=offset;
            shaken=cam;
        }
        void AfterCamera(ScriptableRenderContext context,Camera cam)
        {
            if(shaken && shaken==cam) { shaken.transform.position-=offset; shaken=null; }
        }
        void Unhook()
        {
            if(shaken) shaken.transform.position-=offset;
            shaken=null; shakeEnd=0;
            RenderPipelineManager.beginCameraRendering-=BeforeCamera;
            RenderPipelineManager.endCameraRendering-=AfterCamera;
        }
        void OnDisable()
        {
            Unhook();
            if(voices==null) return;
            if(animating && Application.isPlaying)
            {
                released=true;
                Pose(1); animating=false;
                SetOpen(Stage==3);
            }
            debris.Clear(); effects.Clear();
            foreach(var a in voices) if(a) a.Stop();
        }
        void OnDestroy()
        {
            leak?.Dispose();
            if(body) Destroy(body);
            set?.Release();
        }
    }
}
