// Unlit sprite with the light sweep of the collectible magazines (Mathra/Collectibles/Magazine
// Shimmer URP), which only works on meshes. The sweep is masked by the sprite's alpha.
Shader "Game/Sprite Shimmer"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        [HDR] _ShimmerColor ("Shimmer Color", Color) = (0.55, 0.83, 1.0, 1)
        _Brightness ("Brightness", Range(0, 8)) = 1
        _BandWidth ("Band Width (fraction)", Range(0.02, 0.8)) = 0.35
        _CoreSharpness ("Core Sharpness", Range(2, 24)) = 12
        _VeilStrength ("Soft Veil", Range(0, 1)) = 0.4
        _SweepDuration ("Sweep Duration (s)", Range(0.1, 5)) = 1.1
        _Pause ("Pause Between Sweeps (s)", Range(0, 10)) = 1
        _Frames ("Frames In The Sheet Row", Float) = 1
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _ShimmerColor;
                float _Brightness;
                float _BandWidth;
                float _CoreSharpness;
                float _VeilStrength;
                float _SweepDuration;
                float _Pause;
                float _Frames;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = CommonUnlitFragment(input, input.color);

                float duration = max(0.05, _SweepDuration);
                float p = saturate(fmod(_Time.y, duration + _Pause) / duration);
                float projection = (frac(input.uv.x * _Frames) + input.uv.y) * 0.5;
                float center = lerp(-_BandWidth, 1.0 + _BandWidth, p);
                float distance = abs(projection - center) / _BandWidth;
                float veil = pow(saturate(1.0 - distance), 1.35);
                float core = pow(saturate(1.0 - distance), _CoreSharpness);
                float fade = smoothstep(0.0, 0.10, p) * (1.0 - smoothstep(0.90, 1.0, p));

                color.rgb += _ShimmerColor.rgb * ((veil * _VeilStrength + core) * _Brightness * fade);
                return color;
            }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/2D/Sprite-Unlit-Default"
}
