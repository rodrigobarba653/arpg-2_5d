Shader "ROQUE/ElectroDome V2/Particle optics"
{
    Properties
    {
        _Atlas ("Optical density atlas",2D)="black"{}
        _Family ("Population",Float)=0
        _Dst ("Destination",Float)=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+24" "RenderType"="Transparent" }
        Pass
        {
            Blend One [_Dst]
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "RoqueIntersection.hlsl"
            TEXTURE2D(_Atlas); SAMPLER(sampler_Atlas);
            CBUFFER_START(UnityPerMaterial)
            float _Family,_ParticleGain,_EDDepthFade;
            float4 _Optics;
            CBUFFER_END
            struct Input { float3 p:POSITION; float4 c:COLOR; float2 uv:TEXCOORD0; };
            struct Output { float4 p:SV_POSITION; float4 c:COLOR; float2 uv:TEXCOORD0; float eye:TEXCOORD1; };
            Output Vert(Input v)
            {
                Output o;
                o.p=TransformObjectToHClip(v.p);
                o.eye=-TransformWorldToView(TransformObjectToWorld(v.p)).z;
                o.uv=v.uv; o.c=v.c;
                return o;
            }
            float3 Atlas(float2 uv,float row,float frame)
            {
                return SAMPLE_TEXTURE2D(_Atlas,sampler_Atlas,(float2(frame,3-row)+.012+.976*saturate(uv))*.25).rgb;
            }
            half4 Frag(Output i):SV_Target
            {
                float2 xy=i.uv*2-1;
                float radius=length(xy);
                float edge=1-smoothstep(.72,.995,max(abs(xy.x),abs(xy.y)));
                float depth=RoqueIntersection(i.p,i.eye,_EDDepthFade);
                float cycle=frac(_Optics.x*.86+i.c.r*.23+i.c.b*.38)*4;
                float row=_Family==2 ? 2 : (_Family==3 ? 3 : 0);
                float3 shape=lerp(Atlas(i.uv,row,floor(cycle)),Atlas(i.uv,row,fmod(floor(cycle)+1,4)),frac(cycle));
                float gain=_Optics.y;
                float alpha=i.c.a*edge*depth;
                if(_Family==3)
                {
                    float a=saturate(shape.r*alpha);
                    return half4(i.c.rgb*a,a);
                }
                float3 rgb;
                if(_Family==1)
                {
                    float x=abs(xy.x);
                    float y=abs(xy.y);
                    float star=exp2(-96*x-6*y)+exp2(-76*y-7*x);
                    rgb=i.c.rgb*(shape.b*_Optics.w+.45*shape.r)+float3(.92,.98,1)*(star*2.9+shape.g*1.8);
                }
                else if(_Family==4)
                {
                    float along=saturate(i.uv.x);
                    float width=.048+.31*along;
                    float distance=abs(xy.y)/width;
                    float taper=smoothstep(.01,.85,along)*(1-smoothstep(.76,1,along));
                    rgb=(i.c.rgb*exp2(-2*distance*distance)*1.75+exp2(-19*distance*distance)*2.8)*taper;
                }
                else if(_Family==2) rgb=i.c.rgb*(.66*shape.r+.32*shape.b+.44*shape.g);
                else
                {
                    float3 shard=Atlas(i.uv,1,floor(cycle));
                    float shift=smoothstep(.18,.53,i.c.r-i.c.b*.13);
                    float halo=exp2(-8*radius*radius/max(.001,_Optics.z*_Optics.z));
                    rgb=i.c.rgb*(lerp(shape.r,shard.r,shift)*1.7+halo*_Optics.w*.67)+lerp(shape.g,shard.g,shift)*1.8;
                    gain*=_ParticleGain;
                }
                return half4(rgb*gain*alpha,0);
            }
            ENDHLSL
        }
    }
}
