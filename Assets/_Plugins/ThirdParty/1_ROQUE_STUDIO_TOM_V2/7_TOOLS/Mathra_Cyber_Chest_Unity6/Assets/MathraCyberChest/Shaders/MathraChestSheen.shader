Shader "Mathra/Chest Collectible Sheen"
{
    Properties { _SheenColor("Color",Color)=(0.8,0.93,1,1) _SheenIntensity("Intensity",Float)=0.8 _BandWidth("Width",Float)=0.12 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+15" "RenderType"="Transparent" }
        Pass
        {
            Name "CollectibleSheen"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1,-1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4x4 _ChestWorldToLocal;
            float4 _SweepDirection, _SweepOrigin, _SheenColor;
            float _SweepExtent, _SweepProgress, _BandWidth, _SheenIntensity;
            struct Attributes { float4 positionOS:POSITION; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; o.positionWS=TransformObjectToWorld(v.positionOS.xyz); o.positionCS=TransformWorldToHClip(o.positionWS); return o; }
            half4 frag(Varyings i):SV_Target
            {
                float3 p=mul(_ChestWorldToLocal,float4(i.positionWS,1)).xyz-_SweepOrigin.xyz;
                float x=dot(p,_SweepDirection.xyz)/max(.001,_SweepExtent)*.5+.5;
                float width=max(.001,_BandWidth);
                float center=lerp(-width,1+width,_SweepProgress);
                float dist=abs(x-center)/width;
                half a=(1-smoothstep(0,1,dist));
                half core=1-smoothstep(0,.2,dist);
                return half4(_SheenColor.rgb*_SheenIntensity*(a*.55+core*.45),0);
            }
            ENDHLSL
        }
    }
}
