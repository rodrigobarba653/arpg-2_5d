// Lightning strips and faint rim of ElectricSphereVfx. Additive: it only adds light.
Shader "Game/VFX/ElectricSphere"
{
    Properties
    {
        [HDR] _Color ("Glow", Color) = (0.25, 0.75, 2.4, 1)
        [HDR] _CoreColor ("Core", Color) = (2.2, 2.6, 3, 1)
        _CoreWidth ("Core Width", Range(0.02, 1)) = 0.2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _CoreColor;
                half _CoreWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;     // a = brightness
                float3 uv : TEXCOORD0;   // xy = -1..1, z = 0 lightning, 1 rim
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half brightness : COLOR;
                float3 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.brightness = v.color.a;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (i.uv.z > 0.5)
                {
                    half r = length(i.uv.xy);
                    half rim = pow(saturate(r), 7) * smoothstep(1, 0.93, r);
                    return half4(_Color.rgb * rim * i.brightness, 0);
                }

                half side = abs(i.uv.x);
                half core = smoothstep(_CoreWidth, _CoreWidth * 0.4, side);
                half glow = (1 - side) * (1 - side) * 0.8;
                return half4((_CoreColor.rgb * core + _Color.rgb * glow) * i.brightness, 0);
            }
            ENDHLSL
        }
    }
}
