Shader "Zachet/Menu Landscape"
{
    Properties
    {
        _BaseColor("Color", Color) = (1,1,1,1)
        _SurfaceTex("Surface", 2D) = "white" {}
        _PathTex("Path", 2D) = "white" {}
        _RockTex("Rock", 2D) = "white" {}
        _GroundTint("Ground tint", Color) = (1,1,1,1)
        _HighlandTint("Highland tint", Color) = (1,1,1,1)
        _PathTint("Path tint", Color) = (1,1,1,1)
        _IsTerrain("Terrain", Float) = 0
        _PathPhase("Path phase", Float) = 0
        _PathOffset("Path offset", Float) = 0
        _PathBaseX("Path base X", Float) = 8
        _PathAmp1("Path amp 1", Float) = 8.5
        _PathFreq1("Path freq 1", Float) = 0.042
        _PathAmp2("Path amp 2", Float) = 2.6
        _PathFreq2("Path freq 2", Float) = 0.091
        _RoadHalfWidth("Road half width", Float) = 2.85
        _HighlandHeight("Highland height", Float) = 7.5
        _TextureScale("Texture scale", Float) = .2
        _MenuFogColor("Fog", Color) = (.16,.23,.25,1)
        _MenuFogSunColor("Fog sun glow", Color) = (.35,.32,.28,1)
        _MenuFogDensity("Fog density", Float) = .012
        _SunDir("Sun direction", Vector) = (0.3, 0.4, 0.85, 0)
        _MenuAmbientSky("Ambient sky", Color) = (.32,.36,.42,1)
        _MenuAmbientEquator("Ambient equator", Color) = (.26,.28,.30,1)
        _MenuAmbientGround("Ambient ground", Color) = (.14,.13,.12,1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_SurfaceTex); SAMPLER(sampler_SurfaceTex);
            TEXTURE2D(_PathTex); SAMPLER(sampler_PathTex);
            TEXTURE2D(_RockTex); SAMPLER(sampler_RockTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _GroundTint;
                half4 _HighlandTint;
                half4 _PathTint;
                half4 _MenuFogColor;
                half4 _MenuFogSunColor;
                float _MenuFogDensity;
                float _TextureScale;
                float _IsTerrain;
                float _PathPhase;
                float _PathOffset;
                float _PathBaseX;
                float _PathAmp1;
                float _PathFreq1;
                float _PathAmp2;
                float _PathFreq2;
                float _RoadHalfWidth;
                float _HighlandHeight;
                float4 _SunDir;
                half4 _MenuAmbientSky;
                half4 _MenuAmbientEquator;
                half4 _MenuAmbientGround;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half4 color : COLOR;
                float3 positionWS : TEXCOORD1;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(cell);
                float b = Hash21(cell + float2(1.0, 0.0));
                float c = Hash21(cell + float2(0.0, 1.0));
                float d = Hash21(cell + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float2 RotateUv(float2 uv)
            {
                return float2(uv.x * 0.80 - uv.y * 0.60, uv.x * 0.60 + uv.y * 0.80) * 0.43 + float2(0.37, 0.71);
            }

            half3 SampleTriplanar(TEXTURE2D_PARAM(tex, samp), float3 pos, half3 weights)
            {
                half3 xProj = SAMPLE_TEXTURE2D(tex, samp, pos.zy).rgb * weights.x;
                half3 yProj = SAMPLE_TEXTURE2D(tex, samp, pos.xz).rgb * weights.y;
                half3 zProj = SAMPLE_TEXTURE2D(tex, samp, pos.xy).rgb * weights.z;
                return xProj + yProj + zProj;
            }

            half3 SampleTerrainTriplanar(TEXTURE2D_PARAM(tex, samp), float3 pos, half3 weights, half macroMix)
            {
                half3 fine = SampleTriplanar(TEXTURE2D_ARGS(tex, samp), pos, weights);
                half3 macroX = SAMPLE_TEXTURE2D(tex, samp, RotateUv(pos.zy)).rgb * weights.x;
                half3 macroY = SAMPLE_TEXTURE2D(tex, samp, RotateUv(pos.xz)).rgb * weights.y;
                half3 macroZ = SAMPLE_TEXTURE2D(tex, samp, RotateUv(pos.xy)).rgb * weights.z;
                half3 macro = macroX + macroY + macroZ;
                return lerp(fine, macro, macroMix);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionWS = posWS;
                o.color = v.color * _BaseColor;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 normalWS = normalize(i.normalWS);
                half3 weights = max(abs(normalWS) - 0.18h, 0.0001h);
                weights = weights * weights;
                weights /= (weights.x + weights.y + weights.z);

                float3 p = i.positionWS * _TextureScale;
                half3 albedo;

                if (_IsTerrain > 0.5)
                {
                    float n1 = Noise2D(i.positionWS.xz * 0.085 + _PathOffset * 0.01);
                    float n2 = Noise2D(i.positionWS.xz * 0.23 - _PathOffset * 0.017);
                    float organicNoise = (n1 * 0.65 + n2 * 0.35) - 0.5;
                    half macroMix = (half)saturate(n1 * 0.55 + 0.15);

                    half3 groundCol = SampleTerrainTriplanar(TEXTURE2D_ARGS(_SurfaceTex, sampler_SurfaceTex), p, weights, macroMix) * _GroundTint.rgb;
                    half3 rockSample = SampleTerrainTriplanar(TEXTURE2D_ARGS(_RockTex, sampler_RockTex), p * 0.85, weights, macroMix) * _HighlandTint.rgb;

                    // Smooth organic blend of rocks onto steeper slopes and higher elevations
                    float slopeMetric = (1.0 - saturate(normalWS.y)) + organicNoise * 0.11;
                    float slopeRock = smoothstep(0.11, 0.36, slopeMetric);
                    float heightRock = smoothstep(_HighlandHeight - 2.5, _HighlandHeight + 5.0, i.positionWS.y + organicNoise * 2.2) * 0.76;
                    float rockBlend = saturate(max(slopeRock, heightRock));

                    float z = i.positionWS.z;
                    float center = _PathBaseX
                        + sin(z * _PathFreq1 + _PathPhase) * _PathAmp1
                        + sin(z * _PathFreq2 + _PathPhase * 1.7 + 1.1) * _PathAmp2;
                    float edgeVariation = sin(z * 0.37 + _PathOffset) * 0.32
                        + sin(z * 0.81 + _PathOffset * 0.6) * 0.16;
                    float distanceFromPath = abs(i.positionWS.x - center) + edgeVariation;

                    float pathMask = 1.0 - smoothstep(_RoadHalfWidth - 0.55, _RoadHalfWidth + 1.45, distanceFromPath);
                    // Subtle wheel/foot ruts darken the center slightly while keeping road readable
                    float rut = 1.0 - smoothstep(0.6, 1.8, abs(distanceFromPath - 0.85)) * 0.08;
                    float2 pathUv = p.xz * 1.25;
                    half3 dirtFine = SAMPLE_TEXTURE2D(_PathTex, sampler_PathTex, pathUv).rgb;
                    half3 dirtMacro = SAMPLE_TEXTURE2D(_PathTex, sampler_PathTex, RotateUv(pathUv)).rgb;
                    half3 dirt = lerp(dirtFine, dirtMacro, macroMix * 0.5h) * _PathTint.rgb * rut;

                    // Keep rocks off the roadbed
                    rockBlend *= (1.0 - pathMask);
                    half3 terrainCol = lerp(groundCol, rockSample, rockBlend);
                    albedo = lerp(terrainCol, dirt, pathMask) * i.color.rgb;
                }
                else
                {
                    albedo = SampleTriplanar(TEXTURE2D_ARGS(_SurfaceTex, sampler_SurfaceTex), p, weights) * i.color.rgb;
                }

                // Trilight ambient
                half upMask = normalWS.y * 0.5h + 0.5h;
                half3 ambient = lerp(_MenuAmbientGround.rgb, _MenuAmbientSky.rgb, upMask);
                ambient = lerp(ambient, _MenuAmbientEquator.rgb, 1.0h - abs(normalWS.y));

                // Main directional light with shadows
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                half3 lighting = ambient + mainLight.color * (ndotl * mainLight.shadowAttenuation);

                // Additional punctual lights (e.g. gate braziers at dusk/night)
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = normalWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint pixelLightCount = GetAdditionalLightsCount();

                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light addLight = GetAdditionalLight(lightIndex, i.positionWS);
                    half addNdotL = saturate(dot(normalWS, addLight.direction));
                    lighting += addLight.color * (addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation);
                }
                #endif

                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light addLight = GetAdditionalLight(lightIndex, i.positionWS);
                    half addNdotL = saturate(dot(normalWS, addLight.direction));
                    lighting += addLight.color * (addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation);
                LIGHT_LOOP_END
                #endif

                half3 lit = albedo * lighting;

                // Sky-matched per-pixel distance fog aligned with URP FogMode.ExponentialSquared on Lit trees
                float viewZ = -(mul(UNITY_MATRIX_V, float4(i.positionWS, 1.0)).z);
                float fogDistance = max(viewZ - _ProjectionParams.y, 0.0);
                float fogFactor = exp(-pow(fogDistance * _MenuFogDensity, 2.0));
                float3 viewDir = normalize(i.positionWS - _WorldSpaceCameraPos);
                float3 sunDir = normalize(_SunDir.xyz + float3(0.0, 0.0001, 0.0));
                float sunScatter = pow(saturate(dot(viewDir, sunDir)), 4.0);
                half3 fogCol = lerp(_MenuFogColor.rgb, _MenuFogSunColor.rgb, sunScatter * 0.45);
                return half4(lerp(fogCol, lit, saturate(fogFactor)), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
