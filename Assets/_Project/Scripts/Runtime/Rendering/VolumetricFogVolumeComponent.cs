using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Per-volume controls for raymarched Volumetric Fog &amp; Volumetric Lighting (god rays, valley mist, local light halos).
    /// </summary>
    [Serializable, VolumeComponentMenu("Xianxia/Volumetric Fog and Lighting")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class VolumetricFogVolumeComponent : VolumeComponent, IPostProcessComponent
    {
        public BoolParameter enabled = new BoolParameter(false);
        public ClampedFloatParameter density = new ClampedFloatParameter(0.0055f, 0f, 0.15f);
        public ClampedFloatParameter heightFogDensity = new ClampedFloatParameter(0.026f, 0f, 0.25f);
        public FloatParameter baseHeight = new FloatParameter(-9f);
        public ClampedFloatParameter heightFalloff = new ClampedFloatParameter(0.13f, 0.01f, 1.0f);
        public ClampedFloatParameter maxDistance = new ClampedFloatParameter(105f, 10f, 220f);
        public ClampedIntParameter stepCount = new ClampedIntParameter(40, 16, 64);
        public ClampedFloatParameter anisotropy = new ClampedFloatParameter(0.72f, -0.5f, 0.92f);
        public ClampedFloatParameter sunScatterIntensity = new ClampedFloatParameter(1.25f, 0f, 4f);
        public ClampedFloatParameter ambientScatterIntensity = new ClampedFloatParameter(0.24f, 0f, 2f);
        public ColorParameter fogTint = new ColorParameter(new Color(0.90f, 0.94f, 1.0f, 1f));
        public ClampedFloatParameter noiseStrength = new ClampedFloatParameter(0.36f, 0f, 1f);
        public ClampedFloatParameter noiseScale = new ClampedFloatParameter(0.045f, 0.005f, 0.2f);
        public ClampedFloatParameter localLightScatter = new ClampedFloatParameter(0.55f, 0f, 3f);
        public ClampedFloatParameter maxFogOpacity = new ClampedFloatParameter(0.65f, 0f, 0.98f);

        public bool IsActive() => enabled.value && (density.value > 1e-5f || heightFogDensity.value > 1e-5f);
    }
}
