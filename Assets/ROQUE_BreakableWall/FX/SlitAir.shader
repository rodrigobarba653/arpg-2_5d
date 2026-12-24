Shader "ROQUE/URP/Light through steel"
{
    Properties
    {
        [HDR] _Core ("White light",Color) = (.89,.99,1,1)
        [HDR] _Mist ("Scattered light",Color) = (.4,.85,.91,1)
        [HDR] _Speck ("Dust",Color) = (.92,.95,.96,1)
        _Power ("Emission",Float) = 3.1
        _Breath ("Variation",Vector) = (.05,.18,0,0)
        _Glow ("Glow",Vector) = (.21,1,.5,1)
        _Shaft ("Rays",Vector) = (.22,1,.18,.2)
        _Dust ("Motes",Vector) = (.33,1,1,1)
        _Wind ("Drift",Vector) = (0,1,.5,1)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" "DisableBatching"="True"}
        Pass
        {
            Tags {"LightMode"="SRPDefaultUnlit"}
            Cull Back ZWrite Off ZTest LEqual Blend One One ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Core,_Mist,_Speck,_Breath,_Glow,_Shaft,_Dust,_Wind;
                float _Power;
            CBUFFER_END
            struct App
            {
                float4 p:POSITION; float4 attr:COLOR;
                float4 a:TEXCOORD0; float4 b:TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Out
            {
                float4 p:SV_POSITION; float4 a:TEXCOORD0; float4 b:TEXCOORD1;
                float4 k:TEXCOORD2; float3 obj:TEXCOORD3;
                float2 eyeFog:TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Out Vert(App i)
            {
                Out o=(Out)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.a=i.a;o.b=i.b;o.k=i.attr;
                float3 p=i.p.xyz;
                if(i.attr.x>1.5)
                {
                    float seed=i.attr.z;
                    float phase=seed*82.93+_Time.y*_Dust.z*(.48+seed*.87);
                    float3 flow=float3(.54*sin(phase*1.27+seed),sin(phase*.91),.38*cos(phase*1.41));
                    flow.xy+=_Wind.xy*sin(phase*.77);
                    p+=flow*_Wind.z*i.a.w;
                    o.k.y*=step(seed,_Dust.x)*(.22+.78*pow(.5+.5*cos(phase*1.76),2.0));
                }
                o.obj=p;
                float3 view=TransformWorldToView(TransformObjectToWorld(p));
                if(i.attr.x>1.5)
                {
                    float pixel=2*lerp(-view.z,1.0,unity_OrthoParams.w)/max(.01,abs(UNITY_MATRIX_P[1][1])*_ScaledScreenParams.y);
                    float size=i.a.z*length(TransformObjectToWorldDir(float3(1,0,0),false))*_Dust.y;
                    float r=max(size,.88*pixel);
                    o.k.y*=saturate(size/max(.00001,r));
                    view.xy+=r*i.a.xy;
                }
                o.p=mul(UNITY_MATRIX_P,float4(view,1));
                o.eyeFog=float2(-view.z,ComputeFogFactor(o.p.z));
                return o;
            }
            // Orthographic and perspective rays are intersected with the lobe in wall space.
            float scatter(Out i)
            {
                float3 axis=i.b.xyz;
                float len=max(.001,length(axis));
                float3 unitAxis=axis/len;
                float3 ray=normalize(TransformWorldToObjectDir(-GetWorldSpaceNormalizeViewDir(TransformObjectToWorld(i.obj)),false));
                float3 start=i.obj-i.a.xyz;
                float axial=dot(start,unitAxis);
                float slope=dot(ray,unitAxis);
                float3 transverse=ray-unitAxis*slope;
                float3 rel=start-unitAxis*axial;
                float widen=(i.b.w-i.a.w)/len;
                float rr=i.a.w+widen*axial;
                float k=widen*slope;
                float A=dot(transverse,transverse)-k*k;
                float B=dot(rel,transverse)-rr*k;
                float C=dot(rel,rel)-rr*rr;
                float det=max(B*B-A*C,0);
                float farSide=(-B+sqrt(det))/(abs(A)<.00001 ? .00001:A);
                float cap=slope>=0 ? (len-axial)/max(.0001,slope):-axial/min(-.0001,slope);
                float endDist=min(max(0,cap),A>.00001 ? max(0,farSide):len*2);
                // Guard against a missing camera depth texture. Normal depth testing still applies.
                float raw=SampleSceneDepth(GetNormalizedScreenSpaceUV(i.p));
                if(raw>.000001 && raw<.999999)
                {
                    float scene=LinearEyeDepth(raw,_ZBufferParams);
                    #if UNITY_REVERSED_Z
                    raw=1-raw;
                    #endif
                    if(unity_OrthoParams.w>.5) scene=lerp(_ProjectionParams.y,_ProjectionParams.z,raw);
                    float dz=max(.001,-mul((float3x3)UNITY_MATRIX_V,TransformObjectToWorldDir(ray,false)).z);
                    endDist=min(endDist,max(0,scene-i.eyeFog.x)/dz);
                }
                float sum=0;
                // Fixed quadrature avoids screen-space dithering and temporal noise on camera moves.
                [unroll] for(int j=0;j<5;j++)
                {
                    float distanceAlongRay=endDist*((j+.5)*.2);
                    float along=saturate((axial+slope*distanceAlongRay)/len);
                    float3 across=rel+transverse*distanceAlongRay;
                    float radius=max(.0001,lerp(i.a.w,i.b.w,along));
                    float normalizedR2=dot(across,across)/(radius*radius);
                    float falloff=saturate(1-normalizedR2);
                    float extinction=(1-along)*(1-along);
                    sum+=pow(falloff,max(.55,_Shaft.y))*extinction/(radius+.019);
                }
                float time=_Time.y*_Shaft.w;
                float density=1+_Shaft.z*(.63*sin(9*i.obj.y+time*3+5*i.k.z)+.37*cos(14*i.obj.x-time*5));
                return min(1.35,sum*.2*endDist)*density*i.k.y;
            }
            half4 Frag(Out i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 light=0;
                if(i.k.x<.5)
                {
                    float breakup=.93+.07*sin(41*i.a.y+18*i.a.x);
                    light=_Mist.rgb*pow(max(0,i.k.y),_Glow.y)*_Glow.x*breakup;
                }
                else if(i.k.x<1.5) light=_Mist.rgb*scatter(i)*_Shaft.x;
                else
                {
                    float r2=dot(i.a.xy,i.a.xy);
                    float w=saturate(1-r2);
                    light=_Speck.rgb*(.68*w*w*w+.32*w)*i.k.y*_Dust.w;
                }
                float t=_Time.y*_Breath.y*6.2831853;
                light*=_Power*_Glow.w*(1+_Breath.x*(.66*sin(t)+.34*sin(t*1.54+i.obj.y*6.8)));
                return half4(MixFogColor(light,half3(0,0,0),i.eyeFog.y),0);
            }
            ENDHLSL
        }
    }
}
