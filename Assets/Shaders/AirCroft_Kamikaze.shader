Shader "AirCroft/Kamikaze"
{
    Properties
    {
        _BaseColor ("Charred Hull Color", Color) = (0.09, 0.03, 0.02, 1)
        [HDR] _StripeColor ("Primary Orange Stripe", Color) = (4.2, 1.25, 0.08, 1)
        [HDR] _HotCoreColor ("Hot Amber-Yellow Core", Color) = (5.0, 2.8, 0.25, 1)
        [HDR] _RimColor ("Thermal Edge Glow", Color) = (3.6, 0.62, 0.06, 1)
        _StripeCount ("Stripe Density (Nose-to-Tail)", Range(0.2, 5.0)) = 0.85
        _StripeSpeed ("Stripe Flow Speed", Range(0.5, 18.0)) = 4.6
        _StripeWidth ("Stripe Sharpness Width", Range(0.05, 0.55)) = 0.24
        _ChevronSweep ("Wing Chevron Angle", Range(-1.5, 1.5)) = 0.32
        _FresnelPower ("Thermal Rim Power", Range(0.5, 8.0)) = 2.4
        _PulseSpeed ("Overload Pulse Speed", Range(1.0, 20.0)) = 9.0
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
            Name "KamikazeForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _StripeColor;
                half4 _HotCoreColor;
                half4 _RimColor;
                half _StripeCount;
                half _StripeSpeed;
                half _StripeWidth;
                half _ChevronSweep;
                half _FresnelPower;
                half _PulseSpeed;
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
                float3 positionOS : TEXCOORD2;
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
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 L = normalize(float3(0.4, 0.85, 0.35));

                // Simple metallic hull shading so the dark charred silhouette stays crisp
                float ndotl = saturate(dot(N, L)) * 0.65 + 0.35;
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Orange energy stripes racing from nose (+Z) -> tail (-Z) along the aircraft's local frame,
                // swept back into aerodynamic V-chevrons matching the delta wings
                float travelCoord = (IN.positionOS.z + abs(IN.positionOS.x) * _ChevronSweep) * _StripeCount + t * _StripeSpeed;
                float phase = frac(travelCoord);

                // Sharp crisp leading edge + glowing trailing tail on each racing orange band
                float stripeBand = smoothstep(0.0, 0.06, phase) * (1.0 - smoothstep(0.06, 0.06 + _StripeWidth, phase));
                float hotCenter = smoothstep(0.01, 0.055, phase) * (1.0 - smoothstep(0.055, 0.055 + _StripeWidth * 0.42, phase));

                // Secondary fine thermal chase line between main orange stripes
                float subPhase = frac(travelCoord + 0.5);
                float subStripe = smoothstep(0.0, 0.03, subPhase) * (1.0 - smoothstep(0.03, 0.09, subPhase)) * 0.45;

                // High-energy unstable overload pulse
                float pulse = 0.85 + 0.15 * sin(t * _PulseSpeed);

                half3 hull = _BaseColor.rgb * ndotl;
                half3 stripes = _StripeColor.rgb * (stripeBand + subStripe) + _HotCoreColor.rgb * (hotCenter * 0.9);
                half3 rim = _RimColor.rgb * (fresnel * 1.15 * pulse);

                half3 finalCol = hull + (stripes * pulse) + rim;
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
