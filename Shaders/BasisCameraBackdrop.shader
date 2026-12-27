Shader "Hidden/Basis/Camera/Backdrop"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Cull Off
        ZWrite Off
        ZTest Always

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex);
        float4 _MainTex_TexelSize;
        float4 _BlurStep;

        struct Attributes
        {
            float4 vertex : POSITION;
            float2 uv : TEXCOORD0;
        };
        struct Varyings
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
        };
        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.position = TransformObjectToHClip(input.vertex.xyz);
            output.uv = input.uv;
            return output;
        }
        float3 Read(float2 uv)
        {
            return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, uv, 0).rgb;
        }
        ENDHLSL

        Pass
        {
            Name "Shrink"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy;
                float3 sum = Read(input.uv + t * float2(-1, -1)) + Read(input.uv + t * float2(1, -1)) + Read(input.uv + t * float2(-1, 1)) + Read(input.uv + t * float2(1, 1));
                // One bad pixel would otherwise spread into a black or white square.
                return float4(clamp(sum * 0.25, 0.0, 8.0), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy * _BlurStep.xy;
                float3 sum = Read(input.uv) * 0.2270270;
                sum += (Read(input.uv + t * 1.3846154) + Read(input.uv - t * 1.3846154)) * 0.3162162;
                sum += (Read(input.uv + t * 3.2307692) + Read(input.uv - t * 3.2307692)) * 0.0702703;
                return float4(sum, 1.0);
            }
            ENDHLSL
        }
    }
}
