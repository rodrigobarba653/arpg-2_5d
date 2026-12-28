Shader "ROQUE/ElectroDome V2/Scene exposure"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            ZTest Always
            Cull Off
            Blend DstColor Zero
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _SceneMultiplier;
            CBUFFER_END
            float4 Vert(float3 p:POSITION):SV_POSITION { return float4(p.xy, .5, 1); }
            half4 Frag():SV_Target { return half4(_SceneMultiplier,_SceneMultiplier,_SceneMultiplier,1); }
            ENDHLSL
        }
    }
}
