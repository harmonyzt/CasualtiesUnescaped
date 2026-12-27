// One eye gone. Casualties: Unknown halves the view (_EyeDamage = 1); here the lost side goes dark from the middle
// outwards, and the middle itself stays clear for the sights.
#ifndef CU_HALF_BLIND_CORE
#define CU_HALF_BLIND_CORE

float _LostSide;   // -1 left eye, 1 right eye
float _HalfBlind;  // 0..1

Texture2D _MainTex;  SamplerState sampler_MainTex;

float3 CuHalfBlind(float2 uv)
{
    float3 col = _MainTex.SampleLevel(sampler_MainTex, uv, 0).rgb;
    float2 ndc = uv * 2.0 - 1.0;

    // The bridge of the nose: the edge leans outwards at the top and further at the bottom.
    float edge = 0.06 + 0.10 * ndc.y * ndc.y;
    float dark = smoothstep(edge, edge + 0.42, ndc.x * _LostSide);
    return col * (1.0 - 0.99 * dark * _HalfBlind);
}
#endif
