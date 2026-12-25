Shader "Xianxia/URP/InfiniteBiomeTerrain"
{
    Properties
    {
        _PathMap("Path Albedo", 2D) = "white" {}
        _Smoothness("Base Smoothness", Range(0.0, 1.0)) = 0.08
        _ExteriorDimStrength("Exterior Dim Strength", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry-100"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/_Project/Art/Shaders/MeadowStylizedCommon.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _PathMap_ST;
            half _Smoothness;
            half _ExteriorDimStrength;
        CBUFFER_END

        float _IndoorExteriorDim;

        TEXTURE2D(_PathMap);
        SAMPLER(sampler_PathMap);

        void EvaluateBiomeSurface(
            float3 posWS, half3 normalWS, half4 vcol, float2 uv0,
            out half3 outAlbedo, out half outSmoothness, out float outCloudSun)
        {
            float2 logicalXZ = posWS.xz + _WorldOriginOffset.xz;
            float wMeadow = vcol.r;
            float wBamboo = vcol.g;
            float wPeak = vcol.b;
            float wMarsh = vcol.a;
            float wSnow = saturate(1.0 - (wMeadow + wBamboo + wPeak + wMarsh));
            float wSum = max(wMeadow + wBamboo + wPeak + wMarsh + wSnow, 1e-4);
            wMeadow /= wSum; wBamboo /= wSum; wPeak /= wSum; wMarsh /= wSum; wSnow /= wSum;

            float nMacro = MeadowFbmRotated(logicalXZ * 0.020 + float2(3.2, -1.7));
            float nMid = MeadowFbmRotated(logicalXZ * 0.072 - float2(4.1, 2.8));
            float nFine = MeadowFbmRotated(logicalXZ * 0.19 + float2(1.5, 5.9));

            half3 meadowCol = SampleMeadowGroundAlbedo(logicalXZ, _Time.y, outCloudSun);
            half cloudShade = lerp(0.72, 1.0, outCloudSun);

            // 翠竹雾谷: deeper emerald-teal moss-jade with terraced earth bands
            float terrace = 0.5 + 0.5 * sin(posWS.y * 1.15 + nMacro * 2.2);
            half3 bambooCol = lerp(half3(0.012, 0.082, 0.062), half3(0.036, 0.168, 0.096), saturate(nMid * 0.68 + terrace * 0.32)) * cloudShade;

            // 云巅剑峰: dramatic dark Song-dynasty blue-slate ink stone with summit frost above 58..82m
            float strata = 0.5 + 0.5 * sin(posWS.y * 0.62 + nMacro * 3.8);
            half3 cliffBase = lerp(half3(0.065, 0.095, 0.138), half3(0.165, 0.215, 0.270), saturate(strata * 0.62 + nMid * 0.38));
            half3 shelfMoss = half3(0.042, 0.118, 0.068);
            half3 peakCol = lerp(shelfMoss, cliffBase, smoothstep(0.08, 0.30, 1.0 - normalWS.y));
            float peakFrost = smoothstep(58.0, 82.0, posWS.y + nMacro * 8.0);
            peakCol = lerp(peakCol, half3(0.68, 0.78, 0.88), peakFrost * 0.78) * lerp(0.78, 1.0, outCloudSun);

            // 碧水芦泽: dark wet reed-mud banks & glossy ink-turquoise wetland pools below y < -1.0m
            float poolMask = smoothstep(-0.6, -2.8, posWS.y + (nMid - 0.5) * 1.1);
            half3 bankCol = lerp(half3(0.018, 0.062, 0.056), half3(0.048, 0.118, 0.082), saturate(nMid * 0.65 + nFine * 0.35));
            half3 poolCol = half3(0.016, 0.072, 0.088);
            half3 marshCol = lerp(bankCol, poolCol, poolMask) * cloudShade;

            // 寒玉雪原: luminous crisp frost-jade snow plateaus with cool cyan shadows
            half3 snowCol = lerp(half3(0.54, 0.70, 0.84), half3(0.86, 0.93, 0.98), saturate(nMacro * 0.60 + nFine * 0.40)) * lerp(0.80, 1.0, outCloudSun);

            half3 albedo = meadowCol * wMeadow + bambooCol * wBamboo + peakCol * wPeak + marshCol * wMarsh + snowCol * wSnow;

            // Steep slope rock reveal prevents grass/snow stretching on vertical cliffs
            float slope = smoothstep(0.18, 0.52, 1.0 - normalWS.y);
            albedo = lerp(albedo, cliffBase * cloudShade, slope * (1.0 - wPeak * 0.65));

            // Courtyard collar & stone paths
            float wPath = saturate(uv0.x) * (1.0 - slope * 0.85);
            half3 pathRaw = SAMPLE_TEXTURE2D(_PathMap, sampler_PathMap, logicalXZ * 0.085).rgb;
            half3 pathCol = lerp(pathRaw, half3(0.78, 0.85, 0.92), max(_MeadowSeasonSnow, wSnow) * 0.72) * lerp(0.74, 1.0, outCloudSun);
            albedo = lerp(albedo, pathCol, wPath);

            // Weather wetness & puddles (kept dry on snow)
            half wet = saturate(_WeatherWetness) * (1.0 - saturate(wSnow + _MeadowSeasonSnow));
            half upward = smoothstep(0.68, 0.94, normalWS.y);
            half pNoise = MeadowFbmRotated(logicalXZ * 0.28) * 0.65 + MeadowNoise(logicalXZ * 0.95 + float2(3.7, -2.1)) * 0.35;
            half puddle = wet * upward * saturate(wPath + wMarsh * 0.9 + poolMask * 0.75) * smoothstep(0.34, 0.70, pNoise);
            albedo *= lerp(1.0, 0.76, wet) * lerp(1.0, 0.82, puddle);

            half baseSmooth = lerp(_Smoothness, 0.44, wSnow * (1.0 - slope));
            baseSmooth = lerp(baseSmooth, 0.86, poolMask * wMarsh * upward);
            half wetSmooth = lerp(baseSmooth, lerp(0.46, 0.84, max(wPath, wMarsh * 0.75 + slope * 0.4)), wet);
            outAlbedo = albedo;
            outSmoothness = lerp(wetSmooth, 0.94, max(puddle, poolMask * wMarsh * upward * wet));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_fog
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                float2 uv0        : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4  color      : TEXCOORD2;
                float2 uv0        : TEXCOORD3;
                half3  vertexSH   : TEXCOORD4;
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs v = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = v.positionCS;
                o.positionWS = v.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.color = input.color;
                o.uv0 = input.uv0;
                o.vertexSH = SampleSHVertex(o.normalWS);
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
                half3 nrmWS = normalize(input.normalWS);
                half3 albedo; half smoothness; float cloudSun;
                EvaluateBiomeSurface(input.positionWS, nrmWS, input.color, input.uv0, albedo, smoothness, cloudSun);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = nrmWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                inputData.shadowMask = half4(1, 1, 1, 1);
                inputData.bakedGI = SampleSHPixel(input.vertexSH, nrmWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.0;
                surfaceData.smoothness = smoothness;
                surfaceData.occlusion = 1.0;
                surfaceData.normalTS = half3(0, 0, 1);

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(
                    inputData, surfaceData, false, true, false, false, true, false, true);
                color.rgb += half3(0.42, 0.50, 0.65) * (_WeatherLightningFlash * albedo);
                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));

                half extMask = saturate(_IndoorExteriorDim) * _ExteriorDimStrength;
                color.rgb *= lerp(1.0, 0.72, extMask);
                outColor = half4(color.rgb, 1.0);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings ShadowVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 ShadowFrag(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings DepthVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }
            half DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv0 : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; float2 uv0 : TEXCOORD3; };
            Varyings DNVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs v = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = v.positionCS;
                o.positionWS = v.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.color = input.color;
                o.uv0 = input.uv0;
                return o;
            }
            void DNFrag(Varyings input, out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                half3 nrmWS = normalize(input.normalWS);
                half smooth = 0.0;
                #if defined(_WRITE_SMOOTHNESS)
                    half3 tmpAlb; float tmpSun;
                    EvaluateBiomeSurface(input.positionWS, nrmWS, input.color, input.uv0, tmpAlb, smooth, tmpSun);
                #endif
                outNormalWS = half4(PackNormalWSToTexture(nrmWS), smooth);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
