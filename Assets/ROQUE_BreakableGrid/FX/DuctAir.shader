Shader "ROQUE/URP/DuctAir"
{
    Properties
    {
        [MainTexture] _BaseMap("Density", 2D) = "white" {}
        _SoftDistance("Contact fade",Range(0,1)) = .25
        _Heat("Incandescence",Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Destination",Float) = 10
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off Blend SrcAlpha [_DstBlend]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #if UNITY_VERSION >= 600100
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #else
            #pragma multi_compile _ _FORWARD_PLUS
            #endif
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _SoftDistance, _Heat, _DstBlend;
            CBUFFER_END
            struct App
            {
                float4 vertex : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Data
            {
                float4 pos : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float eye : TEXCOORD1;
                half fog : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Data Vert(App v)
            {
                Data o = (Data)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.vertex.xyz);
                o.pos=p.positionCS;
                o.eye=-p.positionVS.z;
                o.fog=ComputeFogFactor(o.pos.z);
                o.uv=v.uv;
                Light key=GetMainLight();
                half3 sky=SampleSH(half3(0,1,0));
                half3 fill=SampleSH(half3(0,-1,0));
                half3 response=max(half3(.055,.06,.072),sky*.68h+fill*.32h)
                    + key.color*(.21h+.37h*saturate(key.direction.y))*key.distanceAttenuation;
                o.color=half4(v.color.rgb*(_Heat>0 ? half3(_Heat,_Heat,_Heat):response),v.color.a);
                return o;
            }
            half4 Frag(Data i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
                half4 c=tex*i.color;
                if(_SoftDistance>.001)
                {
                    float raw=SampleSceneDepth(GetNormalizedScreenSpaceUV(i.pos));
                    if(raw>.000001 && raw<.999999)
                    {
                        float scene=LinearEyeDepth(raw,_ZBufferParams);
                        if(unity_OrthoParams.w>.5)
                        {
                            #if UNITY_REVERSED_Z
                            raw=1-raw;
                            #endif
                            scene=lerp(_ProjectionParams.y,_ProjectionParams.z,raw);
                        }
                        c.a*=saturate((scene-i.eye)/_SoftDistance);
                    }
                }
                if(_Heat>0) c.rgb=MixFogColor(c.rgb,half3(0,0,0),i.fog);
                else c.rgb=MixFog(c.rgb,i.fog);
                return c;
            }
            ENDHLSL
        }
    }
}
