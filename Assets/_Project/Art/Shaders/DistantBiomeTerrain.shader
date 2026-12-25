Shader "Xianxia/URP/DistantBiomeTerrain"
{
    Properties
    {
        _Smoothness("Base Smoothness", Range(0.0, 1.0)) = 0.08
        _ExteriorDimStrength("Exterior Dim Strength", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry-90"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }
        LOD 300

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/_Project/Art/Shaders/MeadowStylizedCommon.hlsl"

        struct DistantTileSpec
        {
            float2 relAnchorMinXZ;
            float tileSize;
            uint ringAndStitch;
        };

        StructuredBuffer<DistantTileSpec> _VisibleTiles;
        TEXTURE2D_ARRAY(_ClipHeightNormalTex);
        SAMPLER(sampler_ClipHeightNormalTex);
        TEXTURE2D_ARRAY(_ClipBiomeTex);
        SAMPLER(sampler_ClipBiomeTex);
        TEXTURE2D(_NearChunkMaskTex);
        SAMPLER(sampler_NearChunkMaskTex);

        float3 _AnchorRenderPos;
        float4 _NearSolidBoxLog; // x=minX, y=minZ, z=maxX, w=maxZ
        float4 _NearChunkMaskParams; // xy = originChunkXZ, z = texRes (32), w = chunkSize (64)
        float4 _ClipAmbientSky;
        float4 _ClipAmbientEq;
        float4 _ClipAmbientGnd;
        float _IndoorExteriorDim;

        half3 EvalTrilightAmbient(half3 nrmWS)
        {
            half3 upIrr = _ClipAmbientSky.rgb * half(0.62) + _ClipAmbientEq.rgb * half(0.38);
            half3 eqIrr = _ClipAmbientEq.rgb * half(0.50) + (_ClipAmbientSky.rgb + _ClipAmbientGnd.rgb) * half(0.25);
            half3 dnIrr = _ClipAmbientGnd.rgb * half(0.62) + _ClipAmbientEq.rgb * half(0.38);
            half y = nrmWS.y;
            return y >= 0.0 ? lerp(eqIrr, upIrr, saturate(y)) : lerp(eqIrr, dnIrr, saturate(-y));
        }

        CBUFFER_START(UnityPerMaterial)
            half _Smoothness;
            half _ExteriorDimStrength;
        CBUFFER_END

        float2 RelToClipUV(float2 relXZ, uint slice)
        {
            float halfE = 1024.0 * (float)(1u << slice);
            return (relXZ / (2.0 * halfE) + 0.5) * (255.0 / 256.0) + (0.5 / 256.0);
        }

        float SampleClipHeight(float2 relXZ, uint slice)
        {
            float2 uv = saturate(RelToClipUV(relXZ, slice));
            return SAMPLE_TEXTURE2D_ARRAY_LOD(_ClipHeightNormalTex, sampler_ClipHeightNormalTex, uv, slice, 0).x;
        }

        float EvalTileVertex(float3 positionOS, float2 gridUV, uint instanceID, out float3 outPosWS, out float2 outClipUV, out uint outRing)
        {
            DistantTileSpec tile = _VisibleTiles[instanceID];
            uint ring = tile.ringAndStitch & 3u;
            uint stitch = (tile.ringAndStitch >> 2u) & 15u;
            outRing = ring;

            int ix = (int)round(gridUV.x);
            int iz = (int)round(gridUV.y);
            float2 relXZ = tile.relAnchorMinXZ + positionOS.xz * tile.tileSize;
            float stepM = tile.tileSize / 16.0;
            float h;

            if (ring < 3u)
            {
                bool sPosZ = (stitch & 1u) != 0u && iz == 16;
                bool sNegZ = (stitch & 2u) != 0u && iz == 0;
                bool sPosX = (stitch & 4u) != 0u && ix == 16;
                bool sNegX = (stitch & 8u) != 0u && ix == 0;
                if (sPosZ || sNegZ)
                {
                    uint nextR = ring + 1u;
                    h = ((ix & 1) != 0)
                        ? 0.5 * (SampleClipHeight(relXZ + float2(-stepM, 0.0), nextR) + SampleClipHeight(relXZ + float2(stepM, 0.0), nextR))
                        : SampleClipHeight(relXZ, nextR);
                }
                else if (sPosX || sNegX)
                {
                    uint nextR = ring + 1u;
                    h = ((iz & 1) != 0)
                        ? 0.5 * (SampleClipHeight(relXZ + float2(0.0, -stepM), nextR) + SampleClipHeight(relXZ + float2(0.0, stepM), nextR))
                        : SampleClipHeight(relXZ, nextR);
                }
                else
                {
                    h = SampleClipHeight(relXZ, ring);
                }
            }
            else
            {
                h = SampleClipHeight(relXZ, ring);
            }

            float3 posWSTmp = float3(_AnchorRenderPos.x + relXZ.x, h, _AnchorRenderPos.z + relXZ.y);
            if (_NearSolidBoxLog.z > _NearSolidBoxLog.x)
            {
                float2 logXZ = posWSTmp.xz + _WorldOriginOffset.xz;
                float insideDist = min(min(logXZ.x - _NearSolidBoxLog.x, _NearSolidBoxLog.z - logXZ.x),
                                       min(logXZ.y - _NearSolidBoxLog.y, _NearSolidBoxLog.w - logXZ.y));
                float tuck = smoothstep(-2.0, 16.0, insideDist);
                h -= tuck * 2.8;
            }

            outClipUV = RelToClipUV(relXZ, ring);
            outPosWS = float3(_AnchorRenderPos.x + relXZ.x, h, _AnchorRenderPos.z + relXZ.y);
            return h;
        }

        bool IsNearLoadedChunk(int2 cc)
        {
            int2 idx = cc - int2((int)round(_NearChunkMaskParams.x), (int)round(_NearChunkMaskParams.y));
            int res = (int)_NearChunkMaskParams.z;
            if (idx.x < 0 || idx.y < 0 || idx.x >= res || idx.y >= res) return false;
            return _NearChunkMaskTex.Load(int3(idx, 0)).r > 0.5;
        }

        void ClipNearCoveredPixel(float3 posWS)
        {
            float chunkSize = max(_NearChunkMaskParams.w, 1.0);
            float2 logXZ = posWS.xz + _WorldOriginOffset.xz;
            float2 fChunk = logXZ / chunkSize;
            int2 cc = int2(floor(fChunk));
            if (!IsNearLoadedChunk(cc)) return;

            float2 localF = frac(fChunk);
            const float lip = 0.20; // ~12.8m overlap apron tucked smoothly under near chunks
            bool keepLip =
                (localF.x < lip && !IsNearLoadedChunk(cc + int2(-1, 0))) ||
                (localF.x > 1.0 - lip && !IsNearLoadedChunk(cc + int2(1, 0))) ||
                (localF.y < lip && !IsNearLoadedChunk(cc + int2(0, -1))) ||
                (localF.y > 1.0 - lip && !IsNearLoadedChunk(cc + int2(0, 1)));
            if (!keepLip)
                discard;
        }

        void EvaluateDistantBiomeSurface(
            float3 posWS, float2 clipUV, uint ring,
            out half3 outNormalWS, out half3 outAlbedo, out half outSmoothness)
        {
            float4 hn = SAMPLE_TEXTURE2D_ARRAY(_ClipHeightNormalTex, sampler_ClipHeightNormalTex, saturate(clipUV), ring);
            float nx = hn.y, nz = hn.z;
            float ny = sqrt(saturate(1.0 - nx * nx - nz * nz));
            outNormalWS = normalize(half3(nx, ny, nz));

            float4 bw = SAMPLE_TEXTURE2D_ARRAY(_ClipBiomeTex, sampler_ClipBiomeTex, saturate(clipUV), ring);
            float wMeadow = bw.x, wBamboo = bw.y, wPeak = bw.z, wMarsh = bw.w;
            float wSnow = saturate(1.0 - (wMeadow + wBamboo + wPeak + wMarsh));
            float wSum = max(wMeadow + wBamboo + wPeak + wMarsh + wSnow, 1e-4);
            wMeadow /= wSum; wBamboo /= wSum; wPeak /= wSum; wMarsh /= wSum; wSnow /= wSum;

            float2 logicalXZ = posWS.xz + _WorldOriginOffset.xz;
            float nMacro = MeadowFbmRotated(logicalXZ * 0.020 + float2(3.2, -1.7));
            float nMid = MeadowFbmRotated(logicalXZ * 0.072 - float2(4.1, 2.8));
            float nFine = MeadowFbmRotated(logicalXZ * 0.19 + float2(1.5, 5.9));

            float outCloudSun;
            half3 meadowCol = SampleMeadowGroundAlbedo(logicalXZ, _Time.y, outCloudSun);
            half cloudShade = lerp(0.72, 1.0, outCloudSun);

            float terrace = 0.5 + 0.5 * sin(posWS.y * 1.15 + nMacro * 2.2);
            half3 bambooCol = lerp(half3(0.012, 0.082, 0.062), half3(0.036, 0.168, 0.096), saturate(nMid * 0.68 + terrace * 0.32)) * cloudShade;

            float strata = 0.5 + 0.5 * sin(posWS.y * 0.62 + nMacro * 3.8);
            half3 cliffBase = lerp(half3(0.065, 0.095, 0.138), half3(0.165, 0.215, 0.270), saturate(strata * 0.62 + nMid * 0.38));
            half3 shelfMoss = half3(0.042, 0.118, 0.068);
            half3 peakCol = lerp(shelfMoss, cliffBase, smoothstep(0.08, 0.30, 1.0 - outNormalWS.y));
            float peakFrost = smoothstep(58.0, 82.0, posWS.y + nMacro * 8.0);
            peakCol = lerp(peakCol, half3(0.68, 0.78, 0.88), peakFrost * 0.78) * lerp(0.78, 1.0, outCloudSun);

            float poolMask = smoothstep(-0.6, -2.8, posWS.y + (nMid - 0.5) * 1.1);
            half3 bankCol = lerp(half3(0.018, 0.062, 0.056), half3(0.048, 0.118, 0.082), saturate(nMid * 0.65 + nFine * 0.35));
            half3 marshCol = lerp(bankCol, half3(0.016, 0.072, 0.088), poolMask) * cloudShade;

            half3 snowCol = lerp(half3(0.54, 0.70, 0.84), half3(0.86, 0.93, 0.98), saturate(nMacro * 0.60 + nFine * 0.40)) * lerp(0.80, 1.0, outCloudSun);
            half3 albedo = meadowCol * wMeadow + bambooCol * wBamboo + peakCol * wPeak + marshCol * wMarsh + snowCol * wSnow;

            float slope = smoothstep(0.18, 0.52, 1.0 - outNormalWS.y);
            albedo = lerp(albedo, cliffBase * cloudShade, slope * (1.0 - wPeak * 0.65));

            half wet = saturate(_WeatherWetness) * (1.0 - saturate(wSnow + _MeadowSeasonSnow));
            albedo *= lerp(1.0, 0.78, wet);
            half baseSmooth = lerp(_Smoothness, 0.44, wSnow * (1.0 - slope));
            baseSmooth = lerp(baseSmooth, 0.86, poolMask * wMarsh * smoothstep(0.68, 0.94, outNormalWS.y));
            outAlbedo = albedo;
            outSmoothness = lerp(baseSmooth, 0.72, wet * saturate(wMarsh + slope * 0.4));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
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
                float2 uv0        : TEXCOORD0;
                uint   instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 clipUV     : TEXCOORD1;
                nointerpolation uint ring : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 posWS; float2 clipUV; uint ring;
                EvalTileVertex(input.positionOS.xyz, input.uv0, input.instanceID, posWS, clipUV, ring);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.clipUV = clipUV;
                o.ring = ring;
                return o;
            }

            void frag(Varyings input, out half4 outColor : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                ClipNearCoveredPixel(input.positionWS);
                half3 nrmWS, albedo; half smoothness;
                EvaluateDistantBiomeSurface(input.positionWS, input.clipUV, input.ring, nrmWS, albedo, smoothness);

                half3 sunDir = normalize(_MainLightPosition.xyz);
                half3 sunCol = _MainLightColor.rgb;
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half nDotL = saturate(dot(nrmWS, sunDir));
                half3 diffuse = albedo * half(0.96);

                half perceptualRoughness = max(half(1.0) - smoothness, half(0.045));
                half roughness = max(perceptualRoughness * perceptualRoughness, half(0.002));
                half roughness2 = roughness * roughness;
                half3 halfVec = SafeNormalize(sunDir + viewDir);
                half nDotH = saturate(dot(nrmWS, halfVec));
                half lDotH = saturate(dot(sunDir, halfVec));
                half d = nDotH * nDotH * (roughness2 - half(1.0)) + half(1.00001);
                half specTerm = roughness2 / (max(half(0.1), lDotH * lDotH) * (roughness + half(0.5)) * (d * d) * half(4.0));
                half3 directLit = (diffuse + half3(0.04, 0.04, 0.04) * min(specTerm, half(4.0))) * (sunCol * nDotL);

                half3 bakedGI = EvalTrilightAmbient(nrmWS);
                half3 indirectLit = diffuse * bakedGI + half3(0.04, 0.04, 0.04) * bakedGI * (smoothness * half(0.5));
                half3 litColor = directLit + indirectLit + half3(0.42, 0.50, 0.65) * (_WeatherLightningFlash * albedo);
                half3 fogged = BlendDistanceFog(litColor, input.positionCS);

                float dist = length(input.positionWS - _WorldSpaceCameraPos);
                float valleyMist = smoothstep(650.0, 4500.0, dist) * (1.0 - smoothstep(10.0, 58.0, input.positionWS.y));
                fogged = lerp(fogged, unity_FogColor.rgb, valleyMist * 0.32);
                float horizonFade = smoothstep(6000.0, 8000.0, dist);
                fogged = lerp(fogged, unity_FogColor.rgb, horizonFade);

                half extMask = saturate(_IndoorExteriorDim) * _ExteriorDimStrength;
                outColor = half4(ClampExposed(GetPreExposureMultiplier() * fogged * lerp(1.0, 0.72, extMask)), 1.0);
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
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct Attributes { float4 positionOS : POSITION; float2 uv0 : TEXCOORD0; uint instanceID : SV_InstanceID; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            Varyings DepthVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 posWS; float2 clipUV; uint ring;
                EvalTileVertex(input.positionOS.xyz, input.uv0, input.instanceID, posWS, clipUV, ring);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                return o;
            }
            half DepthFrag(Varyings input) : SV_Target
            {
                ClipNearCoveredPixel(input.positionWS);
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
            #pragma target 4.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv0 : TEXCOORD0; uint instanceID : SV_InstanceID; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 clipUV : TEXCOORD1; nointerpolation uint ring : TEXCOORD2; };
            Varyings DNVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 posWS; float2 clipUV; uint ring;
                EvalTileVertex(input.positionOS.xyz, input.uv0, input.instanceID, posWS, clipUV, ring);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.clipUV = clipUV;
                o.ring = ring;
                return o;
            }
            void DNFrag(Varyings input, out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                ClipNearCoveredPixel(input.positionWS);
                half3 nrmWS, tmpAlb; half smooth;
                EvaluateDistantBiomeSurface(input.positionWS, input.clipUV, input.ring, nrmWS, tmpAlb, smooth);
                #if !defined(_WRITE_SMOOTHNESS)
                    smooth = 0.0;
                #endif
                outNormalWS = half4(PackNormalWSToTexture(nrmWS), smooth);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
