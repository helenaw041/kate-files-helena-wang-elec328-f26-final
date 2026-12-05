
Shader "Custom/PerspectiveProjection"
{
    Properties
    {
        _UserViewTexture ("Projection Texture", 2D) = "black" {}
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_UserViewTexture);
            SAMPLER(sampler_UserViewTexture);

            CBUFFER_START(UnityPerMaterial)
                float4x4 _UserViewProjection;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS =
                    TransformObjectToWorld(input.positionOS.xyz);

                output.positionHCS =
                    TransformWorldToHClip(output.positionWS);

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float4 projected = mul(
                    _UserViewProjection,
                    float4(input.positionWS, 1.0)
                );

                // Reject points behind the source camera.
                if (projected.w <= 0.0)
                    return half4(0, 0, 0, 1);

                // Perspective divide.
                float3 ndc = projected.xyz / projected.w;

                // Reject points outside the camera frustum.
                if (any(abs(ndc) > 1.0))
                    return half4(0, 0, 0, 1);

                // Convert normalized coordinates into texture UVs.
                float2 uv = ndc.xy * 0.5 + 0.5;

                return SAMPLE_TEXTURE2D(
                    _UserViewTexture,
                    sampler_UserViewTexture,
                    uv
                );
            }

            ENDHLSL
        }
    }
}
