Shader "Hidden/Basis/Camera/Blur"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        HLSLINCLUDE
        #pragma target 3.5
        #pragma editor_sync_compilation

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Filtering.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        TEXTURE2D_X(_BasisBlurDepthOfField);
        TEXTURE2D_X(_BasisBlurBloom);
        float4 _BasisBlurDepthOfField_TexelSize;
        float4 _BasisBlurBloom_TexelSize;

        // xy: size of the picture, zw: where the four samples of the smaller picture lie.
        float4 _BasisBlurSize;
        // Bokeh: focus distance, strength, widest radius, one line of the 1080 lines picture. Gaussian: start, end.
        float4 _BasisBlurLens;
        // Bokeh: from where to where everything is sharp. Both are the focus distance while nobody is kept sharp.
        float4 _BasisBlurSharp;
        // x: 0 none, 1 Gaussian, 2 bokeh. y: the alpha of the picture matters.
        float4 _BasisBlurUse;
        // x: strength, yzw: tint.
        float4 _BasisBlurBloomTint;

        float EyeDepth(float2 uv)
        {
            uint2 pixel = min(uint2(uv * _BasisBlurSize.xy), uint2(_BasisBlurSize.xy) - 1);
            return LinearEyeDepth(LOAD_TEXTURE2D_X(_CameraDepthTexture, pixel).x, _ZBufferParams);
        }

        // Bokeh from -1 (near) to 1 (far), Gaussian from 0 to 1.
        float Blurred(float2 uv)
        {
            float depth = EyeDepth(uv);
            if (_BasisBlurUse.x > 1.5)
            {
                // Counted from the nearer edge, so nothing steps where the blur begins, and far away it is as strong as without a zone.
                return clamp((1.0 - clamp(depth, _BasisBlurSharp.x, _BasisBlurSharp.y) / depth) * _BasisBlurLens.y, -1.0, 1.0);
            }
            return saturate((depth - _BasisBlurLens.x) / (_BasisBlurLens.y - _BasisBlurLens.x));
        }
        ENDHLSL

        Pass
        {
            Name "BasisCameraBlurResize"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float4 offset = float4(_BasisBlurSize.zw, -_BasisBlurSize.zw);
                float4 colour = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + offset.xy, 0);
                colour += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + offset.zy, 0);
                colour += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + offset.xw, 0);
                colour += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + offset.zw, 0);
                return colour * 0.25;
            }
            ENDHLSL
        }

        Pass
        {
            Name "BasisCameraBlurAmount"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float blurred = Blurred(UnityStereoTransformScreenSpaceTex(input.texcoord));
                return _BasisBlurUse.x > 1.5 ? blurred * 0.5 + 0.5 : blurred;
            }
            ENDHLSL
        }

        Pass
        {
            Name "BasisCameraBlurCompose"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float4 picture = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0);
                float3 colour = picture.rgb;

                UNITY_BRANCH
                if (_BasisBlurUse.x > 0.5)
                {
                    float blurred = Blurred(uv);
                    float4 soft = SampleTexture2DBicubic(TEXTURE2D_X_ARGS(_BasisBlurDepthOfField, sampler_LinearClamp), uv, _BasisBlurDepthOfField_TexelSize.zwxy, (1.0).xx, unity_StereoEyeIndex);
                    if (_BasisBlurUse.x > 1.5)
                    {
                        // The same steps as in a 1080 lines picture, so the edge between sharp and soft lies where it lies there.
                        float distant = smoothstep(_BasisBlurLens.w * 2.0, _BasisBlurLens.w * 4.0, blurred * _BasisBlurLens.z);
                        colour = lerp(colour, soft.rgb, distant + soft.a - distant * soft.a);
                    }
                    else if (blurred > 0.0)
                    {
                        float mixed = saturate(sqrt(blurred * TWO_PI));
                        colour = lerp(colour, soft.rgb, mixed);
                    }
                    if (_BasisBlurUse.y > 0.5 && picture.a <= 0.0)
                    {
                        colour = picture.rgb;
                    }
                }

                UNITY_BRANCH
                if (_BasisBlurBloomTint.x > 0.0)
                {
                    float3 glow = SampleTexture2DBicubic(TEXTURE2D_X_ARGS(_BasisBlurBloom, sampler_LinearClamp), uv, _BasisBlurBloom_TexelSize.zwxy, (1.0).xx, unity_StereoEyeIndex).rgb;
                    colour += glow * _BasisBlurBloomTint.x * _BasisBlurBloomTint.yzw;
                }
                return float4(colour, picture.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
