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
        // Bokeh: how far each pixel of the smaller picture spreads, and of every tile of it the widest, the smallest and the nearest.
        TEXTURE2D_X(_BasisBlurAmount);
        TEXTURE2D_X(_BasisBlurWidest);
        TEXTURE2D_X(_BasisBlurHalf);
        float4 _BasisBlurDepthOfField_TexelSize;
        float4 _BasisBlurBloom_TexelSize;

        // xy: size of the picture, zw: where the four samples of the smaller picture lie.
        float4 _BasisBlurSize;
        // Bokeh: radius far behind the focus and the widest there is, in pixels of the smaller picture. Gaussian: start, end.
        float4 _BasisBlurLens;
        // xy: size of the smaller picture, zw: of its half.
        float4 _BasisBlurSmall;
        // Corners of the aperture, how straight its edges are, its turn, and how far an edge's middle is from the centre.
        float4 _BasisBlurBlades;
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

        #define TILE 36
        #define GOLDEN_ANGLE 2.39996323
        // Up to here the samples lie as close as the pixels, further out wide apart in the half as large picture, and what they miss is filled
        // in after.
        #define DENSE 8.0
        #define COARSE 2.0

        // Bokeh: the radius a point spreads over in pixels of the smaller picture, below 0 in front of the focus. Gaussian from 0 to 1.
        float Blurred(float2 uv)
        {
            float depth = EyeDepth(uv);
            if (_BasisBlurUse.x > 1.5)
            {
                // Counted from the nearer edge, so nothing steps where the blur begins, and far away it is as strong as without a zone.
                float radius = (1.0 - clamp(depth, _BasisBlurSharp.x, _BasisBlurSharp.y) / depth) * _BasisBlurLens.x;
                // A real lens's circle, that nears the widest but never passes it.
                float wide = min(abs(radius) / _BasisBlurLens.y, 200.0);
                return sign(radius) * _BasisBlurLens.y * wide / sqrt(sqrt(1.0 + wide * wide * wide * wide));
            }
            return saturate((depth - _BasisBlurLens.x) / (_BasisBlurLens.y - _BasisBlurLens.x));
        }

        float3 WithDepthOfField(float4 picture, float2 uv)
        {
            float3 colour = picture.rgb;
            float blurred = Blurred(uv);
            float4 soft = SampleTexture2DBicubic(TEXTURE2D_X_ARGS(_BasisBlurDepthOfField, sampler_LinearClamp), uv, _BasisBlurDepthOfField_TexelSize.zwxy, (1.0).xx, unity_StereoEyeIndex);
            if (_BasisBlurUse.x > 1.5)
            {
                // The alpha is how much of something near lies over the pixel. The smaller picture blurs by 2.5 of its pixels at the least, so a
                // smaller circle gets a share of it that spreads as wide.
                colour = lerp(colour, soft.rgb, saturate(max(blurred * blurred * 0.16, soft.a * 3.0)));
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
            return colour;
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
                return Blurred(UnityStereoTransformScreenSpaceTex(input.texcoord));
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
                    colour = WithDepthOfField(picture, uv);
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

        Pass
        {
            Name "BasisCameraBlurComposeSmall"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // What the bloom is made of. Without the bloom itself.
            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float4 picture = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0);
                return float4(WithDepthOfField(picture, uv), picture.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "BasisCameraBlurWidest"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int2 last = int2(_BasisBlurSmall.xy) - 1;
                int2 first = int2(UnityStereoTransformScreenSpaceTex(input.texcoord) * ceil(_BasisBlurSmall.xy / TILE)) * TILE;
                float3 found = float3(0.0, 1e4, 1e4);
                UNITY_LOOP
                for (int y = 0; y < TILE; y++)
                {
                    UNITY_LOOP
                    for (int x = 0; x < TILE; x++)
                    {
                        float circle = LOAD_TEXTURE2D_X(_BlitTexture, min(first + int2(x, y), last)).x;
                        found = float3(max(found.x, abs(circle)), min(found.yz, float2(abs(circle), circle)));
                    }
                }
                return float4(found, 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "BasisCameraBlurHalve"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // Every second pixel's circle, with the smoothed colour of those around it as far from the focus. The others' would spread as widely.
            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int2 last = int2(_BasisBlurSmall.xy) - 1;
                int2 corner = int2(UnityStereoTransformScreenSpaceTex(input.texcoord) * _BasisBlurSmall.zw) * 2;
                float circle = LOAD_TEXTURE2D_X(_BasisBlurAmount, min(corner, last)).x;
                float4 sum = 0.0;
                for (int y = -1; y <= 2; y++)
                {
                    for (int x = -1; x <= 2; x++)
                    {
                        int2 pixel = clamp(corner + int2(x, y), int2(0, 0), last);
                        float weight = (x == 0 || x == 1 ? 3.0 : 1.0) * (y == 0 || y == 1 ? 3.0 : 1.0);
                        weight *= step(abs(LOAD_TEXTURE2D_X(_BasisBlurAmount, pixel).x - circle), 1.0 + 0.25 * abs(circle));
                        sum += float4(LOAD_TEXTURE2D_X(_BlitTexture, pixel).rgb, 1.0) * weight;
                    }
                }
                return float4(sum.rgb / sum.a, circle);
            }
            ENDHLSL
        }

        Pass
        {
            Name "BasisCameraBlurLens"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // From near to far, each a colour times its cover and the cover. Circles from 2 pixels to the widest make four layers, shared by the
            // two next to them.
            struct Layers
            {
                float4 near;
                // How much of the near spreads wider than its own pixels.
                float nearWide;
                float4 focus;
                float4 far[4];
                // What lies around here in the layers behind the near, however little it spreads: a guess at what the near hides. Lamps hardly
                // count, a guess must not shine.
                float4 hiddenFocus;
                float4 hiddenFar[4];
            };

            float4 Small(int2 pixel)
            {
                pixel = clamp(pixel, int2(0, 0), int2(_BasisBlurSmall.xy) - 1);
                return float4(LOAD_TEXTURE2D_X(_BlitTexture, pixel).rgb, LOAD_TEXTURE2D_X(_BasisBlurAmount, pixel).x);
            }

            void Gather(inout Layers layers, float4 other, float reach, float area, float beside, bool hides)
            {
                float isNear = 1.0 - smoothstep(-1.5, -0.5, other.a);
                float isFar = smoothstep(0.5, 1.5, other.a);
                float isFocus = 1.0 - isNear - isFar;
                float4 part = float4(other.rgb, 1.0) * min(reach * area / (PI * max(other.a * other.a, 1.0)), 1.0);
                layers.near += part * isNear;
                layers.nearWide += part.a * smoothstep(1.5, 3.5, -other.a);
                layers.focus += part * isFocus;
                float place = clamp((log2(max(other.a, 1.0)) - 1.0) * 0.75, 0.0, 3.0);
                float4 shares = max(1.0 - abs(place - float4(0.0, 1.0, 2.0, 3.0)), 0.0) * isFar;
                int layer;
                UNITY_UNROLL
                for (layer = 0; layer < 4; layer++)
                {
                    layers.far[layer] += part * shares[layer];
                }
                UNITY_BRANCH
                if (hides)
                {
                    float dim = 1.0 / (1.0 + Max3(other.r, other.g, other.b));
                    float4 seen = float4(other.rgb, 1.0) * (dim * dim * area * beside);
                    layers.hiddenFocus += seen * isFocus;
                    UNITY_UNROLL
                    for (layer = 0; layer < 4; layer++)
                    {
                        layers.hiddenFar[layer] += seen * shares[layer];
                    }
                }
            }

            float4 Mean(float4 sum)
            {
                return float4(sum.rgb / max(sum.a, 1e-6), 1.0);
            }

            void LayUnder(inout float4 result, float4 sum)
            {
                result += Mean(sum) * min(sum.a, 1.0 - result.a);
            }

            // near: how much of what is still open the near may hide.
            void LayHidden(inout float4 result, float4 sum, float near, float all)
            {
                result += Mean(sum) * ((1.0 - result.a) * near * min(sum.a / all * 4.0, 1.0));
            }

            // How far the aperture reaches in a direction: 1 all round without straight edges.
            float Aperture(float angle)
            {
                if (_BasisBlurBlades.y <= 0.0)
                {
                    return 1.0;
                }
                float corner = cos(angle - TWO_PI / _BasisBlurBlades.x * floor((_BasisBlurBlades.x * angle + PI) / TWO_PI));
                return pow(abs(_BasisBlurBlades.w / corner), _BasisBlurBlades.y);
            }

            // What is near, in focus and far is gathered apart and laid over each other by how much of the circle it covers, so behind the soft
            // edge of something near lies the background as soft as beside it.
            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                int2 corner = int2(uv * _BasisBlurSmall.zw) * 2;
                float2 middle = float2(corner) + 1.0;

                int2 tile = corner / TILE, lastTile = int2(ceil(_BasisBlurSmall.xy / TILE)) - 1;
                // The widest circle around here, the smallest and the nearest.
                float3 widest = float3(0.0, 1e4, 1e4);
                int x, y;
                for (y = -1; y <= 1; y++)
                {
                    for (x = -1; x <= 1; x++)
                    {
                        float3 found = LOAD_TEXTURE2D_X(_BasisBlurWidest, clamp(tile + int2(x, y), int2(0, 0), lastTile)).xyz;
                        widest = float3(max(widest.x, found.x), min(widest.yz, found.yz));
                    }
                }

                Layers layers = (Layers)0;
                bool hides = widest.z < -0.5;
                float furthest = -1e9, closest = 1e9;
                for (int four = 0; four < 4; four++)
                {
                    float4 one = Small(corner + int2(four & 1, four >> 1));
                    furthest = max(furthest, one.a);
                    closest = min(closest, one.a);
                    Gather(layers, one, 1.0, 1.0, 1.0, hides);
                }

                // What a surface as far away as this pixel adds up to with these samples: 1 but for their coarseness, that would let
                // through what is behind.
                float even = max(max(-furthest, closest), 1.0), whole = 4.0 / (PI * even * even);
                float dense = widest.y > DENSE ? 0.0 : DENSE, radius = 1.23, angle = 0.0, end = widest.x + 0.5;
                UNITY_LOOP
                while (radius < end)
                {
                    float2 at = middle + float2(cos(angle), sin(angle)) * radius;
                    bool close = radius < dense;
                    float4 other;
                    UNITY_BRANCH
                    if (close)
                    {
                        other = Small(int2(floor(at)));
                    }
                    else
                    {
                        other = LOAD_TEXTURE2D_X(_BasisBlurHalf, clamp(int2(floor(at * 0.5)), int2(0, 0), int2(_BasisBlurSmall.zw) - 1));
                    }
                    float stepSize = close ? (radius < dense * 0.5 ? 0.25 : 0.5) : COARSE;
                    float area = TWO_PI * stepSize;
                    float lies = radius / Aperture(angle + _BasisBlurBlades.z);
                    float reach = smoothstep(lies - 0.5, lies + 0.5, abs(other.a));
                    UNITY_BRANCH
                    if (reach > 0.0 || hides)
                    {
                        Gather(layers, other, reach, area, (1.0 - radius / end) * (1.0 - radius / end), hides);
                    }
                    whole += smoothstep(lies - 0.5, lies + 0.5, even) * area / (PI * even * even);
                    radius += stepSize / radius;
                    angle += GOLDEN_ANGLE;
                }

                float nearShare = furthest < -1.0 ? 1.0 / whole : 1.0;
                layers.near *= nearShare;
                float farShare = closest > 1.0 ? 1.0 / whole : 1.0;
                float covered = min(layers.near.a, 1.0), floorArea = 0.03 * end * end;
                float4 hidden = layers.hiddenFocus + layers.hiddenFar[0] + layers.hiddenFar[1] + layers.hiddenFar[2] + layers.hiddenFar[3];
                float4 result = 0.0;
                LayUnder(result, layers.near);
                LayUnder(result, layers.focus);
                LayHidden(result, layers.hiddenFocus, covered, hidden.a + floorArea);
                // What is open then looks as the furthest there is.
                float4 rest = layers.near * 1e-6 + layers.focus * 1e-3;
                float weight = 1.0;
                UNITY_UNROLL
                for (int layer = 0; layer < 4; layer++)
                {
                    LayUnder(result, layers.far[layer] * farShare);
                    LayHidden(result, layers.hiddenFar[layer], covered, hidden.a + floorArea);
                    rest += layers.far[layer] * weight;
                    weight *= 4.0;
                }
                // Where nothing but a lamp is to be seen, what covers it goes on.
                hidden += Mean(result) * floorArea;
                rest += hidden * (16.0 * covered / hidden.a);
                return float4(result.rgb + rest.rgb / max(rest.a, 1e-9) * (1.0 - result.a), min(layers.nearWide * nearShare, 1.0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "BasisCameraBlurFill"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // What the wide apart samples missed: the mean with the pixels beside it that are blurred alike. Small circles stay as they are.
            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int2 last = int2(_BasisBlurSmall.zw) - 1;
                int2 pixel = min(int2(UnityStereoTransformScreenSpaceTex(input.texcoord) * _BasisBlurSmall.zw), last);
                float4 colour = LOAD_TEXTURE2D_X(_BlitTexture, pixel);
                float circle = LOAD_TEXTURE2D_X(_BasisBlurHalf, pixel).a;
                UNITY_BRANCH
                if (abs(circle) > 3.0)
                {
                    colour *= 4.0;
                    float count = 4.0;
                    for (int y = -1; y <= 1; y++)
                    {
                        for (int x = -1; x <= 1; x++)
                        {
                            int2 beside = clamp(pixel + int2(x, y), int2(0, 0), last);
                            float other = LOAD_TEXTURE2D_X(_BasisBlurHalf, beside).a;
                            float smaller = min(abs(other), abs(circle));
                            bool alike = (x != 0 || y != 0) && other * circle >= 0.0 && smaller * 2.0 >= max(abs(other), abs(circle));
                            float share = alike ? smoothstep(3.0, 6.0, smaller) * float((2 - abs(x)) * (2 - abs(y))) : 0.0;
                            colour += LOAD_TEXTURE2D_X(_BlitTexture, beside) * share;
                            count += share;
                        }
                    }
                    colour /= count;
                }
                return colour;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
