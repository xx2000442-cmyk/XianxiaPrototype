Shader "Xianxia/URP/CloudSeaMist"
{
    Properties
    {
        _CloudColor("Cloud Lit Color", Color) = (0.98, 0.98, 1.0, 1)
        _ShadowColor("Cloud Shadow Color", Color) = (0.32, 0.46, 0.66, 1)
        _Opacity("Opacity", Range(0.0, 1.0)) = 0.72
        _BaseFill("Base Fill Floor", Range(0.0, 1.0)) = 0.0
        _DriftSpeed("Drift Speed (XY)", Vector) = (0.012, 0.005, 0, 0)
        _NoiseScale("Billow Scale", Float) = 0.014
        _WaveAmp("Wave Height (m)", Range(0.0, 4.0)) = 1.8
        _SoftDepth("Cliff Soft Fade (m)", Range(1.0, 25.0)) = 8.5
        _EdgeFade("Radial Edge Fade", Range(0.05, 0.48)) = 0.28
        _SilverLining("Sun Silver Lining", Range(0.0, 1.5)) = 0.55
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Name "CloudSeaForward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _CloudColor, _ShadowColor;
                half _Opacity, _SilverLining, _BaseFill;
                float4 _DriftSpeed;
                float _NoiseScale, _WaveAmp, _SoftDepth, _EdgeFade;
            CBUFFER_END
            float4 _WeatherWindVecXZ;
            float _WeatherRainIntensity;
            float _WeatherLightningFlash;
            float _WeatherActive;
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            float Hash21(float2 p) { p = frac(p * float2(127.1, 311.7)); p += dot(p, p + 34.23); return frac(p.x * p.y); }
            float ValueNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x),
                            lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
            }
            float FbmCloud(float2 p)
            {
                float v = 0.54 * ValueNoise(p);
                v += 0.30 * ValueNoise(p * 2.07 + float2(5.2, 1.3));
                v += 0.16 * ValueNoise(p * 4.11 - float2(1.7, 9.2));
                return v;
            }
            float EvalCloud(float2 xz)
            {
                float2 wOff = _WeatherActive > 0.5 ? (_WeatherWindVecXZ.xy * (_Time.y * 0.008)) : float2(0.0, 0.0);
                float2 uv1 = xz * _NoiseScale + _Time.y * _DriftSpeed.xy - wOff;
                float2 warp = float2(ValueNoise(uv1 * 0.8 + 3.1), ValueNoise(uv1 * 0.8 - 4.7)) - 0.5;
                float2 uv2 = xz * (_NoiseScale * 1.48) - _Time.y * (_DriftSpeed.xy * 0.58) - wOff * 0.65 + warp * 0.85;
                return smoothstep(0.32, 0.72, lerp(FbmCloud(uv1), FbmCloud(uv2), 0.46));
            }
            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(input.positionOS.xyz);
                ws.y += sin(ws.x * 0.022 + _Time.y * 0.35) * cos(ws.z * 0.019 - _Time.y * 0.28) * _WaveAmp;
                o.positionWS = ws; o.positionCS = TransformWorldToHClip(ws); o.uv = input.uv;
                return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                float billow = EvalCloud(input.positionWS.xz);
                float3 sunDir = normalize(_MainLightPosition.xyz);
                float bSun = EvalCloud(input.positionWS.xz + sunDir.xz * (0.25 / max(_NoiseScale, 0.002)));
                float crestLit = saturate(0.50 + (billow - bSun) * 3.4 + billow * 0.35);

                float3 viewDir = normalize(input.positionWS - _WorldSpaceCameraPos);
                float hg = pow(saturate(dot(viewDir, sunDir)), 5.0) * _SilverLining * (1.0 - billow * 0.45);
                half3 sunClamped = min(_MainLightColor.rgb, half3(1.15, 1.08, 1.00));
                half3 litCol = _CloudColor.rgb * max(sunClamped, unity_FogColor.rgb * 1.15);
                half3 shdCol = _ShadowColor.rgb * max(unity_FogColor.rgb * 0.72, half3(0.14, 0.19, 0.28)) * lerp(1.0, 0.52, saturate(_WeatherRainIntensity));
                half3 col = lerp(shdCol, litCol, crestLit) + sunClamped * (hg * 0.65) + half3(0.45, 0.56, 0.72) * (_WeatherLightningFlash * 0.55);
                float dist = length(input.positionWS - _WorldSpaceCameraPos);
                col = lerp(col, unity_FogColor.rgb, saturate(dist * 0.0008));

                float r = length(input.uv * 2.0 - 1.0);
                float edgeFade = 1.0 - smoothstep(1.0 - _EdgeFade * 2.0, 1.0, r);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS)), _ZBufferParams);
                float depthFade = saturate((sceneDepth - LinearEyeDepth(input.positionCS.z, _ZBufferParams)) / max(_SoftDepth, 0.5));
                return half4(col, _Opacity * lerp(_BaseFill, 1.0, billow) * edgeFade * depthFade);
            }
            ENDHLSL
        }
    }
    FallBack Off
}