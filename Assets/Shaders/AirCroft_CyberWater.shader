Shader "AirCroft/CyberWater"
{
    Properties
    {
        _DeepColor ("Deep Harbor Ocean Color", Color) = (0.012, 0.028, 0.062, 1)
        _ShallowTint ("Bay Teal Undertone", Color) = (0.028, 0.088, 0.145, 1)
        [HDR] _ReflectCyan ("Neon Cyan Water Reflection", Color) = (0.14, 0.92, 1.25, 1)
        [HDR] _ReflectMagenta ("Neon Magenta City Reflection", Color) = (1.10, 0.18, 0.62, 1)
        _WaveScale ("Wave Ripple Scale", Range(0.005, 0.15)) = 0.032
        _WaveSpeed ("Wave Drift Speed", Range(0.05, 3.0)) = 0.65
        _WaveStrength ("Normal Ripple Intensity", Range(0.02, 0.5)) = 0.16
        _FresnelPower ("Water Fresnel Sharpness", Range(1.0, 6.0)) = 3.2

        // Phase 16B: Sky IBL reflections, sun glitter, depth shoreline & wave-crest foam
        _IblStrength ("Sky IBL Reflection Strength", Range(0.0, 2.0)) = 1.15
        _SunGlintStrength ("Sun / Moon Glitter Strength", Range(0.0, 3.0)) = 1.45
        _FoamIntensity ("Shore & Crest Foam Intensity", Range(0.0, 1.5)) = 0.72
        _ShoreDepth ("Shoreline Foam Depth (m)", Range(0.5, 25.0)) = 6.5
        _FoamColor ("Foam Color", Color) = (0.86, 0.94, 0.98, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-200"
        }

        Pass
        {
            Name "CyberWaterForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One Zero
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ShallowTint;
                half4 _ReflectCyan;
                half4 _ReflectMagenta;
                half _WaveScale;
                half _WaveSpeed;
                half _WaveStrength;
                half _FresnelPower;
                half _IblStrength;
                half _SunGlintStrength;
                half _FoamIntensity;
                half _ShoreDepth;
                half4 _FoamColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float  fogFactor   : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1.0, 0.0)), f.x),
                    lerp(Hash21(i + float2(0.0, 1.0)), Hash21(i + float2(1.0, 1.0)), f.x),
                    f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float2 p = IN.positionWS.xz;
                float t = _Time.y * _WaveSpeed;
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float rippleFade = 1.0 - smoothstep(550.0, 2400.0, camDist);
                float microFade  = 1.0 - smoothstep(180.0, 950.0, camDist);

                // Multi-octave directional ocean swells + crossing harbor chop + fine capillary ripples
                float ws = max(0.004, _WaveScale);
                float ph1 = dot(p, float2( 1.00,  0.62)) * ws + t * 1.35;
                float ph2 = dot(p, float2(-0.74,  1.12)) * (ws * 1.18) - t * 1.08;
                float ph3 = dot(p, float2( 1.85, -1.28)) * (ws * 1.45) + t * 2.05;
                float ph4 = dot(p, float2( 0.36,  0.44)) * (ws * 0.55) - t * 0.55;
                float ph5 = dot(p, float2(-2.90, -2.15)) * (ws * 2.40) + t * 3.10;

                float w1 = sin(ph1);
                float w2 = cos(ph2);
                float w3 = sin(ph3) * 0.48;
                float w4 = cos(ph4) * 0.85;
                float w5 = sin(ph5) * 0.24 * microFade;

                float waveAmp = _WaveStrength * (0.32 + 0.68 * rippleFade);
                float nx = (w1 + w3 + w5) * waveAmp;
                float nz = (w2 + w4 - w5 * 0.85) * waveAmp;
                float3 N = normalize(float3(nx, 1.0, nz));

                // Cascaded shadows from skyscrapers & bridges onto Victoria Bay
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 L = normalize(mainLight.direction);
                float3 H = normalize(L + V);
                half mainShadow = mainLight.shadowAttenuation;

                // Scene depth behind water surface -> shallow absorption + shoreline foam
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float surfEyeDepth  = LinearEyeDepth(IN.positionHCS.z, _ZBufferParams);
                float waterDepth    = max(0.0, sceneEyeDepth - surfEyeDepth);
                // Ignore sky/far-plane misses where depth is huge
                float hasSubmergedGeo = step(waterDepth, 120.0);

                float shallowAbsorb = exp(-waterDepth / max(1.0, _ShoreDepth * 2.2)) * hasSubmergedGeo;

                // Animated organic shoreline foam hugging seawalls & piers + subtle wave-crest whitecaps
                float foamNoiseA = ValueNoise(p * 0.16 + float2(t * 0.35, -t * 0.22));
                float foamNoiseB = ValueNoise(p * 0.42 - float2(t * 0.50,  t * 0.38));
                float foamTex = saturate(foamNoiseA * 0.6 + foamNoiseB * 0.4);

                float shoreMask = (1.0 - smoothstep(0.0, max(0.5, _ShoreDepth), waterDepth)) * hasSubmergedGeo;
                float shoreLap = 0.55 + 0.45 * sin(waterDepth * 2.2 - t * 3.0 + foamNoiseA * 4.5);
                float shoreFoam = saturate(shoreMask * smoothstep(0.22, 0.72, foamTex + shoreMask * 0.48) * shoreLap);

                float crestSteep = saturate((abs(w1 + w3) + abs(w2 + w4)) * 0.34 - 0.52);
                float crestFoam = crestSteep * smoothstep(0.45, 0.82, foamTex) * microFade * 0.48;
                float totalFoam = saturate((shoreFoam + crestFoam) * _FoamIntensity);

                // Grazing Fresnel + real baked GGX Sky IBL blended with neon harbor city bounce
                float ndotv = saturate(dot(N, V));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);
                float3 R = reflect(-V, N);
                R.y = max(R.y, 0.02); // Keep grazing wave troughs reflecting horizon rather than black underside

                half3 skyIbl = GlossyEnvironmentReflection(R, IN.positionWS, 0.06h, 1.0h, screenUV) * _IblStrength;

                float azMix = 0.5 + 0.5 * sin(atan2(R.z, R.x) * 2.0 + 0.8 + w4 * 0.6);
                half3 cityBounce = lerp(_ReflectMagenta.rgb, _ReflectCyan.rgb, azMix);
                float bayDist = length(p - float2(0.0, 350.0));
                float harborGlowMask = 1.0 - smoothstep(450.0, 2100.0, bayDist);

                // Multi-lobe sun/moon specular glitter across wavelets (shadowed cleanly by towers/bridges)
                float ndoth = saturate(dot(N, H));
                float tightGlitter = pow(ndoth, 180.0) * 1.85 * (0.55 + 0.45 * foamNoiseB);
                float broadPath    = pow(ndoth, 28.0) * 0.28;
                half3 sunSpec = lerp(mainLight.color, cityBounce, 0.25) * ((tightGlitter + broadPath) * _SunGlintStrength * mainShadow);

                // Combine water body + sky/city reflections + foam
                float bodyMix = saturate(shallowAbsorb * 0.78 + harborGlowMask * 0.35 + (0.5 + 0.5 * w4) * 0.12);
                half3 waterBody = lerp(_DeepColor.rgb, _ShallowTint.rgb, bodyMix);
                waterBody *= lerp(0.55h, 1.0h, mainShadow);

                half3 envRefl = skyIbl * (0.20 + 0.80 * fresnel)
                              + cityBounce * (fresnel * 0.48 + harborGlowMask * 0.12 * (0.6 + 0.4 * w1));

                half3 foamLit = _FoamColor.rgb * (mainLight.color * (0.45 + 0.55 * mainShadow) + SampleSH(float3(0, 1, 0)) * 0.85);
                half3 finalCol = lerp(waterBody + envRefl + sunSpec, foamLit, totalFoam);

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
