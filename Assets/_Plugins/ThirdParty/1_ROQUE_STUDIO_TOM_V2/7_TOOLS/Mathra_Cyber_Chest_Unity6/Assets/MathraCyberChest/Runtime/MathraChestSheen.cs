using UnityEngine;

namespace Mathra.Chests
{
    [DisallowMultipleComponent]
    public sealed class MathraChestSheen : MonoBehaviour
    {
        public Renderer[] overlayRenderers;
        public Transform player;
        public bool requirePlayer = true;
        [Min(.1f)] public float activationDistance = 12;
        [Min(0)] public float exitDistanceBuffer = 2;
        [Min(.1f)] public float interval = 4;
        [Min(.05f)] public float sweepSeconds = .85f;
        public bool playImmediately = true;
        [ColorUsage(false,true)] public Color sheenColor = new Color(.8f,.93f,1f,1);
        [Range(0,3)] public float intensity = .8f;
        [Range(.015f,.5f)] public float bandWidth = .12f;
        public Vector3 localDirection = new Vector3(1,.7f,.3f);
        public Bounds localBounds = new Bounds(Vector3.zero,Vector3.one);
        MaterialPropertyBlock block;
        float next, started;
        bool sweeping, nearby;
        void OnEnable() { sweeping = false; nearby = false; next = Time.time + (playImmediately ? 0 : interval); SetVisible(false); }
        void OnDisable() { sweeping = false; SetVisible(false); }
        void Awake() { if (!player) { try { var p = GameObject.FindGameObjectWithTag("Player"); if(p) player=p.transform; } catch(UnityException) {} } }
        void Update()
        {
            bool eligible = player ? Vector3.Distance(player.position,transform.position) <= activationDistance + (nearby ? exitDistanceBuffer : 0) : !requirePlayer;
            if (!eligible) { nearby=false; sweeping=false; SetVisible(false); return; }
            if (!nearby) { nearby=true; next=Time.time+(playImmediately?0:interval); }
            if (!sweeping && Time.time >= next) { started=Time.time; sweeping=true; SetVisible(true); }
            if (!sweeping) return;
            float p = (Time.time-started)/Mathf.Max(.05f,sweepSeconds);
            if (p>=1) { sweeping=false; next=Time.time+interval; SetVisible(false); return; }
            var direction = localDirection.sqrMagnitude > .0001f ? localDirection.normalized : Vector3.right;
            float extent = Vector3.Dot(localBounds.extents,new Vector3(Mathf.Abs(direction.x),Mathf.Abs(direction.y),Mathf.Abs(direction.z)));
            if (block==null) block=new MaterialPropertyBlock();
            if (overlayRenderers==null) return;
            foreach (var r in overlayRenderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(block); block.SetMatrix("_ChestWorldToLocal",transform.worldToLocalMatrix);
                block.SetVector("_SweepDirection",direction); block.SetVector("_SweepOrigin",localBounds.center);
                block.SetFloat("_SweepExtent",Mathf.Max(.001f,extent)); block.SetFloat("_SweepProgress",p);
                block.SetFloat("_BandWidth",bandWidth); block.SetFloat("_SheenIntensity",intensity); block.SetColor("_SheenColor",sheenColor);
                r.SetPropertyBlock(block);
            }
        }
        void SetVisible(bool visible) { if (overlayRenderers!=null) foreach(var r in overlayRenderers) if(r) r.enabled=visible; }
    }
}
