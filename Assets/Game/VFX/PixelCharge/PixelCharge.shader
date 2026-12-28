// Wind-up of a robot attack, drawn on one quad in square pixels. PixelChargeVfx drives it.
Shader "Game/VFX/PixelCharge"
{
    Properties
    {
        [HDR] _Color ("Energy", Color) = (1.7, 0.16, 0.1, 1)
        [HDR] _HotColor ("Hot", Color) = (1.9, 0.75, 0.35, 1)
        [HDR] _CoreColor ("Core", Color) = (1.9, 1.75, 1.5, 1)
        _CoreStart ("Core Radius Start (px)", Float) = 1.5
        _CoreEnd ("Core Radius End (px)", Float) = 5.5
        _SparkRate ("Spark Rate", Float) = 3.2
        [HideInInspector] _Charge ("Charge", Range(0, 1)) = 0.6
        [HideInInspector] _Age ("Age", Float) = 0
        [HideInInspector] _HalfSize ("Half Size (px)", Float) = 40
        [HideInInspector] _DepthOffset ("Depth Offset", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            // Premultiplied: the ball covers, the glow only adds light.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define SPARKS 14

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _HotColor;
                half4 _CoreColor;
                float _CoreStart;
                float _CoreEnd;
                float _SparkRate;
                float _Charge;
                float _Age;
                float _HalfSize;
                float _DepthOffset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 pixel : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float2 corner = v.uv - 0.5;
                float size = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float3 centerVS = TransformWorldToView(TransformObjectToWorld(float3(0, 0, 0)));
                float3 positionVS = centerVS + float3(corner * size, 0);
                o.positionCS = TransformWViewToHClip(positionVS);

                // Only the depth moves; the drawing stays on the eye. View space looks down -Z.
                float4 moved = TransformWViewToHClip(positionVS - float3(0, 0, _DepthOffset));
                o.positionCS.z = moved.z / moved.w * o.positionCS.w;

                o.pixel = corner * 2 * _HalfSize;
                return o;
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = floor(i.pixel) + 0.5;
                float r = length(p);
                float checker = frac((floor(p.x) + floor(p.y)) * 0.5) * 2; // 0 or 1

                float grow = _Charge * (2 - _Charge);
                // The ball beats faster as it fills up.
                float beat = step(0.5, frac(_Age * lerp(9, 16, _Charge)));
                float core = lerp(_CoreStart, _CoreEnd, grow) + beat * lerp(0.5, 1.5, _Charge);

                half3 light = 0;
                half cover = 0;

                // Sparks that fall into the eye, with a short tail behind them.
                for (int s = 0; s < SPARKS; s++)
                {
                    float clock = _Age * _SparkRate * lerp(0.8, 1.3, Hash(float2(s, 3.7))) + Hash(float2(s, 9.1));
                    float travel = frac(clock);
                    float angle = (s + Hash(float2(s, floor(clock)))) * (6.2831853 / SPARKS);
                    float2 dir = float2(cos(angle), sin(angle));
                    float from = _HalfSize * lerp(0.6, 0.92, Hash(float2(floor(clock), s + 0.5)));
                    float head = lerp(from, core * 0.6, travel * travel);

                    float along = dot(p, dir) - head;
                    float side = abs(dot(p, float2(-dir.y, dir.x)));
                    float tail = 2 + 7 * travel;
                    float thick = along < 2.5 ? 1.05 : 0.6;
                    float hit = step(0, along) * step(along, tail) * step(side, thick);
                    light += hit * saturate(travel * 5) * lerp(_HotColor.rgb, _Color.rgb, saturate(along / tail));
                }

                // A ring that closes on the eye.
                float ringTravel = frac(_Age * 2.4);
                float ring = lerp(_HalfSize * 0.7, core, ringTravel);
                light += step(abs(r - ring), 0.6) * checker * ringTravel * 0.6 * _Color.rgb;

                // Glow around the ball, in two flat steps.
                light += step(r, core * 1.35 + 1) * 0.3 * _Color.rgb;
                light += step(r, core * 1.8 + 1) * checker * 0.16 * _Color.rgb;

                // Almost ready: rays on the four sides.
                float ready = saturate((_Charge - 0.7) / 0.3);
                float2 q = abs(p);
                float ray = core + ready * (5 + 4 * beat);
                float rays = step(min(q.x, q.y), 0.6) * step(max(q.x, q.y), ray) * step(0.01, ready);
                light += rays * _HotColor.rgb;

                // The ball. Its rim swaps color on each beat once it is nearly full.
                if (r < core)
                {
                    half3 rim = lerp(_Color.rgb, _HotColor.rgb, beat * step(0.6, _Charge));
                    light = r < core * 0.5 ? _CoreColor.rgb : (r < core * 0.8 ? _HotColor.rgb : rim);
                    cover = 1;
                }

                return half4(light, cover);
            }
            ENDHLSL
        }
    }
}
