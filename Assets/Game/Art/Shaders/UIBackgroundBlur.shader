// Shrinks and blurs the game image for UiBackgroundBlur.
Shader "Hidden/Game/UI/BackgroundBlur"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        half3 Tap(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
        }

        half4 Shrink(Varyings i) : SV_Target
        {
            float2 t = _BlitTexture_TexelSize.xy;
            half3 c = Tap(i.texcoord + t * float2(-1, -1)) + Tap(i.texcoord + t * float2(1, -1))
                    + Tap(i.texcoord + t * float2(-1, 1)) + Tap(i.texcoord + t * float2(1, 1));
            return half4(c * 0.25, 1);
        }

        // 9-tap gaussian in 5 bilinear reads.
        half4 Gauss(float2 uv, float2 t)
        {
            half3 c = Tap(uv) * 0.227027;
            c += (Tap(uv + t * 1.384615) + Tap(uv - t * 1.384615)) * 0.316216;
            c += (Tap(uv + t * 3.230769) + Tap(uv - t * 3.230769)) * 0.070270;
            return half4(c, 1);
        }

        half4 Horizontal(Varyings i) : SV_Target
        {
            return Gauss(i.texcoord, float2(_BlitTexture_TexelSize.x, 0));
        }

        half4 Vertical(Varyings i) : SV_Target
        {
            return Gauss(i.texcoord, float2(0, _BlitTexture_TexelSize.y));
        }
        ENDHLSL

        Pass
        {
            Name "Shrink"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Shrink
            ENDHLSL
        }
        Pass
        {
            Name "Horizontal"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Horizontal
            ENDHLSL
        }
        Pass
        {
            Name "Vertical"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Vertical
            ENDHLSL
        }
    }
}
