using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Xianxia.Runtime;

namespace Xianxia.Editor
{
    public static class M0PipelineConfigurator
    {
        private const string RpAssetPath = "Assets/Settings/PC_RPAsset.asset";
        private const string RendererAssetPath = "Assets/Settings/PC_Renderer.asset";

        public static void ConfigureModernRasterizationPipeline()
        {
            ConfigureRenderPipelineAsset();
            ConfigureRendererAndFeatures();
            EnsureAlwaysIncludedShaders(
                "Hidden/Xianxia/URP/VolumetricClouds",
                "Hidden/Xianxia/URP/VolumetricFog",
                "Hidden/Xianxia/URP/InteractOutline",
                "Xianxia/URP/PixelFoliageLit",
                "Xianxia/URP/MeadowStylizedTerrain",
                "Xianxia/URP/InfiniteBiomeTerrain",
                "Xianxia/URP/DistantBiomeTerrain",
                "Xianxia/URP/BiomePropIndirectLit",
                "Xianxia/URP/VelvetGrassLit");
        }

        private static void EnsureAlwaysIncludedShaders(params string[] shaderNames)
        {
            var graphicsSettings = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
            if (graphicsSettings == null) return;
            var so = new SerializedObject(graphicsSettings);
            var prop = so.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null || !prop.isArray) return;

            bool changed = false;
            foreach (string shaderName in shaderNames)
            {
                Shader s = Shader.Find(shaderName);
                if (s == null) continue;
                bool exists = false;
                for (int i = 0; i < prop.arraySize; i++)
                {
                    if (prop.GetArrayElementAtIndex(i).objectReferenceValue == s)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    int idx = prop.arraySize;
                    prop.arraySize = idx + 1;
                    prop.GetArrayElementAtIndex(idx).objectReferenceValue = s;
                    changed = true;
                }
            }
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
        }

        private static void ConfigureRenderPipelineAsset()
        {
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(RpAssetPath);
            if (urp == null) return;

            urp.supportsHDR = true;
            urp.msaaSampleCount = 2;
            urp.shadowDistance = 75f;
            urp.supportsCameraDepthTexture = true;
            urp.supportsCameraOpaqueTexture = false;
            urp.useSRPBatcher = true;

            var so = new SerializedObject(urp);
            SetInt(so, "m_HDRColorBufferPrecision", 0);
            SetInt(so, "m_ColorGradingMode", 1);
            SetInt(so, "m_MainLightShadowmapResolution", 4096);
            SetInt(so, "m_AdditionalLightsShadowmapResolution", 2048);
            SetInt(so, "m_SoftShadowQuality", 3);
            SetInt(so, "m_ReflectionProbeBlending", 1);
            SetInt(so, "m_ReflectionProbeBoxProjection", 1);
            SetInt(so, "m_ReflectionProbeAtlas", 1);
            SetInt(so, "m_SupportScreenSpaceLensFlare", 1);
            SetFloat(so, "m_ShadowDepthBias", 0.04f);
            SetFloat(so, "m_ShadowNormalBias", 0.25f);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(urp);
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureRendererAndFeatures()
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null) return;

            var so = new SerializedObject(rendererData);
            SetInt(so, "m_RenderingMode", 2);
            SetInt(so, "m_DepthPrimingMode", 1);
            SetBool(so, "m_UseNativeRenderPass", true);
            so.ApplyModifiedPropertiesWithoutUndo();

            EnsureRendererFeature(rendererData, typeof(ScreenSpaceAmbientOcclusion));

            var ssShadowsType = typeof(UniversalRendererData).Assembly.GetType(
                "UnityEngine.Rendering.Universal.ScreenSpaceShadows");
            if (ssShadowsType != null)
                EnsureRendererFeature(rendererData, ssShadowsType);
            else
                Debug.LogWarning("M0PipelineConfigurator: ScreenSpaceShadows type not found.");

            var ssrFeature = EnsureRendererFeature(
                rendererData, typeof(ScreenSpaceReflectionRendererFeature)) as ScreenSpaceReflectionRendererFeature;
            if (ssrFeature != null)
            {
                ssrFeature.afterOpaque = false;
                EditorUtility.SetDirty(ssrFeature);
            }

            var cloudFeature = EnsureRendererFeature(
                rendererData, typeof(XianxiaVolumetricCloudsFeature)) as XianxiaVolumetricCloudsFeature;
            if (cloudFeature != null)
            {
                cloudFeature.shader = Shader.Find("Hidden/Xianxia/URP/VolumetricClouds");
                EditorUtility.SetDirty(cloudFeature);
            }

            var volFeature = EnsureRendererFeature(
                rendererData, typeof(XianxiaVolumetricFogFeature)) as XianxiaVolumetricFogFeature;
            if (volFeature != null)
            {
                volFeature.shader = Shader.Find("Hidden/Xianxia/URP/VolumetricFog");
                EditorUtility.SetDirty(volFeature);
            }

            var outlineFeature = EnsureRendererFeature(
                rendererData, typeof(XianxiaInteractOutlineFeature)) as XianxiaInteractOutlineFeature;
            if (outlineFeature != null)
            {
                outlineFeature.shader = Shader.Find("Hidden/Xianxia/URP/InteractOutline");
                EditorUtility.SetDirty(outlineFeature);
            }

            EditorUtility.SetDirty(rendererData);
            rendererData.SetDirty();
            AssetDatabase.SaveAssets();
        }

        private static ScriptableRendererFeature EnsureRendererFeature(UniversalRendererData data, Type featureType)
        {
            foreach (var existing in data.rendererFeatures)
            {
                if (existing != null && existing.GetType() == featureType)
                {
                    existing.SetActive(true);
                    EditorUtility.SetDirty(existing);
                    return existing;
                }
            }

            var feature = ScriptableObject.CreateInstance(featureType) as ScriptableRendererFeature;
            if (feature == null)
            {
                Debug.LogError($"M0PipelineConfigurator: Failed to instantiate {featureType.FullName}");
                return null;
            }

            feature.name = featureType.Name;
            feature.SetActive(true);
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.SaveAssets();

            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

            var so = new SerializedObject(data);
            var listProp = so.FindProperty("m_RendererFeatures");
            var mapProp = so.FindProperty("m_RendererFeatureMap");
            int idx = listProp.arraySize;
            listProp.arraySize = idx + 1;
            listProp.GetArrayElementAtIndex(idx).objectReferenceValue = feature;
            mapProp.arraySize = idx + 1;
            mapProp.GetArrayElementAtIndex(idx).longValue = localId;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            return feature;
        }

        public static void ConfigureGtaoOverride(
            ScreenSpaceAmbientOcclusionVolumeOverride gtao,
            float intensity, float radius, float directLighting, int minPx, float falloff)
        {
            var so = new SerializedObject(gtao);
            SetParamEnum(so, "m_Mode", (int)ScreenSpaceAmbientOcclusionMode.GTAO);
            SetParamEnum(so, "m_Quality", (int)ScreenSpaceAmbientOcclusionQuality.High);
            SetParamFloat(so, "m_Intensity", intensity);
            SetParamFloat(so, "m_Radius", radius);
            SetParamFloat(so, "m_DirectLightingStrength", directLighting);
            SetParamFloat(so, "m_FalloffDistance", falloff);
            SetParamInt(so, "m_MinimumRadiusInPixels", minPx);
            SetParamBool(so, "m_AfterOpaque", false);
            SetParamBool(so, "m_UseComputeShader", true);
            SetParamEnum(so, "m_DepthSampling", (int)ScreenSpaceAmbientOcclusionDepthSampling.DepthPyramid);
            SetParamEnum(so, "m_SpatialFilter", (int)ScreenSpaceAmbientOcclusionSpatialFilter.Bilateral);
            SetParamBool(so, "m_TemporalFilter", true);
            SetParamFloat(so, "m_GhostingMitigation", 0.65f);
            SetParamFloat(so, "m_HistoryLength", 0.85f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gtao);
        }

        public static void ConfigureSsrOverride(
            ScreenSpaceReflectionVolumeSettings ssr,
            float strength, float minSmooth, float fadeStart, bool reflectSky = false)
        {
            ssr.mode.overrideState = true;
            ssr.mode.value = ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly;
            ssr.reflectionStrength.overrideState = true;
            ssr.reflectionStrength.value = strength;
            ssr.resolution.overrideState = true;
            ssr.resolution.value = ScreenSpaceReflectionVolumeSettings.Resolution.Half;
            ssr.upscalingMethod.overrideState = true;
            ssr.upscalingMethod.value = ScreenSpaceReflectionVolumeSettings.UpscalingMethod.Bilateral;
            ssr.marchingMethod.overrideState = true;
            ssr.marchingMethod.value = ScreenSpaceReflectionVolumeSettings.MarchingMethod.Hierarchical;
            ssr.maxRaySteps.overrideState = true;
            ssr.maxRaySteps.value = 64;
            ssr.hitRefinementSteps.overrideState = true;
            ssr.hitRefinementSteps.value = 5;
            ssr.objectThickness.overrideState = true;
            ssr.objectThickness.value = 0.05f;
            ssr.finalThicknessMultiplier.overrideState = true;
            ssr.finalThicknessMultiplier.value = 0.16f;
            ssr.roughnessFilter.overrideState = true;
            ssr.roughnessFilter.value = ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.GaussianBlur;
            ssr.contactHardeningScale.overrideState = true;
            ssr.contactHardeningScale.value = 0.45f;
            ssr.contactDistanceBias.overrideState = true;
            ssr.contactDistanceBias.value = 0.35f;
            ssr.minimumSmoothness.overrideState = true;
            ssr.minimumSmoothness.value = minSmooth;
            ssr.smoothnessFadeStart.overrideState = true;
            ssr.smoothnessFadeStart.value = fadeStart;
            ssr.screenEdgeFadeDistance.overrideState = true;
            ssr.screenEdgeFadeDistance.value = 0.18f;
            ssr.reflectSky.overrideState = true;
            ssr.reflectSky.value = reflectSky;
            ssr.temporalFiltering.overrideState = true;
            ssr.temporalFiltering.value = true;
            ssr.baseBlendFactor.overrideState = true;
            ssr.baseBlendFactor.value = 0.88f;
            EditorUtility.SetDirty(ssr);
        }

        public static void ConfigureLensFlareOverride(ScreenSpaceLensFlare flare, float intensity)
        {
            flare.intensity.overrideState = true;
            flare.intensity.value = intensity;
            flare.firstFlareIntensity.overrideState = true;
            flare.firstFlareIntensity.value = 0.55f;
            flare.secondaryFlareIntensity.overrideState = true;
            flare.secondaryFlareIntensity.value = 0.30f;
            flare.warpedFlareIntensity.overrideState = true;
            flare.warpedFlareIntensity.value = 0.20f;
            flare.streaksIntensity.overrideState = true;
            flare.streaksIntensity.value = 0.14f;
            flare.streaksThreshold.overrideState = true;
            flare.streaksThreshold.value = 0.65f;
            flare.chromaticAberrationIntensity.overrideState = true;
            flare.chromaticAberrationIntensity.value = 0.18f;
            flare.bloomMip.overrideState = true;
            flare.bloomMip.value = 1;
            EditorUtility.SetDirty(flare);
        }

        public static void ConfigureVolumetricFogOverride(
            VolumetricFogVolumeComponent vol,
            float density, float heightDensity, float baseHeight, float heightFalloff,
            float maxDist, int steps, float anisotropy, float sunScatter,
            float ambientScatter, float noiseStrength, float localScatter, float maxOpacity,
            Color? fogTint = null)
        {
            vol.enabled.overrideState = true; vol.enabled.value = true;
            vol.density.overrideState = true; vol.density.value = density;
            vol.heightFogDensity.overrideState = true; vol.heightFogDensity.value = heightDensity;
            vol.baseHeight.overrideState = true; vol.baseHeight.value = baseHeight;
            vol.heightFalloff.overrideState = true; vol.heightFalloff.value = heightFalloff;
            vol.maxDistance.overrideState = true; vol.maxDistance.value = maxDist;
            vol.stepCount.overrideState = true; vol.stepCount.value = steps;
            vol.anisotropy.overrideState = true; vol.anisotropy.value = anisotropy;
            vol.sunScatterIntensity.overrideState = true; vol.sunScatterIntensity.value = sunScatter;
            vol.ambientScatterIntensity.overrideState = true; vol.ambientScatterIntensity.value = ambientScatter;
            vol.fogTint.overrideState = true; vol.fogTint.value = fogTint ?? new Color(0.86f, 0.94f, 1.0f, 1f);
            vol.noiseStrength.overrideState = true; vol.noiseStrength.value = noiseStrength;
            vol.noiseScale.overrideState = true; vol.noiseScale.value = 0.045f;
            vol.localLightScatter.overrideState = true; vol.localLightScatter.value = localScatter;
            vol.maxFogOpacity.overrideState = true; vol.maxFogOpacity.value = maxOpacity;
            EditorUtility.SetDirty(vol);
        }

        public static ReflectionProbe BuildSceneProbes(Transform pavilion)
        {
            CreateReflectionProbe("Pavilion_F0_ReflectionProbe", pavilion,
                new Vector3(0f, 1.8f, 0f), new Vector3(8.4f, 3.6f, 7.4f), 1.2f, 2, false);
            CreateReflectionProbe("Pavilion_F1_ReflectionProbe", pavilion,
                new Vector3(0f, 5.0f, 0f), new Vector3(8.4f, 3.4f, 7.4f), 1.0f, 2, false);
            Transform courtyardParent = pavilion.parent != null ? pavilion.parent : pavilion;
            ReflectionProbe courtyardProbe = CreateReflectionProbe("Courtyard_ReflectionProbe", courtyardParent,
                new Vector3(0f, 2.5f, -2.0f), new Vector3(28f, 12f, 28f), 3.0f, 1, true);

            var lpgGo = new GameObject("Pavilion_LightProbeGroup");
            lpgGo.transform.SetParent(pavilion, false);
            var lpg = lpgGo.AddComponent<LightProbeGroup>();
            var positions = new Vector3[54];
            int idx = 0;
            float[] inX = { -3.0f, 0.0f, 3.0f };
            float[] inZ = { -2.5f, 0.0f, 2.5f };
            float[] inY = { 0.6f, 2.3f, 4.0f, 5.6f };
            foreach (float y in inY)
                foreach (float z in inZ)
                    foreach (float x in inX)
                        positions[idx++] = new Vector3(x, y, z);

            float[] outX = { -7.5f, 0.0f, 7.5f };
            float[] outZ = { -7.5f, -4.5f, 6.5f };
            float[] outY = { 0.8f, 3.2f };
            foreach (float y in outY)
                foreach (float z in outZ)
                    foreach (float x in outX)
                        positions[idx++] = new Vector3(x, y, z);
            lpg.probePositions = positions;
            return courtyardProbe;
        }

        private static ReflectionProbe CreateReflectionProbe(
            string name, Transform parent, Vector3 localPos, Vector3 size, float blendDistance, int importance, bool dynamicWeather)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = dynamicWeather ? ReflectionProbeRefreshMode.ViaScripting : ReflectionProbeRefreshMode.OnAwake;
            rp.timeSlicingMode = dynamicWeather ? ReflectionProbeTimeSlicingMode.IndividualFaces : ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            rp.hdr = true;
            rp.boxProjection = true;
            rp.resolution = 256;
            rp.size = size;
            rp.blendDistance = blendDistance;
            rp.importance = importance;
            return rp;
        }

        private static void SetInt(SerializedObject so, string name, int value)
        {
            var p = so.FindProperty(name);
            if (p != null) p.intValue = value;
        }

        private static void SetFloat(SerializedObject so, string name, float value)
        {
            var p = so.FindProperty(name);
            if (p != null) p.floatValue = value;
        }

        private static void SetBool(SerializedObject so, string name, bool value)
        {
            var p = so.FindProperty(name);
            if (p != null) p.boolValue = value;
        }

        private static void SetParamEnum(SerializedObject so, string name, int value)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            p.FindPropertyRelative("m_OverrideState").boolValue = true;
            p.FindPropertyRelative("m_Value").enumValueIndex = value;
        }

        private static void SetParamFloat(SerializedObject so, string name, float value)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            p.FindPropertyRelative("m_OverrideState").boolValue = true;
            p.FindPropertyRelative("m_Value").floatValue = value;
        }

        private static void SetParamInt(SerializedObject so, string name, int value)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            p.FindPropertyRelative("m_OverrideState").boolValue = true;
            p.FindPropertyRelative("m_Value").intValue = value;
        }

        private static void SetParamBool(SerializedObject so, string name, bool value)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            p.FindPropertyRelative("m_OverrideState").boolValue = true;
            p.FindPropertyRelative("m_Value").boolValue = value;
        }
    }
}
