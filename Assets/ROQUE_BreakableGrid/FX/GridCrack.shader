Shader "ROQUE/URP/Vent crack"
{
    Properties
    {
        // R: open slit. G: scorched metal around it. B: light on the edges. A: distance from the center.
        [NoScaleOffset] _Crack ("Crack",2D) = "black" {}
        [HDR] _Color ("Light",Color) = (.43,.84,.9,1)
        _Power ("Power",Float) = 1
        _Reach ("Reach",Range(0,1.1)) = 1
        _Opacity ("Opacity",Range(0,1)) = 1
        // Light caught by the upper edges of the vanes, so the vent reads in a dark room.
        _Sheen ("Sheen on the vanes",Range(0,1)) = .07
        _Area ("Face (min x, min y, size x, size y)",Vector) = (-1.4,-.8,2.8,1.9)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10"}
        Pass
        {
            Tags {"LightMode"="SRPDefaultUnlit"}
            Cull Back ZWrite Off ZTest LEqual Offset -1,-1 Blend One OneMinusSrcAlpha ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Crack); SAMPLER(sampler_Crack);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color,_Area;
                float _Power,_Reach,_Opacity,_Sheen;
            CBUFFER_END
            struct App { float4 p:POSITION; float3 n:NORMAL; float2 face:TEXCOORD1; };
            struct Out { float4 p:SV_POSITION; float2 uv:TEXCOORD0; float fog:TEXCOORD1; float3 n:TEXCOORD2; };
            Out Vert(App i)
            {
                Out o;
                o.p=TransformObjectToHClip(i.p.xyz);
                o.uv=(i.face-_Area.xy)/_Area.zw;
                o.n=TransformObjectToWorldNormal(i.n);
                o.fog=ComputeFogFactor(o.p.z);
                return o;
            }
            half4 Frag(Out i):SV_Target
            {
                float4 c=SAMPLE_TEXTURE2D(_Crack,sampler_Crack,i.uv);
                float show=saturate((_Reach-c.a)*14);
                c.rgb*=show;
                float3 light=_Color.rgb*(c.b*.12+c.r*.75)+float3(1,1,1)*c.r*.35;
                float up=saturate(normalize(i.n).y);
                float dark=saturate(c.g+c.r)*_Opacity;
                light=light*_Power+lerp(float3(1,1,1),_Color.rgb,.45)*_Sheen*_Opacity*(.12+up*up);
                return half4(MixFogColor(light,half3(0,0,0),i.fog),dark);
            }
            ENDHLSL
        }
    }
}
