Shader "Xianxia/URP/SpiritWaterLit"
{
    Properties
    {
        _DeepColor("Deep Jade Color", Color) = (0.14, 0.34, 0.36, 1)
        _ShallowColor("Shallow Jade Color", Color) = (0.34, 0.62, 0.60, 1)
        _FoamColor("Edge Foam Color", Color) = (0.90, 0.96, 0.96, 1)
        _Smoothness("Smoothness", Range(0.5, 0.99)) = 0.94
        _WaveScale("Wave Scale", Float) = 1.65
        _WaveSpeed("Wave Speed", Float) = 0.85
        _WaveStrength("Wave Normal Strength", Range(0.0, 0.25)) = 0.055
        _EdgeFoamWidth("Edge Foam Width", Range(0.02, 0.25)) = 0.08
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _DeepColor;
            half4 _ShallowColor;
            half4 _FoamColor;
            half _Smoothness;
            half _WaveScale;
            half _WaveSpeed;
            half _WaveStrength;
            half _EdgeFoamWidth;
        CBUFFER_END

        float _WeatherRainIntensity;
        float4 _WeatherWindVecXZ;

        float WaterHash21(float2 p)
        {
            p = frac(p * float2(127.1, 311.7));
            p += dot(p, p + 43.21);
            return frac(p.x * p.y);
        }

        float2 RainRippleLayer(float2 xz, float t, float scale)
        {
            float2 g = xz * scale;
            float2 id = floor(g);
            float2 f = frac(g) - 0.5;
            float rnd = WaterHash21(id);
            float phase = frac(t * 1.65 + rnd);
            float2 offset = (float2(WaterHash21(id + 3.1), WaterHash21(id + 7.7)) - 0.5) * 0.45;
            float2 d = f - offset;
            float dist = length(d) + 1e-4;
            float env = (1.0 - phase) * smoothstep(0.48, 0.05, dist) * smoothstep(0.0, 0.06, phase);
            float wave = sin((dist - phase * 0.48) * 38.0) * env;
            return (d / dist) * wave;
        }

        half3 ComputeWaterNormalWS(float3 posWS)
        {
            float windBoost = 1.0 + _WeatherWindVecXZ.z * 0.12;
            float t = _Time.y * _WaveSpeed * lerp(1.0, 1.85, saturate(_WeatherWindVecXZ.z * 0.1));
            float2 p = posWS.xz * _WaveScale;
            float2 d1 = float2(0.84, 0.54);
            float2 d2 = float2(-0.42, 0.91);
            float2 d3 = float2(0.31, -0.95);
            float c1 = cos(dot(p, d1) * 2.1 + t * 1.15);
            float c2 = cos(dot(p, d2) * 3.3 - t * 1.45);
            float c3 = cos(dot(p, d3) * 4.7 + t * 1.85);
            float2 grad = (d1 * c1 * 0.50 + d2 * c2 * 0.32 + d3 * c3 * 0.18) * _WaveStrength * windBoost;
            if (_WeatherRainIntensity > 0.01)
            {
                float2 rip = RainRippleLayer(posWS.xz, _Time.y, 1.45) + RainRippleLayer(posWS.xz + float2(1.7, 2.3), _Time.y + 0.37, 2.15) * 0.72;
                grad += rip * (0.28 * saturate(_WeatherRainIntensity));
            }
            return normalize(half3(-grad.x, 1.0, -grad.y));
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 vertexSH    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                VertexPositionInputs v = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = v.positionCS;
                o.positionWS = v.positionWS;
                o.uv = input.uv;
                o.vertexSH = SampleSHVertex(half3(0.0, 1.0, 0.0));
                return o;
            }

            void frag(
                Varyings input,
                out half4 outColor : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half3 normalWS = ComputeWaterNormalWS(input.positionWS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.0);

                float edgeDist = min(min(input.uv.x, 1.0 - input.uv.x), min(input.uv.y, 1.0 - input.uv.y));
                float waveEdge = edgeDist + 0.014 * sin(dot(input.positionWS.xz, float2(3.1, 2.7)) + _Time.y * 1.4);
                half shallowMask = 1.0 - smoothstep(0.0, _EdgeFoamWidth * 2.4, waveEdge);
                half foamMask = 1.0 - smoothstep(0.0, _EdgeFoamWidth * 0.55, waveEdge);

                half3 albedo = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(shallowMask * 0.75 + fresnel * 0.45));
                albedo = lerp(albedo, _FoamColor.rgb, foamMask * 0.55);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.06;
                surfaceData.smoothness = lerp(_Smoothness, 0.35, foamMask * 0.7);
                surfaceData.occlusion = 1.0;
                surfaceData.normalTS = half3(0, 0, 1);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                inputData.shadowMask = half4(1, 1, 1, 1);
                inputData.bakedGI = SampleSHPixel(input.vertexSH, normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(
                    inputData, surfaceData, false, true, false, false, true, false, true);
                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));
                outColor = half4(color.rgb, 1.0);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings DepthVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS.xyz));
                return o;
            }
            half DepthFrag(Varyings input) : SV_TARGET { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings DNVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }
            void DNFrag(Varyings input, out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                half smoothnessOut = 0.0;
                #if defined(_WRITE_SMOOTHNESS)
                    smoothnessOut = _Smoothness;
                #endif
                outNormalWS = half4(PackNormalWSToTexture(ComputeWaterNormalWS(input.positionWS)), smoothnessOut);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MVVert
            #pragma fragment MVFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 positionOld : TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float4 curCS : TEXCOORD0; float4 prevCS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings MVVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionCS = GetVertexPositionInputs(input.positionOS.xyz).positionCS;
                o.curCS = mul(_NonJitteredViewProjMatrix, mul(UNITY_MATRIX_M, input.positionOS));
                float4 prevPos = (unity_MotionVectorsParams.x == 1) ? float4(input.positionOld, 1.0) : input.positionOS;
                o.prevCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, prevPos));
                return o;
            }
            float4 MVFrag(Varyings input) : SV_Target
            {
                return float4(CalcNdcMotionVectorFromCsPositions(input.curCS, input.prevCS), 0.0, 0.0);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
