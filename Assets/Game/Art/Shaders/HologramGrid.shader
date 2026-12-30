// See-through grid for maps and holograms. Unlit. Additive, unless Solid darkens what is behind.
// UV: a line is drawn at every whole number. Vertex color: rgb = line strength, a = fill strength.
Shader "Game/HologramGrid"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.38, 0.85, 0.82, 1)
        _LineWidth ("Line Width (pixels)", Range(0.5, 4)) = 1.2
        _Solid ("Solid (0 = pure light)", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [HideInInspector] _Area ("Painted Area (model space center, radius)", Vector) = (0, 0, 0, 1)
        [HideInInspector] _AreaColor ("Painted Area Color", Color) = (1, 0, 0, 0)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Cull [_Cull]
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float3 model : TEXCOORD1; };

            float4 _Color;
            float4 _Area;
            float4 _AreaColor;
            float _LineWidth;
            float _Solid;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.model = v.vertex.xyz;
                o.color = v.color;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 toLine = abs(frac(i.uv + 0.5) - 0.5) / max(fwidth(i.uv), 1e-5);
                float lines = saturate(_LineWidth - min(toLine.x, toLine.y));
                float3 c = _Color.rgb * (lines * i.color.rgb + i.color.a);
                float painted = _AreaColor.a * (1 - smoothstep(_Area.w * 0.85, _Area.w, distance(i.model, _Area.xyz)));
                c = lerp(c, _AreaColor.rgb * (lines * max(i.color.rgb, 0.6) + 0.3 + i.color.a), painted);
                return float4(c, _Solid);
            }
            ENDCG
        }
    }
}
