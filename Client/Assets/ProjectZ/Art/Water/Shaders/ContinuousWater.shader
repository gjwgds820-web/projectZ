Shader "ProjectZ/Curved World/Water"
{
    Properties
    {
        _WaterColor ("Unified Water Color", Color) = (0.12, 0.46, 0.60, 1)
        _FoamColor ("Shore Foam", Color) = (0.82, 0.94, 0.94, 1)
        _RippleStrength ("Ripple Strength", Range(0, 0.35)) = 0.085
        _RippleScale ("Ripple Scale", Range(0.2, 4)) = 1.3
        _RippleSpeed ("Ripple Speed", Range(0, 2)) = 0.5
        _ReflectionStrength ("Soft Reflection", Range(0, 1)) = 0.18
        _SpecularStrength ("Sun Glints", Range(0, 1)) = 0.28
        _FoamWidth ("Shore Foam Depth", Range(0.01, 1)) = 0.16
        _FoamStrength ("Shore Foam Strength", Range(0, 1)) = 0.48
        _Opacity ("Water Opacity", Range(0, 1)) = 0.97
        _EdgeFade ("Shore Transparency", Range(0.001, 0.5)) = 0.04
        [HideInInspector] _HexGridEnabled ("Hex Grid", Float) = 0
        [HideInInspector] _HexEdgeWidth ("Hex Edge Width", Float) = 0.025
        [HideInInspector] _HexEdgeStrength ("Hex Edge Strength", Float) = 0.5
        [HideInInspector] _HexRadius ("Hex Radius", Float) = 1
        [HideInInspector] _HexPointy ("Pointy Top", Float) = 0
        [HideInInspector] _LakeReflection ("Lake Reflection", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Name "WaterForward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../CurvedWorld/Shaders/CurvedWorldDeformation.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _WaterColor, _FoamColor;
                float _RippleStrength, _RippleScale, _RippleSpeed;
                float _ReflectionStrength, _SpecularStrength, _FoamWidth, _FoamStrength;
                float _Opacity, _EdgeFade;
                float _HexGridEnabled, _HexEdgeWidth, _HexEdgeStrength, _HexRadius, _HexPointy;
                float _LakeReflection;
                float4x4 _WaterWorldToGrid;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 flatPositionWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.flatPositionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionWS = ProjectZBendWorld(output.flatPositionWS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // Distance to the nearest edge of the exact ZooMap hex grid, before world bending.
            float HexEdgeDistance(float3 flatPositionWS)
            {
                float2 grid = mul(_WaterWorldToGrid, float4(flatPositionWS, 1)).xz / max(.01, _HexRadius);
                if (_HexPointy > .5) grid = grid.yx;
                float q = grid.x * (2.0 / 3.0);
                float r = -grid.x / 3.0 + grid.y * .57735026919;
                float3 cube = float3(q, r, -q - r);
                float3 cell = floor(cube + .5);
                float3 error = abs(cell - cube);
                if (error.x > error.y && error.x > error.z) cell.x = -cell.y - cell.z;
                else if (error.y > error.z) cell.y = -cell.x - cell.z;
                float2 center = float2(1.5 * cell.x, 1.73205080757 * (cell.y + cell.x * .5));
                float2 local = abs(grid - center);
                return max(0, .86602540378 - max(local.y, dot(local, float2(.86602540378, .5))));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.flatPositionWS.xz * _RippleScale;
                float time = _Time.y * _RippleSpeed;
                // World-space phases prevent tile/chunk seams and UV repetition on individual hexes.
                float2 drift = sin(float2(.43 * p.y + .17 * p.x, .27 * p.x - .13 * p.y) + time * .18);
                float a = dot(p, float2(1.35, 0.8)) + time * 1.15 + 1.9 * drift.x;
                float b = dot(p, float2(-0.65, 1.65)) - time * 0.83 + 2.3 * drift.y;
                float c = dot(p, float2(3.7, -2.15)) + time * 1.7 + drift.x - drift.y;
                float2 slope = float2(1.35, .8) * cos(a) * .55
                    + float2(-.65, 1.65) * cos(b) * .35
                    + float2(3.7, -2.15) * cos(c) * .08;
                half3 normalWS = normalize(float3(-slope.x * _RippleStrength, 1, -slope.y * _RippleStrength));
                normalWS.xz -= ProjectZBendGradient(input.flatPositionWS) * normalWS.y;
                normalWS = normalize(normalWS);
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(screenUV);
                #if UNITY_REVERSED_Z
                    bool sky = rawDepth < 0.00001;
                #else
                    bool sky = rawDepth > 0.99999;
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, rawDepth);
                #endif
                float3 sceneWS = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
                // Undo the same world bend before measuring water depth (also valid for orthographic cameras).
                float curveDrop = ProjectZBendWorld(float3(sceneWS.x, 0, sceneWS.z)).y;
                float depth = sky ? 1000 : max(0, input.flatPositionWS.y - (sceneWS.y - curveDrop));
                float edge = saturate(depth / max(.001, _EdgeFade));
                float shore = 1 - smoothstep(0, max(.01, _FoamWidth), depth);
                float foamNoise = .7 + .18 * sin(a * 2.3 - time) + .12 * sin(b * 3.1 + time);
                half foam = saturate(shore * foamNoise * _FoamStrength);

                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 ambient = max(SampleSH(half3(0, 1, 0)), half3(.015, .02, .03));
                half diffuse = .4h + .6h * saturate(dot(normalWS, sun.direction));
                half shadow = lerp(.6h, 1.h, sun.shadowAttenuation);
                half3 illumination = ambient * .65h + sun.color * diffuse * shadow * .65h;
                half3 color = _WaterColor.rgb * illumination;
                half fresnel = pow(1 - saturate(dot(normalWS, viewWS)), 4);
                half3 reflection = GlossyEnvironmentReflection(reflect(-viewWS, normalWS), .32h, 1.h);
                // Modulate baked sky reflection with the live lighting so midnight water does not glow.
                color = lerp(color, reflection * saturate(ambient + sun.color * .35h),
                    saturate(_ReflectionStrength * (.12h + fresnel)));
                half3 halfDirection = SafeNormalize(sun.direction + viewWS);
                half glint = pow(saturate(dot(normalWS, halfDirection)), 96);
                half sparkle = smoothstep(.4h, .95h, .5h * (drift.x + drift.y));
                color += sun.color * glint * (.06h + sparkle * .48h) * _SpecularStrength * sun.shadowAttenuation;
                if (_LakeReflection > .5)
                {
                    // Broad sky gradient and a broken amber reflection along the inlet.
                    // The source is the live sun so the reflection dies away at night.
                    float2 lake = input.flatPositionWS.xz;
                    half horizon = 1 - smoothstep(-18, 14, lake.x + .7 * drift.y);
                    half band = 1 - smoothstep(0, 6, abs(lake.y - 4 + drift.x + slope.y * 2 + lake.x * .16));
                    half crest = smoothstep(.44h, 1.h, cos(c + a + 1.65 * sin(b)) * .58h + slope.x * .74h);
                    half light = saturate(sun.color.r + ambient.b * .55h);
                    color = lerp(color, half3(.24h, .32h, .68h) * light, horizon * .53h);
                    color += half3(1.h, .48h, .15h) * sun.color.r * band *
                        (.07h + .23h * horizon + .28h * crest) * sun.shadowAttenuation;
                }
                if (_HexGridEnabled > .5)
                {
                    float distanceToEdge = HexEdgeDistance(input.flatPositionWS);
                    float aa = max(fwidth(distanceToEdge), .001);
                    float edgeLine = 1 - smoothstep(_HexEdgeWidth - aa, _HexEdgeWidth + aa, distanceToEdge);
                    float rim = (1 - edgeLine) * (1 - smoothstep(_HexEdgeWidth * 2 - aa, _HexEdgeWidth * 2 + aa, distanceToEdge));
                    // A narrow blue seam and soft inner bevel retain a single water palette.
                    color *= 1 + _HexEdgeStrength * (-.45 * edgeLine + .16 * rim);
                }
                color = lerp(color, _FoamColor.rgb * illumination, foam);
                color = MixFog(color, input.fogFactor);
                return half4(color, saturate(_Opacity * edge + foam * .12h));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
