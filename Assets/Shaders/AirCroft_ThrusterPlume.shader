Shader "AirCroft/ThrusterPlume"
{
    Properties
    {
        [HDR] _CoreColor ("Hot Nozzle Core Color", Color) = (2.8, 2.6, 2.2, 1)
        [HDR] _OuterColor ("Plasma Flame Color", Color) = (2.8, 0.78, 0.14, 1)
        [HDR] _DiamondColor ("Mach Shock Diamond Core", Color) = (3.8, 3.6, 3.4, 1)
        _Intensity ("HDR Emission Multiplier", Range(0.2, 8.0)) = 2.6
        _FlickerSpeed ("Plasma Flicker Speed", Range(2.0, 40.0)) = 24.0
        _DiamondFreq ("Mach Diamond Count", Range(1.0, 12.0)) = 5.0
        _DiamondSharpness ("Mach Diamond Sharpness", Range(1.0, 14.0)) = 6.5
        _DiamondStrength ("Mach Diamond Intensity", Range(0.0, 2.5)) = 0.85
        _TurbulenceAmp ("Exhaust Boundary Turbulence", Range(0.0, 0.25)) = 0.06
        _FresnelSoftness ("Edge Softness Power", Range(0.5, 5.0)) = 1.6
        _FadeDistance ("Max Detail Fade Distance (m)", Range(40.0, 400.0)) = 180.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ThrusterPlumeAdditive"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _OuterColor;
                half4 _DiamondColor;
                half _Intensity;
                half _FlickerSpeed;
                half _DiamondFreq;
                half _DiamondSharpness;
                half _DiamondStrength;
                half _TurbulenceAmp;
                half _FresnelSoftness;
                half _FadeDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0; // uv.y: 0 = nozzle exit, 1 = flame tip
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float2 uv          : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float t = _Time.y;
                float3 pos = IN.positionOS.xyz;

                // Subtle supersonic expansion-pinch modulation along the plume + acoustic flicker toward tip
                float tip = saturate(IN.uv.y);
                float machPinch = sin(tip * _DiamondFreq * 6.283185) * 0.085 * saturate(_DiamondStrength) * (1.0 - tip * 0.55);
                float pulse = sin(t * _FlickerSpeed + tip * 11.0) * _TurbulenceAmp * tip;
                float pulse2 = cos(t * (_FlickerSpeed * 1.43) + IN.uv.x * 12.566) * (_TurbulenceAmp * 0.65) * tip;
                pos.xy *= (1.0 + machPinch + pulse + pulse2);
                pos.z  *= (1.0 + sin(t * (_FlickerSpeed * 1.25)) * (_TurbulenceAmp * 1.15) * tip);

                VertexPositionInputs posInputs = GetVertexPositionInputs(pos);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.normalWS    = normInputs.normalWS;
                OUT.uv          = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float t = _Time.y;
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(abs(dot(N, V)));

                // Soft volumetric edge fade (brightest along center axis, zero hard silhouette edges)
                float edgeSoft = pow(ndotv, _FresnelSoftness);
                float coreAxis = pow(ndotv, 2.2);

                float v = saturate(IN.uv.y);
                float baseFade = smoothstep(0.0, 0.045, v);
                float tipFade = pow(1.0 - v, 1.40);

                // Phase 16C: Standing supersonic Mach Shock Diamonds!
                // Real shock diamonds stay axially locked in the exhaust jet with rapid subtle acoustic shimmer.
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float diamondDistFade = 1.0 - smoothstep(_FadeDistance * 0.55, _FadeDistance, camDist);

                float jitter = sin(t * (_FlickerSpeed * 1.65)) * 0.14;
                float wave = cos(v * _DiamondFreq * 6.283185 - 1.35 + jitter);
                float standingNode = pow(saturate(wave * 0.5 + 0.5), _DiamondSharpness);
                // Diamonds are tightest & brightest along the centerline spine and decay naturally down the tail
                float diamondEnvelope = smoothstep(0.04, 0.14, v) * pow(1.0 - v, 1.05) * coreAxis;
                float shockDiamond = standingNode * diamondEnvelope * _DiamondStrength * diamondDistFade;

                // Fast supersonic shear streaks racing backward along the plume skin
                float shearA = 0.78 + 0.22 * sin(IN.uv.x * 18.849 + v * 16.0 - t * (_FlickerSpeed * 1.45));
                float shearB = 0.86 + 0.14 * cos(IN.uv.x * 31.415 - v * 22.0 - t * (_FlickerSpeed * 2.10));
                float plasmaRipples = shearA * shearB;

                // Hot nozzle core -> outer plasma envelope + blazing standing shock-diamond nodes
                float coreMix = pow(1.0 - v, 2.2) * pow(ndotv, 1.25);
                half3 baseFlame = lerp(_OuterColor.rgb, _CoreColor.rgb, saturate(coreMix * 1.15));
                half3 col = baseFlame * (_Intensity * plasmaRipples)
                          + _DiamondColor.rgb * (shockDiamond * (_Intensity * 0.92));

                half alpha = saturate((edgeSoft * baseFade * tipFade * _OuterColor.a) + shockDiamond * 0.55);
                return half4(col * alpha, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
