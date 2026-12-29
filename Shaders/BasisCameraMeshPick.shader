Shader "Hidden/Basis/Camera/MeshPick"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        Pass
        {
            Name "BasisCameraMeshPick"
            Blend Off
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex PickVert
            #pragma fragment PickFrag
            #pragma target 3.5
            #pragma editor_sync_compilation

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BasisPickMap);
            SAMPLER(sampler_BasisPickMap);
            // Looks along the ray, whatever camera renders.
            float4x4 _BasisPickMatrix;
            float4 _BasisPickOrigin;
            float4 _BasisPickDirection;
            float4 _BasisPickMapShape;
            // x: alpha of the colour, y: what is less than this is not there.
            float4 _BasisPickClip;
            float _BasisPickWho;

            struct PickAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct PickVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            PickVaryings PickVert(PickAttributes input)
            {
                PickVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = mul(_BasisPickMatrix, float4(output.positionWS, 1.0));
                output.uv = input.uv * _BasisPickMapShape.xy + _BasisPickMapShape.zw;
                return output;
            }

            float4 PickFrag(PickVaryings input) : SV_Target
            {
                // One pixel says nothing about how far the texture is away, so the largest size is asked.
                float alpha = SAMPLE_TEXTURE2D_LOD(_BasisPickMap, sampler_BasisPickMap, input.uv, 0).a * _BasisPickClip.x;
                clip(alpha - _BasisPickClip.y);
                return float4(_BasisPickWho, dot(input.positionWS - _BasisPickOrigin.xyz, _BasisPickDirection.xyz), 0.0, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
