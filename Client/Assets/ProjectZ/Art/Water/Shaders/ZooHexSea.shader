Shader "ProjectZ/Zoo/HexSea"
{
    Properties
    {
        _Shore ("Shallows", Color) = (.23, .81, .79, 1)
        _Deep ("Deep Water", Color) = (.085, .51, .72, 1)
        [HideInInspector] _CoastDepth ("Shore distance", 2D) = "white" {}
        [HideInInspector] _CoastUV ("Shore scale and offset", Vector) = (0,0,0,0)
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
                float4 _CoastUV;
            CBUFFER_END
            TEXTURE2D(_CoastDepth);
            SAMPLER(sampler_CoastDepth);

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
                o.water = TransformObjectToWorld(v.positionOS.xyz).xz;
                return o;
            }

            half4 Frag(Varying i) : SV_Target
            {
                // Keep each authored sea hex visible, even when zoomed out.
                float2 h = abs(i.hex);
                float edge = .8660254 - max(h.x, dot(h, float2(.5, .8660254)));
                float aa = max(.001, fwidth(edge));
                float outline = 1 - smoothstep(.014 - aa, .014 + aa, edge);
                float bevel = (1 - outline) * (1 - smoothstep(.018, .055 + aa, edge));
                // World-space wave phases stay continuous across sea tiles.
                float phase = _Time.y * .78 + dot(i.water,float2(.34,.29));
                float drift = sin(.24*i.water.x + .13*i.water.y + _Time.y*.23);
                float ripple = sin(.79 * i.water.x + 1.42 * i.water.y + _Time.y + drift) *
                               cos(.44 * i.water.x - 1.09 * i.water.y - _Time.y * .53 + sin(phase));
                float2 uv = i.water*_CoastUV.xy+_CoastUV.zw;
                half depth = SAMPLE_TEXTURE2D(_CoastDepth,sampler_CoastDepth,uv).r;
                depth = _CoastUV.x>0 ? depth : i.depthAndSeed.x;
                half3 sea = lerp(_Shore.rgb, _Deep.rgb, smoothstep(.02,.99,depth));
                sea *= 1 + .025 * sin(phase) + .041 * ripple;
                sea += half3(.12,.19,.16) * smoothstep(.88,.99,ripple) * (.45 + .4 * sin(phase));
                half crest = 1-smoothstep(.006,.026,abs(depth-.087-.009*drift-.007*sin(phase)));
                sea += half3(.22,.15,.12)*crest*(.6+.4*drift);
                sea *= (1 + .145*(i.depthAndSeed.y-.5)) * (1 - .22*outline + .13*bevel);
                return half4(sea, 1);
            }
            ENDHLSL
        }
    }
}
