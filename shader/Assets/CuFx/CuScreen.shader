Shader "Hidden/CuScreenFx"
{
    Properties
    {
        _MainTex ("Screen", 2D) = "white" {}
        _PainImage ("Pain image", 2D) = "black" {}
        _PainNoise ("Pain noise", 2D) = "gray" {}
        _PainGrain ("Pain grain", 2D) = "black" {}
        _MoodOverlay ("Mood overlay", 2D) = "black" {}
        _IceOverlay ("Ice overlay", 2D) = "black" {}
        _WarpMask ("Warp mask", 2D) = "black" {}
        _SleepVignette ("Sleep vignette", 2D) = "black" {}
        _Pain ("Pain", Range(0, 1.2)) = 0
        _Insanity ("Low mood", Range(0, 1)) = 0
        _PainWarp ("Pain warp", Range(0, 0.2)) = 0
        _Frost ("Cold", Range(0, 1)) = 0
        _Heat ("Heat", Range(0, 1)) = 0
        _Sickness ("Sickness", Range(0, 1)) = 0
        _Blur ("Fading consciousness", Range(0, 1.5)) = 0
        _Strength ("Strength", Range(0, 1)) = 1
        _Black ("Gone black", Range(0, 1)) = 0
        _EyesClosed ("Dark ring", Range(0, 1)) = 0
        _PainZoom ("Pain zoom", Range(4, 40)) = 16
        _BrainTex ("Brain stains", 2D) = "gray" {}
        _Damage ("Brain damage", Range(0, 2)) = 0
        _Aberration ("Colour split", Range(0, 3)) = 0
        _Distort ("Fish eye", Range(-0.3, 0.3)) = 0
        _Dim ("Dark edges", Range(0, 1.4)) = 0
        _Saturation ("Saturation", Range(1, 4)) = 1
        _Blind ("Eyes gone", Range(0, 1)) = 0
        _Sight ("Blind sight range", Float) = 15
        _DirtTex ("Lens dirt", 2D) = "black" {}
        _Dirt ("Lens dirt amount", Range(0, 1)) = 0
        _Double ("Double vision", Range(0, 1)) = 0
        _LostSide ("Lost eye", Range(-1, 1)) = 1
        _HalfBlind ("One eye gone", Range(0, 1)) = 0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "CuScreenCore.hlsl"

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(CuScreen(i.uv), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Damaged"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "CuBrainCore.hlsl"

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(CuDamaged(i.uv), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Drugged"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "CuBrainCore.hlsl"

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(CuDrugged(i.uv), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Blind"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "CuBlindCore.hlsl"

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(CuBlind(i.uv), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Dirt"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "CuDirtCore.hlsl"

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(CuDirty(i.uv), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Double"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "CuDoubleCore.hlsl"

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(CuDoubled(i.uv), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "HalfBlind"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "CuHalfBlindCore.hlsl"

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(CuHalfBlind(i.uv), 1.0);
            }
            ENDHLSL
        }
    }
}
