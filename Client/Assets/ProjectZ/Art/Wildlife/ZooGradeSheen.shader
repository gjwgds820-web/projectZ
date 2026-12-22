Shader "ProjectZ/Wildlife/Grade Sheen"
{
    Properties
    {
        _ZooGradeTint("Rim tint and strength", Color) = (1,1,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" }
        Pass
        {
            Name "GradeSheen"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            ColorMask RGB
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../CurvedWorld/Shaders/CurvedWorldDeformation.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZooGradeTint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half3 viewWS : TEXCOORD1;
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                // Match the opaque material in the field. The zoo is flat.
                if (_ProjectZCurveStrength != 0)
                    ProjectZBendVertex(v.positionOS, v.normalOS);
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceNormalizeViewDir(world);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // A soft wash at the centre, saturated along the silhouette.
                // A narrow highlight on upward-facing facets keeps the edge legible in shade.
                half3 n = normalize(i.normalWS);
                half rim = 1.0h - saturate(dot(n, normalize(i.viewWS)));
                half edge = rim * rim;
                half glint = edge * edge * saturate(.55h + n.y);
                half3 hue = lerp(_ZooGradeTint.rgb, half3(1,1,1), glint * .42h);
                half opacity = .035h + .24h * rim + .64h * edge;
                return half4(hue, opacity * _ZooGradeTint.a);
            }
            ENDHLSL
        }
    }
}
