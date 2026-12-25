Shader "Xianxia/URP/CloudSeaMist"
{
    Properties
    {
        _CloudColor("Cloud Color", Color) = (0.94, 0.96, 0.99, 1)
        _Opacity("Opacity", Range(0.0, 1.0)) = 0.65
        _DriftSpeed("Drift Speed (XY)", Vector) = (0.008, 0.004, 0, 0)
        _NoiseScale("Billow Scale", Float) = 0.018
        _SoftDepth("Cliff Soft Fade (m)", Range(1.0, 20.0)) = 7.5
        _EdgeFade("Plane Edge Fade", Range(0.05, 0.45)) = 0.22
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }
        LOD 200
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "CloudSeaForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CloudColor;
                half _Opacity;
                float4 _DriftSpeed;
                float _NoiseScale;
                float _SoftDepth;
                float _EdgeFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = input.uv;
                return o;
            }

            float EvalBillow(float2 p)
            {
                float b1 = sin(p.x * 1.1 + sin(p.y * 0.9)) * cos(p.y * 1.0 - cos(p.x * 0.7));
                float b2 = sin((p.x + p.y) * 1.7 + 1.3) * sin((p.x - p.y) * 1.4 - 0.8);
                return saturate(0.55 + b1 * 0.30 + b2 * 0.22);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv1 = input.positionWS.xz * _NoiseScale + _Time.y * _DriftSpeed.xy;
                float2 uv2 = input.positionWS.xz * (_NoiseScale * 1.73) - _Time.y * (_DriftSpeed.xy * 0.65);
                float billow = lerp(EvalBillow(uv1), EvalBillow(uv2), 0.42);
                billow = smoothstep(0.18, 0.88, billow);

                float edgeX = min(input.uv.x, 1.0 - input.uv.x);
                float edgeY = min(input.uv.y, 1.0 - input.uv.y);
                float edgeFade = smoothstep(0.0, max(_EdgeFade, 0.01), min(edgeX, edgeY));

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float surfDepth = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                float depthFade = saturate((sceneDepth - surfDepth) / max(_SoftDepth, 0.5));

                half alpha = _Opacity * billow * edgeFade * depthFade;
                half3 fogLit = max(unity_FogColor.rgb * 1.25, half3(0.18, 0.22, 0.30));
                half3 col = lerp(unity_FogColor.rgb, _CloudColor.rgb * fogLit, 0.55);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
