using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Xianxia.Runtime;

namespace Xianxia.Editor
{
    public static class M0YardSceneBuilder
    {
        private const string RootDir = "Assets/_Project";
        private const string TexDir = RootDir + "/Art/Textures";
        private const string MatDir = RootDir + "/Art/Materials";
        private const string VolDir = RootDir + "/Settings/Volumes";
        private const string ScenePath = RootDir + "/Scenes/CliffAlchemyYard.unity";

        [MenuItem("Xianxia/M0/Build Cliff Alchemy Yard Scene")]
        public static string BuildCliffAlchemyYardScene()
        {
            Directory.CreateDirectory(TexDir);
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(VolDir);
            Directory.CreateDirectory(RootDir + "/Scenes");
            AssetDatabase.Refresh();

            EnsureUrpHdrAndShadows();
            var mats = CreateMaterials();
            var profiles = CreateVolumeProfiles();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Light sun = SetupLightingAndEnvironment();

            Transform envRoot = new GameObject("Environment").transform;
            InfiniteTerrainManager infTerrain = BuildCliffAndDistantMountains(envRoot, mats.stone);
            FluidWindFieldController windCtrl = M3InkFoliageBuilder.BuildAll(envRoot, null, mats.wallCap);
            Light[] scenicLights = M0LandmarkPropsBuilder.BuildAll(
                envRoot, null, mats.stone, mats.wood, mats.wallCap,
                mats.wallPlaster, mats.roof, mats.emissiveCore, mats.bambooPole);

            var pavilion = BuildAlchemyPavilion(envRoot, mats);
            var props = BuildInteriorProps(pavilion.root, mats);
            var f1Built = M0SecondFloorBuilder.Build(pavilion.root, mats.wood, mats.wallPlaster, mats.wallCap, mats.roof, mats.herbCabinet, mats.crate, mats.lanternPaper, mats.studyDesk, mats.meditationMat);
            SpatialLightingController lightingCtrl = BuildAtmosphereLights(pavilion.root, sun, props.furnace, f1Built.upperLantern, f1Built.upperWindowSpot, mats.wallCap, mats.lanternPaper);
            lightingCtrl.exteriorScenicLights = scenicLights;
            var f0Slabs = pavilion.floor0Slabs;
            var f0NorthU = pavilion.floor0NorthU;
            var f0WestU = pavilion.floor0WestU;
            var f0EastU = pavilion.floor0EastU;
            var f0Furn = props.furnRenderers;
            M2NanoBananaRoomBuilder.ApplyToPavilion(pavilion.root, ref f0Slabs, ref f0NorthU, ref f0WestU, ref f0EastU, ref f0Furn, mats.pixelCultivatorMat);
            pavilion.floorLayer.roofRenderers = f1Built.roof;
            pavilion.floorLayer.floors = new[]
            {
                new FloorLevelData
                {
                    floorSlabRenderers = f0Slabs,
                    baseWallRenderers = pavilion.floor0Bases,
                    furnitureRenderers = f0Furn,
                    southUpperWallRenderers = pavilion.floor0SouthU,
                    northUpperWallRenderers = f0NorthU,
                    eastUpperWallRenderers = f0EastU,
                    westUpperWallRenderers = f0WestU
                },
                f1Built.floor1
            };
            var playerRefs = BuildCultivatorPlayer(mats.cultivator, mats.wallPlaster, mats.wallCap, mats.bronze, mats.roof, mats.spiritSwordMat, mats.pixelCultivatorMat);

            var rigRefs = BuildCameraAndVolumes(playerRefs.root, props.furnace, profiles);
            rigRefs.rig.playerController = playerRefs.controller;
            rigRefs.rig.lightingController = lightingCtrl;
            playerRefs.controller.cameraRig = rigRefs.rig;
            playerRefs.controller.furnaceTarget = props.furnace;
            if (windCtrl != null) { windCtrl.followTarget = playerRefs.root; windCtrl.cultivator = playerRefs.controller; }
            var drakeCtrl = SpawnHexapodDrake(envRoot, null, playerRefs.root, playerRefs.controller, windCtrl);
            WireFlightAudioAndSlash(playerRefs.root.gameObject, playerRefs.controller, rigRefs.rig, windCtrl, drakeCtrl);
            ReflectionProbe courtyardProbe = M0PipelineConfigurator.BuildSceneProbes(pavilion.root);
            BuildWeatherSystem(envRoot, windCtrl, lightingCtrl, rigRefs.rig, rigRefs.weatherVol, courtyardProbe, playerRefs.root);
            if (playerRefs.visual != null) playerRefs.visual.cameraRig = rigRefs.rig;

            IndoorZoneTrigger trigger = BuildIndoorTrigger(pavilion.root, pavilion.floorLayer, rigRefs.rig, rigRefs.globals, playerRefs.controller, props.furnace);
            M1AlchemySceneBuilder.Build(envRoot, null, props.furnace, playerRefs.controller, mats.stone);
            if (infTerrain != null)
            {
                infTerrain.followTarget = playerRefs.root;
                infTerrain.cameraRig = rigRefs.rig;
                infTerrain.velvetGrass = Object.FindAnyObjectByType<VelvetGrassFieldRenderer>();
                infTerrain.fluidWind = windCtrl;
                var hud = Object.FindAnyObjectByType<AlchemyHudView>();
                if (hud != null) hud.infiniteTerrain = infTerrain;
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return $"Built '{ScenePath}' | Trigger={trigger != null} |HDR={UniversalRenderPipeline.asset?.supportsHDR}";
        }

        private static void EnsureUrpHdrAndShadows()
        {
            M0PipelineConfigurator.ConfigureModernRasterizationPipeline();
        }

        private static Light SetupLightingAndEnvironment()
        {
            GameObject sunGo = new GameObject("Sun_DirectionalLight");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.975f, 0.925f);
            sun.intensity = 1.95f;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.22f;
            sunGo.transform.rotation = Quaternion.Euler(54f, -38f, 0f);

            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                Material skyMat = SaveOrLoadMat(MatDir + "/Mat_XianxiaNoonSky.mat", skyShader);
                skyMat.SetFloat("_SunSize", 0.035f);
                skyMat.SetFloat("_SunSizeConvergence", 7f);
                skyMat.SetFloat("_AtmosphereThickness", 0.72f);
                skyMat.SetColor("_SkyTint", new Color(0.50f, 0.52f, 0.55f));
                skyMat.SetColor("_GroundColor", new Color(0.58f, 0.66f, 0.76f));
                skyMat.SetFloat("_Exposure", 1.28f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.68f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.66f, 0.70f, 0.75f);
            RenderSettings.ambientGroundColor = new Color(0.44f, 0.40f, 0.35f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.75f, 0.86f, 0.96f);
            RenderSettings.fogDensity = 0.0014f;
            RenderSettings.defaultReflectionResolution = 256;
            DynamicGI.UpdateEnvironment();
            return sun;
        }

        private struct MaterialSet
        {
            public Material stone, wood, wallPlaster, wallCap, roof, cliff, mountain;
            public Material bamboo, bambooPole, bronze, emissiveCore, cultivator, lightBeam, herbCabinet, crate;
            public Material lanternPaper, spiritSwordMat, studyDesk, meditationMat, pixelCultivatorMat;
        }

        private struct VolumeProfileSet
        {
            public VolumeProfile outdoor, indoor, flight, weather;
        }

        private static MaterialSet CreateMaterials()
        {
            Shader cutShader = Shader.Find("Xianxia/URP/SharpBilinearCutawayLit");
            if (cutShader == null) throw new System.Exception("Missing shader Xianxia/URP/SharpBilinearCutawayLit");

            MaterialSet m;
            // M0 clean architectural whitebox palette (zero procedural noise textures).
            // Exterior surfaces receive gentle focal dimming (~56%) indoors while staying readable.
            m.stone = MakeMat("Mat_StoneTile", cutShader, null, new Color(0.82f, 0.80f, 0.77f), 0.28f, 0f, false, false, 1.0f, Vector2.one);
            m.roof = MakeMat("Mat_RoofTile", cutShader, null, new Color(0.29f, 0.35f, 0.42f), 0.36f, 0.05f, false, false, 1.0f, Vector2.one);
            m.cliff = MakeMat("Mat_CliffRock", cutShader, null, new Color(0.52f, 0.56f, 0.61f), 0.08f, 0f, false, false, 1.0f, Vector2.one);
            m.mountain = MakeMat("Mat_MountainHLOD", cutShader, null, new Color(0.54f, 0.63f, 0.72f), 0.05f, 0f, false, false, 1.0f, Vector2.one);
            m.bamboo = MakeMat("Mat_BambooLeaf", cutShader, null, new Color(0.39f, 0.58f, 0.37f), 0.14f, 0f, true, false, 1.0f, Vector2.one);
            m.bambooPole = MakeMat("Mat_BambooPole", cutShader, null, new Color(0.33f, 0.50f, 0.31f), 0.20f, 0f, true, false, 1.0f, Vector2.one);

            // Curated low-noise pixel-art interiors (Back to the Dawn aesthetic); exterior stays clean 3D.
            Texture2D woodTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_InteriorWoodFloor.png", M2PixelInteriorTex.CreateWoodFloor(), false);
            Texture2D plasterTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_InteriorWallPlaster.png", M2PixelInteriorTex.CreateWainscotPlaster(), false);
            Texture2D wallCapTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_PixelWallCap.png", M2PixelInteriorTex.CreateWallCap(), false);
            Texture2D cabTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_PixelHerbCabinet.png", M2PixelPropTex.CreateHerbCabinet(), false);
            Texture2D crateTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_PixelCrate.png", M2PixelPropTex.CreateCrate(), false);
            Texture2D deskTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_PixelStudyDesk.png", M2PixelPropTex.CreateStudyDesk(), false);
            Texture2D matTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_PixelMeditationMat.png", M2PixelPropTex.CreateMeditationMat(), false);
            Texture2D sheetTex = M2PixelInteriorTex.SavePixelTex(TexDir + "/Tex_CultivatorPixelSheet.png", M2PixelCultivatorSheet.CreateSpriteSheet(), true);

            m.wood = MakeMat("Mat_WoodFloor", cutShader, woodTex, Color.white, 0.62f, 0f, false, false, 0f, new Vector2(4f, 3.5f));
            m.wood.SetFloat("_PixelSpecularSteps", 3f);
            m.wood.SetFloat("_PixelSpecularStrength", 0.24f);
            m.wood.SetFloat("_PixelSpecularPower", 26f);
            EditorUtility.SetDirty(m.wood);
            m.wallPlaster = MakeMat("Mat_WallPlaster", cutShader, plasterTex, Color.white, 0.14f, 0f, false, false, 0f, new Vector2(2f, 1f));
            m.wallCap = MakeMat("Mat_WallCap", cutShader, null, new Color(0.20f, 0.22f, 0.25f), 0.30f, 0f, false, false, 0f, Vector2.one);
            m.bronze = MakeMat("Mat_FurnaceBronze", cutShader, null, new Color(0.46f, 0.36f, 0.26f), 0.72f, 0.82f, false, false, 0f, Vector2.one);
            m.herbCabinet = MakeMat("Mat_HerbCabinet", cutShader, cabTex, Color.white, 0.30f, 0f, false, false, 0f, Vector2.one);
            m.crate = MakeMat("Mat_Crate", cutShader, crateTex, Color.white, 0.22f, 0f, false, false, 0f, Vector2.one);
            m.studyDesk = MakeMat("Mat_StudyDesk", cutShader, deskTex, Color.white, 0.42f, 0f, false, false, 0f, Vector2.one);
            m.meditationMat = MakeMat("Mat_MeditationMat", cutShader, matTex, Color.white, 0.12f, 0f, false, false, 0f, Vector2.one);
            Shader spriteShader = Shader.Find("Xianxia/URP/BillboardPixelSpriteLit");
            if (spriteShader == null) throw new System.Exception("Missing shader Xianxia/URP/BillboardPixelSpriteLit");
            m.pixelCultivatorMat = SaveOrLoadMat(MatDir + "/Mat_PixelCultivator.mat", spriteShader);
            m.pixelCultivatorMat.SetTexture("_BaseMap", sheetTex);
            m.pixelCultivatorMat.SetColor("_BaseColor", Color.white);
            m.pixelCultivatorMat.SetFloat("_TiltDegrees", 12f);
            m.pixelCultivatorMat.SetFloat("_UpwardNormalBias", 0.72f);
            m.pixelCultivatorMat.SetFloat("_Smoothness", 0.08f);
            m.pixelCultivatorMat.SetVector("_SpriteUvRect", new Vector4(0f, 2f / 3f, 0.25f, 1f / 3f));
            EditorUtility.SetDirty(m.pixelCultivatorMat);
            m.emissiveCore = MakeMat("Mat_FurnaceFire", cutShader, null, new Color(1f, 0.55f, 0.18f), 0.2f, 0f, false, false, 0f, Vector2.one);
            m.emissiveCore.SetColor("_EmissionColor", new Color(2.2f, 0.85f, 0.22f, 1f));
            m.lanternPaper = MakeMat("Mat_LanternPaper", cutShader, null, new Color(1.0f, 0.90f, 0.68f), 0.15f, 0f, false, false, 0f, Vector2.one);
            m.lanternPaper.SetColor("_EmissionColor", new Color(2.1f, 1.35f, 0.52f, 1f));
            m.spiritSwordMat = MakeMat("Mat_SpiritSword", cutShader, null, new Color(0.76f, 0.96f, 1.0f), 0.85f, 0.35f, false, false, 0f, Vector2.one);
            m.spiritSwordMat.SetColor("_EmissionColor", new Color(0.45f, 1.65f, 1.85f, 1f));
            m.cultivator = MakeMat("Mat_CultivatorWhitebox", cutShader, null, new Color(0.86f, 0.89f, 0.87f), 0.18f, 0f, false, false, 0f, Vector2.one);

            Shader beamShader = Shader.Find("Xianxia/URP/VolumetricLightBeam");
            if (beamShader == null) throw new System.Exception("Missing shader Xianxia/URP/VolumetricLightBeam");
            m.lightBeam = SaveOrLoadMat(MatDir + "/Mat_VolumetricLightBeam.mat", beamShader);
            m.lightBeam.SetColor("_Color", new Color(1.0f, 0.90f, 0.68f, 0.12f));
            m.lightBeam.SetFloat("_Softness", 0.35f);
            EditorUtility.SetDirty(m.lightBeam);
            return m;
        }

        private static Material MakeMat(string name, Shader shader, Texture2D tex, Color col, float smooth, float metal,
            bool dither, bool alphaClip, float extDim, Vector2 scale)
        {
            Material mat = SaveOrLoadMat($"{MatDir}/{name}.mat", shader);
            mat.SetColor("_BaseColor", col);
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", scale);
            mat.SetFloat("_Smoothness", smooth);
            mat.SetFloat("_Metallic", metal);
            mat.SetFloat("_UseSharpBilinear", tex != null ? 1f : 0f);
            mat.SetFloat("_UseDitherCutaway", dither ? 1f : 0f);
            mat.SetFloat("_PixelSpecularSteps", 0f);
            mat.SetFloat("_PixelSpecularStrength", 0f);
            mat.SetFloat("_ExteriorDimStrength", extDim);
            mat.SetFloat("_AlphaClip", alphaClip ? 1f : 0f);
            if (alphaClip) mat.EnableKeyword("_ALPHATEST_ON");
            else mat.DisableKeyword("_ALPHATEST_ON");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material SaveOrLoadMat(string path, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static VolumeProfileSet CreateVolumeProfiles()
        {
            VolumeProfileSet set;
            set.outdoor = CreateOrUpdateProfile(VolDir + "/Vol_Outdoor.asset", profile =>
            {
                var tm = AddOrGet<Tonemapping>(profile);
                tm.mode.overrideState = true; tm.mode.value = TonemappingMode.Neutral;
                var ca = AddOrGet<ColorAdjustments>(profile);
                ca.postExposure.overrideState = true; ca.postExposure.value = 0.18f;
                ca.saturation.overrideState = true; ca.saturation.value = 8f;
                ca.contrast.overrideState = true; ca.contrast.value = 6f;
                var st = AddOrGet<SplitToning>(profile);
                st.shadows.overrideState = true; st.shadows.value = new Color(0.48f, 0.50f, 0.54f);
                st.highlights.overrideState = true; st.highlights.value = new Color(0.52f, 0.51f, 0.49f);
                var bl = AddOrGet<Bloom>(profile);
                bl.threshold.overrideState = true; bl.threshold.value = 1.15f;
                bl.intensity.overrideState = true; bl.intensity.value = 0.22f;
                bl.scatter.overrideState = true; bl.scatter.value = 0.62f;
                bl.highQualityFiltering.overrideState = true; bl.highQualityFiltering.value = true;
                var gtao = AddOrGet<ScreenSpaceAmbientOcclusionVolumeOverride>(profile);
                M0PipelineConfigurator.ConfigureGtaoOverride(gtao, 0.55f, 0.60f, 0.12f, 32, 90f);
                var ssr = AddOrGet<ScreenSpaceReflectionVolumeSettings>(profile);
                M0PipelineConfigurator.ConfigureSsrOverride(ssr, 0.85f, 0.22f, 0.36f);
                var flare = AddOrGet<ScreenSpaceLensFlare>(profile);
                M0PipelineConfigurator.ConfigureLensFlareOverride(flare, 0.08f);
                var vfog = AddOrGet<VolumetricFogVolumeComponent>(profile);
                M0PipelineConfigurator.ConfigureVolumetricFogOverride(vfog, 0.0014f, 0.026f, -10f, 0.18f, 165f, 44, 0.74f, 1.38f, 0.16f, 0.36f, 0.58f, 0.40f);
                var dof = AddOrGet<DepthOfField>(profile);
                dof.mode.overrideState = true; dof.mode.value = DepthOfFieldMode.Bokeh;
                dof.focusDistance.overrideState = true; dof.focusDistance.value = 5.4f;
                dof.focalLength.overrideState = true; dof.focalLength.value = 52f;
                dof.aperture.overrideState = true; dof.aperture.value = 3.4f;
                var vig = AddOrGet<Vignette>(profile);
                vig.intensity.overrideState = true; vig.intensity.value = 0.12f;
                var chr = AddOrGet<ChromaticAberration>(profile);
                chr.intensity.overrideState = true; chr.intensity.value = 0f;
            });

            set.indoor = CreateOrUpdateProfile(VolDir + "/Vol_Indoor.asset", profile =>
            {
                var tm = AddOrGet<Tonemapping>(profile);
                tm.mode.overrideState = true; tm.mode.value = TonemappingMode.Neutral;
                var ca = AddOrGet<ColorAdjustments>(profile);
                ca.postExposure.overrideState = true; ca.postExposure.value = 0.15f;
                ca.contrast.overrideState = true; ca.contrast.value = 8f;
                ca.saturation.overrideState = true; ca.saturation.value = 8f;
                var st = AddOrGet<SplitToning>(profile);
                st.shadows.overrideState = true; st.shadows.value = new Color(0.45f, 0.49f, 0.56f);
                st.highlights.overrideState = true; st.highlights.value = new Color(0.55f, 0.51f, 0.46f);
                var bl = AddOrGet<Bloom>(profile);
                bl.threshold.overrideState = true; bl.threshold.value = 1.15f;
                bl.intensity.overrideState = true; bl.intensity.value = 0.24f;
                bl.highQualityFiltering.overrideState = true; bl.highQualityFiltering.value = true;
                var gtao = AddOrGet<ScreenSpaceAmbientOcclusionVolumeOverride>(profile);
                M0PipelineConfigurator.ConfigureGtaoOverride(gtao, 0.78f, 0.45f, 0.14f, 36, 75f);
                var ssr = AddOrGet<ScreenSpaceReflectionVolumeSettings>(profile);
                M0PipelineConfigurator.ConfigureSsrOverride(ssr, 0.96f, 0.18f, 0.32f);
                var flare = AddOrGet<ScreenSpaceLensFlare>(profile);
                M0PipelineConfigurator.ConfigureLensFlareOverride(flare, 0.05f);
                var vfog = AddOrGet<VolumetricFogVolumeComponent>(profile);
                M0PipelineConfigurator.ConfigureVolumetricFogOverride(vfog, 0.0042f, 0.012f, -9f, 0.14f, 85f, 36, 0.68f, 0.95f, 0.14f, 0.28f, 1.25f, 0.48f);
                var dof = AddOrGet<DepthOfField>(profile);
                dof.mode.overrideState = true; dof.mode.value = DepthOfFieldMode.Gaussian;
                dof.gaussianStart.overrideState = true; dof.gaussianStart.value = 32f;
                dof.gaussianEnd.overrideState = true; dof.gaussianEnd.value = 52f;
                dof.gaussianMaxRadius.overrideState = true; dof.gaussianMaxRadius.value = 0.65f;
                var vig = AddOrGet<Vignette>(profile);
                vig.intensity.overrideState = true; vig.intensity.value = 0.16f;
                var chr = AddOrGet<ChromaticAberration>(profile);
                chr.intensity.overrideState = true; chr.intensity.value = 0f;
            });

            set.flight = CreateOrUpdateProfile(VolDir + "/Vol_Flight.asset", profile =>
            {
                var dof = AddOrGet<DepthOfField>(profile);
                dof.mode.overrideState = true; dof.mode.value = DepthOfFieldMode.Gaussian;
                dof.gaussianStart.overrideState = true; dof.gaussianStart.value = 95f;
                dof.gaussianEnd.overrideState = true; dof.gaussianEnd.value = 360f;
                dof.gaussianMaxRadius.overrideState = true; dof.gaussianMaxRadius.value = 0.72f;
                var bl = AddOrGet<Bloom>(profile);
                bl.threshold.overrideState = true; bl.threshold.value = 1.05f;
                bl.intensity.overrideState = true; bl.intensity.value = 0.30f;
                bl.highQualityFiltering.overrideState = true; bl.highQualityFiltering.value = true;
                var vfog = AddOrGet<VolumetricFogVolumeComponent>(profile);
                M0PipelineConfigurator.ConfigureVolumetricFogOverride(vfog, 0.0011f, 0.026f, -10f, 0.18f, 220f, 48, 0.76f, 1.50f, 0.16f, 0.38f, 0.45f, 0.42f);
                var vig = AddOrGet<Vignette>(profile);
                vig.intensity.overrideState = true; vig.intensity.value = 0.16f;
            });

            set.weather = CreateOrUpdateProfile(VolDir + "/Vol_Weather.asset", profile =>
            {
                var ssr = AddOrGet<ScreenSpaceReflectionVolumeSettings>(profile);
                M0PipelineConfigurator.ConfigureSsrOverride(ssr, 0.96f, 0.36f, 0.48f, true);
                var vfog = AddOrGet<VolumetricFogVolumeComponent>(profile);
                M0PipelineConfigurator.ConfigureVolumetricFogOverride(vfog, 0.0065f, 0.042f, -9f, 0.14f, 175f, 44, 0.62f, 0.38f, 0.30f, 0.48f, 1.45f, 0.62f, new Color(0.58f, 0.68f, 0.80f, 1f));
                var ca = AddOrGet<ColorAdjustments>(profile);
                ca.postExposure.overrideState = true; ca.postExposure.value = 0.04f;
                ca.contrast.overrideState = true; ca.contrast.value = 12f;
                ca.saturation.overrideState = true; ca.saturation.value = -12f;
                var st = AddOrGet<SplitToning>(profile);
                st.shadows.overrideState = true; st.shadows.value = new Color(0.40f, 0.47f, 0.58f);
                st.highlights.overrideState = true; st.highlights.value = new Color(0.50f, 0.53f, 0.56f);
                var bl = AddOrGet<Bloom>(profile);
                bl.threshold.overrideState = true; bl.threshold.value = 0.88f;
                bl.intensity.overrideState = true; bl.intensity.value = 0.38f;
                bl.scatter.overrideState = true; bl.scatter.value = 0.72f;
                bl.highQualityFiltering.overrideState = true; bl.highQualityFiltering.value = true;
                var flare = AddOrGet<ScreenSpaceLensFlare>(profile);
                M0PipelineConfigurator.ConfigureLensFlareOverride(flare, 0.0f);
                var vig = AddOrGet<Vignette>(profile);
                vig.intensity.overrideState = true; vig.intensity.value = 0.22f;
            });
            return set;
        }

        private static VolumeProfile CreateOrUpdateProfile(string path, System.Action<VolumeProfile> configure)
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            profile.components.RemoveAll(c => c == null);
            configure(profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T AddOrGet<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T comp) || comp == null)
            {
                comp = profile.Add<T>(false);
                comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                if (!AssetDatabase.IsSubAsset(comp) && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(profile)))
                {
                    AssetDatabase.AddObjectToAsset(comp, profile);
                }
            }
            EditorUtility.SetDirty(comp);
            return comp;
        }

        private static InfiniteTerrainManager BuildCliffAndDistantMountains(Transform parent, Material stone)
        {
            InfiniteTerrainManager mgr = M0TerrainBuilder.BuildInfiniteTerrain(parent);

            GameObject yard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            yard.name = "CliffTerrace_30x24";
            yard.transform.SetParent(parent, false);
            yard.transform.position = new Vector3(0f, -0.35f, 0f);
            yard.transform.localScale = new Vector3(30f, 0.7f, 24f);
            yard.GetComponent<Renderer>().sharedMaterial = stone;
            return mgr;
        }

        private static void BuildBambooClusters(Transform parent, Material leafMat, Material poleMat, Material nodeMat, Terrain terrain)
        {
            Transform grp = new GameObject("BambooClusters").transform;
            grp.SetParent(parent, false);
            Vector2[] spots = {
                new Vector2(-12.5f, -8.5f), new Vector2(-13.4f, -4.5f), new Vector2(12.2f, -8.2f),
                new Vector2(13.2f, -4.2f), new Vector2(-10.5f, 9.6f), new Vector2(10.8f, 9.4f),
                new Vector2(-5.2f, -10.8f), new Vector2(5.2f, -10.8f),
                new Vector2(-18f, -16f), new Vector2(-21f, -30f), new Vector2(18f, -9f),
                new Vector2(24f, 6f), new Vector2(31f, 13f), new Vector2(-19f, 12f),
                new Vector2(19f, 12f), new Vector2(-26f, -4f), new Vector2(27f, -12f),
                new Vector2(-10f, 18f), new Vector2(10f, 19f), new Vector2(-26f, -36f)
            };
            for (int i = 0; i < spots.Length; i++)
            {
                bool insideYard = Mathf.Abs(spots[i].x) <= 14.8f && Mathf.Abs(spots[i].y) <= 11.8f;
                float groundY = insideYard ? 0f : M0TerrainBuilder.SampleWorldHeight(terrain, spots[i].x, spots[i].y);
                Vector3 basePos = new Vector3(spots[i].x, groundY, spots[i].y);
                float lean = (i % 2 == 0 ? 1f : -1f) * 3.5f;

                var cluster = new GameObject($"BambooCluster_{i}").transform;
                cluster.SetParent(grp, false);
                cluster.position = basePos;

                var main = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                main.name = $"BambooPole_{i}";
                main.transform.SetParent(cluster, false);
                main.transform.localPosition = new Vector3(0f, 2.7f, 0f);
                main.transform.localRotation = Quaternion.Euler(lean * 0.45f, i * 29f, lean);
                main.transform.localScale = new Vector3(0.12f, 2.7f, 0.12f);
                main.GetComponent<Renderer>().sharedMaterial = poleMat;

                for (int r = 0; r < 3; r++)
                {
                    var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    ring.name = $"BambooNode_{i}_{r}";
                    ring.transform.SetParent(main.transform, false);
                    ring.transform.localPosition = new Vector3(0f, -0.45f + r * 0.42f, 0f);
                    ring.transform.localScale = new Vector3(1.30f, 0.015f, 1.30f);
                    Object.DestroyImmediate(ring.GetComponent<Collider>());
                    ring.GetComponent<Renderer>().sharedMaterial = nodeMat;
                }

                var sub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                sub.name = $"BambooSub_{i}";
                sub.transform.SetParent(cluster, false);
                sub.transform.localPosition = new Vector3(0.32f, 1.9f, -0.18f);
                sub.transform.localRotation = Quaternion.Euler(-lean * 0.6f, i * 17f, -lean * 0.9f);
                sub.transform.localScale = new Vector3(0.09f, 1.9f, 0.09f);
                Object.DestroyImmediate(sub.GetComponent<Collider>());
                sub.GetComponent<Renderer>().sharedMaterial = poleMat;

                for (int f = 0; f < 6; f++)
                {
                    float ang = i * 31f + f * 60f;
                    float rad = ang * Mathf.Deg2Rad;
                    float fy = 3.25f + (f / 5f) * 2.0f;
                    float droop = -16f - (f % 3) * 7f;
                    var frond = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    frond.name = $"BambooFrond_{i}_{f}";
                    frond.transform.SetParent(cluster, false);
                    frond.transform.localPosition = new Vector3(Mathf.Cos(rad) * 0.72f, fy, Mathf.Sin(rad) * 0.72f);
                    frond.transform.localRotation = Quaternion.Euler((f % 2 == 0 ? 1f : -1f) * 6f, -ang, droop);
                    frond.transform.localScale = new Vector3(1.52f - (f % 2) * 0.22f, 0.045f, 0.32f);
                    Object.DestroyImmediate(frond.GetComponent<Collider>());
                    frond.GetComponent<Renderer>().sharedMaterial = leafMat;
                }
            }
        }

        private static (Transform root, BuildingFloorLayer floorLayer, Renderer[] floor0Slabs, Renderer[] floor0Bases, Renderer[] floor0NorthU, Renderer[] floor0EastU, Renderer[] floor0WestU, Renderer[] floor0SouthU) BuildAlchemyPavilion(Transform parent, MaterialSet mats)
        {
            GameObject rootGo = new GameObject("AlchemyPavilion");
            rootGo.transform.SetParent(parent, false);
            rootGo.transform.position = new Vector3(0f, 0f, 1.2f);
            BuildingFloorLayer layer = rootGo.AddComponent<BuildingFloorLayer>();

            Renderer floorRen = MakeBox("InteriorWoodFloor", rootGo.transform, new Vector3(0, 0.04f, 0), new Vector3(14f, 0.08f, 9.6f), mats.wood).GetComponent<Renderer>();

            Renderer[] bases = new[]
            {
                MakeBox("NorthBase", rootGo.transform, new Vector3(0, 0.25f, 4.65f), new Vector3(14f, 0.5f, 0.3f), mats.wallCap).GetComponent<Renderer>(),
                MakeBox("EastBase", rootGo.transform, new Vector3(6.85f, 0.25f, 0), new Vector3(0.3f, 0.5f, 9.0f), mats.wallCap).GetComponent<Renderer>(),
                MakeBox("WestBase", rootGo.transform, new Vector3(-6.85f, 0.25f, 0), new Vector3(0.3f, 0.5f, 9.0f), mats.wallCap).GetComponent<Renderer>(),
                MakeBox("SouthBase_L", rootGo.transform, new Vector3(-4.10f, 0.25f, -4.65f), new Vector3(5.8f, 0.5f, 0.3f), mats.wallCap).GetComponent<Renderer>(),
                MakeBox("SouthBase_R", rootGo.transform, new Vector3(4.10f, 0.25f, -4.65f), new Vector3(5.8f, 0.5f, 0.3f), mats.wallCap).GetComponent<Renderer>()
            };

            Renderer[] northU = BuildWindowedUpperWall("NorthUpper", rootGo.transform, new Vector3(0, 0, 4.65f), true, 14.0f, 2.6f, mats.wallPlaster, mats.wallCap);
            Renderer[] eastU = BuildWindowedUpperWall("EastUpper", rootGo.transform, new Vector3(6.85f, 0, 0), false, 9.0f, 3.6f, mats.wallPlaster, mats.wallCap);
            Renderer[] westU = BuildWindowedUpperWall("WestUpper", rootGo.transform, new Vector3(-6.85f, 0, 0), false, 9.0f, 3.6f, mats.wallPlaster, mats.wallCap);
            Renderer[] southU = new[]
            {
                MakeBox("SouthUpper_L", rootGo.transform, new Vector3(-4.10f, 1.9f, -4.65f), new Vector3(5.8f, 2.8f, 0.3f), mats.wallPlaster).GetComponent<Renderer>(),
                MakeBox("SouthUpper_R", rootGo.transform, new Vector3(4.10f, 1.9f, -4.65f), new Vector3(5.8f, 2.8f, 0.3f), mats.wallPlaster).GetComponent<Renderer>(),
                MakeBox("SouthUpper_DoorLintel", rootGo.transform, new Vector3(0, 2.85f, -4.65f), new Vector3(2.4f, 0.9f, 0.3f), mats.wallPlaster).GetComponent<Renderer>()
            };
            return (rootGo.transform, layer, new[] { floorRen }, bases, northU, eastU, westU, southU);
        }

        private static Renderer[] BuildWindowedUpperWall(
            string prefix, Transform parent, Vector3 center, bool alongX,
            float totalLen, float winLen, Material wallMat, Material frameMat)
        {
            float sideLen = (totalLen - winLen) * 0.5f;
            float sideOff = winLen * 0.5f + sideLen * 0.5f;
            Vector3 P(float along, float y) => alongX
                ? center + new Vector3(along, y, 0f)
                : center + new Vector3(0f, y, along);
            Vector3 S(float len, float h, float thick) => alongX
                ? new Vector3(len, h, thick)
                : new Vector3(thick, h, len);

            return new[]
            {
                MakeBox(prefix + "_L", parent, P(-sideOff, 1.9f), S(sideLen, 2.8f, 0.3f), wallMat).GetComponent<Renderer>(),
                MakeBox(prefix + "_R", parent, P(sideOff, 1.9f), S(sideLen, 2.8f, 0.3f), wallMat).GetComponent<Renderer>(),
                MakeBox(prefix + "_Sill", parent, P(0f, 0.85f), S(winLen, 0.7f, 0.3f), wallMat).GetComponent<Renderer>(),
                MakeBox(prefix + "_Lintel", parent, P(0f, 2.95f), S(winLen, 0.7f, 0.3f), wallMat).GetComponent<Renderer>(),
                MakeBox(prefix + "_MullionV1", parent, P(-winLen * 0.22f, 1.9f), S(0.11f, 1.4f, 0.14f), frameMat).GetComponent<Renderer>(),
                MakeBox(prefix + "_MullionV2", parent, P(winLen * 0.22f, 1.9f), S(0.11f, 1.4f, 0.14f), frameMat).GetComponent<Renderer>(),
                MakeBox(prefix + "_MullionH", parent, P(0f, 1.92f), S(winLen, 0.11f, 0.14f), frameMat).GetComponent<Renderer>()
            };
        }

        private static void BuildLightBeam(string name, Transform parent, Vector3 localPos, Quaternion rot, Vector3 scale, Material mat)
        {
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Quad);
            beam.name = name;
            beam.transform.SetParent(parent, false);
            beam.transform.localPosition = localPos;
            beam.transform.localRotation = rot;
            beam.transform.localScale = scale;
            Object.DestroyImmediate(beam.GetComponent<Collider>());
            Renderer ren = beam.GetComponent<Renderer>();
            ren.sharedMaterial = mat;
            ren.shadowCastingMode = ShadowCastingMode.Off;
            ren.receiveShadows = false;
        }

        private static (Transform furnace, Renderer[] furnRenderers) BuildInteriorProps(Transform pavilion, MaterialSet mats)
        {
            var furnace = new GameObject("AlchemyFurnace_Bronze");
            furnace.transform.SetParent(pavilion, false);
            furnace.transform.localPosition = new Vector3(-0.3f, 0.08f, 0.6f);
            var col = furnace.AddComponent<CapsuleCollider>();
            col.radius = 0.80f; col.height = 1.65f; col.center = new Vector3(0f, 0.82f, 0f);

            var rens = new System.Collections.Generic.List<Renderer>(14);
            Renderer Part(PrimitiveType pt, string nm, Transform p, Vector3 pos, Vector3 scl, Quaternion rot, Material mat)
            {
                var g = GameObject.CreatePrimitive(pt); g.name = nm; g.transform.SetParent(p, false);
                g.transform.localPosition = pos; g.transform.localScale = scl; g.transform.localRotation = rot;
                Object.DestroyImmediate(g.GetComponent<Collider>());
                var r = g.GetComponent<Renderer>(); r.sharedMaterial = mat; rens.Add(r); return r;
            }

            var body = new GameObject("CauldronBody").transform;
            body.SetParent(furnace.transform, false);
            Part(PrimitiveType.Sphere, "FurnaceBelly", body, new Vector3(0f, 0.72f, 0f), new Vector3(1.36f, 0.90f, 1.36f), Quaternion.identity, mats.bronze);
            Part(PrimitiveType.Cylinder, "FurnaceRim", body, new Vector3(0f, 1.08f, 0f), new Vector3(1.16f, 0.085f, 1.16f), Quaternion.identity, mats.bronze);
            Part(PrimitiveType.Cube, "FurnaceEar_L", body, new Vector3(-0.72f, 0.96f, 0f), new Vector3(0.14f, 0.36f, 0.24f), Quaternion.identity, mats.wallCap);
            Part(PrimitiveType.Cube, "FurnaceEar_R", body, new Vector3(0.72f, 0.96f, 0f), new Vector3(0.14f, 0.36f, 0.24f), Quaternion.identity, mats.wallCap);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 30f) * Mathf.Deg2Rad;
                Part(PrimitiveType.Cylinder, $"FurnaceLeg_{i}", body, new Vector3(Mathf.Cos(a) * 0.48f, 0.30f, Mathf.Sin(a) * 0.48f),
                    new Vector3(0.18f, 0.32f, 0.18f), Quaternion.Euler(Mathf.Sin(a) * 14f, 0f, -Mathf.Cos(a) * 14f), mats.wallCap);
            }
            Part(PrimitiveType.Sphere, "FurnaceFireCore", body, new Vector3(0f, 1.16f, 0f), new Vector3(0.66f, 0.28f, 0.66f), Quaternion.identity, mats.emissiveCore);

            var lid = new GameObject("FurnaceLid").transform;
            lid.SetParent(furnace.transform, false);
            lid.localPosition = new Vector3(0f, 1.18f, 0f);
            Part(PrimitiveType.Sphere, "LidDome", lid, new Vector3(0f, 0.06f, 0f), new Vector3(0.96f, 0.28f, 0.96f), Quaternion.identity, mats.bronze);
            Part(PrimitiveType.Sphere, "LidKnob", lid, new Vector3(0f, 0.26f, 0f), Vector3.one * 0.19f, Quaternion.identity, mats.bronze);

            Part(PrimitiveType.Cylinder, "FurnaceSpiritRing", furnace.transform, new Vector3(0f, 0.02f, 0f), new Vector3(1.92f, 0.015f, 1.92f), Quaternion.identity, mats.emissiveCore);

            var lightGo = new GameObject("Furnace_PointLight");
            lightGo.transform.SetParent(furnace.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            Light pl = lightGo.AddComponent<Light>();
            pl.type = LightType.Point; pl.color = new Color(1.0f, 0.62f, 0.28f);
            pl.intensity = 2.6f; pl.range = 9.0f; pl.shadows = LightShadows.Soft;
            lightGo.AddComponent<FurnaceLightFlicker>();

            rens.Add(MakeBox("HerbCabinet", pavilion, new Vector3(-2.65f, 0.95f, 2.55f), new Vector3(1.8f, 1.9f, 0.7f), mats.herbCabinet).GetComponent<Renderer>());
            rens.Add(MakeBox("StorageCrate_A", pavilion, new Vector3(-2.5f, 0.45f, -1.6f), new Vector3(0.9f, 0.9f, 0.9f), mats.crate).GetComponent<Renderer>());
            rens.Add(MakeBox("StorageCrate_B", pavilion, new Vector3(-1.7f, 0.35f, -1.9f), new Vector3(0.65f, 0.7f, 0.65f), mats.crate).GetComponent<Renderer>());
            return (furnace.transform, rens.ToArray());
        }

        private static SpatialLightingController BuildAtmosphereLights(Transform pavilion, Light sun, Transform furnace, Light upperLantern, Light upperWindowSpot, Material frameMat, Material paperMat)
        {
            void AddLanternMesh(Transform p)
            {
                var cap = MakeBox("Cap", p, new Vector3(0f, 0.20f, 0f), new Vector3(0.36f, 0.06f, 0.36f), frameMat);
                Object.DestroyImmediate(cap.GetComponent<Collider>());
                var bse = MakeBox("Base", p, new Vector3(0f, -0.20f, 0f), new Vector3(0.34f, 0.05f, 0.34f), frameMat);
                Object.DestroyImmediate(bse.GetComponent<Collider>());
                var core = MakeBox("PaperCore", p, Vector3.zero, new Vector3(0.26f, 0.34f, 0.26f), paperMat);
                Object.DestroyImmediate(core.GetComponent<Collider>());
            }

            GameObject winGo = new GameObject("IndoorWindow_SpotLight");
            winGo.transform.SetParent(pavilion, false);
            winGo.transform.localPosition = new Vector3(0f, 3.6f, 7.2f);
            winGo.transform.LookAt(pavilion.TransformPoint(new Vector3(0f, 0.1f, 0.4f)));
            Light winSpot = winGo.AddComponent<Light>();
            winSpot.type = LightType.Spot; winSpot.innerSpotAngle = 42f; winSpot.spotAngle = 74f;
            winSpot.range = 18f; winSpot.color = new Color(1.0f, 0.88f, 0.64f); winSpot.intensity = 2.2f; winSpot.shadows = LightShadows.Soft;
            if (upperLantern != null) upperLantern.shadows = LightShadows.None;

            GameObject cornerGo = new GameObject("IndoorCorner_LanternLight");
            cornerGo.transform.SetParent(pavilion, false);
            cornerGo.transform.localPosition = new Vector3(-2.3f, 2.125f, 1.9f);
            AddLanternMesh(cornerGo.transform);
            Light corner = cornerGo.AddComponent<Light>();
            corner.type = LightType.Point; corner.color = new Color(1.0f, 0.64f, 0.28f); corner.range = 7.0f; corner.intensity = 0.8f;

            GameObject doorGo = new GameObject("ExteriorDoorway_LanternLight");
            doorGo.transform.SetParent(pavilion, false);
            doorGo.transform.localPosition = new Vector3(0f, 2.55f, -5.45f);
            AddLanternMesh(doorGo.transform);
            Light doorway = doorGo.AddComponent<Light>();
            doorway.type = LightType.Point; doorway.color = new Color(1.0f, 0.61f, 0.25f); doorway.range = 8.5f; doorway.intensity = 4.8f;

            SpatialLightingController ctrl = pavilion.gameObject.AddComponent<SpatialLightingController>();
            ctrl.directionalSun = sun; ctrl.windowSpotLight = winSpot; ctrl.upperWindowSpotLight = upperWindowSpot;
            ctrl.cornerLanternLight = corner; ctrl.exteriorDoorwayLantern = doorway;
            ctrl.upperFloorLanternLight = upperLantern; ctrl.furnaceFlicker = furnace.GetComponentInChildren<FurnaceLightFlicker>();
            return ctrl;
        }

        private static (Transform root, CultivatorController controller, PixelBillboardVisual visual) BuildCultivatorPlayer(
            Material robeMat, Material skinMat, Material hairMat, Material bronzeMat, Material trimMat, Material spiritSwordMat, Material pixelSpriteMat)
        {
            GameObject player = new GameObject("Cultivator_Player");
            player.transform.position = new Vector3(0f, 0.05f, -7.8f);
            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.6f; cc.radius = 0.36f; cc.center = new Vector3(0f, 0.8f, 0f);
            cc.slopeLimit = 45f; cc.stepOffset = 0.4f;
            CultivatorController ctrl = player.AddComponent<CultivatorController>();

            Transform pawn = new GameObject("WhiteboxPawn").transform;
            pawn.SetParent(player.transform, false);
            Renderer Part(PrimitiveType pt, string nm, Transform p, Vector3 pos, Vector3 scl, Quaternion rot, Material mat)
            {
                var g = GameObject.CreatePrimitive(pt); g.name = nm; g.transform.SetParent(p, false);
                g.transform.localPosition = pos; g.transform.localScale = scl; g.transform.localRotation = rot;
                Object.DestroyImmediate(g.GetComponent<Collider>());
                var r = g.GetComponent<Renderer>(); r.sharedMaterial = mat; return r;
            }
            var sword = new GameObject("BackSword").transform;
            sword.SetParent(pawn, false);
            sword.localPosition = new Vector3(0.05f, 1.06f, -0.24f);
            sword.localRotation = Quaternion.Euler(8f, 0f, -28f);

            Renderer[] parts =
            {
                Part(PrimitiveType.Cylinder, "RobeSkirt", pawn, new Vector3(0f, 0.36f, 0f), new Vector3(0.62f, 0.35f, 0.54f), Quaternion.identity, robeMat),
                Part(PrimitiveType.Capsule, "Body", pawn, new Vector3(0f, 0.84f, 0f), new Vector3(0.52f, 0.44f, 0.44f), Quaternion.identity, robeMat),
                Part(PrimitiveType.Cube, "ShoulderYoke", pawn, new Vector3(0f, 1.12f, 0f), new Vector3(0.56f, 0.095f, 0.36f), Quaternion.identity, trimMat),
                Part(PrimitiveType.Cylinder, "WaistSash", pawn, new Vector3(0f, 0.69f, 0f), new Vector3(0.54f, 0.055f, 0.46f), Quaternion.identity, hairMat),
                Part(PrimitiveType.Sphere, "Head", pawn, new Vector3(0f, 1.42f, 0f), Vector3.one * 0.33f, Quaternion.identity, skinMat),
                Part(PrimitiveType.Sphere, "Topknot", pawn, new Vector3(0f, 1.64f, 0f), Vector3.one * 0.13f, Quaternion.identity, hairMat),
                Part(PrimitiveType.Cylinder, "HairCrown", pawn, new Vector3(0f, 1.59f, 0f), new Vector3(0.18f, 0.04f, 0.18f), Quaternion.identity, bronzeMat),
                Part(PrimitiveType.Cube, "SwordBlade", sword, Vector3.zero, new Vector3(0.055f, 1.14f, 0.022f), Quaternion.identity, skinMat),
                Part(PrimitiveType.Cube, "SwordGuard", sword, new Vector3(0f, 0.56f, 0f), new Vector3(0.22f, 0.04f, 0.06f), Quaternion.identity, bronzeMat),
                Part(PrimitiveType.Cylinder, "SwordHilt", sword, new Vector3(0f, 0.72f, 0f), new Vector3(0.04f, 0.14f, 0.04f), Quaternion.identity, hairMat)
            };

            var mount = new GameObject("MountFlyingSword").transform;
            mount.SetParent(pawn, false);
            mount.localPosition = new Vector3(0f, 0.06f, 0.05f);
            var mBlade = Part(PrimitiveType.Cube, "MountBlade", mount, new Vector3(0f, 0.015f, 0.08f), new Vector3(0.20f, 0.038f, 1.92f), Quaternion.identity, spiritSwordMat);
            var mTip = Part(PrimitiveType.Cube, "MountTip", mount, new Vector3(0f, 0.015f, 1.04f), new Vector3(0.145f, 0.035f, 0.145f), Quaternion.Euler(0f, 45f, 0f), spiritSwordMat);
            var mGuard = Part(PrimitiveType.Cube, "MountGuard", mount, new Vector3(0f, 0.018f, -0.70f), new Vector3(0.52f, 0.065f, 0.09f), Quaternion.identity, bronzeMat);
            var mHilt = Part(PrimitiveType.Cylinder, "MountHilt", mount, new Vector3(0f, 0.018f, -0.92f), new Vector3(0.065f, 0.20f, 0.065f), Quaternion.Euler(90f, 0f, 0f), hairMat);
            var mAura = Part(PrimitiveType.Cube, "SwordAuraDisc", mount, new Vector3(0f, -0.012f, 0.10f), new Vector3(0.32f, 0.010f, 2.04f), Quaternion.identity, spiritSwordMat);
            var trailGo = new GameObject("SwordTrail");
            trailGo.transform.SetParent(mount, false);
            trailGo.transform.localPosition = new Vector3(0f, 0f, -0.92f);
            var trail = trailGo.AddComponent<TrailRenderer>();
            trail.time = 0.40f; trail.minVertexDistance = 0.10f; trail.widthMultiplier = 0.24f;
            trail.emitting = false; trail.shadowCastingMode = ShadowCastingMode.Off; trail.receiveShadows = false;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.55f, 0.96f, 1.0f), 0f), new GradientColorKey(new Color(0.18f, 0.55f, 0.95f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = grad;
            mount.gameObject.SetActive(false);

            var spriteGo = new GameObject("PixelCultivatorQuad");
            spriteGo.transform.SetParent(player.transform, false);
            spriteGo.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            spriteGo.AddComponent<MeshFilter>().sharedMesh = M2PixelCultivatorSheet.EnsureBottomPivotQuad();
            var spriteRen = spriteGo.AddComponent<MeshRenderer>();
            spriteRen.sharedMaterial = pixelSpriteMat;
            spriteRen.shadowCastingMode = ShadowCastingMode.Off;
            spriteRen.receiveShadows = true;
            spriteRen.enabled = false;

            PixelBillboardVisual vis = pawn.gameObject.AddComponent<PixelBillboardVisual>();
            vis.controller = ctrl; vis.whiteboxBodyRenderers = parts;
            vis.spriteRenderer = spriteRen;
            vis.backSwordRoot = sword; vis.mountSwordRoot = mount;
            vis.mountSwordRenderers = new[] { mBlade, mTip, mGuard, mHilt, mAura };
            vis.swordTrail = trail; vis.swordAuraRenderer = mAura;
            return (player.transform, ctrl, vis);
        }

        private static (XianxiaCameraRig rig, CutawayShaderGlobals globals, Volume weatherVol) BuildCameraAndVolumes(
            Transform player, Transform furnace, VolumeProfileSet profiles)
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = false;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            cam.farClipPlane = 1200f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;
            camData.dithering = true;
            camData.stopNaN = true;
            camData.requiresColorOption = CameraOverrideOption.Off;
            camData.requiresDepthOption = CameraOverrideOption.On;

            XianxiaCameraRig rig = camGo.AddComponent<XianxiaCameraRig>();
            rig.followTarget = player;
            rig.outdoorVolume = CreateVolume("Vol_Outdoor", profiles.outdoor, 10, 1f);
            rig.indoorVolume = CreateVolume("Vol_Indoor", profiles.indoor, 20, 0f);
            rig.flightVolume = CreateVolume("Vol_Flight", profiles.flight, 30, 0f);
            Volume weatherVol = CreateVolume("Vol_Weather", profiles.weather, 35, 0f);

            CutawayShaderGlobals globals = camGo.AddComponent<CutawayShaderGlobals>();
            globals.targetCamera = cam;
            globals.playerTarget = player;
            FoliageWindGlobals wind = camGo.AddComponent<FoliageWindGlobals>();
            wind.primaryTarget = player;
            var ambWind = camGo.AddComponent<AmbientWindController>();
            ambWind.windClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Ambience/Wind_GentleSunnyBreeze.mp3");
            ambWind.cameraRig = rig;
            ambWind.targetVolume = 0.42f;
            return (rig, globals, weatherVol);
        }

        private static Volume CreateVolume(string name, VolumeProfile profile, float priority, float weight)
        {
            GameObject go = new GameObject(name);
            Volume vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
            vol.priority = priority;
            vol.weight = weight;
            return vol;
        }

        private static IndoorZoneTrigger BuildIndoorTrigger(
            Transform pavilion, BuildingFloorLayer layer,
            XianxiaCameraRig rig, CutawayShaderGlobals globals,
            CultivatorController player, Transform furnaceAnchor)
        {
            GameObject go = new GameObject("IndoorZone_Trigger");
            go.transform.SetParent(pavilion, false);
            go.transform.localPosition = new Vector3(0f, 3.4f, 0f);
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(13.4f, 6.8f, 9.0f);

            IndoorZoneTrigger trigger = go.AddComponent<IndoorZoneTrigger>();
            trigger.floorLevel = 0;
            trigger.pavilionOrigin = pavilion;
            trigger.buildingFloorLayer = layer;
            trigger.cameraRig = rig;
            trigger.cutawayGlobals = globals;
            trigger.player = player;
            trigger.benchFocusAnchor = furnaceAnchor;
            return trigger;
        }

        private static ProceduralControl.ProceduralCreatureController SpawnHexapodDrake(
            Transform envRoot, Terrain terrain, Transform playerRoot, CultivatorController playerCtrl, FluidWindFieldController windCtrl)
        {
            GameObject prefab = M4HexapodDrakeImporter.EnsureDrakePrefab(true);
            if (prefab == null) return null;
            var inst = PrefabUtility.InstantiatePrefab(prefab, envRoot) as GameObject;
            if (inst == null) return null;
            float groundY = M0TerrainBuilder.SampleWorldHeight(terrain, -7.5f, -16.8f);
            inst.transform.position = new Vector3(-7.5f, groundY + 0.72f, -16.8f);
            inst.transform.rotation = Quaternion.Euler(0f, 25f, 0f);
            var companion = inst.GetComponent<HexapodDrakeMeadowCompanion>() ?? inst.AddComponent<HexapodDrakeMeadowCompanion>();
            companion.controller = inst.GetComponent<ProceduralControl.ProceduralCreatureController>();
            companion.playerTarget = playerRoot;
            companion.cultivator = playerCtrl;
            companion.fluidWind = windCtrl;
            return companion.controller;
        }

        private static void WireFlightAudioAndSlash(
            GameObject playerGo, CultivatorController playerCtrl, XianxiaCameraRig rig,
            FluidWindFieldController windCtrl, ProceduralControl.ProceduralCreatureController drakeCtrl)
        {
            var reedSfx = playerGo.AddComponent<ReedBrushSfx>();
            reedSfx.grassSea = Object.FindAnyObjectByType<InkGrassSeaRenderer>();
            reedSfx.brushClips = new[]
            {
                AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Ambience/Reeds/Reed_Brush_01.mp3"),
                AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Ambience/Reeds/Reed_Brush_03.mp3")
            };

            var flightAudio = playerGo.AddComponent<FlightAudioFeedback>();
            flightAudio.cultivator = playerCtrl;
            flightAudio.cameraRig = rig;
            flightAudio.windRushClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Ambience/Wind_WarmBreeze.mp3");

            var swordAssets = M1VfxBuilder.EnsureSwordQiAssets();
            var slash = playerGo.AddComponent<SwordQiSlashController>();
            slash.cultivator = playerCtrl;
            slash.cameraRig = rig;
            slash.fluidWind = windCtrl;
            slash.drake = drakeCtrl;
            slash.crescentMesh = swordAssets.crescentMesh;
            slash.slashMaterial = swordAssets.slashMat;
            slash.sparkMaterial = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_VfxAdditiveGlow.mat");
        }

        private static void BuildWeatherSystem(
            Transform envRoot, FluidWindFieldController windCtrl, SpatialLightingController lightingCtrl,
            XianxiaCameraRig rig, Volume weatherVol, ReflectionProbe courtyardProbe, Transform playerRoot)
        {
            var go = new GameObject("WeatherSystem");
            go.transform.SetParent(envRoot, false);
            var rain = M1VfxBuilder.BuildWeatherRainSystems(go.transform);
            var ws = go.AddComponent<XianxiaWeatherSystem>();
            ws.fluidWind = windCtrl;
            ws.lighting = lightingCtrl;
            ws.meadowSeason = Object.FindAnyObjectByType<MeadowSeasonController>();
            ws.cameraRig = rig;
            ws.weatherVolume = weatherVol;
            ws.courtyardReflectionProbe = courtyardProbe;
            ws.followTarget = playerRoot;
            ws.rainParticles = rain.drops;
            ws.rainSplashParticles = rain.splashes;
            ws.SetWeatherImmediate(WeatherPreset.Clear);
            var hud = Object.FindAnyObjectByType<AlchemyHudView>();
            if (hud != null) hud.weather = ws;
        }

        private static GameObject MakeBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
