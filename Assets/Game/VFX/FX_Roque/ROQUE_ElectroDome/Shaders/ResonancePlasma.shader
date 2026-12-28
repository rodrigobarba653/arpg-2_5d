Shader "ROQUE/ElectroDome V2/Resonance plasma"
{
    Properties { _Flow ("Field flow",2D)="gray"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+15" "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off
            ColorMask RGB
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "RoqueIntersection.hlsl"
            TEXTURE2D(_Flow); SAMPLER(sampler_Flow);
            CBUFFER_START(UnityPerMaterial)
            float4 _Body,_Branch,_Film,_FilmMotion,_Surface,_Pattern;
            float4 _Electrodes[4];
            float4x4 _FieldFromWorld;
            float _PulseGain,_EDDepthFade;
            CBUFFER_END
            struct Input { float3 p:POSITION; float3 n:NORMAL; };
            struct Output { float4 p:SV_POSITION; float3 os:TEXCOORD0; float3 world:TEXCOORD1; float3 n:TEXCOORD2; };
            Output Vert(Input i)
            {
                Output o;
                float3 world=TransformObjectToWorld(i.p);
                o.os=mul(_FieldFromWorld,float4(world,1)).xyz;
                o.n=TransformObjectToWorldNormal(i.n);
                float t=_FilmMotion.x;
                float rupture=_FilmMotion.w;
                float lift=sin(dot(o.os,float3(9.3,-4.2,3.6))+t*6)*.5+.5;
                float bend=cos(dot(o.os,float3(-3.4,11.2,6.7))-t*3);
                float deformation=.025*bend+rupture*rupture*(lift*.49+bend*.16)*_Pattern.z;
                o.world=world+o.n*deformation*_Electrodes[0].w;
                o.p=TransformWorldToHClip(o.world);
                return o;
            }
            float3 Flow(float3 p)
            {
                float3 a=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,p.xz+.17*p.y).rgb;
                float3 b=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,p.zy-.21*p.x).rgb;
                return .5*(a+b);
            }
            half4 Frag(Output i):SV_Target
            {
                if(_FilmMotion.y<.5) clip(i.os.y);
                float3 n=normalize(i.n);
                float facing=dot(n,GetWorldSpaceNormalizeViewDir(i.world));
                float side=facing>=0 ? _Surface.y : _Surface.z;
                float rim=pow(saturate(1-abs(facing)),max(.05,_Film.y));
                float t=_FilmMotion.x;
                float3 p=i.os*max(.01,_Film.z)*.082;
                float3 first=Flow(p+float3(.17,-.21,.13)*t);
                float3 warp=(first-.5)*_Pattern.x;
                float3 fine=Flow(p*2.37+warp+float3(-.24,.14,.21)*t);
                float3 swirl=Flow(p*.77+warp*.58+fine*.16*_Pattern.y-float3(t*.08,t*.24,0));
                float hot=0;
                [unroll] for(int k=0;k<4;k++)
                {
                    float3 d=(i.world-_Electrodes[k].xyz)/_Electrodes[k].w;
                    hot=max(hot,exp2(-5.6*dot(d,d)));
                }
                float surge=pow(.5+.5*sin(i.os.y*13-t*14+warp.x*5),6)*_PulseGain;
                float interference=abs(swirl.x-.5+(fine.b-.5)*.31);
                float thread=1-smoothstep(.009,.063,interference);
                float visible=smoothstep(.31,.72,first.g*.54+swirl.b*.46+.21*hot*_Pattern.w);
                float mask=visible*(.14+.62*thread+.33*surge+.55*hot*_Pattern.w)*(.32+1.6*rim);
                float formation=1-smoothstep(_Surface.w-.14,_Surface.w+.15,i.os.y*.88+warp.y*.12);
                float fracture=lerp(.5,first.r*.58+fine.b*.42,saturate(_Pattern.z));
                float dissolve=smoothstep(_FilmMotion.w*1.15-.12,_FilmMotion.w*1.15+.11,fracture);
                float spectral=.5+.5*cos(8*swirl.r+4*rim+t*.94);
                float3 tint=lerp(_Body.rgb,_Branch.rgb,saturate(spectral*_Film.w));
                tint=lerp(tint,float3(.055,.89,.81),smoothstep(.57,.84,fine.r)*.49);
                float depth=RoqueIntersection(i.p,-TransformWorldToView(i.world).z,_EDDepthFade);
                float strength=mask*formation*dissolve*side*depth*_Film.x*_Surface.x;
                float3 rgb=tint*strength;
                if(_FilmMotion.z>0)
                {
                    float2 uv=GetNormalizedScreenSpaceUV(i.p);
                    float2 shift=(fine.xy-.5)*_FilmMotion.z;
                    rgb+=(SampleSceneColor(saturate(uv+shift))-SampleSceneColor(uv))*saturate(strength*3);
                }
                return half4(rgb,0);
            }
            ENDHLSL
        }
    }
}
