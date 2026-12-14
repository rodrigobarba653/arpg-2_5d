#ifndef ROQUE_INTERSECTION_INCLUDED
#define ROQUE_INTERSECTION_INCLUDED

// Soft depth fade against the camera depth texture. Shipped with ElectroDome V1;
// V2 shaders still include this file by relative path.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

float RoqueIntersection(float4 clipPos, float eyeZ, float fade)
{
    if (fade <= 0.0001)
        return 1.0;

    float2 uv = GetNormalizedScreenSpaceUV(clipPos);
#if UNITY_REVERSED_Z
    float raw = SampleSceneDepth(uv);
#else
    float raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, SampleSceneDepth(uv));
#endif
    float scene = LinearEyeDepth(raw, _ZBufferParams);
    return saturate((scene - eyeZ) / max(0.0001, fade));
}

#endif
