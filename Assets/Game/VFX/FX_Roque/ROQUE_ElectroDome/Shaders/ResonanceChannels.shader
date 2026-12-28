Shader "ROQUE/ElectroDome V2/Resonance channels"
{
    Properties { _Density ("Discharge density",2D)="gray"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+34" "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            ColorMask RGB
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Density); SAMPLER(sampler_Density);
            CBUFFER_START(UnityPerMaterial)
            float4 _Core,_Body,_Branch,_Front,_Ribbon,_Ray;
            float4 _Bands,_Energy,_Motion,_Storm,_Silhouette,_PixelStyle;
            CBUFFER_END
            struct Input { float3 p:POSITION; float4 packed:COLOR; float2 uv:TEXCOORD0; };
            struct Output { float4 p:SV_POSITION; float4 packed:TEXCOORD0; float2 uv:TEXCOORD1; float3 world:TEXCOORD2; };
            Output Vert(Input i)
            {
                Output o;
                o.world=TransformObjectToWorld(i.p);
                float grid=max(.0001,_PixelStyle.y);
                o.world=lerp(o.world,round(o.world/grid)*grid,saturate(_PixelStyle.x));
                o.p=TransformWorldToHClip(o.world);
                o.packed=i.packed;
                o.uv=i.uv;
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                float kind=floor((i.uv.x+1.5)*.25);
                float side=i.uv.x-kind*4;
                float s=i.uv.y;
                float seed=i.packed.w;
                float t=_Motion.x;
                float drift=t*(1.2-.86*_Storm.w);
                float3 broad=SAMPLE_TEXTURE2D(_Density,sampler_Density,float2(s*.23+seed-drift*.14,side*.13+seed+t*.17)).rgb;
                float3 fine=SAMPLE_TEXTURE2D(_Density,sampler_Density,float2(s*.71+t*.31,side*.22+drift*.46+seed)).rgb;
                float flow=frac(s*.32-_Motion.y*t*.72+seed);
                float pulse=exp2(-pow(abs(flow-.5)/max(.015,_Motion.z*.52),2));
                float local=lerp(1,.58+broad.b*.75+fine.g*.36,_Storm.x);
                float width=max(.035,i.packed.b)*max(.2,local);
                float shift=(broad.r-.5)*.17*_Storm.z+(fine.r-.5)*.067*_Storm.y;
                float3 tint=_Body.rgb;
                float3 band=_Bands.xyz;
                if(kind==1) tint=lerp(_Body.rgb,_Branch.rgb,.68);
                if(kind==2) { tint=_Front.rgb; band=float3(.046,.235,.49); shift*=1.32; }
                if(kind==3) { tint=lerp(_Ribbon.rgb,_Branch.rgb,.36*broad.b); band=float3(.032,.114,.53); shift*=.12; }
                if(kind==4) { tint=_Ray.rgb; band=float3(.085,.184,.48); shift=0; }
                float x=abs(side-shift)/width;
                float aa=max(.001,fwidth(side)*.48/width);
                float coreWidth=max(.001,band.x*(.59+.84*fine.b));
                float core=exp2(-1.8*x*x/max(.000001,coreWidth*coreWidth+aa*aa))*saturate(coreWidth/aa);
                float body=exp2(-2.5*x*x/max(.00001,band.y*band.y));
                float corona=exp2(-2.8*pow(x/max(.003,band.z),max(.2,_Bands.w)));
                float edge=1-smoothstep(.62,.995,abs(side));
                float boost=1+_Motion.w*(pulse*1.95+.17*sin(35*s-12*t+seed));
                float broadening=1.0+.5*pulse;
                float3 rgb=_Core.rgb*core*_Energy.x*.63+tint*body*_Energy.y*(.22+.43*fine.g);
                rgb+=lerp(tint,_Branch.rgb,.35*broad.r)*corona*_Energy.z*(1.1+broadening*broad.g);
                rgb=lerp(rgb,round(rgb*_PixelStyle.z)/max(2,_PixelStyle.z),saturate(_PixelStyle.x));
                float3 view=GetWorldSpaceNormalizeViewDir(i.world);
                float3 offset=i.world-_Silhouette.xyz;
                float lateral=length(offset-dot(offset,view)*view)/max(.01,_Silhouette.w);
                float preserve=lerp(.25,1,smoothstep(.085,.245,lateral));
                if(kind>=2) preserve=1;
                return half4(max(0,rgb*edge*boost*i.packed.g*4*_Energy.w*preserve),0);
            }
            ENDHLSL
        }
    }
}
