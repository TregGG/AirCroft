Shader "AirCroft/CyberBuilding"
{
    Properties
    {
        _GlassTint ("Curtain-Wall Glass Tint", Color) = (0.09, 0.15, 0.26, 1)
        _MullionColor ("Architectural Wall / Mullion Color", Color) = (0.16, 0.19, 0.25, 1)
        _ReflectSky ("Sky Reflection Zenith", Color) = (0.16, 0.28, 0.52, 1)
        _ReflectHorizon ("Sky Reflection Neon Horizon", Color) = (0.68, 0.18, 0.46, 1)
        [HDR] _WindowWarm ("Warm Office Interior", Color) = (1.55, 0.92, 0.36, 1)
        [HDR] _WindowCool ("Cool Cyber Office Interior", Color) = (0.34, 1.18, 1.58, 1)
        [HDR] _AccentColor ("District Glass Rim Tint", Color) = (0.28, 0.96, 1.25, 1)
        _FloorHeight ("Story Height (m)", Range(2.5, 10.0)) = 4.6
        _BayWidth ("Window Bay Width (m)", Range(1.5, 8.0)) = 3.2
        _Occupancy ("Lit Suite Density", Range(0.05, 0.85)) = 0.42
        _ReflectStrength ("Glass Reflection Strength", Range(0.1, 2.5)) = 1.35

        // Phase 15C: Architectural PBR maps for mullions, spandrels, piers, and rooftops between glass panes
        _WallBaseMap ("Wall PBR Albedo Variation", 2D) = "white" {}
        [Normal] _WallBumpMap ("Wall PBR Normal Map", 2D) = "bump" {}
        _WallMaskMap ("Wall PBR Mask (R=Met, G=AO, B=Edge, A=Smooth)", 2D) = "white" {}
        _WallTileScale ("Wall Texture Scale (cycles / m)", Range(0.02, 0.4)) = 0.09
        _WallBumpScale ("Wall Normal Strength", Range(0.0, 2.5)) = 1.35
        _WallTexStrength ("Wall Albedo Texture Strength", Range(0.0, 1.0)) = 0.92

        // Phase 16B.2: 2.5D Interior Parallax Rooms & Selective HDR Ceiling Fixtures
        _InteriorDepth ("Interior Room Parallax Depth", Range(0.2, 1.6)) = 0.72
        _CeilingLightHDR ("Interior Ceiling Strip HDR Boost", Range(0.5, 4.5)) = 1.60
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
            Name "CyberGlassFacadeForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_WallBaseMap); SAMPLER(sampler_WallBaseMap);
            TEXTURE2D(_WallBumpMap); SAMPLER(sampler_WallBumpMap);
            TEXTURE2D(_WallMaskMap); SAMPLER(sampler_WallMaskMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _GlassTint;
                half4 _MullionColor;
                half4 _ReflectSky;
                half4 _ReflectHorizon;
                half4 _WindowWarm;
                half4 _WindowCool;
                half4 _AccentColor;
                half _FloorHeight;
                half _BayWidth;
                half _Occupancy;
                half _ReflectStrength;
                float _WallTileScale;
                half _WallBumpScale;
                half _WallTexStrength;
                half _InteriorDepth;
                half _CeilingLightHDR;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            // Lightweight analytic 2.5D interior room ray-box trace for lit skyscraper offices
            // Returns HDR interior radiance (ceiling light panels glow brightly; walls/floor carry recessed depth)
            half3 EvaluateInteriorRoom(float2 paneUV, float3 viewDirTS, half3 roomCol, float roomSeed, float depth)
            {
                // Ray starts at window plane z = 0 going inward (-viewDirTS into +z room interior)
                float3 rayOrigin = float3(paneUV.x, paneUV.y, 0.0);
                float3 rayDir = normalize(float3(-viewDirTS.x, -viewDirTS.y, max(0.22, viewDirTS.z)));

                float tx = (rayDir.x > 0.0 ? (1.0 - rayOrigin.x) : -rayOrigin.x) / (abs(rayDir.x) + 1e-4);
                float ty = (rayDir.y > 0.0 ? (1.0 - rayOrigin.y) : -rayOrigin.y) / (abs(rayDir.y) + 1e-4);
                float tz = depth / (rayDir.z + 1e-4);

                float tHit = min(tz, min(tx, ty));
                float3 hitPos = rayOrigin + rayDir * tHit;
                float zNorm = saturate(hitPos.z / max(0.05, depth));

                // Identify which interior surface was hit: Back Wall, Ceiling, Floor, or Side Wall
                half shade = 0.0h;
                half ceilingEmit = 0.0h;

                if (tHit >= tz - 1e-4)
                {
                    // Back Wall: warm/cool top-down illumination wash + subtle vertical office column/monitor silhouette
                    float wallGrad = lerp(0.26, 0.86, pow(saturate(hitPos.y), 0.65));
                    float pillar = step(0.14, abs(hitPos.x - (0.35 + 0.30 * frac(roomSeed * 5.7))));
                    float deskZone = smoothstep(0.16, 0.34, hitPos.y);
                    shade = wallGrad * lerp(0.55, 1.0, pillar) * lerp(0.35, 1.0, deskZone) * 0.72;
                }
                else if (tHit >= ty - 1e-4)
                {
                    if (rayDir.y > 0.0)
                    {
                        // Ceiling: recessed acoustic grid + twin glowing HDR fluorescent / LED light troffers!
                        float stripU = smoothstep(0.10, 0.18, hitPos.x) * (1.0 - smoothstep(0.82, 0.90, hitPos.x));
                        float stripZ = smoothstep(0.08, 0.22, frac(zNorm * 2.0)) * (1.0 - smoothstep(0.45, 0.60, frac(zNorm * 2.0)));
                        float troffer = stripU * stripZ;
                        shade = 0.28 * (1.0 - zNorm * 0.45);
                        ceilingEmit = troffer * _CeilingLightHDR;
                    }
                    else
                    {
                        // Floor: shadowed office carpet/concrete catching soft light from above
                        shade = lerp(0.24, 0.10, zNorm);
                    }
                }
                else
                {
                    // Left / Right Side Walls: recessed vertical falloff + subtle doorway/shelving contrast
                    float wallGrad = lerp(0.22, 0.74, pow(saturate(hitPos.y), 0.75));
                    shade = wallGrad * lerp(0.75, 0.38, zNorm);
                }

                // Optional half-drawn horizontal venetian blinds on ~38% of suites for realistic skyline variety
                float hasBlinds = step(0.62, frac(roomSeed * 13.1));
                float blindHeight = 0.42 + 0.32 * frac(roomSeed * 3.9);
                float inBlinds = hasBlinds * step(blindHeight, paneUV.y);
                float blindSlats = 0.32 + 0.68 * smoothstep(0.25, 0.75, frac(paneUV.y * 14.0));
                float blindMask = lerp(1.0, blindSlats * 0.42, inBlinds);

                // Combine soft recessed interior room bounce + bright white-tinted HDR ceiling light fixtures
                half3 ceilingCol = lerp(roomCol, half3(1.0, 0.97, 0.94), 0.45h);
                return (roomCol * shade + ceilingCol * ceilingEmit) * blindMask;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 posWS = IN.positionWS;
                float3 geomN = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(posWS));

                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 L = normalize(mainLight.direction);
                half mainShadow = mainLight.shadowAttenuation;

                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
                    half ssaoIndirect = aoFactor.indirectAmbientOcclusion;
                    half ssaoDirect   = aoFactor.directAmbientOcclusion;
                #else
                    half ssaoIndirect = 1.0h;
                    half ssaoDirect   = 1.0h;
                #endif

                // Smooth horizontal wall coordinate that works cleanly on 90-deg, 45-deg chamfer, and 60-deg hex facades
                float2 horizN = normalize(geomN.xz + float2(1e-5, 0.0));
                float2 wallTangent2D = float2(-horizN.y, horizN.x);
                float wallU = dot(posWS.xz, wallTangent2D);
                float wallV = posWS.y;

                // Distance fade to prevent far-distance window/normal aliasing
                float camDist = length(_WorldSpaceCameraPos - posWS);
                float detailFade = 1.0 - smoothstep(450.0, 1400.0, camDist);
                float parallaxFade = 1.0 - smoothstep(260.0, 720.0, camDist);

                // Rooftop / angled crown faces get textured architectural roof slabs without office windows
                float isRoof = smoothstep(0.45, 0.70, abs(geomN.y));

                // Architectural curtain-wall story & window bay grid
                float floorH = max(2.0, _FloorHeight);
                float bayW   = max(1.5, _BayWidth);
                float floorIdx  = floor(wallV / floorH);
                float floorFrac = frac(wallV / floorH);
                float bayIdx    = floor(wallU / bayW);
                float bayFrac   = frac(wallU / bayW);

                // Crisp structural floor spandrels (bottom 26% + top 10% of each story) & vertical mullions
                float spandrel = step(floorFrac, 0.26) + step(0.90, floorFrac);
                float mullion  = step(bayFrac, 0.09) + step(0.91, bayFrac);
                float isGlassPane = saturate(1.0 - max(spandrel, mullion)) * (1.0 - isRoof);

                // Recessed window-frame bevel, inner sill shadow & sleek architectural center sub-mullion
                float paneU = saturate((bayFrac - 0.09) / 0.82);
                float paneV = saturate((floorFrac - 0.26) / 0.64);
                float paneEdge = min(min(paneU, 1.0 - paneU), min(paneV, 1.0 - paneV));
                float frameLip = (1.0 - smoothstep(0.0, 0.065, paneEdge)) * isGlassPane;
                float topSillShadow = (1.0 - smoothstep(0.0, 0.14, 1.0 - paneV)) * isGlassPane;

                // Crisp slim center glazing bar & upper transom rail inside each pane (breaks up "blocky square" look!)
                float subVertBar = (1.0 - smoothstep(0.012, 0.028, abs(paneU - 0.5))) * isGlassPane * detailFade;
                float subHorzBar = (1.0 - smoothstep(0.012, 0.028, abs(paneV - 0.76))) * isGlassPane * detailFade;
                float glazingBar = saturate(max(subVertBar, subHorzBar));

                // Wall outer bevel around each window opening for crisp concrete/metal sill highlight
                float outerBevelU = min(abs(bayFrac - 0.09), abs(bayFrac - 0.91));
                float outerBevelV = min(abs(floorFrac - 0.26), abs(floorFrac - 0.90));
                float wallWindowLip = (1.0 - smoothstep(0.0, 0.032, min(outerBevelU, outerBevelV))) * (1.0 - isGlassPane) * (1.0 - isRoof);

                // =========================================================================
                // Phase 15C: Sample real PBR Concrete / Steel textures for walls, mullions & roof
                // =========================================================================
                float2 wallUv = lerp(float2(wallU, wallV), posWS.xz, isRoof) * max(0.01, _WallTileScale);
                half3 wallAlbTex  = SAMPLE_TEXTURE2D(_WallBaseMap, sampler_WallBaseMap, wallUv).rgb;
                half4 wallMaskTex = SAMPLE_TEXTURE2D(_WallMaskMap, sampler_WallMaskMap, wallUv);
                half3 wallNrmTS   = UnpackNormalScale(SAMPLE_TEXTURE2D(_WallBumpMap, sampler_WallBumpMap, wallUv), _WallBumpScale * lerp(0.35, 1.0, detailFade));

                // Construct world-space tangent basis aligned to wallU / wallV (or XZ for roofs)
                float3 T = normalize(lerp(float3(wallTangent2D.x, 0.0, wallTangent2D.y), float3(1.0, 0.0, 0.0), isRoof));
                float3 B = normalize(cross(geomN, T));
                float3 wallNormalWS = normalize(T * wallNrmTS.x + B * wallNrmTS.y + geomN * wallNrmTS.z);

                // Subtle per-pane glass reflection tilt so adjacent windows reflect the sky organically
                float2 paneJitter = float2(Hash21(float2(bayIdx, floorIdx)) - 0.5, Hash21(float2(floorIdx * 3.1, bayIdx * 7.3)) - 0.5) * 0.042;
                float3 glassNormalWS = normalize(geomN + T * paneJitter.x + B * paneJitter.y);
                float3 N = normalize(lerp(wallNormalWS, glassNormalWS, isGlassPane * (1.0 - glazingBar)));

                float ndotl = saturate(dot(N, L));
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, 3.2);

                // Realistic multi-bay office suite clusters
                float2 towerId = floor(posWS.xz * 0.02);
                float suiteIdx = floor(bayIdx * 0.25);
                float floorActive = Hash21(float2(floorIdx, towerId.x * 13.7 + towerId.y * 29.1));
                float suiteSeed = Hash21(float2(suiteIdx + floorIdx * 7.3, towerId.x * 3.1 + towerId.y * 5.7));
                float baySeed = Hash21(float2(bayIdx, floorIdx) + towerId * 11.3);

                float isMechFloor = step(0.92, frac(floorIdx / 12.0));
                float aboveLobby = smoothstep(4.0, 12.0, wallV);

                float suiteLit = step(1.0 - _Occupancy * (0.4 + floorActive * 1.15), suiteSeed) * step(0.22, baySeed);
                float loneDesk = step(0.93, baySeed);
                float litMask = saturate(suiteLit + loneDesk) * isGlassPane * (1.0 - isMechFloor) * aboveLobby;

                // Office lighting palette: warm amber executive, cool cyber cyan-white, subtle district accent suites
                float toneRnd = frac(suiteSeed * 23.7);
                half3 roomCol = toneRnd < 0.54
                    ? _WindowWarm.rgb
                    : (toneRnd < 0.86 ? _WindowCool.rgb : lerp(_WindowCool.rgb, _AccentColor.rgb, 0.55));
                float lumVar = 0.65 + 0.55 * frac(suiteSeed * 7.9);

                // Phase 16B.2: 2.5D Interior Parallax Rooms close-to-mid + smooth fallback far away
                half3 interiorEmission = half3(0.0, 0.0, 0.0);
                if (litMask > 0.01)
                {
                    float3 viewTS = float3(dot(V, T), dot(V, B), dot(V, geomN));
                    half3 parallaxRoom = EvaluateInteriorRoom(float2(paneU, paneV), viewTS, roomCol, baySeed + suiteSeed, _InteriorDepth);
                    half3 farFallback = roomCol * lerp(0.25, 0.95, pow(paneV, 0.8)) * 0.72;
                    half3 roomRad = lerp(farFallback, parallaxRoom, parallaxFade);
                    half clearPane = (1.0h - frameLip * 0.90h) * (1.0h - glazingBar * 0.92h);
                    interiorEmission = roomRad * (litMask * lumVar * clearPane);
                }

                // Real GGX-convolved Sky IBL reflection blended with district accent tint
                float3 R = reflect(-V, N);
                float horizonRefl = pow(1.0 - saturate(abs(R.y)), 3.2);
                float sideSplit = 0.5 + 0.5 * sin(atan2(R.z, R.x) * 2.0 + 0.6);
                half3 envHorizon = lerp(_ReflectHorizon.rgb, _AccentColor.rgb * 0.55, sideSplit * 0.5);
                half3 proceduralRefl = lerp(_ReflectSky.rgb, envHorizon, horizonRefl);

                float glassOpen = isGlassPane * (1.0 - glazingBar);
                half reflRoughness = lerp(saturate(1.0h - wallMaskTex.a), 0.06h, glassOpen);
                half3 iblRefl = GlossyEnvironmentReflection(R, posWS, reflRoughness, ssaoIndirect, screenUV);
                half3 envRefl = lerp(proceduralRefl * 0.36h, iblRefl, 0.82h) + _AccentColor.rgb * (horizonRefl * 0.14h * glassOpen);

                // Specular highlight: crisp sharp glass spec vs broader PBR metal/concrete spec modulated by wallMaskTex.a
                float3 H = normalize(L + V);
                half ndoth = saturate(dot(N, H));
                half glassSpec = pow(ndoth, 72.0) * glassOpen;
                half wallSpec  = pow(ndoth, lerp(10.0, 32.0, wallMaskTex.a)) * (1.0 - glassOpen) * (0.18 + 0.42 * wallMaskTex.r);

                // Textured PBR wall base with AO + recessed window lip darkening + dark aluminum sub-mullion bars
                half wallAO = lerp(1.0h, wallMaskTex.g, 0.85h) * (1.0h - wallWindowLip * 0.35h) * ssaoIndirect;
                half3 texturedWall = _MullionColor.rgb * lerp(half3(1.0, 1.0, 1.0), wallAlbTex, _WallTexStrength) * wallAO;
                half3 insetGlass = _GlassTint.rgb * (1.0h - frameLip * 0.68h - topSillShadow * 0.35h);
                insetGlass = lerp(insetGlass, _MullionColor.rgb * 0.45h, glazingBar);
                half3 surfaceBase = lerp(texturedWall, insetGlass, isGlassPane);

                half3 ambientBounce = SampleSH(N) * lerp(wallAO, ssaoIndirect, glassOpen);
                half3 directTerm = mainLight.color * (ndotl * mainShadow * ssaoDirect * 0.90h);
                half3 litHull = surfaceBase * (directTerm + ambientBounce + half3(0.05, 0.05, 0.08) * ssaoIndirect);

                // Glass reflection softens slightly over bright lit rooms so interior depth stays readable
                half roomDimRefl = lerp(1.0h, 0.42h, litMask);
                half wallReflFactor = (0.10 + 0.28 * wallMaskTex.a) * wallAO;
                half3 reflection = envRefl * ((0.26 + fresnel * 0.74) * _ReflectStrength * lerp(wallReflFactor, (1.0h - frameLip * 0.6h) * roomDimRefl, glassOpen));
                half3 specular = mainLight.color * (glassSpec * 0.92 + wallSpec * 0.55) * mainShadow;

                // Subtle atmospheric height gradient at street base
                float smogBase = lerp(0.74, 1.0, saturate(wallV / 38.0));
                half3 finalCol = (litHull + reflection + specular) * smogBase + interiorEmission;

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormalsVert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                return OUT;
            }

            half4 DepthNormalsFrag(Varyings IN) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float3 normalWS = normalize(IN.normalWS);
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                    half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                    return half4(packedNormalWS, 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
