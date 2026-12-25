using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Xianxia.Runtime
{
    /// <summary>
    /// URP 17.7 Render Graph Volumetric Clouds feature:
    /// half-resolution raymarched cumulus deck synchronized to _WeatherCloudScrollXZ ground shadows,
    /// Beer-Powder silver lining, Song-dynasty storm cloud bellies, and intra-cloud lightning glow.
    /// </summary>
    [DisallowMultipleRendererFeature("Xianxia Volumetric Clouds")]
    public sealed class XianxiaVolumetricCloudsFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader m_Shader;
        private Material m_Material;
        private VolumetricCloudsPass m_Pass;

        public Shader shader { get => m_Shader; set => m_Shader = value; }

        public override void Create()
        {
            if (m_Shader == null) m_Shader = Shader.Find("Hidden/Xianxia/URP/VolumetricClouds");
            if (m_Material != null) CoreUtils.Destroy(m_Material);
            if (m_Shader != null) m_Material = CoreUtils.CreateEngineMaterial(m_Shader);
            m_Pass = new VolumetricCloudsPass { renderPassEvent = RenderPassEvent.AfterRenderingSkybox };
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
            if (m_Material == null || !XianxiaWeatherSystem.CloudsEnabled) return;
            var cd = renderingData.cameraData;
            if (UniversalRenderer.IsOffscreenDepthTexture(ref cd)) return;
            if (cd.cameraType != CameraType.Game && cd.cameraType != CameraType.SceneView && cd.cameraType != CameraType.Reflection) return;
            if (cd.camera.orthographic) return;
            m_Pass.Setup(m_Material);
            renderer.EnqueuePass(m_Pass);
        }

        private sealed class VolumetricCloudsPass : ScriptableRenderPass
        {
            private static readonly int IdInputTex = Shader.PropertyToID("_CloudInputTex");
            private static readonly int IdTexelSize = Shader.PropertyToID("_CloudTexelSize");
            private static readonly int IdInvVP = Shader.PropertyToID("_CloudInvVP");
            private static readonly int IdAltParams = Shader.PropertyToID("_CloudAltitudeParams");
            private static readonly int IdLookParams = Shader.PropertyToID("_CloudLookParams");
            private static readonly int IdLightParams = Shader.PropertyToID("_CloudLightningParams");

            private readonly MaterialPropertyBlock _mpbRay = new MaterialPropertyBlock();
            private readonly MaterialPropertyBlock _mpbDenoise = new MaterialPropertyBlock();
            private readonly MaterialPropertyBlock _mpbComp = new MaterialPropertyBlock();
            private Material _material;

            public VolumetricCloudsPass() { profilingSampler = new ProfilingSampler("Xianxia Volumetric Clouds"); }
            public void Setup(Material mat) => _material = mat;

            private sealed class RayData
            {
                public Material mat;
                public MaterialPropertyBlock mpb;
                public TextureHandle depthTex;
                public Matrix4x4 invVP;
                public Vector4 texel, alt, look, lightning;
            }

            private sealed class DenoiseData
            {
                public Material mat;
                public MaterialPropertyBlock mpb;
                public TextureHandle inputTex;
                public TextureHandle depthTex;
                public Vector4 texel;
            }

            private sealed class CompData
            {
                public Material mat;
                public MaterialPropertyBlock mpb;
                public TextureHandle inputTex;
                public TextureHandle depthTex;
                public Vector4 texel;
                public Vector4 alt;
            }

            public override void RecordRenderGraph(RenderGraph rg, ContextContainer frameData)
            {
                if (_material == null) return;
                var res = frameData.Get<UniversalResourceData>();
                if (res.isActiveTargetBackBuffer || !res.activeColorTexture.IsValid() || !res.cameraDepthTexture.IsValid()) return;
                var camData = frameData.Get<UniversalCameraData>();

                TextureDesc half = res.activeColorTexture.GetDescriptor(rg);
                half.width = Mathf.Max(1, half.width / 2);
                half.height = Mathf.Max(1, half.height / 2);
                half.format = GraphicsFormat.R16G16B16A16_SFloat;
                half.depthBufferBits = DepthBits.None;
                half.msaaSamples = MSAASamples.None;
                half.clearBuffer = false;
                half.name = "_VolumetricCloudsHalf";
                TextureHandle cloudHalf = rg.CreateTexture(half);
                half.name = "_VolumetricCloudsSmooth";
                TextureHandle cloudSmooth = rg.CreateTexture(half);

                Vector4 texel = new Vector4(1f / half.width, 1f / half.height, half.width, half.height);
                Vector4 altParams = new Vector4(105f, 235f, 0.000022f, 2800f);
                Matrix4x4 proj = GL.GetGPUProjectionMatrix(camData.GetProjectionMatrix(0), true);
                Matrix4x4 invVP = Matrix4x4.Inverse(proj * camData.GetViewMatrix(0));

                using (var b = rg.AddRasterRenderPass<RayData>("Volumetric Clouds Raymarch", out var pd, profilingSampler))
                {
                    pd.mat = _material; pd.mpb = _mpbRay; pd.depthTex = res.cameraDepthTexture;
                    pd.invVP = invVP; pd.texel = texel;
                    pd.alt = altParams;
                    pd.look = new Vector4(0.068f, 0.015f, 0.72f, XianxiaWeatherSystem.RainDarknessFallback);
                    pd.lightning = XianxiaWeatherSystem.LightningVector;
                    b.UseTexture(pd.depthTex, AccessFlags.Read);
                    b.SetRenderAttachment(cloudHalf, 0, AccessFlags.WriteAll);
                    b.SetRenderFunc(static (RayData d, RasterGraphContext ctx) =>
                    {
                        d.mpb.Clear();
                        d.mpb.SetMatrix(IdInvVP, d.invVP);
                        d.mpb.SetVector(IdTexelSize, d.texel);
                        d.mpb.SetVector(IdAltParams, d.alt);
                        d.mpb.SetVector(IdLookParams, d.look);
                        d.mpb.SetVector(IdLightParams, d.lightning);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 0, MeshTopology.Triangles, 3, 1, d.mpb);
                    });
                }

                using (var b = rg.AddRasterRenderPass<DenoiseData>("Volumetric Clouds Denoise", out var pd, profilingSampler))
                {
                    pd.mat = _material; pd.mpb = _mpbDenoise; pd.inputTex = cloudHalf;
                    pd.depthTex = res.cameraDepthTexture; pd.texel = texel;
                    b.UseTexture(pd.inputTex, AccessFlags.Read);
                    b.UseTexture(pd.depthTex, AccessFlags.Read);
                    b.SetRenderAttachment(cloudSmooth, 0, AccessFlags.WriteAll);
                    b.SetRenderFunc(static (DenoiseData d, RasterGraphContext ctx) =>
                    {
                        d.mpb.Clear();
                        d.mpb.SetTexture(IdInputTex, d.inputTex);
                        d.mpb.SetVector(IdTexelSize, d.texel);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 1, MeshTopology.Triangles, 3, 1, d.mpb);
                    });
                }

                using (var b = rg.AddRasterRenderPass<CompData>("Volumetric Clouds Composite", out var pd, profilingSampler))
                {
                    pd.mat = _material; pd.mpb = _mpbComp; pd.inputTex = cloudSmooth;
                    pd.depthTex = res.cameraDepthTexture; pd.texel = texel; pd.alt = altParams;
                    b.UseTexture(pd.inputTex, AccessFlags.Read);
                    b.UseTexture(pd.depthTex, AccessFlags.Read);
                    b.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    b.SetRenderFunc(static (CompData d, RasterGraphContext ctx) =>
                    {
                        d.mpb.Clear();
                        d.mpb.SetTexture(IdInputTex, d.inputTex);
                        d.mpb.SetVector(IdTexelSize, d.texel);
                        d.mpb.SetVector(IdAltParams, d.alt);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 2, MeshTopology.Triangles, 3, 1, d.mpb);
                    });
                }
            }
        }
    }
}
