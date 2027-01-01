Shader "AirCroft/CyberRoadRibbon"
{
    Properties
    {
        _AsphaltColor ("Wet Asphalt Color", Color) = (0.048, 0.052, 0.075, 1)
        _CurbColor ("Concrete Sidewalk Curb", Color) = (0.20, 0.22, 0.28, 1)
        [HDR] _CenterGlow ("Center Median Neon", Color) = (0.20, 2.2, 2.8, 1)
        [HDR] _EdgeGlow ("Curb Edge Neon", Color) = (2.4, 0.22, 0.55, 1)
        [HDR] _TrafficHead ("Headlight Traffic Glow", Color) = (3.4, 2.4, 0.9, 1)
        [HDR] _TrafficTail ("Taillight Traffic Glow", Color) = (3.6, 0.24, 0.36, 1)
        _TrafficSpeed ("Traffic Flow Speed", Range(1.0, 40.0)) = 14.0

        // Phase 16B.2: Real 1024x1024 PBR Asphalt textures + organic tire-rut wet puddles + Sky IBL
        _AsphaltBaseMap ("Asphalt PBR Albedo", 2D) = "white" {}
        [Normal] _AsphaltBumpMap ("Asphalt PBR Normal", 2D) = "bump" {}
        _AsphaltMaskMap ("Asphalt Mask (R=Wear, G=AO, B=PuddleBasin, A=Smooth)", 2D) = "white" {}
        _AsphaltTileScale ("Asphalt Tile Scale (cycles / m)", Range(0.02, 0.5)) = 0.14
        _AsphaltBumpScale ("Asphalt Micro-Normal Strength", Range(0.0, 2.5)) = 1.45
        _Wetness ("Wet Asphalt Puddle Coverage", Range(0.0, 1.0)) = 0.58
        _IblReflection ("Wet Puddle Sky IBL Strength", Range(0.0, 2.0)) = 1.25
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry+1"
        }

        Pass
        {
            Name "CyberRoadRibbonForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off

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

            TEXTURE2D(_AsphaltBaseMap); SAMPLER(sampler_AsphaltBaseMap);
            TEXTURE2D(_AsphaltBumpMap); SAMPLER(sampler_AsphaltBumpMap);
            TEXTURE2D(_AsphaltMaskMap); SAMPLER(sampler_AsphaltMaskMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _AsphaltColor;
                half4 _CurbColor;
                half4 _CenterGlow;
                half4 _EdgeGlow;
                half4 _TrafficHead;
                half4 _TrafficTail;
                half _TrafficSpeed;
                float _AsphaltTileScale;
                half _AsphaltBumpScale;
                half _Wetness;
                half _IblReflection;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0; // uv.x = across road [0..1], uv.y = meters along road
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float2 uv          : TEXCOORD1;
                float  fogFactor   : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            // Crisp twin-headlight / twin-taillight vehicle pairs cruising along a lane
            void EvalLaneTraffic(float u, float distAlong, float laneCenter, float speed, float dirSign, float seedOffset,
                                 out float lampDots, out float wetStreak)
            {
                float flowCoord = distAlong * 0.038 + _Time.y * (speed * 0.038 * dirSign) + seedOffset;
                float slotIdx = floor(flowCoord);
                float slotFrac = frac(flowCoord);
                float slotRnd = Hash11(slotIdx * 17.3 + seedOffset * 31.7);

                // ~42% of slots carry a car at a varied offset inside the slot
                float hasCar = step(0.58, slotRnd);
                float carPos = 0.25 + 0.50 * frac(slotRnd * 9.7);
                float dz = slotFrac - carPos;

                // Twin narrow headlight / taillight dots spaced realistically across car width
                float duL = abs(u - (laneCenter - 0.017));
                float duR = abs(u - (laneCenter + 0.017));
                float dotL = exp(-(duL * duL * 18000.0 + dz * dz * 2600.0));
                float dotR = exp(-(duR * duR * 18000.0 + dz * dz * 2600.0));
                lampDots = saturate(dotL + dotR) * hasCar;

                // Soft wet-pavement reflection streak trailing subtly in front/behind the car
                float duCenter = abs(u - laneCenter);
                float streakLong = exp(-dz * dz * 85.0);
                float streakWide = exp(-duCenter * duCenter * 1100.0);
                wetStreak = streakLong * streakWide * hasCar;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.uv          = IN.uv;
                OUT.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float u = IN.uv.x;         // 0..1 across width (~14m standard road)
                float distAlong = IN.uv.y; // meters along road

                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float detailFade = 1.0 - smoothstep(420.0, 1450.0, camDist);

                // =========================================================================
                // 1. Sample 1024x1024 PBR Asphalt textures in true meters (crisp close-up + smooth mips)
                // =========================================================================
                float2 roadMeters = float2(u * 14.0, distAlong);
                float2 asphaltUV = roadMeters * max(0.02, _AsphaltTileScale);
                float2 macroUV   = roadMeters * 0.028;

                half3 aspAlb   = SAMPLE_TEXTURE2D(_AsphaltBaseMap, sampler_AsphaltBaseMap, asphaltUV).rgb;
                half4 aspMask  = SAMPLE_TEXTURE2D(_AsphaltMaskMap, sampler_AsphaltMaskMap, asphaltUV);
                half4 aspMacro = SAMPLE_TEXTURE2D(_AsphaltMaskMap, sampler_AsphaltMaskMap, macroUV);
                half3 aspNrmTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_AsphaltBumpMap, sampler_AsphaltBumpMap, asphaltUV), _AsphaltBumpScale * lerp(0.30, 1.0, detailFade));

                // =========================================================================
                // 2. Architectural Sidewalks, Beveled Curbs, Gutter AO & Storm Drains
                // =========================================================================
                float edgeDist = min(u, 1.0 - u); // 0 at outer edge, 0.5 at median
                float isCurb = 1.0 - smoothstep(0.088, 0.102, edgeDist);
                float curbBevel = (1.0 - smoothstep(0.0, 0.012, abs(edgeDist - 0.095))) * detailFade;
                float gutterAO = (1.0 - smoothstep(0.095, 0.135, edgeDist)) * (1.0 - isCurb);

                // Segmented concrete sidewalk slab joints every 2.8m
                float sidewalkJoint = (1.0 - smoothstep(0.0, 0.04, min(frac(distAlong / 2.8), 1.0 - frac(distAlong / 2.8)))) * isCurb * detailFade;

                // Slotted metal storm-drain grates along road gutters every 18m
                float drainCycle = abs(frac(distAlong / 18.0) - 0.5);
                float inDrainLen = 1.0 - smoothstep(0.016, 0.022, drainCycle);
                float inDrainWid = (1.0 - smoothstep(0.0, 0.016, abs(edgeDist - 0.116)));
                float drainBars  = step(0.42, frac(distAlong * 4.5));
                float isDrain    = inDrainLen * inDrainWid * detailFade;

                // =========================================================================
                // 3. Sleek Double-Rail Inset Cyber Median + Weathered Painted Road Markings
                // =========================================================================
                float medianDist = abs(u - 0.5);
                float medianHousing = 1.0 - smoothstep(0.016, 0.024, medianDist); // Dark gunmetal channel
                float medianFiber   = 1.0 - smoothstep(0.0028, 0.0068, medianDist); // Razor-thin glowing fiber core!

                // Solid painted white shoulder lines + crisp dashed lane dividers
                float shoulderLine = (1.0 - smoothstep(0.004, 0.009, abs(edgeDist - 0.138))) * detailFade;
                float dashCycle = step(0.48, frac(distAlong * 0.075));
                float laneDashes = ((1.0 - smoothstep(0.004, 0.009, abs(u - 0.295)))
                                 +  (1.0 - smoothstep(0.004, 0.009, abs(u - 0.705)))) * dashCycle * detailFade;
                // Modulate paint with asphalt grit so paint looks bonded to tarmac, not pasted on top
                float paintMask = saturate(shoulderLine * 0.85 + laneDashes) * saturate(0.55 + aspAlb.r * 0.55);

                // Subtle architectural curb-lip streetlamp pools every 32m
                float curbStrip = 1.0 - smoothstep(0.002, 0.007, abs(edgeDist - 0.094));
                float lampWave  = pow(saturate(cos(distAlong * (3.14159 / 32.0))), 10.0);
                float curbLamp  = lampWave * curbStrip;

                // =========================================================================
                // 4. Organic Tire-Track Wet Puddles (ZERO blocky procedural grid artifacts!)
                // =========================================================================
                // Tire ruts run naturally around u = 0.21, 0.37, 0.63, 0.79
                float rutProfile = exp(-pow(abs(u - 0.22) * 14.0, 2.0))
                                 + exp(-pow(abs(u - 0.38) * 14.0, 2.0))
                                 + exp(-pow(abs(u - 0.62) * 14.0, 2.0))
                                 + exp(-pow(abs(u - 0.78) * 14.0, 2.0));
                float basinHeight = aspMask.b * 0.55 + aspMacro.b * 0.45 + saturate(rutProfile) * 0.20 + gutterAO * 0.26;
                float puddleCutoff = lerp(1.05, 0.34, _Wetness);
                float puddleMask = smoothstep(puddleCutoff - 0.06, puddleCutoff + 0.08, basinHeight) * (1.0 - isCurb * 0.88) * (1.0 - medianHousing);
                float dampEdgeHalo = smoothstep(puddleCutoff - 0.16, puddleCutoff + 0.02, basinHeight) * (1.0 - isCurb * 0.80);

                // Flatten normal inside standing water puddles -> crisp mirror reflection; keep aggregate normal on damp/dry tarmac
                float3 roadNormal = normalize(float3(aspNrmTS.x, 1.0, aspNrmTS.y));
                float3 N = normalize(lerp(roadNormal, float3(0.0, 1.0, 0.0), puddleMask));

                // =========================================================================
                // 5. Crisp Twin-Dot Car Headlights & Taillights
                // =========================================================================
                float headDots, headStreak, tailDots, tailStreak;
                EvalLaneTraffic(u, distAlong, 0.62, _TrafficSpeed, -1.0, 1.3, headDots, headStreak);
                EvalLaneTraffic(u, distAlong, 0.38, _TrafficSpeed * 0.92, 1.0, 7.9, tailDots, tailStreak);

                // =========================================================================
                // 6. Lighting, Shadows, SSAO & Wet-Pavement Sky IBL Reflections
                // =========================================================================
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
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

                // Combine textured asphalt, tire wear darkening, concrete sidewalk, curb bevel, drains & painted markings
                half3 tarmacBase = _AsphaltColor.rgb * lerp(half3(1.0, 1.0, 1.0), aspAlb, 0.92h);
                tarmacBase *= lerp(1.0h, 0.84h, saturate(rutProfile) * 0.5h); // subtle worn tire tracks
                tarmacBase = lerp(tarmacBase, half3(0.76, 0.80, 0.86), paintMask * 0.78h);
                tarmacBase = lerp(tarmacBase, half3(0.05, 0.055, 0.07), medianHousing * 0.92h);
                tarmacBase = lerp(tarmacBase, half3(0.03, 0.035, 0.045) + half3(0.18, 0.20, 0.24) * drainBars, isDrain);

                half3 sidewalkBase = _CurbColor.rgb * lerp(0.85h, 1.08h, aspAlb.r) * (1.0h - sidewalkJoint * 0.42h);
                half3 surfaceAlb = lerp(tarmacBase, sidewalkBase, isCurb);
                surfaceAlb *= (1.0h - gutterAO * 0.34h) + curbBevel * 0.14h;

                // Physically accurate wet darkening (damp halo darkens moderately, standing puddle darkens strongly)
                surfaceAlb *= lerp(1.0h, 0.70h, dampEdgeHalo * 0.65h);
                surfaceAlb *= lerp(1.0h, 0.44h, puddleMask);

                half microAO = lerp(1.0h, aspMask.g, 0.75h) * ssaoIndirect;
                float ndotl = saturate(dot(N, L));
                float ndotv = saturate(dot(N, V));
                float fresnel = pow(1.0 - ndotv, 3.8);

                half3 directLit  = surfaceAlb * (mainLight.color * (ndotl * mainShadow * ssaoDirect * 0.88h));
                half3 ambientLit = surfaceAlb * (SampleSH(N) * microAO + half3(0.04, 0.04, 0.07) * microAO);

                // Mirror-sharp baked Sky IBL inside wet puddles + satin damp road sheen
                float3 R = reflect(-V, N);
                R.y = max(R.y, 0.02);
                half baseRough = saturate(1.0h - aspMask.a * 0.65h);
                half roughness = lerp(lerp(baseRough, 0.28h, dampEdgeHalo), 0.04h, puddleMask);
                half3 ibl = GlossyEnvironmentReflection(R, IN.positionWS, roughness, microAO, screenUV);
                half iblWeight = lerp(lerp(0.08h, 0.32h, dampEdgeHalo), 0.96h, puddleMask) * (0.24 + 0.76 * fresnel);
                half3 wetSkyRefl = ibl * (_IblReflection * iblWeight);

                // Sun/moon specular sparkle on asphalt aggregate & crisp mirror glare on wet puddles
                half specPow = lerp(lerp(18.0h, 48.0h, dampEdgeHalo), 180.0h, puddleMask);
                half3 sunSpec = mainLight.color * (pow(saturate(dot(N, H)), specPow) * lerp(0.14h, 1.15h, puddleMask) * mainShadow);

                // Wet-pavement neon reflections from thin median fiber, streetlamps & passing cars
                float medianRefl = exp(-medianDist * 18.0);
                float curbRefl   = exp(-max(0.0, edgeDist - 0.095) * 14.0) * (0.25 + 0.75 * lampWave);
                half wetGlowMask = lerp(dampEdgeHalo * 0.14h, 0.42h, puddleMask) * (0.35 + 0.65 * fresnel);
                half3 wetNeonRefl = (_CenterGlow.rgb * medianRefl * 0.65h
                                  +  _EdgeGlow.rgb * curbRefl * 0.75h
                                  +  _TrafficHead.rgb * headStreak * 0.85h
                                  +  _TrafficTail.rgb * tailStreak * 0.85h) * wetGlowMask;

                // Crisp HDR emissives (hot white-core fiber median + curb lamps + crisp twin-dot car lights)
                half3 medianCore = lerp(_CenterGlow.rgb, half3(1.0, 0.98, 1.0) * max(_CenterGlow.r, max(_CenterGlow.g, _CenterGlow.b)), 0.45h);
                half3 emissive = medianCore * (medianFiber * 1.15h)
                               + _EdgeGlow.rgb * (curbLamp * 1.05h)
                               + _TrafficHead.rgb * (headDots * 1.35h)
                               + _TrafficTail.rgb * (tailDots * 1.35h);

                half3 finalCol = directLit + ambientLit + wetSkyRefl + sunSpec + wetNeonRefl + emissive;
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
            Cull Off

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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormalsVert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 DepthNormalsFrag(Varyings IN) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 normalWS = float3(0.0, 1.0, 0.0);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    half3 packedNormalWS = PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5));
                    return half4(packedNormalWS, 0.0);
                #else
                    return half4(normalWS, 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
