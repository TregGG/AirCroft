Shader "AirCroft/CyberSkybox"
{
    Properties
    {
        _ZenithColor ("Zenith Midnight Color", Color) = (0.02, 0.025, 0.08, 1)
        _MidSkyColor ("Mid-Sky Synth Violet", Color) = (0.08, 0.035, 0.16, 1)
        _HorizonGlowColor ("Horizon Neon Magenta Glow", Color) = (0.42, 0.06, 0.24, 1)
        _HorizonCyanGlow ("Horizon Cyan Accent", Color) = (0.05, 0.34, 0.44, 1)
        _LowerFogColor ("Under-City Abyss Color", Color) = (0.03, 0.02, 0.06, 1)
        _HorizonSharpness ("Horizon Glow Falloff", Range(1.0, 12.0)) = 4.2
        _StarDensity ("Starfield Brightness", Range(0.0, 2.0)) = 0.85
        _SmogSpeed ("Atmospheric Cloud Drift", Range(0.0, 0.2)) = 0.015
        _MoonDir ("Orbital Moon / Sun Direction", Vector) = (0.35, 0.48, 0.80, 0)
        [HDR] _MoonColor ("Orbital Moon / Sun Color", Color) = (0.75, 1.45, 1.85, 1)
        [HDR] _CityLineColor ("Distant Skyline Lights", Color) = (1.6, 0.38, 0.68, 1)
        _DayMode ("Daylight Mode (0=Night, 1=Day/Sunset)", Range(0.0, 1.0)) = 0.0
        _CloudTopColor ("Day Cloud Crown Color", Color) = (0.98, 0.99, 1.0, 1)
        _CloudBellyColor ("Day Cloud Shadow Belly", Color) = (0.62, 0.72, 0.85, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "CyberSkyboxPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonGlowColor;
                half4 _HorizonCyanGlow;
                half4 _LowerFogColor;
                half _HorizonSharpness;
                half _StarDensity;
                half _SmogSpeed;
                float4 _MoonDir;
                half4 _MoonColor;
                half4 _CityLineColor;
                half _DayMode;
                half4 _CloudTopColor;
                half4 _CloudBellyColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 viewDir : TEXCOORD0;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += amp * ValueNoise(p);
                    p = p * 2.07 + float2(17.3, 9.1);
                    amp *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.viewDir = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.viewDir);
                float y = dir.y;
                float t = _Time.y;

                // Azimuthal variation so the city horizon glows magenta on one side and cyan on the other
                float azimuth = atan2(dir.z, dir.x); // -PI..PI
                float sideMix = 0.5 + 0.5 * sin(azimuth * 2.0 + 0.7);
                half3 horizonCol = lerp(_HorizonGlowColor.rgb, _HorizonCyanGlow.rgb, sideMix * 0.48);

                // Vertical sky dome gradient
                float upMask = saturate(y);
                half3 sky = lerp(_MidSkyColor.rgb, _ZenithColor.rgb, pow(upMask, 0.65));

                if (_DayMode > 0.5)
                {
                    // Daytime / Golden Hour smooth atmospheric horizon blend + solar scattering
                    float dayHorizon = pow(1.0 - upMask, _HorizonSharpness);
                    half3 dayHorizCol = lerp(_HorizonGlowColor.rgb, _HorizonCyanGlow.rgb, sideMix * 0.35);
                    sky = lerp(sky, dayHorizCol, dayHorizon);
                }
                else
                {
                    // Intense Night City light-pollution band right above the horizon
                    float horizonBand = pow(1.0 - saturate(abs(y)), _HorizonSharpness);
                    float lowGlow = pow(1.0 - saturate(max(y, 0.0)), _HorizonSharpness * 1.9) * step(-0.08, y);
                    sky += horizonCol * (horizonBand * 0.85 + lowGlow * 0.65);
                }

                // Below horizon blends into ocean/mist abyss
                if (y < 0.0)
                {
                    float downFade = saturate(-y * 5.0);
                    sky = lerp(sky, _LowerFogColor.rgb + (_DayMode > 0.5 ? half3(0,0,0) : horizonCol * 0.14), downFade);
                }

                // 1. High-altitude drifting cirrus cloud deck (gives pitch & speed reference)
                if (y > 0.02)
                {
                    float2 highUv = dir.xz / (y + 0.22) * 1.45 + float2(t * _SmogSpeed, t * _SmogSpeed * 0.45);
                    float cHigh = Fbm(highUv);
                    float cHighDetail = Fbm(highUv * 2.4 - float2(t * _SmogSpeed * 0.6, 0.0));
                    float highMask = smoothstep(0.38, 0.80, cHigh * 0.72 + cHighDetail * 0.28)
                                   * smoothstep(0.02, 0.22, y) * (1.0 - smoothstep(0.58, 0.94, y));
                    if (_DayMode > 0.5)
                    {
                        half3 dayCirrus = lerp(_CloudBellyColor.rgb, _CloudTopColor.rgb, saturate(cHighDetail * 1.2));
                        sky = lerp(sky, dayCirrus, saturate(highMask * 0.55));
                    }
                    else
                    {
                        half3 highTint = lerp(horizonCol * 0.62, half3(0.16, 0.13, 0.32), saturate(y * 2.0));
                        sky += highTint * (highMask * 0.48);
                    }
                }

                // Subtle high-altitude starfield (Night mode only)
                if (_DayMode < 0.5 && y > 0.12 && _StarDensity > 0.001)
                {
                    float2 starUv = dir.xz / (y + 0.35) * 95.0;
                    float2 starCell = floor(starUv);
                    float starSeed = Hash21(starCell);
                    float starPresence = step(0.986, starSeed);
                    float2 local = frac(starUv) - 0.5;
                    float dist = length(local);
                    float twinkle = 0.72 + 0.28 * sin(t * (2.5 + starSeed * 6.0) + starSeed * 40.0);
                    float star = starPresence * smoothstep(0.28, 0.02, dist) * twinkle * smoothstep(0.12, 0.45, y);
                    half3 starCol = lerp(half3(0.75, 0.92, 1.0), half3(1.0, 0.72, 0.90), frac(starSeed * 19.3));
                    sky += starCol * (star * _StarDensity);
                }

                // Sun (Day/Sunset) OR Cyberpunk Orbital Moon + Halo Ring (Night)
                float3 moonDir = normalize(_MoonDir.xyz);
                float moonDot = dot(dir, moonDir);
                if (_DayMode > 0.5)
                {
                    float sunDisc = smoothstep(0.9982, 0.9990, moonDot);
                    float sunCorona = pow(saturate(moonDot), 120.0) * 0.85 + pow(saturate(moonDot), 10.0) * 0.24;
                    sky += _MoonColor.rgb * (sunDisc * 2.2 + sunCorona);
                }
                else
                {
                    float moonDisc = smoothstep(0.9965, 0.9974, moonDot);
                    float moonHalo = pow(saturate(moonDot), 48.0) * 0.38 + pow(saturate(moonDot), 8.0) * 0.08;
                    float3 ringAxis = normalize(float3(-0.35, 0.88, 0.30));
                    float ringPlane = abs(dot(dir - moonDir * moonDot, ringAxis));
                    float ringDist = length(dir - moonDir * moonDot);
                    float ringMask = smoothstep(0.012, 0.002, ringPlane)
                                   * smoothstep(0.085, 0.095, ringDist)
                                   * (1.0 - smoothstep(0.135, 0.155, ringDist))
                                   * step(0.85, moonDot);
                    sky += _MoonColor.rgb * (moonDisc * 0.95 + moonHalo + ringMask * 0.55);
                }

                // 2. Lush 360-degree seamless billowing horizon cloud bank
                if (y > -0.04 && y < 0.36)
                {
                    float2 hBaseUv = dir.xz * 3.6 + float2(t * (_SmogSpeed * 1.15), -t * (_SmogSpeed * 0.65));
                    float hWarp = Fbm(hBaseUv * 0.85 + float2(y * 4.5, 1.7));
                    float cloudShape = Fbm(hBaseUv * 1.45 + float2(hWarp * 0.9, y * 7.5));
                    float cloudPuff  = Fbm(hBaseUv * 3.10 - float2(t * (_SmogSpeed * 1.8), y * 11.0));

                    float bankTop = 0.055 + cloudShape * 0.165 + cloudPuff * 0.045;
                    float bankMask = (1.0 - smoothstep(bankTop - 0.055, bankTop + 0.025, y)) * smoothstep(-0.035, 0.012, y);
                    float heightInCloud = saturate(y / max(0.04, bankTop));

                    if (_DayMode > 0.5)
                    {
                        // Sunlit daytime / golden-hour cumulus clouds (bright sun-facing crowns + soft shaded undersides!)
                        float sunKiss = pow(saturate(moonDot * 0.5 + 0.5), 3.0);
                        half3 bankColor = lerp(_CloudBellyColor.rgb, _CloudTopColor.rgb, pow(heightInCloud, 0.65));
                        bankColor += _MoonColor.rgb * (smoothstep(0.45, 0.92, cloudPuff) * sunKiss * 0.35);
                        sky = lerp(sky, bankColor, saturate(bankMask * 0.88));
                    }
                    else
                    {
                        half3 cloudBelly = horizonCol * 0.92 + half3(0.08, 0.04, 0.12);
                        half3 cloudTopCol = half3(0.055, 0.045, 0.125) + horizonCol * 0.18;
                        half3 cloudRim = lerp(_HorizonCyanGlow.rgb, _HorizonGlowColor.rgb, sideMix) * 0.55;

                        float rimLit = smoothstep(0.55, 0.95, cloudPuff) * smoothstep(0.25, 0.85, heightInCloud);
                        half3 bankColor = lerp(cloudBelly, cloudTopCol, pow(heightInCloud, 0.75)) + cloudRim * (rimLit * 0.45);

                        float mistSoft = (1.0 - smoothstep(0.0, 0.07, abs(y))) * (0.45 + 0.55 * hWarp);
                        sky = lerp(sky, bankColor, saturate(bankMask * 0.82));
                        sky += horizonCol * (mistSoft * 0.22);
                    }
                }

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
