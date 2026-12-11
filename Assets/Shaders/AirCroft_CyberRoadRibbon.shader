Shader "AirCroft/CyberRoadRibbon"
{
    Properties
    {
        _AsphaltColor ("Wet Asphalt Color", Color) = (0.048, 0.052, 0.075, 1)
        _CurbColor ("Concrete Sidewalk Curb", Color) = (0.20, 0.22, 0.28, 1)
        [HDR] _CenterGlow ("Center Median Neon", Color) = (0.20, 2.2, 2.8, 1)
        [HDR] _EdgeGlow ("Curb Edge Neon", Color) = (2.4, 0.22, 0.55, 1)
        [HDR] _TrafficHead ("Headlight Traffic Glow", Color) = (2.6, 1.75, 0.45, 1)
        [HDR] _TrafficTail ("Taillight Traffic Glow", Color) = (2.8, 0.22, 0.42, 1)
        _TrafficSpeed ("Traffic Flow Speed", Range(1.0, 40.0)) = 14.0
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _AsphaltColor;
                half4 _CurbColor;
                half4 _CenterGlow;
                half4 _EdgeGlow;
                half4 _TrafficHead;
                half4 _TrafficTail;
                half _TrafficSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0; // uv.x = across road [0..1], uv.y = meters along road
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float u = IN.uv.x; // 0..1 across width
                float distAlong = IN.uv.y; // meters along road
                float t = _Time.y;

                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float detailFade = 1.0 - smoothstep(500.0, 1600.0, camDist);

                float edgeDist = min(u, 1.0 - u); // 0 at outer edge, 0.5 at road center
                float isCurb = 1.0 - smoothstep(0.08, 0.11, edgeDist);

                // Crisp center median divider
                float centerLine = 1.0 - smoothstep(0.015, 0.032, abs(u - 0.5));

                // Dashed lane dividers at u = 0.28 and u = 0.72
                float dash = step(0.45, frac(distAlong * 0.065));
                float laneLines = ((1.0 - smoothstep(0.008, 0.018, abs(u - 0.29)))
                                +  (1.0 - smoothstep(0.008, 0.018, abs(u - 0.71)))) * dash * detailFade;

                // Subtle periodic streetlamp pools along outer curbs every 36m
                float curbStrip = 1.0 - smoothstep(0.008, 0.022, abs(edgeDist - 0.105));
                float lampPool = pow(saturate(cos(distAlong * (3.14159 / 36.0))), 8.0) * curbStrip;

                // Opposing directional night-traffic streaks strictly in right & left lanes
                float laneRight = 1.0 - smoothstep(0.018, 0.045, abs(u - 0.62));
                float laneLeft  = 1.0 - smoothstep(0.018, 0.045, abs(u - 0.38));
                float flowFwd = pow(saturate(sin(distAlong * 0.045 - t * _TrafficSpeed * 0.38) * 0.5 + 0.5), 14.0);
                float flowRev = pow(saturate(sin(distAlong * 0.045 + t * _TrafficSpeed * 0.34 + 1.8) * 0.5 + 0.5), 14.0);

                Light mainLight = GetMainLight();
                half3 baseCol = lerp(_AsphaltColor.rgb, _CurbColor.rgb, isCurb);
                half3 lit = baseCol * (mainLight.color * 0.55 + half3(0.22, 0.20, 0.32));

                half3 markings = half3(0.65, 0.70, 0.80) * (laneLines * 0.55);
                half3 glow = _CenterGlow.rgb * (centerLine * 0.65)
                           + _EdgeGlow.rgb * (lampPool * 0.90)
                           + _TrafficHead.rgb * (laneRight * flowFwd * 0.95)
                           + _TrafficTail.rgb * (laneLeft * flowRev * 0.95);

                half3 finalCol = lit + markings + glow;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
