// Light, scanlines and static of an old television, drawn over the UI. Driven by MenuCrtPowerOn.
Shader "Game/UI/CrtPowerOn"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Light", Color) = (0.80, 1, 0.97, 1)
        _Glow ("Glow", Range(0, 1)) = 1
        _Lines ("Scanlines", Range(0, 1)) = 1
        _LineCount ("Scanline Count", Float) = 230
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            fixed4 _Color;
            float _Glow;
            float _Lines;
            float _LineCount;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // The game is paused while the menu is open, so _Time stands still: move the
                // static with the fade itself.
                float2 cell = floor(i.uv * float2(320, _LineCount)) + floor(_Lines * 40) * 7;
                float noise = hash(cell / 512) * _Lines;
                float dark = (0.5 + 0.5 * sin(i.uv.y * _LineCount * 6.2832)) * 0.45 * _Lines;
                // One bright band rolls down as the picture settles.
                float band = smoothstep(0.12, 0, abs(i.uv.y - _Lines)) * 0.22 * _Lines;

                float light = saturate(_Glow + band + noise * 0.12);
                float cover = saturate(_Glow + dark);
                return fixed4(_Color.rgb * light, cover);
            }
            ENDCG
        }
    }
}
