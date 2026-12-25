Shader "Xianxia/URP/SharpBilinearCutawayLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.2
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        [HDR] _EmissionColor("Emission Color", Color) = (0,0,0,1)
        _UseSharpBilinear("Use Sharp Bilinear", Float) = 1.0
        _UseDitherCutaway("Use Dither Cutaway", Float) = 0.0
        _BuildingCutMask("Building Circular Cutaway Mask", Float) = 0.0
        _ExteriorDimStrength("Exterior Dim Strength", Range(0.0, 1.0)) = 0.0
        _UseVertexColor("Multiply Vertex Color", Float) = 0.0
        _PixelSpecularSteps("Pixel Specular Steps", Float) = 0.0
        _PixelSpecularStrength("Pixel Specular Strength", Range(0.0, 2.0)) = 0.0
        _PixelSpecularPower("Pixel Specular Power", Range(4.0, 128.0)) = 28.0
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clipping", Float) = 0.0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull Mode", Float) = 2.0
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
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Smoothness;
            half _Metallic;
            half _UseSharpBilinear;
            half _UseDitherCutaway;
            half _BuildingCutMask;
            half _ExteriorDimStrength;
            half _UseVertexColor;
            half _PixelSpecularSteps;
            half _PixelSpecularStrength;
            half _PixelSpecularPower;
            half _Cutoff;
        CBUFFER_END

        // Global uniforms kept outside UnityPerMaterial to preserve SRP Batcher compatibility.
        float4 _CutawayTargetPos;
        float4 _CutawayCamPos;
        float4 _CutawayParams; // x: radius, y: activeWeight, z: blockSizePx, w: softness
        float4 _IndoorCircleParams; // x: activeWorldRadius, y: activeWeight, z: featherMeters, w: rimStrength
        float4 _IndoorCircleNoise;  // x: noiseAmpMeters, y: noiseScale, z: centerOffsetY, w: unused
        float4 _WorldOriginOffset;
        float _IndoorExteriorDim;
        float _WeatherWetness;
        float _WeatherLightningFlash;

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        float2 ComputeSharpBilinearUV(float2 uv, float4 texelSize)
        {
            float2 p = uv * texelSize.zw + 0.5;
            float2 i = floor(p);
            float2 f = p - i;
            float2 fw = clamp(fwidth(p), 1e-5, 1.0);
            f = clamp((f - 0.5) / fw + 0.5, 0.0, 1.0);
            return (i + f - 0.5) * texelSize.xy;
        }

        float Bayer4x4(float2 pixelPos, float blockSize)
        {
            int2 cell = int2(floor(pixelPos / max(blockSize, 1.0))) & 3;
            static const float kMatrix[16] = {
                 0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
                12.0 / 16.0,  4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
                 3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
                15.0 / 16.0,  7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
            };
            return kMatrix[cell.y * 4 + cell.x];
        }

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float SmoothValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1.0, 0.0));
            float c = Hash21(i + float2(0.0, 1.0));
            float d = Hash21(i + float2(1.0, 1.0));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        half ComputeExteriorWetSmoothness(float3 posWS, half3 normalWS, half baseSmooth, out half wetMask, out half puddleMask)
        {
            wetMask = saturate(_WeatherWetness) * _ExteriorDimStrength;
            half upward = smoothstep(0.65, 0.92, normalWS.y);
            half pNoise = SmoothValueNoise(posWS.xz * 0.42) * 0.65 + SmoothValueNoise(posWS.xz * 1.15 + float2(3.7, -2.1)) * 0.35;
            puddleMask = wetMask * upward * smoothstep(0.36, 0.72, pNoise);
            half wetSmooth = lerp(baseSmooth, 0.80, wetMask * 0.78);
            return lerp(wetSmooth, 0.94, puddleMask);
        }

        half ApplyDitherCutaway(float3 positionWS, float2 screenPixelPos)
        {
            half rimFactor = 0.0;

            // 1) Indoor organic noise-warped circular peek-hole on occluding building shells.
            if (_BuildingCutMask > 0.5 && _IndoorCircleParams.y > 0.001 && _IndoorCircleParams.x > 0.01)
            {
                float3 circleTarget = _CutawayTargetPos.xyz + float3(0.0, _IndoorCircleNoise.z, 0.0);
                float3 camToTarget = circleTarget - _CutawayCamPos.xyz;
                float targetDist = max(length(camToTarget), 0.1);
                float3 rayAxis = camToTarget / targetDist;
                float3 camToFrag = positionWS - _CutawayCamPos.xyz;
                float fragDepth = dot(camToFrag, rayAxis);
                if (fragDepth > 0.1)
                {
                    float3 projOnTargetPlane = camToFrag * (targetDist / fragDepth);
                    float perpDist = length(projOnTargetPlane - camToTarget);

                    float nScale = max(_IndoorCircleNoise.y, 0.05);
                    float n1 = SmoothValueNoise(positionWS.xz * nScale + positionWS.y * 0.22);
                    float n2 = SmoothValueNoise(float2(positionWS.x - positionWS.z, positionWS.y * 1.15 + positionWS.x * 0.35) * (nScale * 2.15));
                    float noiseSigned = (n1 * 0.65 + n2 * 0.35) * 2.0 - 1.0;
                    float radius = max(0.0, _IndoorCircleParams.x + noiseSigned * (_IndoorCircleNoise.x * _IndoorCircleParams.y));

                    float feather = max(_IndoorCircleParams.z, 0.02);
                    if (perpDist < radius - feather)
                    {
                        clip(-1.0);
                    }
                    else if (perpDist < radius)
                    {
                        float vis = saturate((perpDist - (radius - feather)) / feather);
                        float threshold = Bayer4x4(screenPixelPos, max(_CutawayParams.z, 2.0));
                        clip(vis - threshold - 0.001);
                        rimFactor = (1.0 - vis) * _IndoorCircleParams.w;
                    }
                    else if (perpDist < radius + 0.18)
                    {
                        rimFactor = (1.0 - saturate((perpDist - radius) / 0.18)) * _IndoorCircleParams.w;
                    }
                }
            }

            // 2) Outdoor foliage/bamboo sightline cone dither cutaway.
            if (_UseDitherCutaway < 0.5 || _CutawayParams.y <= 0.001)
                return rimFactor;

            float3 seg = _CutawayTargetPos.xyz - _CutawayCamPos.xyz;
            float segLenSq = max(dot(seg, seg), 1e-4);
            float t = dot(positionWS - _CutawayCamPos.xyz, seg) / segLenSq;
            if (t <= 0.05 || t >= 0.92)
                return rimFactor;
            float3 closest = _CutawayCamPos.xyz + seg * t;
            float dist = length(positionWS - closest);
            float radius = max(_CutawayParams.x, 0.01);
            float softness = max(_CutawayParams.w, 0.01);
            float fade = saturate((dist - (radius - softness)) / softness);
            float visibility = lerp(1.0, fade, _CutawayParams.y);
            if (visibility < 0.999)
            {
                float threshold = Bayer4x4(screenPixelPos, _CutawayParams.z);
                clip(visibility - threshold - 0.001);
            }
            return rimFactor;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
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
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half3 vertexSH    : TEXCOORD3;
                half4 color       : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs v = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(input.normalOS);
                output.positionCS = v.positionCS;
                output.positionWS = v.positionWS;
                output.normalWS = n.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.vertexSH = SampleSHVertex(n.normalWS);
                output.color = input.color;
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
                UNITY_SETUP_INSTANCE_ID(input);
                half cutRim = ApplyDitherCutaway(input.positionWS, input.positionCS.xy);

                float2 sampleUV = _UseSharpBilinear > 0.5
                    ? ComputeSharpBilinearUV(input.uv, _BaseMap_TexelSize)
                    : input.uv;
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, sampleUV) * _BaseColor;
                tex.rgb *= lerp(half3(1.0, 1.0, 1.0), input.color.rgb, _UseVertexColor);

                #if defined(_ALPHATEST_ON)
                    clip(tex.a - _Cutoff);
                #endif

                half extMask = saturate(_IndoorExteriorDim) * _ExteriorDimStrength;
                half wet, puddleMask;
                half wetSmooth = ComputeExteriorWetSmoothness(input.positionWS, normalize(input.normalWS), _Smoothness, wet, puddleMask);
                tex.rgb *= lerp(1.0, 0.74, wet) * lerp(1.0, 0.84, puddleMask);
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalize(input.normalWS);

                float3 dndu = ddx(inputData.normalWS);
                float3 dndv = ddy(inputData.normalWS);
                half normalVariance = saturate(0.25 * (dot(dndu, dndu) + dot(dndv, dndv)));
                half rough = 1.0 - wetSmooth;
                rough = sqrt(saturate(rough * rough + min(2.0 * normalVariance, 0.18)));

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = tex.rgb;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = 1.0 - rough;
                surfaceData.emission = _EmissionColor.rgb;
                surfaceData.occlusion = 1.0;
                surfaceData.normalTS = half3(0, 0, 1);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                inputData.shadowMask = half4(1, 1, 1, 1);
                inputData.bakedGI = SampleSHPixel(input.vertexSH, inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(
                    inputData, surfaceData, false, true, false, false, true, false, true);
                color.rgb += half3(0.32, 0.40, 0.56) * (_WeatherLightningFlash * _ExteriorDimStrength * tex.rgb * 0.50);
                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));

                if (_PixelSpecularSteps > 0.5 && _PixelSpecularStrength > 0.001)
                {
                    half grain = saturate(dot(tex.rgb, half3(0.3, 0.59, 0.11)) * 1.9);
                    half specPow = max(_PixelSpecularPower, 4.0);
                    half3 pixelSpecAccum = half3(0.0, 0.0, 0.0);

                    Light mainLight = GetMainLight(inputData.shadowCoord, true, false);
                    half3 halfVec = normalize(mainLight.direction + inputData.viewDirectionWS);
                    half ndoth = saturate(dot(inputData.normalWS, halfVec));
                    half specRaw = pow(ndoth, specPow) * grain * mainLight.shadowAttenuation;
                    half specStepped = floor(specRaw * _PixelSpecularSteps + 0.35) / _PixelSpecularSteps;
                    pixelSpecAccum += mainLight.color * specStepped;

                    #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, inputData.positionWS, inputData.shadowMask);
                        half3 addHalf = normalize(addLight.direction + inputData.viewDirectionWS);
                        half addNdoth = saturate(dot(inputData.normalWS, addHalf));
                        half addRaw = pow(addNdoth, specPow * 0.75) * grain
                                    * saturate(addLight.distanceAttenuation * addLight.shadowAttenuation);
                        half addStepped = floor(addRaw * _PixelSpecularSteps + 0.25) / _PixelSpecularSteps;
                        pixelSpecAccum += addLight.color * addStepped * 0.65;
                    LIGHT_LOOP_END
                    #endif

                    color.rgb += pixelSpecAccum * _PixelSpecularStrength * (1.0 - extMask);
                }

                // Soft daylight exterior dimming so sunlit yard & bamboo stay bright and fresh indoors.
                color.rgb *= lerp(1.0, 0.72, extMask);
                color.rgb = lerp(color.rgb, color.rgb * half3(0.42, 0.44, 0.48), saturate(cutRim));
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
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings ShadowVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, lightDir));
                o.positionCS = ApplyShadowClamping(posCS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }
            // ShadowCaster intentionally skips Bayer cutaway clip() so cut walls/foliage keep casting shadows.
            half4 ShadowFrag(Varyings input) : SV_TARGET
            {
                #if defined(_ALPHATEST_ON)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings DepthVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }
            half DepthFrag(Varyings input) : SV_TARGET
            {
                ApplyDitherCutaway(input.positionWS, input.positionCS.xy);
                #if defined(_ALPHATEST_ON)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings DNVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }
            void DNFrag(
                Varyings input,
                out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                ApplyDitherCutaway(input.positionWS, input.positionCS.xy);
                #if defined(_ALPHATEST_ON)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                #endif
                half smoothnessOut = 0.0;
                #if defined(_WRITE_SMOOTHNESS)
                    half wetTmp, puddleTmp;
                    smoothnessOut = ComputeExteriorWetSmoothness(input.positionWS, normalize(input.normalWS), _Smoothness, wetTmp, puddleTmp);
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
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MVVert
            #pragma fragment MVFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            struct Attributes
            {
                float4 positionOS  : POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionOld : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS                 : SV_POSITION;
                float4 positionCSNoJitter         : TEXCOORD0;
                float4 previousPositionCSNoJitter : TEXCOORD1;
                float3 positionWS                 : TEXCOORD2;
                float2 uv                         : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings MVVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                VertexPositionInputs v = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = v.positionCS;
                o.positionWS = v.positionWS;
                o.positionCSNoJitter = mul(_NonJitteredViewProjMatrix, mul(UNITY_MATRIX_M, input.positionOS));
                float4 prevPos = (unity_MotionVectorsParams.x == 1) ? float4(input.positionOld, 1.0) : input.positionOS;
                o.previousPositionCSNoJitter = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, prevPos));
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }
            float4 MVFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyDitherCutaway(input.positionWS, input.positionCS.xy);
                #if defined(_ALPHATEST_ON)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                #endif
                return float4(CalcNdcMotionVectorFromCsPositions(input.positionCSNoJitter, input.previousPositionCSNoJitter), 0.0, 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex UniversalVertexMeta
            #pragma fragment MetaFrag
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"
            half4 MetaFrag(Varyings input) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                MetaInput metaInput = (MetaInput)0;
                metaInput.Albedo = albedo;
                metaInput.Emission = _EmissionColor.rgb;
                return UniversalFragmentMeta(input, metaInput);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
