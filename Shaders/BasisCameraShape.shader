Shader "Basis/Camera/Screen Shape"
{
    Properties
    {
        [HideInInspector] _MainTex ("Texture", 2D) = "white" {}
        [NoScaleOffset] _Backdrop ("Blurred Picture", 2D) = "black" {}
        [NoScaleOffset] _Photo ("Last Shot", 2D) = "black" {}
        _BackdropST ("Picture Crop", Vector) = (1, 1, 0, 0)
        _BackdropReady ("Blurred Picture Ready", Range(0, 1)) = 0
        _ScreenSize ("Screen Size", Vector) = (1920, 1080, 0, 0)
        _GlassTint ("Glass Tint", Range(0, 1)) = 0.78
        _PlainAlpha ("Alpha Without Glass", Range(0, 1)) = 0.8
        _Bend ("Edge Bend", Range(0, 0.05)) = 0.014
        _ShadowStrength ("Shadow Strength", Range(0, 1)) = 0.4
        _BlendFactor ("Accent Amount", Range(0, 1)) = 0.2
        _GradientStrength ("Brand Gradient", Range(0, 1)) = 1
        _GradientCycle ("Brand Gradient Seconds", Range(2, 60)) = 15
        _TimeScale ("Time Scale", Range(0, 4)) = 1
        _SheenStrength ("Sheen", Range(0, 1)) = 0.135
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "Screen Shape"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float4 place : TEXCOORD0;
                float4 outline : TEXCOORD1;
                float4 finish : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float4 place : TEXCOORD0;
                nointerpolation float4 outline : TEXCOORD1;
                nointerpolation float4 finish : TEXCOORD2;
                float2 screen : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _Backdrop, _Photo;
            float4 _BackdropST, _ScreenSize;
            float _BackdropReady, _GlassTint, _PlainAlpha, _Bend, _ShadowStrength;
            float _BlendFactor, _GradientStrength, _GradientCycle, _TimeScale, _SheenStrength;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(Varyings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.place = input.place;
                output.outline = input.outline;
                output.finish = input.finish;
                // Canvas vertices arrive in the canvas's own space, which is the picture's space too.
                output.screen = input.vertex.xy / _ScreenSize.xy + 0.5;
                return output;
            }

            float RoundedBox(float2 p, float2 halfSize, float radius)
            {
                float2 q = abs(p) - halfSize + radius;
                return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
            }
            float Dither(float2 pixel)
            {
                return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))) - 0.5;
            }

            // The menu background's ramp, kept the same so the two read as one design.
            float3 BrandRamp(float t)
            {
                float s = saturate(t) * 3.0;
                float3 c = lerp(float3(0.86660, 0.00296, 0.03434), float3(0.29723, 0.02899, 0.82836), saturate(s));
                c = lerp(c, float3(0.03987, 0.22744, 0.92457), saturate(s - 1.0));
                return lerp(c, float3(0.90784, 0.04614, 0.11154), saturate(s - 2.0));
            }
            float Triangle(float x)
            {
                return 1.0 - abs(1.0 - 2.0 * frac(x * 0.5));
            }
            float3 Lighten(float3 base, float3 light)
            {
                return 1.0 - (1.0 - base) * (1.0 - saturate(light));
            }
            float Blob(float2 uv, float2 centre, float reach)
            {
                float2 away = (uv - centre) * float2(1.7778, 1.0) / reach;
                float near = saturate(1.0 - dot(away, away));
                return near * near;
            }
            float3 MenuGradient(float3 base, float2 uv)
            {
                float turn = _Time.y * _TimeScale * 6.2831853 / max(_GradientCycle, 0.01);
                float sweep = 0.5 - 0.5 * cos(turn);
                float axis = (uv.x + uv.y) * 0.5, k = saturate(axis * 0.7 + sweep * 0.3);
                float2 drift = float2(cos(turn), sin(turn)) * 0.06;
                float amount = _BlendFactor * _GradientStrength;
                base = Lighten(base, BrandRamp(Triangle(k + 0.15)) * (Blob(uv, float2(0.02, 0.86) + drift, 0.85) * amount));
                base = Lighten(base, BrandRamp(Triangle(k + 0.55)) * (Blob(uv, float2(0.36, 0.0) - drift, 0.8) * amount));
                base = Lighten(base, BrandRamp(Triangle(k + 0.95)) * (Blob(uv, float2(0.92, 0.12) + drift.yx, 0.95) * amount));
                float band = saturate(1.0 - abs(axis - sweep) * 3.2);
                return Lighten(base, BrandRamp(k) * (band * band * (3.0 - 2.0 * band) * _SheenStrength * _GradientStrength));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.place.xy, halfSize = input.place.zw;
                float radius = input.outline.x, ring = input.outline.y, arc = input.outline.z, brackets = input.outline.w;
                float soft = input.finish.x, glow = input.finish.y, rim = input.finish.z;
                float kind = input.finish.w;

                float pixel = max(length(float2(ddx(p.x), ddy(p.x))), length(float2(ddx(p.y), ddy(p.y))));
                float body = RoundedBox(p, halfSize, radius), edge = body;
                if (ring > 0.0)
                {
                    edge = abs(body + ring * 0.5) - ring * 0.5;
                }
                float shape = saturate(0.5 - edge / pixel);
                if (brackets > 0.0)
                {
                    float2 fromCorner = halfSize - abs(p) - brackets;
                    shape *= saturate(0.5 - max(fromCorner.x, fromCorner.y) / pixel);
                }
                if (arc < 1.0)
                {
                    float turn = frac(atan2(-p.x, p.y) / 6.2831853), width = pixel / (6.2831853 * max(length(p), 1.0));
                    shape *= saturate(0.5 + min(arc - turn, turn + 0.5 * width) / width) * step(0.0001, arc);
                }

                float height = p.y / max(halfSize.y, 1.0);
                float3 fill = input.color.rgb;
                float opacity = 1.0;
                if (kind > 1.5)
                {
                    float2 uv = p / halfSize * 0.5 + 0.5;
                    fill = tex2Dlod(_Photo, float4(uv * _BackdropST.xy + _BackdropST.zw, 0, 0)).rgb;
                }
                else if (kind > 0.5)
                {
                    float2 uv = input.screen - (p / halfSize) * smoothstep(-30.0, 0.0, body) * _Bend;
                    float3 picture = tex2Dlod(_Backdrop, float4(saturate(uv) * _BackdropST.xy + _BackdropST.zw, 0, 0)).rgb;
                    // Held down so white text still reads over a bright sky.
                    picture = picture / (1.0 + dot(picture, float3(0.2126, 0.7152, 0.0722)) * 1.6);
                    fill = lerp(fill, lerp(picture, fill, _GlassTint), _BackdropReady);
                    opacity = lerp(_PlainAlpha, 1.0, _BackdropReady);
                    fill = MenuGradient(fill, input.screen);
                }
                fill *= 1.0 + rim * 0.22 * height;
                float lit = saturate(1.0 - abs(body + 1.6) / max(1.6, pixel)) * (0.3 + 0.7 * smoothstep(-0.6, 1.0, height));
                fill += lit * rim * 0.3;
                fill += Dither(input.position.xy) / 255.0;

                float alpha = shape * opacity * input.color.a;
                float outside = 1.0 - shape;
                float dropped = 0.0, halo = 0.0;
                if (soft > 0.0)
                {
                    float away = saturate(max(edge, 0.0) / soft);
                    halo = glow * (1.0 - away) * (1.0 - away) * outside * step(1.0, arc);
                    float under = RoundedBox(p + float2(0.0, soft * 0.3), halfSize, radius) / soft;
                    float shade = saturate(1.0 - max(under, 0.0));
                    dropped = shade * shade * _ShadowStrength * saturate(1.0 - glow) * outside * step(ring, 0.0);
                }
                float3 light = max(fill, 0.0) * alpha + input.color.rgb * halo * input.color.a;
                return float4(light, alpha + (1.0 - alpha) * (dropped + halo * 0.35) * input.color.a);
            }
            ENDCG
        }
    }
}
