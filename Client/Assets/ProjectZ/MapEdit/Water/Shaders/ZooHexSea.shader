Shader "ProjectZ/Zoo/HexSea"
{
    Properties
    {
        _Shore ("Shallows", Color) = (.23, .81, .79, 1)
        _Deep ("Deep Water", Color) = (.085, .51, .72, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "HexSea"
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Shore, _Deep;
            CBUFFER_END

            struct Vertex
            {
                float4 positionOS : POSITION;
                float2 hex : TEXCOORD0;
                float2 depthAndSeed : TEXCOORD1;
            };
            struct Varying
            {
                float4 positionCS : SV_POSITION;
                float2 hex : TEXCOORD0;
                float2 depthAndSeed : TEXCOORD1;
                float2 water : TEXCOORD2;
            };

            Varying Vert(Vertex v)
            {
                Varying o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.hex = v.hex;
                o.depthAndSeed = v.depthAndSeed;
                o.water = v.positionOS.xz;
                return o;
            }

            half4 Frag(Varying i) : SV_Target
            {
                // Each hex carries local coordinates, its distance from land and a stable colour variation.
                float2 h = abs(i.hex);
                float edge = .8660254 - max(h.x, dot(h, float2(.5, .8660254)));
                float aa = max(.001, fwidth(edge));
                float outline = 1 - smoothstep(.014 - aa, .014 + aa, edge);
                float bevel = (1 - outline) * (1 - smoothstep(.018, .055 + aa, edge));
                float phase = _Time.y * 1.24 + i.depthAndSeed.y * 6.283;
                float ripple = sin(.79 * i.water.x + 1.42 * i.water.y + _Time.y) *
                               cos(.44 * i.water.x - 1.09 * i.water.y - _Time.y * .53);
                half3 sea = lerp(_Shore.rgb, _Deep.rgb, i.depthAndSeed.x);
                sea *= 1 + .16 * (i.depthAndSeed.y - .5) + .027 * sin(phase) + .039 * ripple;
                sea *= 1 - .215 * outline + .14 * bevel;
                return half4(sea, 1);
            }
            ENDHLSL
        }
    }
}
