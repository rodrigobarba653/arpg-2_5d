using UnityEngine;
using UnityEngine.Rendering;

namespace Roque.Earthborn
{
    // Crack over the vent, drawn on the same animated mesh so it bends with the metal and shows on
    // both sides. Light leaks through it; a small lamp carries that light to the floor.
    internal sealed class GridCrack
    {
        const float LampRange=4f, LampIntensity=1.1f, LampDistance=.6f;
        const float FadeSeconds=.35f, FlashSeconds=.3f, GrowSeconds=.12f;
        static readonly int PowerId=Shader.PropertyToID("_Power"), ColorId=Shader.PropertyToID("_Color"),
            ReachId=Shader.PropertyToID("_Reach"), OpacityId=Shader.PropertyToID("_Opacity");
        // How far the crack extends at each stage.
        static readonly float[] Reach={.62f,.85f,1.05f,1.05f};

        readonly ROQUE_BreakableGrid grid;
        readonly GameObject holder;
        readonly MeshRenderer overlay;
        readonly Light[] lamps=new Light[2];
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        float power,flash,reach;

        internal GridCrack(ROQUE_BreakableGrid owner,MeshFilter skin)
        {
            grid=owner;
            holder=new GameObject("Crack",typeof(MeshFilter),typeof(MeshRenderer));
            holder.layer=owner.gameObject.layer;
            holder.transform.SetParent(skin.transform,false);
            holder.GetComponent<MeshFilter>().sharedMesh=skin.sharedMesh;
            overlay=holder.GetComponent<MeshRenderer>();
            var m=owner.crackMaterial;
            overlay.sharedMaterials=new[] {m,m,m};
            overlay.shadowCastingMode=ShadowCastingMode.Off;
            overlay.receiveShadows=false;
            for(int i=0;i<2;i++)
            {
                var lamp=lamps[i]=new GameObject("Lamp").AddComponent<Light>();
                lamp.transform.SetParent(holder.transform,false);
                lamp.transform.localPosition=new Vector3(0,.1f,i==0 ? LampDistance:-LampDistance-.17f);
                lamp.type=LightType.Point;
                lamp.range=LampRange;
                lamp.shadows=LightShadows.None;
            }
        }
        internal void Flash() => flash=1;
        internal void Restart()
        {
            flash=0; power=1; reach=Reach[0];
            Apply();
        }
        internal void Tick(float dt)
        {
            if(!holder.activeSelf && grid.Stage==3) return;
            flash=Mathf.MoveTowards(flash,0,dt/FlashSeconds);
            reach=Mathf.MoveTowards(reach,Reach[grid.Stage],dt/GrowSeconds);
            power=grid.IsOpen ? Mathf.MoveTowards(power,0,dt/FadeSeconds):1;
            Apply();
        }
        void Apply()
        {
            holder.SetActive(power>0);
            if(power<=0) return;
            float level=power*grid.glowIntensity*(1+.3f*grid.Stage+1.5f*flash);
            level*=1+grid.glowPulse*Mathf.Sin(Time.time*grid.glowPulseSpeed*2*Mathf.PI);
            block.SetColor(ColorId,grid.glowColor);
            block.SetFloat(PowerId,level);
            block.SetFloat(ReachId,reach);
            block.SetFloat(OpacityId,power);
            overlay.SetPropertyBlock(block);
            foreach(var lamp in lamps)
            {
                lamp.enabled=level>0;
                lamp.color=grid.glowColor;
                lamp.intensity=LampIntensity*level;
            }
        }
    }
}
