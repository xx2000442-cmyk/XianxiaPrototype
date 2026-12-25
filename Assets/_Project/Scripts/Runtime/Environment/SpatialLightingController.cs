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
        public Color outdoorSky = new Color(0.42f, 0.44f, 0.56f);
        public Color outdoorEquator = new Color(0.48f, 0.40f, 0.34f);
        public Color outdoorGround = new Color(0.22f, 0.17f, 0.14f);
        public Color outdoorFogColor = new Color(0.57f, 0.51f, 0.46f);
        public float outdoorFogDensity = 0.011f;
        public float outdoorSunIntensity = 1.55f;

        [Header("Indoor Dark Diorama")]
        public Color indoorSky = new Color(0.055f, 0.068f, 0.105f);
        public Color indoorEquator = new Color(0.042f, 0.044f, 0.058f);
        public Color indoorGround = new Color(0.030f, 0.022f, 0.020f);
        public Color indoorFogColor = new Color(0.012f, 0.013f, 0.018f);
        public float indoorFogDensity = 0.002f;
        public float indoorSunIntensity = 0.42f;

        [Header("Local Light Intensities (Outdoor / Indoor)")]
        public Vector2 windowSpotRange = new Vector2(1.0f, 18.0f);
        public Vector2 cornerLanternRange = new Vector2(0.8f, 2.6f);
        public Vector2 doorwayLanternRange = new Vector2(4.8f, 0.25f);
        public Vector2 furnaceIntensityRange = new Vector2(3.2f, 6.8f);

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
