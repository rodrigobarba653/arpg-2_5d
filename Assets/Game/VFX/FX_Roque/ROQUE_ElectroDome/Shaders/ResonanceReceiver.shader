Shader "ROQUE/ElectroDome V2/Sprite highlights"
{
    Properties { [PerRendererData] _MainTex ("Sprite",2D)="white"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_TexelSize,_Receiver,_LightTint;
            float4 _Sources[4],_Weights;
            float2 _Mirror;
            CBUFFER_END
            struct Input { float3 p:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct Output { float4 p:SV_POSITION; float2 uv:TEXCOORD0; float3 w:TEXCOORD1; float alpha:TEXCOORD2; };
            Output Vert(Input v)
            {
                Output o;
                v.p.xy*=_Mirror;
                o.w=TransformObjectToWorld(v.p);
                o.p=TransformWorldToHClip(o.w);
                o.uv=v.uv; o.alpha=v.color.a;
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                half4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                float2 dx=float2(_MainTex_TexelSize.x,0);
                float2 dy=float2(0,_MainTex_TexelSize.y);
                float2 grad=float2(SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv-dx).a-SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv+dx).a,
                                   SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv-dy).a-SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv+dy).a);
                float3 edge=TransformObjectToWorldDir(float3(grad*_Mirror,.0001));
                float3 normal=TransformObjectToWorldNormal(float3(0,0,-1));
                float illumination=0;
                [unroll] for(int j=0;j<4;j++)
                {
                    float3 delta=_Sources[j].xyz-i.w;
                    float3 L=SafeNormalize(delta);
                    float d=saturate(1-length(delta)/max(.01,_Sources[j].w));
                    float diffuse=(.13+.34*abs(dot(normal,L)))*_Receiver.x;
                    float rim=saturate(dot(edge,L))*saturate(length(grad))*_Receiver.y;
                    illumination+=_Weights[j]*pow(d,max(.15,_Receiver.z))*(diffuse+rim);
                }
                float3 response=lerp(float3(.52,.52,.52),tex.rgb+.075,_Receiver.w);
                return half4(min(_LightTint.rgb*response*illumination,_LightTint.aaa)*tex.a*i.alpha,0);
            }
            ENDHLSL
        }
    }
}
