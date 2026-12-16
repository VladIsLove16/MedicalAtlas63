Shader "MedicalAtlas/URP/ClippedSurface"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Base color", Color) = (0.8, 0.8, 0.8, 1)
        _ClipPlane ("World clipping plane (nx, ny, nz, d)", Vector) = (0, 1, 0, 0)
        _ClipEnabled ("Clip enabled", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry"
               "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ClippedForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _ClipPlane;
                float _ClipEnabled;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                if (_ClipEnabled > 0.5)
                {
                    // Exactly the same world-space half-space equation as
                    // Atlas.Core.AtlasClipPlaneEquation.
                    clip(dot(float4(input.positionWS, 1.0), _ClipPlane));
                }

                // Demonstration lighting only: one directional key light,
                // basic albedo; original materials/PBR shaders are NOT reproduced.
                Light mainLight = GetMainLight();
                half ndotl = saturate(dot(normalize(input.normalWS),
                    normalize(mainLight.direction)));
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap,
                    input.uv) * _BaseColor;
                half3 lighting = 0.30h + mainLight.color.rgb * ndotl * 0.70h;
                return half4(albedo.rgb * lighting, albedo.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
