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

        // Phase 16C: World-Space 3D Raymarched Volumetric Cloud Deck & Crepuscular God Rays
        _CloudCoverage ("Volumetric Cloud Coverage", Range(0.0, 1.0)) = 0.54
        _CloudDensity ("Volumetric Cloud Density", Range(0.1, 2.5)) = 1.05
        _CloudBaseAlt ("Cloud Deck Base Altitude (m)", Range(300.0, 3500.0)) = 950.0
        _CloudTopAlt ("Cloud Deck Top Altitude (m)", Range(600.0, 5000.0)) = 1950.0
        _SilverLining ("Backlit Silver Lining Strength", Range(0.0, 3.0)) = 1.45
        _GodRayIntensity ("Volumetric Sun Shaft Intensity", Range(0.0, 2.0)) = 0.55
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
            #pragma target 3.5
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
                half _CloudCoverage;
                half _CloudDensity;
                float _CloudBaseAlt;
                float _CloudTopAlt;
                half _SilverLining;
                half _GodRayIntensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 viewDir     : TEXCOORD0;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1.0, 0.0)), f.x),
                    lerp(Hash21(i + float2(0.0, 1.0)), Hash21(i + float2(1.0, 1.0)), f.x),
                    f.y);
            }

            float ValueNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            // Interleaved Gradient Noise for banding-free raymarch jitter
            float InterleavedGradientNoise(float2 screenPos)
            {
                float3 magic = float3(0.06711056, 0.00583715, 52.9829189);
                return frac(magic.z * frac(dot(screenPos, magic.xy)));
            }

            float HenyeyGreenstein(float cosTheta, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / (4.0 * 3.14159 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
            }

            // 3D Sculpted Cumulus Volumetric Cloud Density Field (Perlin-style billow shape + wispy edge erosion)
            float SampleVolumetricCloud(float3 posWS, float t, float baseAlt, float topAlt, bool highDetail)
            {
                float h = saturate((posWS.y - baseAlt) / max(100.0, topAlt - baseAlt));
                if (h <= 0.001 || h >= 0.999)
                    return 0.0;

                // Cumulus vertical profile: flat buoyant base, billowing rounded crowns
                float heightProfile = smoothstep(0.0, 0.16, h) * (1.0 - smoothstep(0.55, 1.0, h));

                float3 wind = float3(t * _SmogSpeed * 950.0, 0.0, t * _SmogSpeed * 420.0);
                float3 p = (posWS + wind) * 0.00042;

                // Low-frequency cumulus cloud formations
                float shapeA = ValueNoise3D(p);
                float shapeB = ValueNoise3D(p * 2.15 + float3(5.2, 1.7, 3.8));
                float baseShape = shapeA * 0.68 + shapeB * 0.32;

                // Coverage threshold remap (more coverage near base, wispy turrets near top)
                float coverage = saturate(_CloudCoverage - h * 0.14);
                float density = saturate((baseShape - (1.0 - coverage)) / max(0.08, coverage));
                density *= heightProfile;

                if (highDetail && density > 0.01)
                {
                    // High-frequency billowing puff & edge erosion detail
                    float erosion = ValueNoise3D(p * 5.2 - wind * 0.00025 + float3(1.3, 4.1, 2.7));
                    float wisps   = ValueNoise3D(p * 10.5 + float3(7.1, 2.2, 9.4));
                    float erodeAmt = (1.0 - density) * 0.58;
                    density = saturate(density - (1.0 - (erosion * 0.68 + wisps * 0.32)) * erodeAmt);
                }

                return density * _CloudDensity;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.viewDir     = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.viewDir);
                float y = dir.y;
                float t = _Time.y;

                // Azimuthal variation so the city horizon glows magenta on one side and cyan on the other
                float azimuth = atan2(dir.z, dir.x);
                float sideMix = 0.5 + 0.5 * sin(azimuth * 2.0 + 0.7);
                half3 horizonCol = lerp(_HorizonGlowColor.rgb, _HorizonCyanGlow.rgb, sideMix * 0.48);

                // Vertical sky dome gradient
                float upMask = saturate(y);
                half3 sky = lerp(_MidSkyColor.rgb, _ZenithColor.rgb, pow(upMask, 0.65));

                if (_DayMode > 0.5)
                {
                    float dayHorizon = pow(1.0 - upMask, _HorizonSharpness);
                    half3 dayHorizCol = lerp(_HorizonGlowColor.rgb, _HorizonCyanGlow.rgb, sideMix * 0.35);
                    sky = lerp(sky, dayHorizCol, dayHorizon);
                }
                else
                {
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

                // Subtle high-altitude starfield (Night mode only — clouds naturally occlude stars!)
                if (_DayMode < 0.5 && y > 0.10 && _StarDensity > 0.001)
                {
                    float2 starUv = dir.xz / (y + 0.35) * 95.0;
                    float2 starCell = floor(starUv);
                    float starSeed = Hash21(starCell);
                    float starPresence = step(0.986, starSeed);
                    float2 local = frac(starUv) - 0.5;
                    float dist = length(local);
                    float twinkle = 0.72 + 0.28 * sin(t * (2.5 + starSeed * 6.0) + starSeed * 40.0);
                    float star = starPresence * smoothstep(0.28, 0.02, dist) * twinkle * smoothstep(0.10, 0.42, y);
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

                // =========================================================================
                // Phase 16C: World-Space 3D Raymarched Volumetric Cloud Deck (Earth-curved)
                // =========================================================================
                if (_CloudCoverage > 0.02 && y > -0.02)
                {
                    // Gentle planetary curvature pulls distant clouds gracefully down toward the horizon
                    float baseAlt = max(250.0, _CloudBaseAlt);
                    float topAlt  = max(baseAlt + 300.0, _CloudTopAlt);
                    float camAlt  = clamp(_WorldSpaceCameraPos.y, 0.0, topAlt + 600.0);

                    // Compute ray entry & exit distances through the horizontal cloud slab
                    float safeY = max(y, 0.035);
                    float tStart = (camAlt < baseAlt) ? (baseAlt - camAlt) / safeY : 0.0;
                    float tEnd   = (camAlt < topAlt)  ? (topAlt  - camAlt) / safeY : 0.0;

                    // Clamp extreme horizon ray lengths so step density stays sharp & bounded
                    tStart = min(tStart, 18000.0);
                    tEnd   = min(tEnd,   tStart + 5200.0);

                    if (tEnd > tStart + 25.0)
                    {
                        const int STEPS = 14;
                        float stepLen = (tEnd - tStart) / STEPS;
                        float jitter = InterleavedGradientNoise(IN.positionHCS.xy);

                        // Dual-lobe Henyey-Greenstein phase: crisp backlit silver lining + soft forward glow
                        float phaseForward = HenyeyGreenstein(moonDot, 0.72) * 1.35;
                        float phaseBroad   = HenyeyGreenstein(moonDot, 0.25) * 0.65;
                        float phaseTerm    = lerp(0.32, phaseForward + phaseBroad, 0.72);

                        half3 lightSum = half3(0.0, 0.0, 0.0);
                        float transmittance = 1.0;

                        // Cloud lighting palette adapted cleanly to Day / Sunset / Night
                        half3 sunLightCol = _DayMode > 0.5
                            ? (_MoonColor.rgb * 0.62 + _CloudTopColor.rgb * 0.55)
                            : (_MoonColor.rgb * 0.42 + half3(0.18, 0.22, 0.36));
                        half3 ambientTop = _DayMode > 0.5
                            ? _CloudTopColor.rgb * 0.78
                            : (half3(0.09, 0.10, 0.20) + horizonCol * 0.22);
                        half3 ambientBelly = _DayMode > 0.5
                            ? _CloudBellyColor.rgb * 0.82
                            : (horizonCol * 0.92 + half3(0.06, 0.03, 0.10)); // Night neon city underglow!

                        float3 camOrigin = float3(_WorldSpaceCameraPos.x, camAlt, _WorldSpaceCameraPos.z);

                        [loop]
                        for (int i = 0; i < STEPS; i++)
                        {
                            float marchT = tStart + (i + jitter) * stepLen;
                            float3 samplePos = camOrigin + dir * marchT;

                            // Subtle Earth-curvature drop so distant cloud decks meet the horizon organically
                            float horizSq = dot(samplePos.xz - camOrigin.xz, samplePos.xz - camOrigin.xz);
                            samplePos.y -= horizSq * 0.0000065;

                            float dens = SampleVolumetricCloud(samplePos, t, baseAlt, topAlt, true);
                            if (dens > 0.004)
                            {
                                // 3-tap light-direction optical depth march for authentic self-shadowing & silver lining
                                float lightDepth = 0.0;
                                float lightStep = (topAlt - baseAlt) * 0.20;
                                lightDepth += SampleVolumetricCloud(samplePos + moonDir * (lightStep * 0.8), t, baseAlt, topAlt, false);
                                lightDepth += SampleVolumetricCloud(samplePos + moonDir * (lightStep * 2.0), t, baseAlt, topAlt, false);
                                lightDepth += SampleVolumetricCloud(samplePos + moonDir * (lightStep * 3.8), t, baseAlt, topAlt, false) * 0.65;

                                float beer = exp(-lightDepth * 1.45);
                                float powder = 1.0 - exp(-lightDepth * 2.6) * 0.62; // Dark sugar-edge multi-scattering
                                float directEnergy = max(beer * powder, beer * 0.35 + 0.06);

                                float hNorm = saturate((samplePos.y - baseAlt) / max(100.0, topAlt - baseAlt));
                                half3 ambientCol = lerp(ambientBelly, ambientTop, pow(hNorm, 0.65));
                                half3 directCol  = sunLightCol * (directEnergy * (0.45 + phaseTerm * _SilverLining));

                                // Strong backlit silver-lining rim along cloud edges facing the sun/moon
                                float silverRim = exp(-lightDepth * 0.75) * pow(saturate(moonDot), 8.0) * _SilverLining * 0.75;
                                half3 stepColor = ambientCol + directCol + _MoonColor.rgb * silverRim;

                                float stepExtinction = dens * (stepLen * 0.0028);
                                float stepTrans = exp(-stepExtinction);
                                float alphaStep = 1.0 - stepTrans;

                                lightSum += transmittance * stepColor * alphaStep;
                                transmittance *= stepTrans;

                                if (transmittance < 0.025)
                                    break;
                            }
                        }

                        // Aerial perspective fade toward far horizon so volumetric clouds blend smoothly into sky haze
                        float horizonSoft = smoothstep(-0.015, 0.14, y);
                        float cloudOpacity = (1.0 - transmittance) * horizonSoft;
                        half3 horizonHaze = _DayMode > 0.5
                            ? lerp(_HorizonGlowColor.rgb, _HorizonCyanGlow.rgb, sideMix * 0.35)
                            : (horizonCol * 0.75 + _LowerFogColor.rgb);
                        float distHaze = saturate(tStart / 13500.0) * 0.65;
                        half3 finalCloudCol = lerp(lightSum / max(0.001, 1.0 - transmittance), horizonHaze, distHaze);

                        sky = lerp(sky, finalCloudCol, saturate(cloudOpacity));

                        // =========================================================================
                        // Subtle Cloud-Occluded Volumetric Crepuscular God Rays (Sun / Moon Shafts)
                        // =========================================================================
                        if (_GodRayIntensity > 0.01 && moonDot > 0.52 && y > 0.0)
                        {
                            float shaftAccum = 0.0;
                            float3 shaftOrigin = float3(_WorldSpaceCameraPos.x, camAlt, _WorldSpaceCameraPos.z);
                            for (int g = 1; g <= 5; g++)
                            {
                                float fracG = (float)g / 5.5;
                                float3 rayDirG = normalize(lerp(dir, moonDir, fracG * 0.65));
                                float rayT = (baseAlt - camAlt + (topAlt - baseAlt) * 0.35) / max(0.06, rayDirG.y);
                                float3 pG = shaftOrigin + rayDirG * min(rayT, 12000.0);
                                float occ = SampleVolumetricCloud(pG, t, baseAlt, topAlt, false);
                                shaftAccum += exp(-occ * 3.8);
                            }
                            shaftAccum /= 5.0;
                            float sunCone = pow(saturate((moonDot - 0.52) / 0.48), 2.4) * smoothstep(0.0, 0.16, y);
                            float rayStrength = shaftAccum * sunCone * _GodRayIntensity * (_DayMode > 0.5 ? 0.36 : 0.18);
                            sky += _MoonColor.rgb * rayStrength;
                        }
                    }
                }

                // Soft atmospheric mist cushion right along y = 0 horizon seam
                if (y > -0.04 && y < 0.12)
                {
                    float hWarp = ValueNoise2D(dir.xz * 3.2 + float2(t * _SmogSpeed, -t * _SmogSpeed * 0.5));
                    float mistBand = (1.0 - smoothstep(0.0, 0.095, abs(y))) * (0.45 + 0.55 * hWarp);
                    half3 mistTint = _DayMode > 0.5
                        ? lerp(_HorizonGlowColor.rgb, _HorizonCyanGlow.rgb, sideMix * 0.35)
                        : horizonCol;
                    sky = lerp(sky, mistTint, mistBand * (_DayMode > 0.5 ? 0.30 : 0.24));
                }

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
