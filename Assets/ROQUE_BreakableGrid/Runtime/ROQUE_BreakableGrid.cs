using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Roque.Earthborn
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ROQUE/Breakable Grid")]
    public sealed class ROQUE_BreakableGrid : MonoBehaviour
    {
        [Header("Ventilation grille")]
        [Tooltip("Multiplier. 1 gives 95, 115 and 138 ms.")] [Range(.4f,2)] public float deformationSpeed=1;
        [Tooltip("Local travel direction through the grid. The original vent faces local +X. Strike toward -X.")]
        public Vector3 impactDirection=new Vector3(-1,0,0);
        [Range(.05f,.8f)] public float minimumHitInterval=.24f;
        [Header("Dust and sparks")]
        [Range(0,2)] public float impactDustIntensity=1;
        [Range(.2f,5)] public float impactDustLifetime=.94f;
        [Range(0,2)] public float finalDustIntensity=1;
        [Tooltip("Seconds from rupture until the last dust layer clears. Earlier dust is cleared at rupture.")]
        [Range(.35f,8)] public float finalDustDissipationTime=2.28f;
        [Range(0,2)] public float sparkIntensity=1;
        [Header("Fragments")]
        [Range(0,2)] public float debrisQuantity=1;
        [Range(.15f,2)] public float debrisForce=1;
        [Range(.45f,12)] public float debrisLifetime=4.8f;
        [Header("Feedback")]
        [Range(0,1)] public float audioVolume=.83f;
        [Tooltip("Peak displacement in world units. Zero leaves the camera untouched.")]
        [Range(0,.18f)] public float cameraShakeIntensity=0;
        [Header("Shimmer")]
        [Tooltip("Shine that sweeps over the grid when the player is near, as on collectibles: shows that it can be broken.")]
        public bool shimmer=true;
        [Min(.1f)] public float shimmerDistance=12;
        [Tooltip("Seconds between one sweep and the next.")] [Min(0)] public float shimmerPause=.8f;
        [Range(0,8)] public float shimmerBrightness=.3f;
        [Header("Crack")]
        [Tooltip("Light through the crack: shows the player that the vent can be broken. The crack grows with each hit.")]
        [Range(0,3)] public float glowIntensity=1;
        [ColorUsage(false,true)] public Color glowColor=new Color(.43f,.84f,.90f,1);
        [Range(0,.6f)] public float glowPulse=.3f;
        [Tooltip("Pulses per second.")] [Range(0,2)] public float glowPulseSpeed=.35f;
        [HideInInspector] public Transform Frame;
        [HideInInspector] public TextAsset louvers;
        [HideInInspector] public MeshFilter intact;
        [HideInInspector] public BoxCollider blocker;
        [HideInInspector] public BoxCollider[] remains;
        [HideInInspector] public GameObject fragmentPrefab;
        [HideInInspector] public Material[] steel;
        [HideInInspector] public Material crackMaterial;
        [HideInInspector] public Material[] fxMaterials;
        [HideInInspector] public AudioClip[] sounds;

        public int Stage {get; private set;}
        public bool IsOpen => Stage==3 && !blocker.enabled;
        public bool CanHit => isActiveAndEnabled && !animating && Stage<3 && Time.time>=nextHit;
        GridLouvers set;
        GridDebris debris;
        GridEffects effects;
        GridCrack crack;
        MathraMagazineShimmer shine;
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
        internal float Scale => Mathf.Abs(Frame.lossyScale.x);

        void Awake()
        {
            var child=new GameObject("Vent | Eight folded vanes",typeof(MeshFilter),typeof(MeshRenderer));
            child.layer=gameObject.layer;
            child.transform.SetParent(Frame,false);
            skin=child.GetComponent<MeshFilter>();
            child.GetComponent<MeshRenderer>().sharedMaterials=steel;
            skin.gameObject.SetActive(false);
            Load(impactDirection.x>0);
            if(shimmer)
            {
                // Added while the vent is inactive, so it reads these values when it wakes up.
                shine=child.AddComponent<MathraMagazineShimmer>();
                shine.localSweepAxis=new Vector3(1,1,0);
                shine.activationDistance=shimmerDistance;
                shine.brightness=shimmerBrightness;
                shine.bandWidth=.15f;
                shine.sweepDuration=1.4f;
                shine.pauseBetweenSweeps=shimmerPause;
            }
            effects=new GridEffects(this);
            effects.SetChip(set.loose[6].mesh);
            debris=new GridDebris(this);
            if(crackMaterial) crack=new GridCrack(this,skin);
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
            ResetGrid();
        }
        void Load(bool reverse)
        {
            if(set!=null && set.reversed==reverse) return;
            set?.Release();
            set=GridLouvers.Acquire(louvers,intact.sharedMesh,reverse);
            effects?.SetChip(set.loose[6].mesh);
            if(body==null)
            {
                body=new Mesh {name="ROQUE | Animated steel"};
                body.MarkDynamic();
                skin.sharedMesh=body;
                vertices=new Vector3[set.uv.Length];
            }
            GridLouvers.Initialize(body,set.poses[0],set.uv,set.faces[0]);
            body.uv2=set.surface;
            body.bounds=new Bounds(new Vector3(0,.15f,0),new Vector3(3.8f,3.2f,3.9f));
            topology=0;
        }
        public void Hit()
        {
            if(!CanHit || !Application.isPlaying || voices==null) return;
            var d=impactDirection.sqrMagnitude<.0001f ? Frame.forward:transform.TransformDirection(impactDirection.normalized);
            bool back=Vector3.Dot(d,Frame.forward)<0;
            var local=new Vector3(-.06f,.076f,back ? -.085f:-.382f);
            if(Stage==1) local.z+=set.reversed ? -.29f:.29f;
            if(Stage==2) local=new Vector3(-.06f,-.399f,back ? -.07f:-.32f);
            Hit(Frame.TransformPoint(local),d);
        }
        /// <summary>World-space contact and travel direction. Ignored while locked or open.</summary>
        public void Hit(Vector3 impactPosition,Vector3 direction)
        {
            if(!CanHit || !Application.isPlaying || voices==null) return;
            force=direction.sqrMagnitude>.0001f ? direction.normalized:Frame.forward;
            if(Stage==0) Load(Vector3.Dot(force,Frame.forward)<0);
            contact=impactPosition;
            localContact=Frame.InverseTransformPoint(contact);
            Stage++;
            elapsed=0;
            duration=(Stage==1 ? .095f:Stage==2 ? .115f:.138f)/Mathf.Max(.1f,deformationSpeed);
            nextHit=Time.time+Mathf.Max(minimumHitInterval,duration+.035f);
            animating=true;
            released=false;
            Pose(0);
            Sound(Stage-1,contact,.68f+Stage*.095f,false);
            effects.Punch(contact,force,Stage);
            crack?.Flash();
            if(cameraShakeIntensity>0)
            {
                Unhook();
                shakeTime=Time.time; shakeEnd=shakeTime+.077f+.055f*Stage;
                RenderPipelineManager.beginCameraRendering+=BeforeCamera;
                RenderPipelineManager.endCameraRendering+=AfterCamera;
            }
        }
        void Pose(float t)
        {
            const float hinge=.48f;
            bool past=t>=hinge;
            if(past && !released)
            {
                released=true;
                if(Stage==3)
                {
                    SetOpen(true);
                    if(shine) shine.enabled=false;
                }
                debris.Eject(set,Stage,contact,force);
                effects.Rupture(contact,force,Stage,set.reversed);
                Sound(Stage+2,contact,.48f+.09f*Stage,false);
            }
            int index=Mathf.Max(0,Stage-(past ? 1:2));
            if(index!=topology)
            {
                GridLouvers.SetFaces(body,set.faces[index]);
                topology=index;
            }
            int first=2*(Stage-1)+(past ? 1:0);
            float h=past ? (t-hinge)/(1-hinge):t/hinge;
            h=t>=1 ? 1:past ? 1-(1-h)*(1-h):h*(1.62f-.62f*h);
            var a=set.poses[first]; var b=set.poses[first+1];
            // A short local compression wave follows the contact. It settles to
            // zero at the keyed release so the separated pieces still match.
            float wave=(set.reversed ? -1:1)*.058f*Mathf.Sin(Mathf.PI*h);
            for(int i=0;i<vertices.Length;i++)
            {
                Vector3 v=Vector3.LerpUnclamped(a[i],b[i],h);
                float dx=v.x-localContact.x,dy=v.y-localContact.y;
                float r=1-(dx*dx+dy*dy)*4.4f;
                if(r>0)
                {
                    v.z+=wave*r*r;
                    v.y+=wave*.32f*r*Mathf.Sin(v.y*14+h*6.283185f);
                }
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
        public void ResetGrid()
        {
            if(!Application.isPlaying || voices==null) return;
            animating=false; released=false; nextHit=0; Stage=0;
            SetOpen(false);
            // The same surface stays visible from the intact pose through release.
            // The FBX child provides the matching scene placement preview.
            intact.gameObject.SetActive(false);
            if(topology!=0) { GridLouvers.SetFaces(body,set.faces[0]); topology=0; }
            body.SetVertices(set.poses[0],0,vertices.Length,MeshUpdateFlags.DontRecalculateBounds);
            body.RecalculateNormals();
            body.RecalculateTangents();
            skin.gameObject.SetActive(true);
            debris.Clear();
            effects.Clear();
            crack?.Restart();
            if(shine) shine.enabled=true;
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
            if(animating)
            {
                elapsed+=Time.deltaTime;
                float t=Mathf.Min(1,elapsed/duration);
                Pose(t);
                if(t>=1) animating=false;
            }
            debris.Tick(Time.deltaTime);
            crack?.Tick(Time.deltaTime);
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
            if(body) Destroy(body);
            set?.Release();
        }
    }
}
