using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Xianxia.Runtime
{
    /// <summary>
    /// URP 17.7 Render Graph Volumetric Fog &amp; Lighting feature:
    /// 4-cascade shadowed sun god rays, exponential valley height fog, drifting mist, local light halos,
    /// separable depth-aware bilateral blur, and nearest-depth upsample blended natively onto activeColorTexture.
    /// </summary>
    [DisallowMultipleRendererFeature("Xianxia Volumetric Fog")]
    public sealed class XianxiaVolumetricFogFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader m_Shader;

        private Material m_Material;
        private VolumetricFogPass m_Pass;

        public Shader shader
        {
            get => m_Shader;
            set => m_Shader = value;
        }

        public override void Create()
        {
            if (m_Shader == null)
                m_Shader = Shader.Find("Hidden/Xianxia/URP/VolumetricFog");

            if (m_Material != null)
                CoreUtils.Destroy(m_Material);

            if (m_Shader != null)
                m_Material = CoreUtils.CreateEngineMaterial(m_Shader);

            m_Pass = new VolumetricFogPass
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing
            };
            m_Pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(m_Material);
            m_Material = null;
            m_Pass = null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Material == null)
                return;

            var cameraData = renderingData.cameraData;
            if (UniversalRenderer.IsOffscreenDepthTexture(ref cameraData))
                return;
            if (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView)
                return;
            if (cameraData.camera.orthographic)
                return;

            var vol = VolumeManager.instance.stack.GetComponent<VolumetricFogVolumeComponent>();
            if (vol == null || !vol.IsActive())
                return;

            m_Pass.Setup(m_Material, vol);
            renderer.EnqueuePass(m_Pass);
        }

        private sealed class VolumetricFogPass : ScriptableRenderPass
        {
            private const int MaxVolLights = 8;

            private static readonly int VolInputTexId = Shader.PropertyToID("_VolInputTex");
            private static readonly int VolTexelSizeId = Shader.PropertyToID("_VolTexelSize");
            private static readonly int VolInvVPId = Shader.PropertyToID("_VolInvVP");
            private static readonly int VolFogParamsId = Shader.PropertyToID("_VolFogParams");
            private static readonly int VolScatterParamsId = Shader.PropertyToID("_VolScatterParams");
            private static readonly int VolExtraParamsId = Shader.PropertyToID("_VolExtraParams");
            private static readonly int VolFogTintId = Shader.PropertyToID("_VolFogTint");
            private static readonly int VolLightPosRangeId = Shader.PropertyToID("_VolLightPosRange");
            private static readonly int VolLightColorId = Shader.PropertyToID("_VolLightColor");
            private static readonly int VolLightSpotDirId = Shader.PropertyToID("_VolLightSpotDir");
            private static readonly int VolLightCountId = Shader.PropertyToID("_VolLightCount");

            private readonly MaterialPropertyBlock _mpbRaymarch = new MaterialPropertyBlock();
            private readonly MaterialPropertyBlock _mpbBlurH = new MaterialPropertyBlock();
            private readonly MaterialPropertyBlock _mpbBlurV = new MaterialPropertyBlock();
            private readonly MaterialPropertyBlock _mpbComposite = new MaterialPropertyBlock();
            private readonly Vector4[] _lightPosRange = new Vector4[MaxVolLights];
            private readonly Vector4[] _lightColors = new Vector4[MaxVolLights];
            private readonly Vector4[] _lightSpotDirs = new Vector4[MaxVolLights];
            private readonly float[] _lightScores = new float[MaxVolLights];

            private Material _material;
            private VolumetricFogVolumeComponent _volume;

            public VolumetricFogPass()
            {
                profilingSampler = new ProfilingSampler("Xianxia Volumetric Fog");
            }

            public void Setup(Material material, VolumetricFogVolumeComponent volume)
            {
                _material = material;
                _volume = volume;
            }

            private sealed class RaymarchPassData
            {
                public Material material;
                public MaterialPropertyBlock mpb;
                public TextureHandle depthTex;
                public TextureHandle shadowTex;
                public Matrix4x4 invVP;
                public Vector4 fogParams;
                public Vector4 scatterParams;
                public Vector4 extraParams;
                public Vector4 fogTint;
                public Vector4[] lightPosRange;
                public Vector4[] lightColors;
                public Vector4[] lightSpotDirs;
                public int lightCount;
                public Vector4 halfTexelSize;
            }

            private sealed class FilterPassData
            {
                public Material material;
                public MaterialPropertyBlock mpb;
                public TextureHandle inputTex;
                public TextureHandle depthTex;
                public Vector4 halfTexelSize;
                public int passIndex;
            }

            private int CollectLocalLights(UniversalLightData lightData, Vector3 camPos)
            {
                int count = 0;
                var lights = lightData.visibleLights;
                for (int i = 0; i < lights.Length; i++)
                {
                    var vl = lights[i];
                    if ((vl.lightType != LightType.Point && vl.lightType != LightType.Spot) || vl.range <= 0.1f)
                        continue;

                    Vector3 pos = vl.localToWorldMatrix.GetColumn(3);
                    Color fc = vl.finalColor;
                    float distSq = (pos - camPos).sqrMagnitude;
                    float score = (fc.maxColorComponent * vl.range) / (1f + distSq * 0.06f);

                    if (count == MaxVolLights && score <= _lightScores[MaxVolLights - 1]) continue;
                    int insert = count < MaxVolLights ? count++ : MaxVolLights - 1;
                    while (insert > 0 && score > _lightScores[insert - 1])
                    {
                        _lightScores[insert] = _lightScores[insert - 1];
                        _lightPosRange[insert] = _lightPosRange[insert - 1];
                        _lightColors[insert] = _lightColors[insert - 1];
                        _lightSpotDirs[insert] = _lightSpotDirs[insert - 1];
                        insert--;
                    }
                    _lightScores[insert] = score;
                    _lightPosRange[insert] = new Vector4(pos.x, pos.y, pos.z, 1f / (vl.range * vl.range));
                    _lightColors[insert] = new Vector4(fc.r, fc.g, fc.b, 1f);
                    if (vl.lightType == LightType.Spot)
                    {
                        Vector3 dir = ((Vector3)vl.localToWorldMatrix.GetColumn(2)).normalized;
                        float cosOuter = Mathf.Cos(vl.spotAngle * 0.5f * Mathf.Deg2Rad);
                        _lightSpotDirs[insert] = new Vector4(dir.x, dir.y, dir.z, cosOuter);
                    }
                    else
                    {
                        _lightSpotDirs[insert] = new Vector4(0f, -1f, 0f, -2f);
                    }
                }
                return count;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (_material == null || _volume == null) return;
                var resourceData = frameData.Get<UniversalResourceData>();
                if (resourceData.isActiveTargetBackBuffer || !resourceData.activeColorTexture.IsValid() || !resourceData.cameraDepthTexture.IsValid())
                    return;

                var cameraData = frameData.Get<UniversalCameraData>();
                var lightData = frameData.Get<UniversalLightData>();

                TextureDesc halfDesc = resourceData.activeColorTexture.GetDescriptor(renderGraph);
                halfDesc.width = Mathf.Max(1, halfDesc.width / 2);
                halfDesc.height = Mathf.Max(1, halfDesc.height / 2);
                halfDesc.format = GraphicsFormat.R16G16B16A16_SFloat;
                halfDesc.depthBufferBits = DepthBits.None;
                halfDesc.msaaSamples = MSAASamples.None;
                halfDesc.clearBuffer = false;
                halfDesc.name = "_VolumetricFogHalfA";
                TextureHandle volHalfA = renderGraph.CreateTexture(halfDesc);
                halfDesc.name = "_VolumetricFogHalfB";
                TextureHandle volHalfB = renderGraph.CreateTexture(halfDesc);

                Vector4 halfTexel = new Vector4(1f / halfDesc.width, 1f / halfDesc.height, halfDesc.width, halfDesc.height);
                Matrix4x4 proj = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(0), true);
                Matrix4x4 invVP = Matrix4x4.Inverse(proj * cameraData.GetViewMatrix(0));
                int lightCount = CollectLocalLights(lightData, cameraData.worldSpaceCameraPos);
                Color tint = _volume.fogTint.value.linear;

                using (var builder = renderGraph.AddRasterRenderPass<RaymarchPassData>("Volumetric Fog Raymarch", out var pd, profilingSampler))
                {
                    pd.material = _material; pd.mpb = _mpbRaymarch;
                    pd.depthTex = resourceData.cameraDepthTexture; pd.shadowTex = resourceData.mainShadowsTexture;
                    pd.invVP = invVP; pd.halfTexelSize = halfTexel;
                    pd.fogParams = new Vector4(_volume.density.value, _volume.heightFogDensity.value, _volume.baseHeight.value, _volume.heightFalloff.value);
                    pd.scatterParams = new Vector4(_volume.maxDistance.value, _volume.stepCount.value, _volume.anisotropy.value, _volume.sunScatterIntensity.value);
                    pd.extraParams = new Vector4(_volume.ambientScatterIntensity.value, _volume.noiseStrength.value, _volume.noiseScale.value, _volume.maxFogOpacity.value);
                    pd.fogTint = new Vector4(tint.r, tint.g, tint.b, _volume.localLightScatter.value);
                    pd.lightPosRange = _lightPosRange; pd.lightColors = _lightColors; pd.lightSpotDirs = _lightSpotDirs; pd.lightCount = lightCount;

                    builder.UseTexture(pd.depthTex, AccessFlags.Read);
                    if (pd.shadowTex.IsValid()) builder.UseTexture(pd.shadowTex, AccessFlags.Read);
                    builder.SetRenderAttachment(volHalfA, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (RaymarchPassData data, RasterGraphContext ctx) =>
                    {
                        data.mpb.Clear();
                        data.mpb.SetMatrix(VolInvVPId, data.invVP);
                        data.mpb.SetVector(VolTexelSizeId, data.halfTexelSize);
                        data.mpb.SetVector(VolFogParamsId, data.fogParams);
                        data.mpb.SetVector(VolScatterParamsId, data.scatterParams);
                        data.mpb.SetVector(VolExtraParamsId, data.extraParams);
                        data.mpb.SetVector(VolFogTintId, data.fogTint);
                        data.mpb.SetVectorArray(VolLightPosRangeId, data.lightPosRange);
                        data.mpb.SetVectorArray(VolLightColorId, data.lightColors);
                        data.mpb.SetVectorArray(VolLightSpotDirId, data.lightSpotDirs);
                        data.mpb.SetInt(VolLightCountId, data.lightCount);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3, 1, data.mpb);
                    });
                }

                AddFilterPass(renderGraph, "Volumetric Blur H", _mpbBlurH, volHalfA, volHalfB, resourceData.cameraDepthTexture, halfTexel, 1, AccessFlags.WriteAll);
                AddFilterPass(renderGraph, "Volumetric Blur V", _mpbBlurV, volHalfB, volHalfA, resourceData.cameraDepthTexture, halfTexel, 2, AccessFlags.WriteAll);
                AddFilterPass(renderGraph, "Volumetric Composite", _mpbComposite, volHalfA, resourceData.activeColorTexture, resourceData.cameraDepthTexture, halfTexel, 3, AccessFlags.ReadWrite);
            }

            private void AddFilterPass(
                RenderGraph rg, string passName, MaterialPropertyBlock mpb,
                TextureHandle src, TextureHandle dst, TextureHandle depth,
                Vector4 halfTexel, int passIndex, AccessFlags writeFlags)
            {
                using (var builder = rg.AddRasterRenderPass<FilterPassData>(passName, out var pd, profilingSampler))
                {
                    pd.material = _material; pd.mpb = mpb;
                    pd.inputTex = src; pd.depthTex = depth;
                    pd.halfTexelSize = halfTexel; pd.passIndex = passIndex;

                    builder.UseTexture(src, AccessFlags.Read);
                    builder.UseTexture(depth, AccessFlags.Read);
                    builder.SetRenderAttachment(dst, 0, writeFlags);
                    builder.SetRenderFunc(static (FilterPassData data, RasterGraphContext ctx) =>
                    {
                        data.mpb.Clear();
                        data.mpb.SetTexture(VolInputTexId, data.inputTex);
                        data.mpb.SetVector(VolTexelSizeId, data.halfTexelSize);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.material, data.passIndex, MeshTopology.Triangles, 3, 1, data.mpb);
                    });
                }
            }
        }
    }
}
