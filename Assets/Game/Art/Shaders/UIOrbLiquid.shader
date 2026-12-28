// Pixel art liquid of the life container (HealthOrbWidget). The sprite gives the shape;
// everything else is drawn on its pixel grid.
Shader "Game/UI/OrbLiquid"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        _Level ("Level", Range(0, 1)) = 1
        _Slosh ("Slosh", Range(0, 1)) = 0
        _Grid ("Sprite Size (pixels)", Vector) = (56, 74, 0, 0)
        _Bottom ("Liquid Bottom (pixels)", Float) = 18
        _Top ("Liquid Top (pixels)", Float) = 53
        _FrameRate ("Frames Per Second", Float) = 10

        _Foam ("Surface", Color) = (0.82, 1, 0.94, 1)
        _Light ("Light", Color) = (0.48, 1, 0.87, 1)
        _Body ("Body", Color) = (0.23, 1, 0.77, 1)
        _Shade ("Shade", Color) = (0.16, 0.78, 0.72, 1)
        _Deep ("Deep", Color) = (0.12, 0.58, 0.61, 1)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;
            float _Level;
            float _Slosh;
            float4 _Grid;
            float _Bottom;
            float _Top;
            float _FrameRate;
            fixed4 _Foam;
            fixed4 _Light;
            fixed4 _Body;
            fixed4 _Shade;
            fixed4 _Deep;

            float Surface(float x, float t, float phase)
            {
                float side = x - _Grid.x * 0.5;
                float wave = sin(x * 0.40 + t * 3.0 + phase) * 0.8 + sin(x * 0.21 - t * 2.1 + phase * 2.0) * 0.7;
                float tilt = side * sin(t * 8.0 + phase * 0.5) * 0.22;
                return lerp(_Bottom, _Top, _Level) + wave * (1.0 + _Slosh * 1.5) + tilt * _Slosh;
            }

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = floor(i.texcoord * _Grid.xy);
                float t = floor(_Time.y * _FrameRate) / _FrameRate;

                float front = floor(Surface(p.x, t, 0.0)) - p.y;
                float back = floor(Surface(p.x, t, 2.4) + 1.0) - p.y;

                // Slow bands of shade, more of them toward the bottom.
                float band = sin(p.x * 0.33 + sin(p.y * 0.45 + t) * 1.3 + t * 1.1)
                           + sin(p.y * 0.55 - t * 0.9 + p.x * 0.14);
                float depth = saturate((_Grid.y * 0.5 - p.y) / 18.0);

                fixed4 col = _Body;
                if (band > 1.15 - depth * 0.7) col = _Shade;
                if (band > 1.75 - depth * 0.9) col = _Deep;
                if (front <= 2.0) col = _Light;
                if (front <= 0.0) col = _Foam;

                // Bubbles: one pixel each, rising at their own speed.
                for (int n = 0; n < 4; n++)
                {
                    float rise = frac(t * (0.16 + n * 0.045) + n * 0.37);
                    float2 bubble = floor(float2(_Grid.x * 0.5 - 13.0 + n * 8.7 + sin(t * 2.0 + n) * 1.2,
                                                 lerp(_Bottom, _Top, rise)));
                    if (front > 2.0 && all(abs(p - bubble) < 0.5)) col = _Foam;
                }

                // The far edge of the surface shows behind the near one.
                if (front < 0.0) col = _Deep;
                col.a = max(front, back) >= 0.0 && _Level > 0.0 ? 1.0 : 0.0;
                col *= i.color;
                col.a *= tex2D(_MainTex, i.texcoord).a;

                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - 0.001);
                #endif

                return col;
            }
            ENDCG
        }
    }
}
