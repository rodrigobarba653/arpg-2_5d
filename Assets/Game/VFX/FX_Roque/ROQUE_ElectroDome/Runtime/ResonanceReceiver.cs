using UnityEngine;

namespace ROQUE.ElectroDome
{
    // Opt-in extra response for sprites whose custom shader needs a directional edge.
    // The source SpriteRenderer and its MaterialPropertyBlock remain owned by the game.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(8500)]
    public sealed class ResonanceReceiver : MonoBehaviour
    {
        public SpriteRenderer source;
        [Range(0,2)] public float response = 1;
        SpriteRenderer highlights;
        MaterialPropertyBlock properties;
        readonly Vector4[] sources = new Vector4[4];

        void Reset() => source = GetComponent<SpriteRenderer>();
        void LateUpdate()
        {
            if(!source) source=GetComponent<SpriteRenderer>();
            bool canReceive = source && source.enabled && source.gameObject.activeInHierarchy
                && source.sprite && !source.forceRenderingOff && response > 0;
            var fx = canReceive ? RoqueElectroDomeLighting.Nearest(source.bounds.center) : null;
            if(!fx)
            {
                if(highlights) highlights.enabled=false;
                return;
            }
            if(!highlights)
            {
                properties = new MaterialPropertyBlock();
                var go=new GameObject("Resonance sprite response") {hideFlags=HideFlags.HideAndDontSave};
                go.transform.SetParent(source.transform,false);
                highlights=go.AddComponent<SpriteRenderer>();
                highlights.sharedMaterial=Resources.Load<Material>(ResonanceRenderer.Folder+"Receiver");
            }
            highlights.enabled=true;
            highlights.gameObject.layer=source.gameObject.layer;
            highlights.sprite=source.sprite;
            highlights.color=new Color(1,1,1,source.color.a);
            highlights.sortingLayerID=source.sortingLayerID;
            highlights.sortingOrder=source.sortingOrder;
            highlights.maskInteraction=source.maskInteraction;
            var l=fx.Profile.lighting;
            var s=fx.Profile.resonance.response;
            int n=Mathf.Clamp(fx.Quality.lights,1,4);
            Vector4 weights=Vector4.zero;
            for(int i=0;i<n;i++)
            {
                Vector3 p=fx.HotWorld(i);
                sources[i]=new Vector4(p.x,p.y,p.z,l.range*fx.transform.lossyScale.x);
                weights[i]=fx.SpriteEnergy*response/n;
            }
            Color tint=fx.HotColor*s.spriteTint;
            properties.SetVectorArray("_Sources",sources);
            properties.SetVector("_Weights",weights);
            properties.SetVector("_Mirror",new Vector4(source.flipX ? -1 : 1,source.flipY ? -1 : 1,0,0));
            properties.SetVector("_LightTint",new Vector4(tint.r,tint.g,tint.b,s.maximumBrightness));
            properties.SetVector("_Receiver",new Vector4(s.highlight,l.spriteRim,s.spriteFalloff,s.preserveColor));
            highlights.SetPropertyBlock(properties);
        }
        void OnDisable() { if(highlights) highlights.enabled=false; }
        void OnDestroy() { if(highlights) RoqueElectroDomeInstance.DisposeOwned(highlights.gameObject); }
    }
}
