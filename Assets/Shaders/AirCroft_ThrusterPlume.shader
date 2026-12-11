Shader "AirCroft/ThrusterPlume"
{
    Properties
    {
        [HDR] _CoreColor ("Hot Nozzle Core Color", Color) = (2.8, 2.6, 2.2, 1)
        [HDR] _OuterColor ("Plasma Flame Color", Color) = (2.8, 0.78, 0.14, 1)
        _Intensity ("HDR Emission Multiplier", Range(0.2, 8.0)) = 2.6
        _FlickerSpeed ("Plasma Flicker Speed", Range(2.0, 40.0)) = 22.0
        _DiamondFreq ("Mach Diamond Ring Count", Range(1.0, 12.0)) = 4.5
        _FresnelSoftness ("Edge Softness Power", Range(0.5, 5.0)) = 1.6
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
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _OuterColor;
                half _Intensity;
                half _FlickerSpeed;
                half _DiamondFreq;
                half _FresnelSoftness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0; // uv.y: 0 = nozzle exit, 1 = flame tip
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float t = _Time.y;
                float3 pos = IN.positionOS.xyz;

                // Subtle high-frequency jet exhaust vibration growing toward the flame tip
                float tip = saturate(IN.uv.y);
                float pulse = sin(t * _FlickerSpeed + IN.uv.y * 10.0) * 0.06 * tip;
                float pulse2 = cos(t * (_FlickerSpeed * 1.43) + IN.uv.x * 12.56) * 0.04 * tip;
                pos.xy *= (1.0 + pulse + pulse2);
                pos.z *= (1.0 + sin(t * (_FlickerSpeed * 1.25)) * 0.08 * tip);

                VertexPositionInputs posInputs = GetVertexPositionInputs(pos);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(abs(dot(N, V)));

                // Soft volumetric edge fade (brightest along center spine, fades cleanly to 0 at grazing edges)
                float edgeSoft = pow(ndotv, _FresnelSoftness);

                // Axial profile: crisp hot start at nozzle (v=0) fading smoothly to translucent plasma tail (v=1)
                float v = saturate(IN.uv.y);
                float baseFade = smoothstep(0.0, 0.06, v);
                float tipFade = pow(1.0 - v, 1.45);

                // Standing Mach shock diamonds pulsing rapidly down the jet exhaust
                float diamonds = 0.65 + 0.35 * sin(v * _DiamondFreq * 6.2831 - t * (_FlickerSpeed * 0.9));
                float plasmaRipples = 0.80 + 0.20 * sin(IN.uv.x * 18.84 + v * 14.0 - t * (_FlickerSpeed * 1.3));

                // Hot white/bright core near nozzle -> outer plasma color toward tip
                float coreMix = pow(1.0 - v, 2.4) * pow(ndotv, 1.2);
                half3 col = lerp(_OuterColor.rgb, _CoreColor.rgb, saturate(coreMix * 1.15));
                col *= _Intensity * diamonds * plasmaRipples;

                half alpha = saturate(edgeSoft * baseFade * tipFade * _OuterColor.a);
                return half4(col * alpha, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
