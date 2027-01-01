Shader "AirCroft/CyberLandDeck"
{
    Properties
    {
        _ConcreteColor ("Urban Island Concrete", Color) = (0.14, 0.15, 0.175, 1)
        _SeawallColor ("Coastal Seawall Stone", Color) = (0.095, 0.105, 0.125, 1)
        _TileColor ("Weathered Concrete Variation", Color) = (0.19, 0.20, 0.23, 1)
        [HDR] _DistrictTint ("Subtle Waterfront Edge Light", Color) = (0.18, 0.85, 1.05, 1)
        _SlabSize ("Expansion Joint Spacing (m)", Range(8.0, 80.0)) = 24.0

        // Realistic dual-scale PBR concrete, organic rain puddles & marine seawall weathering
        _DeckBaseMap ("Deck Concrete PBR Albedo", 2D) = "white" {}
        [Normal] _DeckBumpMap ("Deck Concrete PBR Normal", 2D) = "bump" {}
        _DeckMaskMap ("Deck Concrete Mask (R=Met, G=AO, B=Wear, A=Smooth)", 2D) = "white" {}
        _PuddleMaskMap ("Organic Puddle Basin Mask (B Channel)", 2D) = "gray" {}
        _DeckTileScale ("Concrete PBR Scale (cycles / m)", Range(0.02, 0.35)) = 0.09
        _DeckBumpScale ("Concrete Normal Strength", Range(0.0, 2.5)) = 1.35
        _DeckGlowIntensity ("Waterfront Coping Light Strength", Range(0.0, 2.0)) = 0.35
        _Wetness ("Rain Puddle Coverage", Range(0.0, 1.0)) = 0.46
        _IblReflection ("Wet Puddle Sky IBL Strength", Range(0.0, 2.0)) = 1.15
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
            Name "CyberLandDeckForward"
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

            TEXTURE2D(_DeckBaseMap);   SAMPLER(sampler_DeckBaseMap);
            TEXTURE2D(_DeckBumpMap);   SAMPLER(sampler_DeckBumpMap);
            TEXTURE2D(_DeckMaskMap);   SAMPLER(sampler_DeckMaskMap);
            TEXTURE2D(_PuddleMaskMap); SAMPLER(sampler_PuddleMaskMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _ConcreteColor;
                half4 _SeawallColor;
                half4 _TileColor;
                half4 _DistrictTint;
                half _SlabSize;
                float _DeckTileScale;
                half _DeckBumpScale;
                half _DeckGlowIntensity;
                half _Wetness;
                half _IblReflection;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  fogFactor   : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.normalWS    = normInputs.normalWS;
                OUT.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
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
                float3 H = normalize(L + V);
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

                float camDist = length(_WorldSpaceCameraPos - posWS);
                float detailFade = 1.0 - smoothstep(380.0, 1400.0, camDist);
                float closeFade  = 1.0 - smoothstep(110.0, 460.0, camDist);
                float isTop = smoothstep(0.50, 0.85, geomN.y);

                // =========================================================================
                // 1. Dual-Scale Anti-Tiling PBR Concrete Sampling (Zero Repetition!)
                // =========================================================================
                float2 wallCoord = float2(posWS.x + posWS.z, posWS.y);
                float2 baseCoord = lerp(wallCoord, posWS.xz, isTop);
                float scaleFine  = max(0.015, _DeckTileScale);

                // Rotated macro second octave breaks up visible tiling across huge plazas & islands
                float2 uvFine  = baseCoord * scaleFine;
                float2 uvMacro = float2(
                    baseCoord.x * 0.866 - baseCoord.y * 0.500,
                    baseCoord.x * 0.500 + baseCoord.y * 0.866) * (scaleFine * 0.24) + float2(0.37, 0.61);

                half3 albFine  = SAMPLE_TEXTURE2D(_DeckBaseMap, sampler_DeckBaseMap, uvFine).rgb;
                half3 albMacro = SAMPLE_TEXTURE2D(_DeckBaseMap, sampler_DeckBaseMap, uvMacro).rgb;
                half4 mskFine  = SAMPLE_TEXTURE2D(_DeckMaskMap, sampler_DeckMaskMap, uvFine);
                half4 mskMacro = SAMPLE_TEXTURE2D(_DeckMaskMap, sampler_DeckMaskMap, uvMacro);

                half3 nrmFine  = UnpackNormalScale(SAMPLE_TEXTURE2D(_DeckBumpMap, sampler_DeckBumpMap, uvFine), _DeckBumpScale * lerp(0.30, 1.0, detailFade));
                half3 nrmMacro = UnpackNormalScale(SAMPLE_TEXTURE2D(_DeckBumpMap, sampler_DeckBumpMap, uvMacro), _DeckBumpScale * 0.35 * detailFade);
                half3 deckNrmTS = normalize(half3(nrmFine.xy + nrmMacro.xy * 0.45h, nrmFine.z));

                // Smooth organic puddle basin height (3 offset scales from seamless basin map -> natural rain pooling)
                float pA = SAMPLE_TEXTURE2D(_PuddleMaskMap, sampler_PuddleMaskMap, posWS.xz * 0.017).b;
                float pB = SAMPLE_TEXTURE2D(_PuddleMaskMap, sampler_PuddleMaskMap, posWS.xz * 0.049 + float2(0.41, 0.23)).b;
                float pC = SAMPLE_TEXTURE2D(_PuddleMaskMap, sampler_PuddleMaskMap, posWS.xz * 0.135 + float2(0.17, 0.79)).b;
                float puddleField = pA * 0.52 + pB * 0.34 + pC * 0.14;

                // =========================================================================
                // 2. Subtle Architectural Poured-Concrete Expansion Joints & Weathering
                // =========================================================================
                float jointSpacing = max(8.0, _SlabSize);
                float2 expUV = abs(frac(posWS.xz / jointSpacing) - 0.5) * 2.0;
                float expSeam = smoothstep(0.986, 0.996, max(expUV.x, expUV.y)) * closeFade * isTop;

                // Subtle tonal concrete pouring variation (broad organic clouds, zero checkerboard or stamps!)
                half macroWeather = saturate(albMacro.r * 0.65h + pA * 0.35h);
                half3 pouredConcrete = lerp(_ConcreteColor.rgb, _TileColor.rgb, macroWeather * 0.65h);
                pouredConcrete *= lerp(half3(1.0, 1.0, 1.0), albFine * lerp(0.86h, 1.12h, albMacro.r), 0.90h);
                // Subtle grime darkening along weathered crevices & hairline expansion joints
                pouredConcrete *= (1.0h - expSeam * 0.38h);

                // =========================================================================
                // 3. Realistic Marine Seawall Concrete (Vertical Faces Only)
                // =========================================================================
                float formJointX = 1.0 - smoothstep(0.0, 0.035, abs(frac((posWS.x + posWS.z) / 5.5) - 0.5));
                float formJointY = 1.0 - smoothstep(0.0, 0.045, abs(frac(posWS.y / 2.8) - 0.5));
                float formworkSeam = saturate(max(formJointX, formJointY * 0.65)) * (1.0 - isTop) * detailFade;

                float copingShadow = (1.0 - isTop) * smoothstep(4.2, 5.2, posWS.y) * (1.0 - smoothstep(5.4, 5.9, posWS.y));
                float wallEdgeGlow = (1.0 - isTop) * smoothstep(5.05, 5.35, posWS.y) * (1.0 - smoothstep(5.45, 5.75, posWS.y));
                float waterWetBand = (1.0 - smoothstep(-1.5, 3.4, posWS.y)) * (1.0 - isTop);
                float algaeTintBand = (1.0 - smoothstep(-1.0, 1.6, posWS.y)) * (1.0 - isTop);

                half3 wallCol = _SeawallColor.rgb * lerp(half3(1.0, 1.0, 1.0), albFine * lerp(0.88h, 1.08h, albMacro.r), 0.88h);
                wallCol *= (1.0h - formworkSeam * 0.32h) * (1.0h - copingShadow * 0.25h);
                // Realistic darkened wet marine concrete + subtle deep green-slate tidal dampness at waterline
                wallCol = lerp(wallCol, wallCol * half3(0.42, 0.46, 0.44), algaeTintBand * 0.55h);
                wallCol *= lerp(1.0h, 0.46h, waterWetBand);

                // =========================================================================
                // 4. Physically Accurate 3-Zone Rain Puddles (Dry -> Damp Halo -> Mirror Water)
                // =========================================================================
                float pThresh = lerp(0.92, 0.34, _Wetness);
                float standingPuddle = smoothstep(pThresh - 0.045, pThresh + 0.055, puddleField + expSeam * 0.08) * isTop;
                float dampHalo       = smoothstep(pThresh - 0.16,  pThresh + 0.015, puddleField) * isTop;

                // Subtle wind micro-ripple on standing rain puddles so reflections feel alive
                float rippleTime = _Time.y * 1.4;
                float2 puddleRipple = float2(
                    sin(posWS.x * 2.7 + posWS.z * 1.9 + rippleTime),
                    cos(posWS.x * 2.1 - posWS.z * 2.9 - rippleTime * 0.85)) * (0.008 * closeFade * standingPuddle);

                // World-space normal (safe against NaN on underside faces)
                float3 rawT = lerp(cross(geomN, float3(0.0, 1.0, 0.0)), float3(1.0, 0.0, 0.0), isTop);
                float3 T = dot(rawT, rawT) > 1e-4 ? normalize(rawT) : float3(1.0, 0.0, 0.0);
                float3 B = normalize(cross(geomN, T));
                float3 concreteN = normalize(T * deckNrmTS.x + B * deckNrmTS.y + geomN * deckNrmTS.z);
                float3 puddleN   = normalize(geomN + T * puddleRipple.x + B * puddleRipple.y);
                float3 N = normalize(lerp(concreteN, puddleN, standingPuddle));

                float wetMask = saturate(standingPuddle + waterWetBand * 0.85);

                // Porous concrete darkens smoothly in damp halo and strongly under standing water
                half3 topCol = pouredConcrete * lerp(1.0h, 0.68h, dampHalo * 0.65h) * lerp(1.0h, 0.44h, standingPuddle);
                half3 baseCol = lerp(wallCol, topCol, isTop);

                half concreteAO = lerp(1.0h, mskFine.g * lerp(0.85h, 1.05h, mskMacro.g), 0.78h);
                half microAO = concreteAO * ssaoIndirect * (1.0h - expSeam * 0.35h);

                float ndotl = saturate(dot(N, L));
                float ndotv = saturate(dot(N, V));
                float fresnel = pow(1.0 - ndotv, 3.8);

                half3 directLit  = baseCol * (mainLight.color * (ndotl * mainShadow * ssaoDirect * 0.88h));
                half3 ambientLit = baseCol * (SampleSH(N) * microAO + half3(0.035, 0.038, 0.055) * microAO);

                // Baked Volumetric-Cloud Sky IBL: matte on dry concrete, crisp mirror reflection inside rain puddles
                float3 R = reflect(-V, N);
                R.y = max(R.y, 0.02);
                half dryRough = saturate(1.0h - mskFine.a * 0.42h);
                half roughness = lerp(lerp(dryRough, 0.30h, dampHalo), 0.035h, wetMask);
                half3 ibl = GlossyEnvironmentReflection(R, posWS, roughness, microAO, screenUV);
                half reflWeight = lerp(lerp(0.04h, 0.26h, dampHalo), 0.94h, wetMask) * (0.20 + 0.80 * fresnel);
                half3 envRefl = ibl * (_IblReflection * reflWeight);

                // Sun/moon specular (broad stone sheen on dry concrete, razor glint on standing puddles)
                half specPow = lerp(lerp(14.0h, 44.0h, dampHalo), 180.0h, wetMask);
                half3 spec = mainLight.color * (pow(saturate(dot(N, H)), specPow) * lerp(0.07h, 1.05h, wetMask) * mainShadow);

                // Restrained architectural waterfront coping edge light on vertical seawalls only (zero floor Tron lines!)
                half3 wallRailEmissive = _DistrictTint.rgb * (wallEdgeGlow * _DeckGlowIntensity);

                half3 finalCol = directLit + ambientLit + envRefl + spec + wallRailEmissive;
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
                    half3 packedNormalWS = PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5));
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
