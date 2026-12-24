Shader "ROQUE/URP/Split steel aperture"
{
    Properties
    {
        [HDR] _Core ("White light",Color) = (.89,.99,1,1)
        [HDR] _Mist ("Scattered light",Color) = (.4,.85,.91,1)
        _Power ("Emission",Float) = 3.1
        _Breath ("Variation",Vector) = (.05,.18,0,0)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Core,_Mist,_Breath;
                float _Power;
            CBUFFER_END
            struct App { float4 p:POSITION; float4 attr:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 p:SV_POSITION; float4 q:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Out Vert(App i)
            {
                Out o=(Out)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.p=TransformObjectToHClip(i.p.xyz);
                o.q=float4(i.attr.xy,i.p.y,ComputeFogFactor(o.p.z));
                return o;
            }
            half4 Frag(Out i):SV_Target
            {
                float t=_Time.y*_Breath.y*6.2831853;
                float variation=1+_Breath.x*(.66*sin(t)+.34*sin(1.54*t+i.q.z*6.8));
                float value=max(0,i.q.x);
                float3 hue=lerp(_Mist.rgb,_Core.rgb,smoothstep(.048,.585,value));
                float3 c=.004*float3(.6,.83,1)+hue*_Power*variation*value*value*(.24+.83*i.q.y);
                return half4(MixFog(c,i.q.w),1);
            }
            ENDHLSL
        }
    }
}
