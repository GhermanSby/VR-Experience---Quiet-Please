Shader "VRArchitect/ProceduralConcentricRings_MultiAlpha"
{
    Properties
    {
        [HDR] _Color ("Base Color (with Emission)", Color) = (0, 1, 0, 1)
        _EmissionIntensity ("Emission Intensity", Range(0, 5)) = 1.0
        
        [Header(Ring 1)]
        _Radius1 ("Radius 1", Range(0, 0.5)) = 0.2
        _Width1 ("Width 1", Range(0, 0.1)) = 0.02
        _Alpha1 ("Alpha 1", Range(0, 1)) = 1.0
        
        [Header(Ring 2)]
        _Radius2 ("Radius 2", Range(0, 0.5)) = 0.35
        _Width2 ("Width 2", Range(0, 0.1)) = 0.02
        _Alpha2 ("Alpha 2", Range(0, 1)) = 1.0
        
        [Header(Ring 3)]
        _Radius3 ("Radius 3", Range(0, 0.5)) = 0.45
        _Width3 ("Width 3", Range(0, 0.1)) = 0.02
        _Alpha3 ("Alpha 3", Range(0, 1)) = 1.0

        _Smoothing ("Edge Smoothing", Range(0.001, 0.02)) = 0.005
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        LOD 100
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ForwardLit"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float2 uv           : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float2 uv           : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _EmissionIntensity;
                float _Radius1, _Width1, _Alpha1;
                float _Radius2, _Width2, _Alpha2;
                float _Radius3, _Width3, _Alpha3;
                float _Smoothing;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float DrawRing(float dist, float radius, float width, float smoothing)
            {
                float halfWidth = width * 0.5;
                float innerEdge = radius - halfWidth;
                float outerEdge = radius + halfWidth;

                float inside = smoothstep(innerEdge - smoothing, innerEdge, dist);
                float outside = smoothstep(outerEdge, outerEdge + smoothing, dist);
                
                return inside * (1.0 - outside);
            }

            float4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 centeredUV = input.uv - 0.5;
                float dist = length(centeredUV);

                // Calculate rings and apply individual transparencies directly
                float ring1 = DrawRing(dist, _Radius1, _Width1, _Smoothing) * _Alpha1;
                float ring2 = DrawRing(dist, _Radius2, _Width2, _Smoothing) * _Alpha2;
                float ring3 = DrawRing(dist, _Radius3, _Width3, _Smoothing) * _Alpha3;

                // Combine alpha channels safely
                float finalAlpha = saturate(ring1 + ring2 + ring3);

                // Compute final color factoring in the global material tint color's alpha
                float3 finalColor = _Color.rgb * _EmissionIntensity;
                float totalAlpha = finalAlpha * _Color.a;

                return float4(finalColor, totalAlpha);
            }
            ENDHLSL
        }
    }
}