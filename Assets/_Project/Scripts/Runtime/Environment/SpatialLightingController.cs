using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Smoothly blends ambient lighting, fog, sun, window spotlight, and lanterns
    /// between golden-dusk 3D outdoors and moody high-contrast indoor diorama darkness.
    /// </summary>
    public sealed class SpatialLightingController : MonoBehaviour
    {
        [Header("Scene Lights")]
        public Light directionalSun;
        public Light windowSpotLight;
        public Light cornerLanternLight;
        public Light exteriorDoorwayLantern;
        public FurnaceLightFlicker furnaceFlicker;

        [Header("Outdoor Golden Dusk")]
        public Color outdoorSky = new Color(0.44f, 0.48f, 0.60f);
        public Color outdoorEquator = new Color(0.50f, 0.44f, 0.38f);
        public Color outdoorGround = new Color(0.26f, 0.22f, 0.19f);
        public Color outdoorFogColor = new Color(0.62f, 0.58f, 0.54f);
        public float outdoorFogDensity = 0.009f;
        public float outdoorSunIntensity = 1.50f;

        [Header("Indoor Scenery-Preserving Focus")]
        public Color indoorSky = new Color(0.24f, 0.28f, 0.38f);
        public Color indoorEquator = new Color(0.22f, 0.21f, 0.24f);
        public Color indoorGround = new Color(0.13f, 0.11f, 0.10f);
        public Color indoorFogColor = new Color(0.38f, 0.37f, 0.40f);
        public float indoorFogDensity = 0.009f;
        public float indoorSunIntensity = 0.95f;

        [Header("Local Light Intensities (Outdoor / Indoor)")]
        public Vector2 windowSpotRange = new Vector2(1.5f, 12.5f);
        public Vector2 cornerLanternRange = new Vector2(0.6f, 2.2f);
        public Vector2 doorwayLanternRange = new Vector2(4.2f, 1.8f);
        public Vector2 furnaceIntensityRange = new Vector2(2.8f, 5.6f);

        private void OnEnable()
        {
            ApplyBlend(0f);
        }

        private void OnDisable()
        {
            ApplyBlend(0f);
        }

        public void ApplyBlend(float indoorWeight)
        {
            float w = Mathf.Clamp01(indoorWeight);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(outdoorSky, indoorSky, w);
            RenderSettings.ambientEquatorColor = Color.Lerp(outdoorEquator, indoorEquator, w);
            RenderSettings.ambientGroundColor = Color.Lerp(outdoorGround, indoorGround, w);
            RenderSettings.fogColor = Color.Lerp(outdoorFogColor, indoorFogColor, w);
            RenderSettings.fogDensity = Mathf.Lerp(outdoorFogDensity, indoorFogDensity, w);

            if (directionalSun != null)
                directionalSun.intensity = Mathf.Lerp(outdoorSunIntensity, indoorSunIntensity, w);
            if (windowSpotLight != null)
                windowSpotLight.intensity = Mathf.Lerp(windowSpotRange.x, windowSpotRange.y, w);
            if (cornerLanternLight != null)
                cornerLanternLight.intensity = Mathf.Lerp(cornerLanternRange.x, cornerLanternRange.y, w);
            if (exteriorDoorwayLantern != null)
                exteriorDoorwayLantern.intensity = Mathf.Lerp(doorwayLanternRange.x, doorwayLanternRange.y, w);
            if (furnaceFlicker != null)
                furnaceFlicker.baseIntensity = Mathf.Lerp(furnaceIntensityRange.x, furnaceIntensityRange.y, w);
        }
    }
}
