Shader "AirCroft/CyberGround"
{
    Properties
    {
        _AsphaltColor ("Wet Road Asphalt", Color) = (0.042, 0.046, 0.068, 1)
        _SidewalkColor ("Urban Concrete Sidewalk", Color) = (0.12, 0.135, 0.18, 1)
        _ParcelColor ("City Block Plaza Concrete", Color) = (0.095, 0.105, 0.145, 1)
        _PlazaStoneColor ("Corpo Plaza Stone Deck", Color) = (0.14, 0.16, 0.22, 1)
        [HDR] _CyanRoadGlow ("Cyan Avenue & Plaza Neon", Color) = (0.20, 2.2, 2.8, 1)
        [HDR] _CrimsonTraffic ("Crimson Taillight / Divider", Color) = (2.6, 0.20, 0.44, 1)
        [HDR] _AmberTraffic ("Amber Headlight / Crosswalk", Color) = (2.4, 1.55, 0.35, 1)
        _BlockSize ("City Block Grid Size (m)", Range(80.0, 360.0)) = 180.0
        _RoadHalfWidth ("Avenue Half-Width (m)", Range(8.0, 30.0)) = 15.0
        _PlazaCenter ("Corpo Plaza Center XZ", Vector) = (0.0, 480.0, 0.0, 0.0)
        _PlazaRadius ("Corpo Plaza Radius (m)", Range(60.0, 260.0)) = 148.0
        _TrafficSpeed ("Traffic Flow Speed", Range(2.0, 40.0)) = 14.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "CyberCityGroundForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _AsphaltColor;
                half4 _SidewalkColor;
                half4 _ParcelColor;
                half4 _PlazaStoneColor;
                half4 _CyanRoadGlow;
                half4 _CrimsonTraffic;
                half4 _AmberTraffic;
                half _BlockSize;
                half _RoadHalfWidth;
                float4 _PlazaCenter;
                half _PlazaRadius;
                half _TrafficSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 p = IN.positionWS.xz;
                float t = _Time.y;

                // Smooth distance attenuation so crisp road markings never shimmer far away
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float fineFade = 1.0 - smoothstep(420.0, 1250.0, camDist);
                float medFade  = 1.0 - smoothstep(950.0, 2400.0, camDist);

                // --- 1. STRUCTURED CITY BLOCK GRID (Streets run cleanly at (n + 0.5) * _BlockSize!) ---
                float2 gridLocal = abs(frac(p / _BlockSize) - 0.5) * _BlockSize; // 0 at avenue center, 90 at parcel center
                float rw = _RoadHalfWidth;        // 15m -> 30m wide 6-lane asphalt avenues
                float sw = rw + 7.5;              // 7.5m wide raised concrete sidewalks flanking every avenue

                float inRoadX = 1.0 - smoothstep(rw - 0.6, rw + 0.4, gridLocal.y); // East-West avenue
                float inRoadZ = 1.0 - smoothstep(rw - 0.6, rw + 0.4, gridLocal.x); // North-South avenue
                float inRoad = saturate(max(inRoadX, inRoadZ));
                float inIntersection = inRoadX * inRoadZ;

                float inSidewalkX = (1.0 - smoothstep(sw - 0.5, sw + 0.5, gridLocal.y)) * (1.0 - inRoad);
                float inSidewalkZ = (1.0 - smoothstep(sw - 0.5, sw + 0.5, gridLocal.x)) * (1.0 - inRoad);
                float inSidewalk = saturate(max(inSidewalkX, inSidewalkZ));

                // Clean architectural concrete slab expansion joints inside sidewalks & building parcels (zero noise!)
                float2 slabUv = abs(frac(p / 15.0) - 0.5);
                float slabSeam = max(step(0.485, slabUv.x), step(0.485, slabUv.y)) * fineFade * (1.0 - inRoad);

                // Subtle concrete parcel shading + raised sidewalk border
                half3 surface = lerp(_ParcelColor.rgb, _SidewalkColor.rgb, inSidewalk);
                surface *= (1.0 - slabSeam * 0.22);
                surface = lerp(surface, _AsphaltColor.rgb, inRoad);

                // --- 2. CRISP ROAD MARKINGS: MEDIANS, DASHED LANES, CURB LIGHTS & CROSSWALKS ---
                // Center glowing double divider on straight avenues (broken inside intersections)
                float medX = (1.0 - smoothstep(0.35, 0.85, abs(gridLocal.y - 0.7))) * inRoadX * (1.0 - inIntersection);
                float medZ = (1.0 - smoothstep(0.35, 0.85, abs(gridLocal.x - 0.7))) * inRoadZ * (1.0 - inIntersection);

                // Dashed lane markings at +/- 7.5m from avenue center
                float dashPatternX = step(0.45, frac(p.x * 0.08));
                float dashPatternZ = step(0.45, frac(p.y * 0.08));
                float laneX = (1.0 - smoothstep(0.22, 0.55, abs(gridLocal.y - 7.5))) * dashPatternX * inRoadX * (1.0 - inIntersection) * fineFade;
                float laneZ = (1.0 - smoothstep(0.22, 0.55, abs(gridLocal.x - 7.5))) * dashPatternZ * inRoadZ * (1.0 - inIntersection) * fineFade;

                // Pedestrian Zebra Crosswalks right at every intersection entrance (15.5m..21m from intersection center)
                float cwBandX = step(rw + 0.8, gridLocal.x) * step(gridLocal.x, rw + 6.5) * inRoadX;
                float cwBandZ = step(rw + 0.8, gridLocal.y) * step(gridLocal.y, rw + 6.5) * inRoadZ;
                float zebraX = step(0.45, frac(p.y * 0.35)) * cwBandX * fineFade;
                float zebraZ = step(0.45, frac(p.x * 0.35)) * cwBandZ * fineFade;
                float crosswalk = saturate(zebraX + zebraZ);

                // Periodic glowing curb streetlamp pools spaced every 30m along sidewalks
                float curbEdgeX = (1.0 - smoothstep(0.4, 1.3, abs(gridLocal.y - (rw + 1.2)))) * (1.0 - inIntersection);
                float curbEdgeZ = (1.0 - smoothstep(0.4, 1.3, abs(gridLocal.x - (rw + 1.2)))) * (1.0 - inIntersection);
                float lampPoolX = pow(saturate(cos(p.x * (3.14159 / 30.0))), 8.0) * curbEdgeX * medFade;
                float lampPoolZ = pow(saturate(cos(p.y * (3.14159 / 30.0))), 8.0) * curbEdgeZ * medFade;

                // Smooth directional night-traffic streaks strictly inside opposing lanes (no noisy dots!)
                float signedX = (frac(p.y / _BlockSize) - 0.5) * _BlockSize; // -90..+90 around E-W avenue
                float signedZ = (frac(p.x / _BlockSize) - 0.5) * _BlockSize; // -90..+90 around N-S avenue
                float carLaneE = (1.0 - smoothstep(0.4, 1.2, abs(signedX - 4.2))) * inRoadX * (1.0 - inIntersection);
                float carLaneW = (1.0 - smoothstep(0.4, 1.2, abs(signedX + 4.2))) * inRoadX * (1.0 - inIntersection);
                float carLaneN = (1.0 - smoothstep(0.4, 1.2, abs(signedZ - 4.2))) * inRoadZ * (1.0 - inIntersection);
                float carLaneS = (1.0 - smoothstep(0.4, 1.2, abs(signedZ + 4.2))) * inRoadZ * (1.0 - inIntersection);

                float streamE = pow(saturate(sin(p.x * 0.045 - t * _TrafficSpeed * 0.35) * 0.5 + 0.5), 14.0);
                float streamW = pow(saturate(sin(p.x * 0.045 + t * _TrafficSpeed * 0.32 + 2.1) * 0.5 + 0.5), 14.0);
                float streamN = pow(saturate(sin(p.y * 0.045 - t * _TrafficSpeed * 0.38 + 1.4) * 0.5 + 0.5), 14.0);
                float streamS = pow(saturate(sin(p.y * 0.045 + t * _TrafficSpeed * 0.34 + 3.7) * 0.5 + 0.5), 14.0);

                // --- 3. GRAND CENTRAL BOULEVARD (x = 0 spine from Spawn Arch into Corpo Plaza!) ---
                float inCentralBlvd = (1.0 - smoothstep(26.0, 28.0, abs(p.x))) * step(-320.0, p.y) * step(p.y, 1080.0);
                float blvdTrack = (1.0 - smoothstep(0.4, 1.1, abs(abs(p.x) - 13.5))) * inCentralBlvd;
                float blvdCenter = (1.0 - smoothstep(0.5, 1.4, abs(p.x))) * inCentralBlvd;

                // --- 4. DOWNTOWN CORPO PLAZA CIRCULAR ROUNDABOUT (centered at (0, 480)) ---
                float2 toPlaza = p - _PlazaCenter.xy;
                float pDist = length(toPlaza);
                float inPlazaDisc = 1.0 - smoothstep(_PlazaRadius - 2.0, _PlazaRadius + 2.0, pDist);
                float inRingRoad = (1.0 - smoothstep(14.0, 16.0, abs(pDist - (_PlazaRadius - 18.0)))) * inPlazaDisc;
                float ringGlowOuter = 1.0 - smoothstep(0.6, 1.8, abs(pDist - (_PlazaRadius - 2.5)));
                float ringGlowInner = 1.0 - smoothstep(0.6, 1.8, abs(pDist - (_PlazaRadius - 35.0)));
                float ringCoreGlow  = 1.0 - smoothstep(0.8, 2.2, abs(pDist - 42.0));
                float plazaAngle = atan2(toPlaza.y, toPlaza.x);
                float radialSpoke = (1.0 - smoothstep(0.025, 0.048, abs(frac(plazaAngle / 0.785398) - 0.5)))
                                  * step(24.0, pDist) * step(pDist, _PlazaRadius - 36.0);

                // Apply Grand Central Boulevard & Downtown Corpo Plaza deck cleanly on top of the street grid
                surface = lerp(surface, _AsphaltColor.rgb * 0.92, inCentralBlvd);
                surface = lerp(surface, _PlazaStoneColor.rgb, inPlazaDisc);
                surface = lerp(surface, _AsphaltColor.rgb, inRingRoad);

                // Subtle wet architectural specular sheen from main moonlight
                Light mainLight = GetMainLight();
                float3 N = float3(0.0, 1.0, 0.0);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 H = normalize(normalize(mainLight.direction) + V);
                float wetSpec = pow(saturate(dot(N, H)), 28.0) * lerp(0.10, 0.35, max(inRoad, inRingRoad));

                // Combine crisp architectural lighting & neon road markings
                half3 markings = half3(0.55, 0.62, 0.72) * (crosswalk * 0.45 + (laneX + laneZ) * 0.38);
                half3 roadNeon = _CyanRoadGlow.rgb * ((medZ * 0.32 + lampPoolZ * 0.48 + blvdTrack * 0.65 + ringGlowOuter * 0.85 + ringCoreGlow * 0.90 + radialSpoke * 0.35) * medFade)
                               + _CrimsonTraffic.rgb * ((medX * 0.28 + blvdCenter * 0.45 + ringGlowInner * 0.80 + (carLaneW * streamW + carLaneS * streamS) * 0.95) * medFade)
                               + _AmberTraffic.rgb * ((lampPoolX * 0.42 + (carLaneE * streamE + carLaneN * streamN) * 0.85) * medFade);

                // Keep Corpo Plaza markings clean inside the roundabout (suppress overlapping grid dividers inside plaza)
                half3 gridRoadGlow = roadNeon * lerp(1.0, 0.15, inPlazaDisc * (1.0 - inRingRoad))
                                   + _CyanRoadGlow.rgb * (ringGlowOuter * 0.85 + ringCoreGlow * 0.90 + radialSpoke * 0.38)
                                   + _CrimsonTraffic.rgb * (ringGlowInner * 0.80);

                half3 litGround = surface * (mainLight.color * 0.55 + half3(0.22, 0.20, 0.32)) + mainLight.color * wetSpec;
                half3 finalCol = litGround + markings * (1.0 - inPlazaDisc) + gridRoadGlow;

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
