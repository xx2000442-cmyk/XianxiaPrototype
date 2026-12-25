using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Xianxia.Runtime
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class InteractableHighlightRegistry
    {
        public static readonly List<Renderer> Targets = new List<Renderer>(8);
        public static Color HighlightColor = new Color(1.0f, 0.86f, 0.36f, 1.0f);
        public static int Count => Targets.Count;

        public static void SetTargets(Renderer[] renderers, Color color)
        {
            Targets.Clear();
            HighlightColor = color;
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) Targets.Add(renderers[i]);
        }

        public static void Clear() => Targets.Clear();
    }

    /// <summary>
    /// URP 17.7 Render Graph outline highlight for focused interactive objects (herbs &amp; furnace).
    /// Zero frame cost when no target is focused.
    /// </summary>
    [DisallowMultipleRendererFeature("Xianxia Interact Outline")]
    public sealed class XianxiaInteractOutlineFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader m_Shader;

        private Material m_Material;
        private OutlinePass m_Pass;

        public Shader shader
        {
            get => m_Shader;
            set => m_Shader = value;
        }

        public override void Create()
        {
            if (m_Shader == null) m_Shader = Shader.Find("Hidden/Xianxia/URP/InteractOutline");
            if (m_Material != null) CoreUtils.Destroy(m_Material);
            if (m_Shader != null) m_Material = CoreUtils.CreateEngineMaterial(m_Shader);
            m_Pass = new OutlinePass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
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
            if (m_Material == null || InteractableHighlightRegistry.Count == 0) return;
            var cameraData = renderingData.cameraData;
            if (UniversalRenderer.IsOffscreenDepthTexture(ref cameraData)) return;
            if (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView) return;
            m_Pass.Setup(m_Material);
            renderer.EnqueuePass(m_Pass);
        }

        private sealed class OutlinePass : ScriptableRenderPass
        {
            private static readonly int OutlineMaskTexId = Shader.PropertyToID("_OutlineMaskTex");
            private static readonly int OutlineTexelSizeId = Shader.PropertyToID("_OutlineTexelSize");
            private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
            private static readonly int OutlineBaseMapId = Shader.PropertyToID("_OutlineBaseMap");
            private static readonly int OutlineAlphaClipId = Shader.PropertyToID("_OutlineAlphaClip");
            private static readonly int OutlineCutoffId = Shader.PropertyToID("_OutlineCutoff");
            private static readonly int OutlineUvRectId = Shader.PropertyToID("_OutlineUvRect");
            private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
            private static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
            private static readonly int AlphaClipId = Shader.PropertyToID("_AlphaClip");
            private static readonly int SpriteUvRectId = Shader.PropertyToID("_SpriteUvRect");

            private readonly MaterialPropertyBlock _mpbComposite = new MaterialPropertyBlock();
            private Material _material;

            public OutlinePass()
            {
                profilingSampler = new ProfilingSampler("Xianxia Interact Outline");
            }

            public void Setup(Material material) => _material = material;

            private sealed class MaskPassData
            {
                public Material material;
                public TextureHandle maskTex;
            }

            private sealed class CompositePassData
            {
                public Material material;
                public MaterialPropertyBlock mpb;
                public TextureHandle maskTex;
                public Vector4 texelSize;
                public Color outlineColor;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (_material == null || InteractableHighlightRegistry.Count == 0) return;
                var resourceData = frameData.Get<UniversalResourceData>();
                if (resourceData.isActiveTargetBackBuffer || !resourceData.activeColorTexture.IsValid()) return;

                TextureDesc maskDesc = resourceData.activeColorTexture.GetDescriptor(renderGraph);
                maskDesc.format = GraphicsFormat.R8_UNorm;
                maskDesc.depthBufferBits = DepthBits.None;
                maskDesc.msaaSamples = MSAASamples.None;
                maskDesc.clearBuffer = true;
                maskDesc.clearColor = Color.clear;
                maskDesc.name = "_InteractOutlineMask";
                TextureHandle maskTex = renderGraph.CreateTexture(maskDesc);
                Vector4 texelSize = new Vector4(1f / Mathf.Max(1, maskDesc.width), 1f / Mathf.Max(1, maskDesc.height), maskDesc.width, maskDesc.height);

                using (var builder = renderGraph.AddUnsafePass<MaskPassData>("Interact Outline Mask", out var pd, profilingSampler))
                {
                    pd.material = _material;
                    pd.maskTex = maskTex;
                    builder.AllowGlobalStateModification(true);
                    if (resourceData.cameraDepthTexture.IsValid())
                        builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
                    builder.UseTexture(maskTex, AccessFlags.Write);
                    builder.SetRenderFunc(static (MaskPassData data, UnsafeGraphContext ctx) =>
                    {
                        var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                        cmd.SetRenderTarget(data.maskTex);
                        cmd.ClearRenderTarget(false, true, Color.clear);
                        var list = InteractableHighlightRegistry.Targets;
                        for (int i = 0; i < list.Count; i++)
                        {
                            var r = list[i];
                            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                                continue;

                            Material srcMat = r.sharedMaterial;
                            bool useAlphaClip = false;
                            Texture baseTex = Texture2D.whiteTexture;
                            float cutoff = 0.5f;
                            Vector4 uvRect = new Vector4(0f, 0f, 1f, 1f);

                            if (srcMat != null && srcMat.HasProperty(BaseMapId))
                            {
                                bool matClips = srcMat.IsKeywordEnabled("_ALPHATEST_ON")
                                    || (srcMat.HasProperty(AlphaClipId) && srcMat.GetFloat(AlphaClipId) > 0.5f)
                                    || srcMat.renderQueue == (int)RenderQueue.AlphaTest;
                                Texture t = srcMat.GetTexture(BaseMapId);
                                if (matClips && t != null)
                                {
                                    useAlphaClip = true;
                                    baseTex = t;
                                    if (srcMat.HasProperty(CutoffId)) cutoff = srcMat.GetFloat(CutoffId);
                                    if (srcMat.HasProperty(SpriteUvRectId)) uvRect = srcMat.GetVector(SpriteUvRectId);
                                }
                            }

                            cmd.SetGlobalTexture(OutlineBaseMapId, baseTex);
                            cmd.SetGlobalFloat(OutlineAlphaClipId, useAlphaClip ? 1f : 0f);
                            cmd.SetGlobalFloat(OutlineCutoffId, cutoff);
                            cmd.SetGlobalVector(OutlineUvRectId, uvRect);
                            cmd.DrawRenderer(r, data.material, 0, 0);
                        }
                        cmd.SetGlobalFloat(OutlineAlphaClipId, 0f);
                    });
                }

                using (var builder = renderGraph.AddRasterRenderPass<CompositePassData>("Interact Outline Composite", out var pd, profilingSampler))
                {
                    pd.material = _material;
                    pd.mpb = _mpbComposite;
                    pd.maskTex = maskTex;
                    pd.texelSize = texelSize;
                    pd.outlineColor = InteractableHighlightRegistry.HighlightColor;

                    builder.UseTexture(maskTex, AccessFlags.Read);
                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc(static (CompositePassData data, RasterGraphContext ctx) =>
                    {
                        data.mpb.Clear();
                        data.mpb.SetTexture(OutlineMaskTexId, data.maskTex);
                        data.mpb.SetVector(OutlineTexelSizeId, data.texelSize);
                        data.mpb.SetColor(OutlineColorId, data.outlineColor);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.material, 1, MeshTopology.Triangles, 3, 1, data.mpb);
                    });
                }
            }
        }
    }
}
