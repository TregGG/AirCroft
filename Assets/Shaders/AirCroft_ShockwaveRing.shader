Shader "AirCroft/ShockwaveRing"
{
    Properties
    {
        [HDR] _BaseColor ("Energy Tint & Alpha", Color) = (0.28, 2.8, 3.4, 1)
        [HDR] _CoreColor ("Hot Rim Core Color", Color) = (2.6, 3.2, 3.6, 1)
        _FresnelPower ("Fresnel Rim Sharpness", Range(0.5, 8.0)) = 2.6
        _RingMode ("Mode (0=Fresnel Dome, 1=Flat Blast Ring)", Range(0.0, 1.0)) = 0.0
        _NoiseSpeed ("Energy Crackle Speed", Range(0.5, 25.0)) = 10.0
        _NoiseScale ("Energy Crackle Scale", Range(1.0, 20.0)) = 7.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+5"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ShockwaveAdditive"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _CoreColor;
                half _FresnelPower;
                half _RingMode;
                half _NoiseSpeed;
                half _NoiseScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float2 uv : TEXCOORD3;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float alphaFade = saturate(_BaseColor.a);

                if (_RingMode > 0.5)
                {
                    // Flat radial shockwave / warp-portal ring on a Quad (uv in 0..1 -> centered radius r in 0..1)
                    float2 centered = (IN.uv - 0.5) * 2.0;
                    float r = length(centered);
                    float angle = atan2(centered.y, centered.x);

                    // Sharp bright leading shock rim around r = 0.84 with trailing glow inward
                    float outerEdge = 1.0 - smoothstep(0.84, 0.98, r);
                    float innerEdge = smoothstep(0.48, 0.84, r);
                    float ringMask = outerEdge * innerEdge;
                    float hotRim = smoothstep(0.74, 0.85, r) * (1.0 - smoothstep(0.85, 0.95, r));

                    // Cyber radial energy streaks around the ring
                    float arcWave = 0.72 + 0.28 * sin(angle * 10.0 + t * _NoiseSpeed) * cos(angle * 6.0 - t * (_NoiseSpeed * 0.7));

                    half3 col = lerp(_BaseColor.rgb, _CoreColor.rgb, hotRim * 0.85) * (1.45 * arcWave);
                    half a = saturate((ringMask * 0.85 + hotRim * 0.65) * alphaFade);
                    return half4(col * a, a);
                }

                // Mode 0: Translucent Fresnel Energy Dome / EMP Shell (never an opaque solid ball!)
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Animated cyberpunk scanline/electric crackle across the dome shell
                float w1 = 0.5 + 0.5 * sin(IN.positionOS.y * _NoiseScale * 6.0 - t * _NoiseSpeed);
                float w2 = 0.5 + 0.5 * sin((IN.positionOS.x + IN.positionOS.z) * _NoiseScale * 5.0 + t * (_NoiseSpeed * 1.35));
                float crackle = lerp(0.58, 1.25, smoothstep(0.35, 0.95, w1 * 0.6 + w2 * 0.4));

                half3 col = lerp(_BaseColor.rgb, _CoreColor.rgb, fresnel * 0.75) * crackle;
                half a = saturate((0.06 + fresnel * 0.92) * alphaFade);
                return half4(col * a, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
