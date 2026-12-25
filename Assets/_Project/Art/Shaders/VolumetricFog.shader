Shader "Hidden/Xianxia/URP/VolumetricFog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        TEXTURE2D_X(_VolInputTex);
        SAMPLER(sampler_VolInputTex);
        float4 _VolTexelSize;

        float4x4 _VolInvVP;
        float4 _VolFogParams;      // x: baseDensity, y: heightDensity, z: baseHeight, w: heightFalloff
        float4 _VolScatterParams;  // x: maxDistance, y: stepCount, z: anisotropy, w: sunScatterIntensity
        float4 _VolExtraParams;    // x: ambientScatter, y: noiseStrength, z: noiseScale, w: maxFogOpacity
        float4 _VolFogTint;        // rgb: fogTint, a: localLightScatter
        float4 _VolLightPosRange[8];
        float4 _VolLightColor[8];
        float4 _VolLightSpotDir[8];
        int _VolLightCount;
        float4 _WeatherWindVecXZ;
        float _WeatherRainIntensity;
        float _WeatherLightningFlash;
        float _WeatherActive;

        struct VolVaryings
        {
            float4 positionCS : SV_POSITION;
            float2 texcoord   : TEXCOORD0;
        };

        VolVaryings VertVol(uint vertexID : SV_VertexID)
        {
            VolVaryings o;
            o.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
            o.texcoord = GetFullScreenTriangleTexCoord(vertexID);
            return o;
        }

        float InterleavedGradientNoise(float2 p)
        {
            return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
        }

        float HenyeyGreenstein(float cosTheta, float g)
        {
            float g2 = g * g;
            float denom = pow(max(1.0 + g2 - 2.0 * g * cosTheta, 0.001), 1.5);
            return (1.0 - g2) / (12.5663706 * denom);
        }

        float Eval3DMist(float3 posWS, float scale)
        {
            float2 wind = _WeatherActive > 0.5 ? _WeatherWindVecXZ.xy : float2(1.4, 0.7);
            float3 p = posWS * scale - float3(wind.x * _Time.y * 0.025, -_Time.y * 0.015, wind.y * _Time.y * 0.025);
            float w1 = sin(p.x + sin(p.z * 0.85)) * cos(p.z * 0.9 + p.y * 0.7);
            float w2 = sin(p.x * 1.9 - p.y * 1.3 + p.z * 1.6);
            return saturate(0.85 + w1 * 0.30 + w2 * 0.20) + 0.15;
        }

        half SampleSunShadow3D(float3 posWS)
        {
            float4 sc = TransformWorldToShadowCoord(posWS, true);
            if (sc.z <= 0.0 || sc.z >= 1.0 || BEYOND_SHADOW_FAR(sc))
                return 1.0;
            return SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, sc.xyz);
        }

        half3 EvalLocalLights(float3 posWS)
        {
            half3 sum = 0.0;
            [loop] for (int i = 0; i < _VolLightCount; i++)
            {
                float3 d = _VolLightPosRange[i].xyz - posWS;
                float d2 = dot(d, d);
                float att = saturate(1.0 - d2 * _VolLightPosRange[i].w);
                att = (att * att) / (1.0 + d2 * 0.45);
                float4 spot = _VolLightSpotDir[i];
                if (spot.w > -1.5)
                {
                    float3 fromLight = -d * rsqrt(max(d2, 1e-4));
                    float spotCos = dot(fromLight, spot.xyz);
                    float cone = smoothstep(spot.w, lerp(spot.w, 1.0, 0.35), spotCos);
                    att *= cone * cone;
                }
                sum += _VolLightColor[i].rgb * att;
            }
            return sum;
        }
        ENDHLSL
        Pass
        {
            Name "VolumetricRaymarch"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertVol
            #pragma fragment FragRaymarch
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            half4 FragRaymarch(VolVaryings input) : SV_Target
            {
                float rawDepth = SampleSceneDepth(input.texcoord);
                bool isSky =
                #if UNITY_REVERSED_Z
                    rawDepth <= 1e-6;
                #else
                    rawDepth >= 0.999999;
                #endif

                float deviceDepth = rawDepth;
                #if !UNITY_REVERSED_Z
                    deviceDepth = deviceDepth * 2.0 - 1.0;
                #endif

                float safeDepth = isSky ? 0.5 : deviceDepth;
                float3 worldTarget = ComputeWorldSpacePosition(input.texcoord, safeDepth, _VolInvVP);
                float3 camPos = _WorldSpaceCameraPos;
                float3 rayVec = worldTarget - camPos;
                float distToSurface = length(rayVec);
                float3 rayDir = rayVec / max(distToSurface, 1e-4);
                float skyCap = _VolScatterParams.x * lerp(1.0, 0.42, saturate(rayDir.y * 1.8));
                float marchDist = isSky ? skyCap : min(distToSurface, _VolScatterParams.x);

                int steps = clamp((int)_VolScatterParams.y, 16, 64);
                float stepLen = marchDist / steps;
                float startJitter = InterleavedGradientNoise(input.positionCS.xy) * stepLen;

                float3 sunDir = normalize(_MainLightPosition.xyz);
                float fwdPhase = min(HenyeyGreenstein(dot(rayDir, sunDir), _VolScatterParams.z), 2.4);
                float phase = lerp(0.18, fwdPhase, 0.72);
                half3 sunColor = _MainLightColor.rgb * _VolScatterParams.w * phase;
                half3 ambientColor = unity_FogColor.rgb * _VolFogTint.rgb * _VolExtraParams.x;

                half3 inScatter = 0.0;
                float transmittance = 1.0;

                [loop] for (int i = 0; i < steps; i++)
                {
                    float t = startJitter + (i + 0.5) * stepLen;
                    if (t > marchDist) break;
                    float3 posWS = camPos + rayDir * t;

                    float heightFactor = exp(-max(posWS.y - _VolFogParams.z, 0.0) * _VolFogParams.w);
                    float mist = lerp(1.0, Eval3DMist(posWS, _VolExtraParams.z), _VolExtraParams.y);
                    float rainBoost = 1.0 + saturate(_WeatherRainIntensity) * 0.25;
                    float sigmaT = (_VolFogParams.x + _VolFogParams.y * heightFactor) * mist * rainBoost;
                    if (sigmaT <= 1e-5) continue;

                    half shadow = SampleSunShadow3D(posWS);
                    half3 localLit = EvalLocalLights(posWS) * _VolFogTint.a;
                    half3 flashScatter = half3(0.58, 0.72, 0.96) * (_WeatherLightningFlash * 0.55);
                    half3 stepLight = sunColor * shadow + ambientColor + localLit + flashScatter;

                    float stepTrans = exp(-sigmaT * stepLen);
                    float integ = (1.0 - stepTrans) / max(sigmaT, 1e-5);
                    inScatter += transmittance * stepLight * (sigmaT * integ);
                    transmittance *= stepTrans;
                    if (transmittance < 0.02) break;
                }

                transmittance = max(transmittance, 1.0 - _VolExtraParams.w);
                return half4(inScatter, transmittance);
            }
            ENDHLSL
        }
        Pass
        {
            Name "BilateralBlurH"
            ZTest Always
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertVol
            #pragma fragment FragBlurH
            half4 EvalBlur(float2 uv, float2 dir)
            {
                static const float kWeights[4] = { 0.227027, 0.194595, 0.121622, 0.054054 };
                float cEye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float invSigma = 1.0 / max(cEye * 0.08, 0.35);
                half4 accum = SAMPLE_TEXTURE2D_X(_VolInputTex, sampler_VolInputTex, uv) * kWeights[0];
                float wSum = kWeights[0];
                [unroll] for (int k = 1; k <= 3; k++)
                {
                    float2 off = dir * (_VolTexelSize.xy * k);
                    float2 uvP = saturate(uv + off);
                    float2 uvN = saturate(uv - off);
                    float wP = kWeights[k] * exp(-abs(LinearEyeDepth(SampleSceneDepth(uvP), _ZBufferParams) - cEye) * invSigma);
                    float wN = kWeights[k] * exp(-abs(LinearEyeDepth(SampleSceneDepth(uvN), _ZBufferParams) - cEye) * invSigma);
                    accum += SAMPLE_TEXTURE2D_X(_VolInputTex, sampler_VolInputTex, uvP) * wP;
                    accum += SAMPLE_TEXTURE2D_X(_VolInputTex, sampler_VolInputTex, uvN) * wN;
                    wSum += wP + wN;
                }
                return accum / max(wSum, 1e-4);
            }
            half4 FragBlurH(VolVaryings input) : SV_Target { return EvalBlur(input.texcoord, float2(1.0, 0.0)); }
            ENDHLSL
        }

        Pass
        {
            Name "BilateralBlurV"
            ZTest Always
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertVol
            #pragma fragment FragBlurV
            half4 FragBlurV(VolVaryings input) : SV_Target
            {
                static const float kWeights[4] = { 0.227027, 0.194595, 0.121622, 0.054054 };
                float cEye = LinearEyeDepth(SampleSceneDepth(input.texcoord), _ZBufferParams);
                float invSigma = 1.0 / max(cEye * 0.08, 0.35);
                half4 accum = SAMPLE_TEXTURE2D_X(_VolInputTex, sampler_VolInputTex, input.texcoord) * kWeights[0];
                float wSum = kWeights[0];
                [unroll] for (int k = 1; k <= 3; k++)
                {
                    float2 off = float2(0.0, _VolTexelSize.y * k);
                    float2 uvP = saturate(input.texcoord + off);
                    float2 uvN = saturate(input.texcoord - off);
                    float wP = kWeights[k] * exp(-abs(LinearEyeDepth(SampleSceneDepth(uvP), _ZBufferParams) - cEye) * invSigma);
                    float wN = kWeights[k] * exp(-abs(LinearEyeDepth(SampleSceneDepth(uvN), _ZBufferParams) - cEye) * invSigma);
                    accum += SAMPLE_TEXTURE2D_X(_VolInputTex, sampler_VolInputTex, uvP) * wP;
                    accum += SAMPLE_TEXTURE2D_X(_VolInputTex, sampler_VolInputTex, uvN) * wN;
                    wSum += wP + wN;
                }
                return accum / max(wSum, 1e-4);
            }
            ENDHLSL
        }

        Pass
        {
            Name "VolumetricComposite"
            ZTest Always
            ZWrite Off
            Cull Off
            ColorMask RGB
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertVol
            #pragma fragment FragComposite
            half4 FragComposite(VolVaryings input) : SV_Target
            {
                float cEye = LinearEyeDepth(SampleSceneDepth(input.texcoord), _ZBufferParams);
                float invSigma = 1.0 / max(cEye * 0.06, 0.25);
                float2 texCoord = input.texcoord * _VolTexelSize.zw - 0.5;
                float2 baseIdx = floor(texCoord);
                float2 f = texCoord - baseIdx;
                half4 accum = 0.0;
                float wSum = 0.0;
                [unroll] for (int dy = 0; dy <= 1; dy++)
                {
                    [unroll] for (int dx = 0; dx <= 1; dx++)
                    {
                        float2 uv = saturate((baseIdx + float2(dx, dy) + 0.5) * _VolTexelSize.xy);
                        float bw = (dx == 0 ? 1.0 - f.x : f.x) * (dy == 0 ? 1.0 - f.y : f.y);
                        float dw = exp(-abs(LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams) - cEye) * invSigma);
                        float w = bw * dw + 1e-4;
                        accum += SAMPLE_TEXTURE2D_X(_VolInputTex, sampler_VolInputTex, uv) * w;
                        wSum += w;
                    }
                }
                half4 vol = accum / max(wSum, 1e-4);
                return half4(vol.rgb, saturate(vol.a));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
