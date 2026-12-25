Shader "Xianxia/URP/BillboardPixelSpriteLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Sprite Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _TiltDegrees("Backward Tilt Degrees", Range(0.0, 25.0)) = 10.0
        _UpwardNormalBias("Upward Normal Bias", Range(0.0, 1.0)) = 0.72
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.08
        _SpriteUvRect("Sprite UV Rect (xy=off, zw=scale)", Vector) = (0, 0, 1, 1)
        _BankRadians("Flight Bank Radians", Float) = 0.0
        _RimStrength("Silhouette Rim Strength", Range(0.0, 1.0)) = 0.28
        _RimColor("Rim Tint", Color) = (0.90, 0.96, 1.0, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }
        LOD 200
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _TiltDegrees;
            half _UpwardNormalBias;
            half _Smoothness;
            float4 _SpriteUvRect;
            float _BankRadians;
            half _RimStrength;
            half4 _RimColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        void ComputeBillboardVertex(float3 positionOS, out float3 positionWS, out float3 normalWS)
        {
            float3 pivotWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
            float3 scaleWS = float3(
                length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x)),
                length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y)),
                1.0
            );

            float3 camToPivot = pivotWS - _WorldSpaceCameraPos;
            float3 forwardXZ = float3(camToPivot.x, 0.0, camToPivot.z);
            float fwdLen = length(forwardXZ);
            forwardXZ = fwdLen > 1e-4 ? forwardXZ / fwdLen : float3(0.0, 0.0, 1.0);
            float3 rightXZ = normalize(cross(float3(0.0, 1.0, 0.0), forwardXZ));

            float tiltRad = radians(_TiltDegrees);
            float3 upTilted = float3(0.0, cos(tiltRad), 0.0) + forwardXZ * sin(tiltRad);
            float cosB = cos(_BankRadians);
            float sinB = sin(_BankRadians);
            float3 rightRot = rightXZ * cosB + upTilted * sinB;
            float3 upRot = -rightXZ * sinB + upTilted * cosB;

            positionWS = pivotWS
                + rightRot * (positionOS.x * scaleWS.x)
                + upRot * (positionOS.y * scaleWS.y);

            normalWS = normalize(lerp(-forwardXZ, float3(0.0, 1.0, 0.0), _UpwardNormalBias));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half3 vertexSH    : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 posWS;
                float3 nrmWS;
                ComputeBillboardVertex(input.positionOS.xyz, posWS, nrmWS);
                output.positionWS = posWS;
                output.normalWS = nrmWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = _SpriteUvRect.xy + input.uv * _SpriteUvRect.zw;
                output.vertexSH = SampleSHVertex(nrmWS);
                return output;
            }

            void frag(
                Varyings input,
                out half4 outColor : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                clip(tex.a - _Cutoff);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = tex.rgb;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.0;
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = 1.0;
                surfaceData.normalTS = half3(0, 0, 1);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalize(input.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS + _MainLightPosition.xyz * 0.65, false);
                inputData.bakedGI = SampleSHPixel(input.vertexSH, inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(
                    inputData, surfaceData, false, true, false, false, true, false, true);
                half ndv = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                half3 rimLight = lerp(unity_FogColor.rgb, min(_MainLightColor.rgb, half3(1.1, 1.0, 0.95)), 0.65);
                color.rgb += _RimColor.rgb * rimLight * (pow(1.0 - ndv, 2.4) * _RimStrength);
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
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 posWS; float3 nrmWS;
                ComputeBillboardVertex(input.positionOS.xyz, posWS, nrmWS);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = _SpriteUvRect.xy + input.uv * _SpriteUvRect.zw;
                return o;
            }
            half frag(Varyings input) : SV_TARGET
            {
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a;
                clip(a - _Cutoff);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 posWS; float3 nrmWS;
                ComputeBillboardVertex(input.positionOS.xyz, posWS, nrmWS);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = nrmWS;
                o.uv = _SpriteUvRect.xy + input.uv * _SpriteUvRect.zw;
                return o;
            }
            void frag(
                Varyings input,
                out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a;
                clip(a - _Cutoff);
                half smoothnessOut = 0.0;
                #if defined(_WRITE_SMOOTHNESS)
                    smoothnessOut = _Smoothness;
                #endif
                outNormalWS = half4(PackNormalWSToTexture(normalize(input.normalWS)), smoothnessOut);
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
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MVVert
            #pragma fragment MVFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"

            struct Attributes
            {
                float4 positionOS  : POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionOld : TEXCOORD4;
            };

            struct Varyings
            {
                float4 positionCS                 : SV_POSITION;
                float4 positionCSNoJitter         : TEXCOORD0;
                float4 previousPositionCSNoJitter : TEXCOORD1;
                float2 uv                         : TEXCOORD2;
            };

            Varyings MVVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 posWS;
                float3 nrmWS;
                ComputeBillboardVertex(input.positionOS.xyz, posWS, nrmWS);

                float3 currPivotWS = mul(UNITY_MATRIX_M, float4(0.0, 0.0, 0.0, 1.0)).xyz;
                float3 prevPivotWS = mul(UNITY_PREV_MATRIX_M, float4(0.0, 0.0, 0.0, 1.0)).xyz;
                float3 billboardOffsetWS = posWS - currPivotWS;
                float3 prevPosWS = prevPivotWS + billboardOffsetWS;

                o.positionCS = TransformWorldToHClip(posWS);
                o.positionCSNoJitter = mul(_NonJitteredViewProjMatrix, float4(posWS, 1.0));
                o.previousPositionCSNoJitter = mul(_PrevViewProjMatrix, float4(prevPosWS, 1.0));
                o.uv = _SpriteUvRect.xy + input.uv * _SpriteUvRect.zw;
                return o;
            }

            float4 MVFrag(Varyings input) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a;
                clip(a - _Cutoff);
                return float4(CalcNdcMotionVectorFromCsPositions(input.positionCSNoJitter, input.previousPositionCSNoJitter), 0.0, 0.0);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
