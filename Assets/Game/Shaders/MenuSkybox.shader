Shader "Zachet/Menu Skybox"
{
    Properties
    {
        _ZenithColor("Zenith Color", Color) = (0.09, 0.20, 0.38, 1)
        _HorizonColor("Horizon Color", Color) = (0.42, 0.56, 0.68, 1)
        _GroundColor("Ground Color", Color) = (0.06, 0.08, 0.10, 1)
        _SunDir("Sun Direction", Vector) = (0.3, 0.4, 0.85, 0)
        _SunColor("Sun Color", Color) = (1.0, 0.85, 0.62, 1)
        _SunSize("Sun Size", Float) = 0.032
        _SunGlow("Sun Glow", Float) = 0.55
        _HorizonGlowColor("Horizon Glow Color", Color) = (0.95, 0.55, 0.30, 1)
        _HorizonGlowPower("Horizon Glow Power", Float) = 3.2
        _MoonDir("Moon Direction", Vector) = (-0.3, 0.45, 0.84, 0)
        _MoonColor("Moon Color", Color) = (0.78, 0.86, 1.0, 1)
        _MoonSize("Moon Size", Float) = 0.024
        _StarIntensity("Star Intensity", Range(0, 1)) = 0.0
        _CloudColor("Cloud Color", Color) = (0.92, 0.88, 0.85, 1)
        _CloudShadowColor("Cloud Shadow Color", Color) = (0.28, 0.34, 0.44, 1)
        _CloudCoverage("Cloud Coverage", Range(0, 1)) = 0.42
        _CloudSpeed("Cloud Speed", Float) = 0.012
        _AuroraColor("Aurora Color", Color) = (0.20, 0.82, 0.65, 1)
        _AuroraIntensity("Aurora Intensity", Range(0, 1)) = 0.0
        _HazeStrength("Horizon Haze", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                float4 _SunDir;
                half4 _SunColor;
                float _SunSize;
                float _SunGlow;
                half4 _HorizonGlowColor;
                float _HorizonGlowPower;
                float4 _MoonDir;
                half4 _MoonColor;
                float _MoonSize;
                half _StarIntensity;
                half4 _CloudColor;
                half4 _CloudShadowColor;
                float _CloudCoverage;
                float _CloudSpeed;
                half4 _AuroraColor;
                float _AuroraIntensity;
                float _HazeStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Hash31(float3 p)
            {
                p = frac(p * float3(443.897, 441.423, 437.195));
                p += dot(p, p.yzx + 19.19);
                return frac((p.x + p.y) * p.z);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float sum = 0.0;
                float amp = 0.5;
                float2 shift = float2(19.7, 37.3);
                for (int i = 0; i < 4; i++)
                {
                    sum += amp * Noise2D(p);
                    p = p * 2.04 + shift;
                    amp *= 0.5;
                }
                return sum;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);

                // Base sky dome gradient
                half3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(up, 0.52));
                if (d.y < 0.0)
                {
                    sky = lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-d.y * 4.5));
                }

                // Horizon atmospheric scattering toward sun azimuth
                float3 sunDir = normalize(_SunDir.xyz + float3(0.0, 0.0001, 0.0));
                float sunDot = saturate(dot(d, sunDir));
                float horizonBand = exp(-abs(d.y) * 6.0);
                sky += _HorizonGlowColor.rgb * pow(sunDot, max(1.0, _HorizonGlowPower)) * horizonBand;

                // Stars at night / twilight
                if (_StarIntensity > 0.005 && d.y > 0.02)
                {
                    float3 starCell = floor(d * 240.0);
                    float starRand = Hash31(starCell);
                    if (starRand > 0.992)
                    {
                        float3 cellCenter = normalize(starCell + 0.5);
                        float distToStar = length(d - cellCenter) * 240.0;
                        float sparkle = smoothstep(0.45, 0.05, distToStar);
                        float twinkle = 0.72 + 0.28 * sin(_Time.y * 2.1 + starRand * 120.0);
                        float heightMask = smoothstep(0.03, 0.42, d.y);
                        sky += half3(0.88, 0.93, 1.0) * (sparkle * twinkle * heightMask * _StarIntensity * 1.35);
                    }
                }

                // Optional mystical aurora curtains
                if (_AuroraIntensity > 0.005 && d.y > 0.03)
                {
                    float2 aUv = d.xz / (d.y + 0.22);
                    float wave = sin(aUv.x * 2.2 + _Time.y * 0.08) * 0.45 + cos(aUv.y * 1.7 - _Time.y * 0.06) * 0.35;
                    float band = Fbm(aUv * 1.3 + float2(wave, _Time.y * 0.02));
                    float curtain = smoothstep(0.42, 0.82, band) * smoothstep(0.03, 0.25, d.y) * smoothstep(0.95, 0.25, d.y);
                    sky += _AuroraColor.rgb * (curtain * _AuroraIntensity * 0.75);
                }

                // Sun disk and atmospheric corona
                float sunVisible = smoothstep(-0.08, 0.12, sunDir.y);
                float sunAngle = acos(clamp(dot(d, sunDir), -1.0, 1.0));
                float corona = exp(-sunAngle * 3.8) * _SunGlow + exp(-sunAngle * 14.0) * (_SunGlow * 0.85);
                float sunDisk = smoothstep(_SunSize * 1.25, _SunSize * 0.75, sunAngle);
                sky += _SunColor.rgb * (corona * 0.55 + sunDisk * 2.4) * sunVisible;

                // Moon disk and soft halo
                float3 moonDir = normalize(_MoonDir.xyz + float3(0.0, 0.0001, 0.0));
                float moonVisible = smoothstep(-0.05, 0.15, moonDir.y);
                if (moonVisible > 0.001 && dot(_MoonColor.rgb, half3(1.0, 1.0, 1.0)) > 0.01)
                {
                    float moonAngle = acos(clamp(dot(d, moonDir), -1.0, 1.0));
                    float moonHalo = exp(-moonAngle * 10.0) * 0.28;
                    float moonDisk = smoothstep(_MoonSize * 1.15, _MoonSize * 0.85, moonAngle);
                    // Subtle crescent shadow
                    float crescent = smoothstep(-0.005, _MoonSize * 0.8, length(d - normalize(moonDir + float3(0.014, 0.010, 0.0))) - _MoonSize * 0.72);
                    sky += _MoonColor.rgb * (moonHalo + moonDisk * lerp(0.25, 1.15, crescent)) * moonVisible;
                }

                // Procedural drifting clouds
                if (_CloudCoverage > 0.01 && d.y > 0.005)
                {
                    float2 cloudUv = d.xz / (d.y + 0.14);
                    float2 drift = float2(_Time.y * _CloudSpeed, _Time.y * _CloudSpeed * 0.35);
                    float n1 = Fbm(cloudUv * 0.55 + drift);
                    float n2 = Fbm(cloudUv * 1.35 - drift * 0.6 + float2(7.3, 2.9));
                    float density = n1 * 0.72 + n2 * 0.28;
                    float threshold = lerp(0.82, 0.34, _CloudCoverage);
                    float cloudAlpha = smoothstep(threshold, threshold + 0.24, density);
                    cloudAlpha *= smoothstep(0.005, 0.22, d.y);

                    // Cloud self-shading toward sun/moon
                    float2 sunStep = sunDir.xz * 0.06;
                    float densityTowardSun = Fbm((cloudUv + sunStep) * 0.55 + drift);
                    float litFactor = saturate(0.55 + (density - densityTowardSun) * 2.6 + sunDot * 0.35);
                    half3 cloudCol = lerp(_CloudShadowColor.rgb, _CloudColor.rgb, litFactor);
                    cloudCol += _SunColor.rgb * pow(sunDot, 6.0) * 0.35 * sunVisible;

                    sky = lerp(sky, cloudCol, cloudAlpha * 0.85);
                }

                // Seamless blend into horizon fog color
                float haze = exp(-max(d.y, 0.0) * lerp(15.0, 5.2, _HazeStrength));
                sky = lerp(sky, _HorizonColor.rgb, haze * 0.88);

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}
