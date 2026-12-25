using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Bright, crisp midday lighting controller blending gently between outdoor sunlight and clear indoor rooms.
    /// </summary>
    public sealed class SpatialLightingController : MonoBehaviour
    {
        [Header("Scene Lights")]
        public Light directionalSun;
        public Light windowSpotLight;
        public Light cornerLanternLight;
        public Light exteriorDoorwayLantern;
        public Light upperFloorLanternLight;
        public FurnaceLightFlicker furnaceFlicker;

        [Header("Outdoor Midday")]
        public Color outdoorSky = new Color(0.50f, 0.68f, 0.92f);
        public Color outdoorEquator = new Color(0.66f, 0.70f, 0.75f);
        public Color outdoorGround = new Color(0.44f, 0.40f, 0.35f);
        public Color outdoorFogColor = new Color(0.76f, 0.85f, 0.93f);
        public float outdoorFogDensity = 0.0038f;
        public float outdoorSunIntensity = 1.95f;

        [Header("Indoor Bright Noon")]
        public Color indoorSky = new Color(0.40f, 0.52f, 0.70f);
        public Color indoorEquator = new Color(0.48f, 0.51f, 0.56f);
        public Color indoorGround = new Color(0.34f, 0.30f, 0.26f);
        public Color indoorFogColor = new Color(0.64f, 0.73f, 0.82f);
        public float indoorFogDensity = 0.0038f;
        public float indoorSunIntensity = 1.55f;

        [Header("Local Light Intensities (Outdoor / Indoor)")]
        public Vector2 windowSpotRange = new Vector2(2.5f, 9.0f);
        public Vector2 cornerLanternRange = new Vector2(0.4f, 1.8f);
        public Vector2 doorwayLanternRange = new Vector2(1.2f, 0.6f);
        public Vector2 upperLanternRange = new Vector2(0.4f, 2.4f);
        public Vector2 furnaceIntensityRange = new Vector2(2.4f, 3.8f);

        private void OnEnable() => ApplyBlend(0f);
        private void OnDisable() => ApplyBlend(0f);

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
            if (upperFloorLanternLight != null)
                upperFloorLanternLight.intensity = Mathf.Lerp(upperLanternRange.x, upperLanternRange.y, w);
            if (furnaceFlicker != null)
                furnaceFlicker.baseIntensity = Mathf.Lerp(furnaceIntensityRange.x, furnaceIntensityRange.y, w);
        }
    }
}
