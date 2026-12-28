Shader "TOM/Sprites/BreakableWallGlow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0

        [Header(Glow)]
        [HDR] _GlowColor ("Glow Color", Color) = (0.22, 0.85, 1.25, 1)
        _GlowIntensity ("Glow Intensity", Range(0, 8)) = 2.1
        _CoreWhiteness ("Core Whiteness", Range(0, 1)) = 0.4

        [Header(Pulse)]
        [Toggle] _PulseEnabled ("Pulse Enabled", Float) = 1
        _PulseSpeed ("Pulse Speed", Range(0, 8)) = 1.4
        _PulseAmount ("Pulse Amount", Range(0, 1)) = 0.18
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "CanUseSpriteAtlas" = "True"
            "PreviewType" = "Plane"
        }

        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "BreakableWallGlow"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #pragma multi_compile_instancing
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_AlphaTex);
            SAMPLER(sampler_AlphaTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _RendererColor;
                float4 _Flip;
                float _EnableExternalAlpha;
                half4 _GlowColor;
                half _GlowIntensity;
                half _CoreWhiteness;
                half _PulseEnabled;
                half _PulseSpeed;
                half _PulseAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #ifdef UNITY_INSTANCING_ENABLED
            UNITY_INSTANCING_BUFFER_START(PerRendererData)
                UNITY_DEFINE_INSTANCED_PROP(float4, unity_SpriteRendererColorArray)
            UNITY_INSTANCING_BUFFER_END(PerRendererData)
            #define _RendererColor UNITY_ACCESS_INSTANCED_PROP(PerRendererData, unity_SpriteRendererColorArray)
            #endif

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float4 pos = input.positionOS;
                #ifdef UNITY_INSTANCING_ENABLED
                pos.xy *= _Flip.xy;
                #endif

                output.positionCS = TransformObjectToHClip(pos.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color * _Color * _RendererColor;
                return output;
            }

            half4 SampleSpriteTexture(float2 uv)
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                #if ETC1_EXTERNAL_ALPHA
                half alpha = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, uv).r;
                tex.a = lerp(tex.a, alpha, _EnableExternalAlpha);
                #endif
                return tex;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SampleSpriteTexture(input.uv);
                half mask = tex.a * input.color.a;
                clip(mask - 0.001h);

                // Soft core: denser alpha reads hotter / closer to white.
                half core = saturate(mask * mask);
                half3 glowRgb = lerp(_GlowColor.rgb, half3(1.0h, 1.0h, 1.0h), _CoreWhiteness * core);

                half pulse = 1.0h;
                pulse += _PulseEnabled * _PulseAmount * sin(_Time.y * _PulseSpeed);

                half3 rgb = glowRgb * (_GlowIntensity * pulse) * input.color.rgb;

                // Premultiplied alpha so SpriteRenderer compositing stays correct
                // while RGB can exceed 1 for URP Bloom.
                return half4(rgb * mask, mask);
            }
            ENDHLSL
        }

        // Fallback forward pass so the sprite still draws outside the 2D renderer.
        Pass
        {
            Name "BreakableWallGlowForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #pragma multi_compile_instancing
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_AlphaTex);
            SAMPLER(sampler_AlphaTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _RendererColor;
                float4 _Flip;
                float _EnableExternalAlpha;
                half4 _GlowColor;
                half _GlowIntensity;
                half _CoreWhiteness;
                half _PulseEnabled;
                half _PulseSpeed;
                half _PulseAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color * _Color * _RendererColor;
                return output;
            }

            half4 SampleSpriteTexture(float2 uv)
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                #if ETC1_EXTERNAL_ALPHA
                half alpha = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, uv).r;
                tex.a = lerp(tex.a, alpha, _EnableExternalAlpha);
                #endif
                return tex;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SampleSpriteTexture(input.uv);
                half mask = tex.a * input.color.a;
                clip(mask - 0.001h);

                half core = saturate(mask * mask);
                half3 glowRgb = lerp(_GlowColor.rgb, half3(1.0h, 1.0h, 1.0h), _CoreWhiteness * core);

                half pulse = 1.0h;
                pulse += _PulseEnabled * _PulseAmount * sin(_Time.y * _PulseSpeed);

                half3 rgb = glowRgb * (_GlowIntensity * pulse) * input.color.rgb;
                return half4(rgb * mask, mask);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
