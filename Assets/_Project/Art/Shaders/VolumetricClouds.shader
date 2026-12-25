Shader "Hidden/Xianxia/URP/VolumetricClouds"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Assets/_Project/Art/Shaders/MeadowStylizedCommon.hlsl"

        TEXTURE2D_X(_CloudInputTex);
        SAMPLER(sampler_CloudInputTex);
        float4 _CloudTexelSize;
        float4x4 _CloudInvVP;
        float4 _CloudAltitudeParams;  // x = minY, y = maxY, z = curvature, w = maxDist
        float4 _CloudLookParams;      // x = densityScale, y = detailScale, z = silverLining, w = rainDarkness
        float4 _CloudLightningParams; // xyz = lightningDirWS, w = lightningFlash

        struct CloudVaryings
        {
            float4 positionCS : SV_POSITION;
            float2 texcoord   : TEXCOORD0;
        };

        CloudVaryings VertCloud(uint vertexID : SV_VertexID)
        {
            CloudVaryings o;
            o.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
            o.texcoord = GetFullScreenTriangleTexCoord(vertexID);
            return o;
        }

        float CloudIGN(float2 p)
        {
            return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
        }

        float CloudHG(float cosTheta, float g)
        {
            float g2 = g * g;
            return (1.0 - g2) / (12.5663706 * pow(max(1.0 + g2 - 2.0 * g * cosTheta, 0.001), 1.5));
        }

        float Eval3DCloudDetail(float3 posWS, float detailScale)
        {
            float2 scroll = _WeatherActive > 0.5 ? _WeatherCloudScrollXZ.xy : float2(0.0, 0.0);
            float2 logXZ = posWS.xz + _WorldOriginOffset.xz;
            float3 p = float3(logXZ.x - scroll.x * 1.15, posWS.y * 1.4, logXZ.y - scroll.y * 1.15) * detailScale;
            float n1 = MeadowNoise(p.xz + p.y * 0.43);
            float n2 = MeadowNoise(p.xz * 2.31 - p.y * 0.77 + float2(4.2, -2.7));
            float n3 = MeadowNoise(p.xz * 4.73 + p.y * 1.15 + float2(-8.1, 3.6));
            return n1 * 0.52 + n2 * 0.30 + n3 * 0.18;
        }

        float SampleCloudDensity(float3 posWS, out float height01)
        {
            float2 camRel = posWS.xz - _WorldSpaceCameraPos.xz;
            float curvedY = posWS.y + dot(camRel, camRel) * _CloudAltitudeParams.z;
            height01 = saturate((curvedY - _CloudAltitudeParams.x) / max(_CloudAltitudeParams.y - _CloudAltitudeParams.x, 1.0));
            if (height01 <= 0.001 || height01 >= 0.999) return 0.0;

            float skyScale = max(_MeadowCloudParams.z, 0.004) * 0.55;
            float macro = SampleUnifiedCloudCoverage(posWS.xz + _WorldOriginOffset.xz, skyScale);
            float hShape = smoothstep(0.0, 0.22, height01) * smoothstep(1.0, 0.42, height01);
            float baseShape = macro * hShape;
            if (baseShape <= 0.01) return 0.0;

            float detail = Eval3DCloudDetail(posWS, _CloudLookParams.y * 1.25);
            float eroded = saturate(baseShape - (1.0 - detail) * lerp(0.58, 0.32, saturate(_WeatherCloudScrollXZ.z)));
            return smoothstep(0.04, 0.58, eroded) * _CloudLookParams.x;
        }
        ENDHLSL

        Pass
        {
            Name "VolumetricCloudRaymarch"
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertCloud
            #pragma fragment FragCloudRaymarch

            half4 FragCloudRaymarch(CloudVaryings input) : SV_Target
            {
                float rawDepth = SampleSceneDepth(input.texcoord);
                bool isSky =
                #if UNITY_REVERSED_Z
                    rawDepth <= 1e-6;
                #else
                    rawDepth >= 0.999999;
                #endif

                float devDepth = rawDepth;
                #if !UNITY_REVERSED_Z
                    devDepth = devDepth * 2.0 - 1.0;
                #endif

                float skyDepth = isSky ? 0.5 : devDepth;
                float3 worldTarget = ComputeWorldSpacePosition(input.texcoord, skyDepth, _CloudInvVP);
                float3 camPos = _WorldSpaceCameraPos;
                float3 rayVec = worldTarget - camPos;
                float surfDist = isSky ? _CloudAltitudeParams.w : length(rayVec);
                float3 rayDir = normalize(rayVec);
                if (rayDir.y < 0.008) return half4(0.0, 0.0, 0.0, 0.0);

                float minY = _CloudAltitudeParams.x;
                float maxY = _CloudAltitudeParams.y;
                float maxDist = _CloudAltitudeParams.w;
                float t0 = max(0.0, (minY - camPos.y) / rayDir.y);
                float t1 = (maxY - camPos.y) / rayDir.y;
                if (camPos.y >= maxY) return half4(0.0, 0.0, 0.0, 0.0);
                if (camPos.y >= minY) t0 = 0.0;
                float cap = isSky ? maxDist : min(surfDist, maxDist);
                t1 = min(t1, cap);
                if (t1 <= t0 + 1.0) return half4(0.0, 0.0, 0.0, 0.0);

                const int steps = 40;
                float stepLen = (t1 - t0) / steps;
                float t = t0 + CloudIGN(input.positionCS.xy) * stepLen;

                float3 sunDir = normalize(_MainLightPosition.xyz);
                float cosTheta = dot(rayDir, sunDir);
                float phase = lerp(CloudHG(cosTheta, _CloudLookParams.z), CloudHG(cosTheta, -0.25), 0.35);
                phase = clamp(phase, 0.18, 2.2);
                float rainDark = _WeatherActive > 0.5 ? saturate(_WeatherCloudScrollXZ.w) : _CloudLookParams.w;

                half3 brightTop = lerp(half3(1.0, 0.99, 0.96), _MainLightColor.rgb * 0.72 + half3(0.32, 0.36, 0.42), 0.45);
                half3 litCol = lerp(brightTop, half3(0.28, 0.33, 0.41), rainDark * 0.76);
                half3 bellyCol = lerp(half3(0.34, 0.44, 0.58), half3(0.08, 0.11, 0.18), rainDark * 0.88);
                float lightFlash = _CloudLightningParams.w;
                float lightGlow = lightFlash * pow(saturate(dot(rayDir, normalize(_CloudLightningParams.xyz))), 6.0);

                half3 accum = 0.0;
                float trans = 1.0;

                [loop] for (int i = 0; i < steps; i++)
                {
                    float3 posWS = camPos + rayDir * t;
                    float h01;
                    float dens = SampleCloudDensity(posWS, h01);
                    if (dens > 0.001)
                    {
                        float od = 0.0;
                        [unroll] for (int s = 1; s <= 4; s++)
                        {
                            float sh;
                            od += SampleCloudDensity(posWS + sunDir * (s * 24.0), sh) * 24.0;
                        }
                        float beerPowder = exp(-od * 1.45) * (1.0 - 0.55 * exp(-od * 2.8));
                        half3 sunEnergy = litCol * (0.48 + 1.35 * beerPowder * phase);
                        half3 ambEnergy = lerp(bellyCol, litCol * 0.78, smoothstep(0.08, 0.85, h01));
                        half3 flashCol = half3(0.75, 0.88, 1.0) * (lightGlow * 3.8 * (1.0 - h01 * 0.4));
                        half3 sampleCol = sunEnergy + ambEnergy * (1.0 - rainDark * 0.35) + flashCol;

                        float stepTrans = exp(-dens * stepLen);
                        accum += trans * sampleCol * (1.0 - stepTrans);
                        trans *= stepTrans;
                        if (trans < 0.03) break;
                    }
                    t += stepLen;
                }

                float alpha = saturate(1.0 - trans);
                float horizonFade = smoothstep(0.008, 0.14, rayDir.y);
                alpha *= horizonFade;
                accum *= horizonFade;
                return half4(accum, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "VolumetricCloudDenoise"
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertCloud
            #pragma fragment FragCloudDenoise

            half4 FragCloudDenoise(CloudVaryings input) : SV_Target
            {
                float cRaw = SampleSceneDepth(input.texcoord);
                #if UNITY_REVERSED_Z
                    bool cIsSky = cRaw <= 1e-6;
                #else
                    bool cIsSky = cRaw >= 0.999999;
                #endif
                float cEye = LinearEyeDepth(cRaw, _ZBufferParams);
                float invSigma = 1.0 / max(cEye * 0.12, 6.0);
                half4 accum = 0.0;
                float wSum = 0.0;
                [unroll] for (int dy = -1; dy <= 1; dy++)
                {
                    [unroll] for (int dx = -1; dx <= 1; dx++)
                    {
                        float2 uv = saturate(input.texcoord + float2(dx, dy) * _CloudTexelSize.xy);
                        float nRaw = SampleSceneDepth(uv);
                        #if UNITY_REVERSED_Z
                            bool nIsSky = nRaw <= 1e-6;
                        #else
                            bool nIsSky = nRaw >= 0.999999;
                        #endif
                        float nEye = LinearEyeDepth(nRaw, _ZBufferParams);
                        float g = (dx == 0 && dy == 0) ? 0.25 : ((dx == 0 || dy == 0) ? 0.125 : 0.0625);
                        float dw = (cIsSky == nIsSky) ? (cIsSky ? 1.0 : exp(-abs(nEye - cEye) * invSigma)) : 0.0;
                        float w = g * dw;
                        accum += SAMPLE_TEXTURE2D_X(_CloudInputTex, sampler_CloudInputTex, uv) * w;
                        wSum += w;
                    }
                }
                return accum / max(wSum, 1e-4);
            }
            ENDHLSL
        }

        Pass
        {
            Name "VolumetricCloudComposite"
            ZTest Always ZWrite Off Cull Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertCloud
            #pragma fragment FragCloudComposite

            half4 FragCloudComposite(CloudVaryings input) : SV_Target
            {
                float cRaw = SampleSceneDepth(input.texcoord);
                #if UNITY_REVERSED_Z
                    bool cIsSky = cRaw <= 1e-6;
                #else
                    bool cIsSky = cRaw >= 0.999999;
                #endif
                float cEye = LinearEyeDepth(cRaw, _ZBufferParams);
                if (!cIsSky && cEye < _CloudAltitudeParams.x * 0.85) return half4(0.0, 0.0, 0.0, 0.0);

                float invSigma = 1.0 / max(cEye * 0.10, 4.0);
                float2 tc = input.texcoord * _CloudTexelSize.zw - 0.5;
                float2 baseIdx = floor(tc);
                float2 f = tc - baseIdx;
                half4 accum = 0.0;
                float wSum = 0.0;
                [unroll] for (int dy = 0; dy <= 1; dy++)
                {
                    [unroll] for (int dx = 0; dx <= 1; dx++)
                    {
                        float2 uv = saturate((baseIdx + float2(dx, dy) + 0.5) * _CloudTexelSize.xy);
                        float nRaw = SampleSceneDepth(uv);
                        #if UNITY_REVERSED_Z
                            bool nIsSky = nRaw <= 1e-6;
                        #else
                            bool nIsSky = nRaw >= 0.999999;
                        #endif
                        float nEye = LinearEyeDepth(nRaw, _ZBufferParams);
                        float bw = (dx == 0 ? 1.0 - f.x : f.x) * (dy == 0 ? 1.0 - f.y : f.y);
                        float dw = (cIsSky == nIsSky) ? (cIsSky ? 1.0 : exp(-abs(nEye - cEye) * invSigma)) : 0.001;
                        float w = bw * dw + 1e-4;
                        accum += SAMPLE_TEXTURE2D_X(_CloudInputTex, sampler_CloudInputTex, uv) * w;
                        wSum += w;
                    }
                }
                return accum / max(wSum, 1e-4);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
