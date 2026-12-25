Shader "Hidden/Xianxia/URP/InteractOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "OutlineMask"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertMask
            #pragma fragment FragMask
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_OutlineBaseMap);
            SAMPLER(sampler_OutlineBaseMap);
            float _OutlineAlphaClip;
            float _OutlineCutoff;
            float4 _OutlineUvRect;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings VertMask(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = _OutlineUvRect.xy + input.uv * _OutlineUvRect.zw;
                return o;
            }

            half4 FragMask(Varyings input) : SV_Target
            {
                if (_OutlineAlphaClip > 0.5)
                {
                    half a = SAMPLE_TEXTURE2D(_OutlineBaseMap, sampler_OutlineBaseMap, input.uv).a;
                    clip(a - _OutlineCutoff);
                }
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float sceneDepth = SampleSceneDepth(screenUV);
                float sceneEye = LinearEyeDepth(sceneDepth, _ZBufferParams);
                float fragEye = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                if (fragEye > sceneEye + 0.08) clip(-1.0);
                return half4(1, 1, 1, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "OutlineComposite"
            ZTest Always
            ZWrite Off
            Cull Off
            ColorMask RGB
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertComp
            #pragma fragment FragComp
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D_X(_OutlineMaskTex);
            SAMPLER(sampler_OutlineMaskTex);
            float4 _OutlineTexelSize;
            half4 _OutlineColor;

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings VertComp(uint vertexID : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                o.uv = GetFullScreenTriangleTexCoord(vertexID);
                return o;
            }

            half SampleRingMax(float2 uv, float radius)
            {
                float2 s = _OutlineTexelSize.xy * radius;
                float2 d = s * 0.70710678;
                half m = 0.0;
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2( s.x, 0)).r);
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2(-s.x, 0)).r);
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2(0,  s.y)).r);
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2(0, -s.y)).r);
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2( d.x,  d.y)).r);
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2(-d.x,  d.y)).r);
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2( d.x, -d.y)).r);
                m = max(m, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, uv + float2(-d.x, -d.y)).r);
                return m;
            }

            half4 FragComp(Varyings input) : SV_Target
            {
                half c = SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv).r;
                if (c > 0.5) clip(-1.0);
                half inner = SampleRingMax(input.uv, 1.8);
                half outer = SampleRingMax(input.uv, 3.4);
                half alpha = saturate(max(inner * 0.92, outer * 0.36));
                if (alpha < 0.02) clip(-1.0);
                return half4(_OutlineColor.rgb, alpha * _OutlineColor.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}