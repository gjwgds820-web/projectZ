Shader "ProjectZ/Zoo/ExhibitGlass"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ViewingPane"
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                // A fixed orthographic camera sees less through the angled return panels.
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                half facing = abs(dot(n, GetViewForwardDir()));
                o.tint = half4(SRGBToLinear(v.tint.rgb), 1.0h - facing);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                float2 edge = min(p, 1.0-p);
                float2 aa = max(fwidth(p), .001);
                float rim = 1.0 - smoothstep(0.0, 1.1, min(edge.x/aa.x, edge.y/aa.y));
                float d = p.x - p.y*.23;
                float w = max(fwidth(d), .002);
                float gloss = 1.0 - smoothstep(.041, .041+w, abs(d-.24));
                gloss += 1.0 - smoothstep(.008, .008+w, abs(d-.32));
                gloss *= smoothstep(.06,.36,p.y) * smoothstep(.02,.14,edge.y) * saturate(1.0-7.0*w);
                half3 sky = lerp(half3(.02,.30,.29), i.tint.rgb, p.y);
                half sheen = saturate(.58*gloss+.6*rim);
                half opacity = .14h+.09h*i.tint.a+.17h*(1.0h-p.y)+.32h*sheen;
                return half4(lerp(sky,half3(.98,1,1),sheen),opacity);
            }
            ENDHLSL
        }
    }
}
