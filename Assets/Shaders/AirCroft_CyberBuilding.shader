Shader "AirCroft/CyberBuilding"
{
    Properties
    {
        _GlassTint ("Curtain-Wall Glass Tint", Color) = (0.09, 0.15, 0.26, 1)
        _MullionColor ("Architectural Wall / Mullion Color", Color) = (0.16, 0.19, 0.25, 1)
        _ReflectSky ("Sky Reflection Zenith", Color) = (0.16, 0.28, 0.52, 1)
        _ReflectHorizon ("Sky Reflection Neon Horizon", Color) = (0.68, 0.18, 0.46, 1)
        [HDR] _WindowWarm ("Warm Office Interior", Color) = (1.45, 0.92, 0.36, 1)
        [HDR] _WindowCool ("Cool Cyber Office Interior", Color) = (0.38, 1.18, 1.48, 1)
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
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
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 posWS = IN.positionWS;
                float3 geomN = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(posWS));

                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction);

                // Smooth horizontal wall coordinate that works cleanly on 90-deg, 45-deg chamfer, and 60-deg hex facades
                float2 horizN = normalize(geomN.xz + float2(1e-5, 0.0));
                float2 wallTangent2D = float2(-horizN.y, horizN.x);
                float wallU = dot(posWS.xz, wallTangent2D);
                float wallV = posWS.y;

                // Distance fade to prevent far-distance window/normal aliasing
                float camDist = length(_WorldSpaceCameraPos - posWS);
                float detailFade = 1.0 - smoothstep(450.0, 1400.0, camDist);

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

                // Recessed window-frame bevel & inner sill/lintel shadow so windows feel deeply inset into concrete/steel walls
                float paneU = saturate((bayFrac - 0.09) / 0.82);
                float paneV = saturate((floorFrac - 0.26) / 0.64);
                float paneEdge = min(min(paneU, 1.0 - paneU), min(paneV, 1.0 - paneV));
                float frameLip = (1.0 - smoothstep(0.0, 0.075, paneEdge)) * isGlassPane;
                float topSillShadow = (1.0 - smoothstep(0.0, 0.14, 1.0 - paneV)) * isGlassPane;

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
                float2 paneJitter = float2(Hash21(float2(bayIdx, floorIdx)) - 0.5, Hash21(float2(floorIdx * 3.1, bayIdx * 7.3)) - 0.5) * 0.045;
                float3 glassNormalWS = normalize(geomN + T * paneJitter.x + B * paneJitter.y);
                float3 N = normalize(lerp(wallNormalWS, glassNormalWS, isGlassPane));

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
                float aboveLobby = smoothstep(6.0, 18.0, wallV);

                float suiteLit = step(1.0 - _Occupancy * (0.4 + floorActive * 1.15), suiteSeed) * step(0.22, baySeed);
                float loneDesk = step(0.93, baySeed);
                float litMask = saturate(suiteLit + loneDesk) * isGlassPane * (1.0 - isMechFloor) * aboveLobby;

                // Subtle 3D room depth gradient inside each window + blind/desk silhouette
                float interiorGrad = lerp(0.32, 1.0, pow(paneV, 0.72));
                float deskShade = lerp(0.75, 1.0, step(0.18, paneV) * (0.8 + 0.2 * sin(bayFrac * 9.42)));

                float toneRnd = frac(suiteSeed * 23.7);
                half3 roomCol = toneRnd < 0.58
                    ? _WindowWarm.rgb
                    : (toneRnd < 0.88 ? _WindowCool.rgb : lerp(_WindowCool.rgb, _AccentColor.rgb, 0.5));
                float lumVar = 0.55 + 0.55 * frac(suiteSeed * 7.9);
                half3 interiorEmission = roomCol * (litMask * interiorGrad * deskShade * lumVar * (1.0 - frameLip * 0.85) * lerp(0.55, 1.0, detailFade));

                // Procedural Sky Reflection (strong on glass, subtle PBR roughness sheen on concrete/metal piers)
                float3 R = reflect(-V, N);
                float horizonRefl = pow(1.0 - saturate(abs(R.y)), 3.2);
                float sideSplit = 0.5 + 0.5 * sin(atan2(R.z, R.x) * 2.0 + 0.6);
                half3 envHorizon = lerp(_ReflectHorizon.rgb, _AccentColor.rgb * 0.55, sideSplit * 0.5);
                half3 envRefl = lerp(_ReflectSky.rgb, envHorizon, horizonRefl);

                // Specular highlight: crisp sharp glass spec vs broader PBR metal/concrete spec modulated by wallMaskTex.a
                float3 H = normalize(L + V);
                half ndoth = saturate(dot(N, H));
                half glassSpec = pow(ndoth, 56.0) * isGlassPane;
                half wallSpec  = pow(ndoth, lerp(10.0, 32.0, wallMaskTex.a)) * (1.0 - isGlassPane) * (0.18 + 0.42 * wallMaskTex.r);

                // Textured PBR wall base with AO + recessed window lip darkening
                half wallAO = lerp(1.0h, wallMaskTex.g, 0.85h) * (1.0h - wallWindowLip * 0.35h);
                half3 texturedWall = _MullionColor.rgb * lerp(half3(1.0, 1.0, 1.0), wallAlbTex, _WallTexStrength) * wallAO;
                half3 insetGlass = _GlassTint.rgb * (1.0h - frameLip * 0.65h - topSillShadow * 0.35h);
                half3 surfaceBase = lerp(texturedWall, insetGlass, isGlassPane);

                half3 ambientBounce = lerp(half3(0.14, 0.12, 0.22), half3(0.16, 0.22, 0.36), saturate(N.y * 0.5 + 0.5));
                half3 litHull = surfaceBase * (mainLight.color * (ndotl * 0.78 + 0.28) + ambientBounce * lerp(wallAO, 1.0h, isGlassPane));

                half wallReflFactor = (0.08 + 0.22 * wallMaskTex.a) * wallAO;
                half3 reflection = envRefl * ((0.26 + fresnel * 0.74) * _ReflectStrength * lerp(wallReflFactor, 1.0h - frameLip * 0.6h, isGlassPane));
                half3 specular = mainLight.color * (glassSpec * 0.72 + wallSpec * 0.48);

                // Subtle atmospheric height gradient at street base
                float smogBase = lerp(0.74, 1.0, saturate(wallV / 38.0));
                half3 finalCol = (litHull + reflection + specular) * smogBase + interiorEmission;

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
