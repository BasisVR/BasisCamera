Shader "Hidden/Basis/Camera/Upright"
{
    Properties
    {
        _MainTex("Source", 2D) = "black" {}
        _UprightU("Across", Vector) = (1, 0, 0, 0)
        _UprightV("Up", Vector) = (0, 1, 0, 0)
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _UprightU;
            float4 _UprightV;

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata_img input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                float3 place = float3(input.texcoord.xy, 1.0);
                output.uv = float2(dot(_UprightU.xyz, place), dot(_UprightV.xyz, place));
                return output;
            }

            float4 frag(v2f input) : SV_Target
            {
                float2 inside = step(0.0, input.uv) * step(input.uv, 1.0);
                return lerp(float4(0.0, 0.0, 0.0, 1.0), tex2D(_MainTex, input.uv), inside.x * inside.y);
            }
            ENDCG
        }
    }

    Fallback Off
}
