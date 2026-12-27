using UnityEngine;
using Random = UnityEngine.Random;

namespace Roque.Earthborn
{
    // A one-way collision pool. Swept contacts can read the environment but
    // these objects have no solid collider capable of stopping a character.
    internal sealed class GridDebris
    {
        sealed class Flight
        {
            public Transform tr;
            public MeshFilter filter;
            public Vector3 speed,spin,scale,extent;
            public float life,total,radius;
            public bool resting;
            public int contacts;
        }
        readonly Flight[] pool=new Flight[112];
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly ROQUE_BreakableGrid grid;
        readonly Transform root;
        int count,built,target;
        float nextClink;

        public GridDebris(ROQUE_BreakableGrid owner)
        {
            grid=owner;
            root=new GameObject("Loose blades and rivets").transform;
            root.SetParent(owner.Frame,false);
            Warm(12);
        }
        void Warm(int n)
        {
            while(built<Mathf.Min(n,pool.Length))
            {
                var g=Object.Instantiate(grid.fragmentPrefab,root,false);
                g.layer=grid.gameObject.layer;
                g.SetActive(false);
                pool[built++]=new Flight {tr=g.transform,filter=g.GetComponent<MeshFilter>()};
            }
        }
        public void Eject(GridLouvers set,int stage,Vector3 point,Vector3 dir)
        {
            if(grid.debrisQuantity<=0) return;
            int small=Mathf.RoundToInt((stage==1 ? 4:stage==2 ? 7:11)*grid.debrisQuantity);
            float quota=.5f;
            foreach(var p in set.fragments)
            {
                if(p.release!=stage) continue;
                quota+=Mathf.Min(1,grid.debrisQuantity);
                if(quota<1) continue;
                quota--;
                Launch(p,stage,grid.Frame.TransformPoint(p.origin),dir,true);
            }
            for(int i=0;i<small;i++)
            {
                int id=i%5==0 ? Random.Range(0,4):Random.Range(4,stage==1 ? 14:17);
                Launch(set.loose[id],stage,point+Random.insideUnitSphere*(.085f*grid.Scale*stage),dir,false);
            }
            target=stage==1 ? 40:stage==2 ? 96:count;
        }
        void Launch(GridLouvers.Piece p,int stage,Vector3 at,Vector3 dir,bool attached)
        {
            if(count>=pool.Length) return;
            Warm(count+1);
            var a=pool[count++];
            var tr=grid.Frame;
            a.filter.sharedMesh=p.mesh;
            a.scale=Vector3.one*(attached ? 1:Random.Range(.6f,1.23f));
            a.tr.localScale=a.scale;
            a.tr.SetPositionAndRotation(at,attached ? tr.rotation:Random.rotation);
            a.tr.gameObject.SetActive(true);
            a.extent=Vector3.Scale(p.mesh.bounds.extents,a.tr.lossyScale);
            float size=a.extent.magnitude;
            float inertia=Mathf.Clamp01(size/.62f);
            a.radius=Mathf.Clamp(size*.33f,.017f,.15f);
            float sign=attached ? Mathf.Sign(p.origin.x):Random.value>.5f ? 1:-1;
            float travel=(1.9f+stage*1.65f)*Random.Range(.68f,1.11f)*(1.1f-.36f*inertia);
            Vector3 fan=dir*travel + tr.right*(sign*Random.Range(.4f,1.7f)*stage)
                         + Vector3.up*Random.Range(.95f,2.5f+stage*.66f);
            // Broad slats tumble about their length. Alternate the fan away from the opening.
            a.speed=grid.debrisForce*fan;
            a.spin=Random.onUnitSphere*Random.Range(410,990)*(1.14f-.65f*inertia);
            if(attached && a.extent.x>.3f)
            {
                a.spin=new Vector3(Random.Range(430,820)*(Random.value>.5f ? 1:-1),
                    Random.Range(-219,219),Random.Range(-287,287));
                a.speed+=tr.right*sign*Random.Range(.2f,1.29f)*grid.debrisForce;
            }
            a.life=a.total=grid.debrisLifetime*Random.Range(attached ? .82f:.55f,1);
            a.contacts=0;a.resting=false;
        }
        public void Tick(float dt)
        {
            if(target>built) Warm(Mathf.Min(target,built+3));
            if(dt<=0 || count==0) return;
            for(int i=count-1;i>=0;i--)
            {
                Flight a=pool[i]; a.life-=dt;
                if(a.life<=0)
                {
                    a.tr.gameObject.SetActive(false);
                    pool[i]=pool[--count]; pool[count]=a; continue;
                }
                if(a.life<.32f) a.tr.localScale=a.scale*Mathf.SmoothStep(0,1,a.life/.32f);
                if(a.resting) continue;
                int steps=Mathf.Clamp(Mathf.CeilToInt(dt/.023f),1,4);
                for(int k=0;k<steps && !a.resting;k++) Move(a,Mathf.Min(dt,.1f)/steps);
            }
        }
        void Move(Flight a,float dt)
        {
            a.speed=(a.speed+Physics.gravity*dt)/(1+.21f*dt);
            var delta=a.speed*dt;
            float length=delta.magnitude;
            if(length<.00001f) return;
            var start=a.tr.position;
            int n=Physics.SphereCastNonAlloc(start,a.radius,delta/length,hits,length,
                                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            int best=-1;float min=float.MaxValue;
            for(int j=0;j<n;j++)
            {
                var h=hits[j];
                if(h.distance>=min || h.collider==grid.blocker || h.collider.attachedRigidbody ||
                   h.collider is CharacterController) continue;
                min=h.distance;best=j;
            }
            a.tr.rotation=a.tr.rotation*Quaternion.Euler(a.spin*dt);
            if(best<0) { a.tr.position=start+delta; return; }
            var hit=hits[best];
            var normal=hit.normal;
            var incoming=-Vector3.Dot(a.speed,normal);
            a.tr.position=hit.point+normal*(a.radius+.004f);
            if(incoming<=0) return;
            a.contacts++;
            if(Time.time>=nextClink && incoming>1.25f && a.contacts<4)
            {
                nextClink=Time.time+Random.Range(.032f,.072f);
                grid.Sound(a.radius>.08f ? Random.Range(9,11):Random.Range(6,9),hit.point,
                           Mathf.Min(.39f,incoming*.05f),true);
            }
            a.speed=Vector3.ProjectOnPlane(a.speed,normal)*.59f+normal*incoming*Random.Range(.21f,.43f);
            a.spin*=.57f;
            if(normal.y<.55f || (a.contacts<4 && a.speed.sqrMagnitude>1.5f)) return;
            a.resting=true;
            var e=a.extent;
            var axis=e.z<=e.y && e.z<=e.x ? Vector3.forward:e.x<=e.y ? Vector3.right:Vector3.up;
            var worldAxis=a.tr.rotation*axis;
            if(Vector3.Dot(worldAxis,normal)<0) worldAxis=-worldAxis;
            a.tr.rotation=Quaternion.FromToRotation(worldAxis,normal)*a.tr.rotation;
            a.tr.position=hit.point+normal*(Vector3.Dot(e,axis)+.002f);
        }
        public void Clear()
        {
            for(int i=0;i<count;i++) if(pool[i].tr) pool[i].tr.gameObject.SetActive(false);
            nextClink=0;count=0;
        }
    }
}
