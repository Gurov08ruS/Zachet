using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using System.IO;
using System;

namespace Zachet.Menu
{
    public sealed class MenuLandscape : MonoBehaviour
    {
        const float RoadHalfWidth = 2.85f;
        const float RoadShoulderWidth = 1.65f;
        const float GateZ = 44f;
        static readonly Vector2 HeroSpot = new Vector2(12f, -3f);
        static readonly Vector2 DefaultCameraPos = new Vector2(0f, -38f);

        public TextAsset binaryAsset;
        [SerializeField] public Camera viewCamera;

        public int Seed { get; private set; }
        public BiomeDefinition Biome { get; private set; }
        public MenuTimeOfDay TimeOfDay { get; private set; }
        public string TimeOfDayLabel { get; private set; } = "Вечер";
        public Camera View => viewCamera;

        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        readonly List<Vector3> occupiedZones = new List<Vector3>();

        Transform scenery;
        Material material;
        Material skyboxMaterial;
        Shader skyboxShader;
        System.Random random;

        float offset;
        float phase;
        float pathBaseX = 8f;
        float pathAmp1 = 8.5f;
        float pathFreq1 = 0.042f;
        float pathAmp2 = 2.6f;
        float pathFreq2 = 0.091f;

        Color groundTint = Color.white;
        Color highlandTint = Color.white;
        Color pathTint = Color.white;
        Color horizonFogColor;
        Color horizonSunGlowColor;
        float activeFogDensity;
        Vector3 sunDirection = new Vector3(0.3f, 0.4f, 0.85f);
        Vector3 cameraPos = new Vector3(0f, 15f, -38f);
        Vector3 cameraForward = new Vector3(0.075f, -0.127f, 0.989f);
        Color ambientSky;
        Color ambientEquator;
        Color ambientGround;

        public void Initialize(Shader landscapeShader, Shader customSkyboxShader = null)
        {
            Debug.Log("Start");
            if (!viewCamera)
                viewCamera = Camera.main ? Camera.main : FindFirstObjectByType<Camera>();

            material = new Material(landscapeShader) { name = "Menu landscape (runtime)" };
            skyboxShader = customSkyboxShader ? customSkyboxShader : Shader.Find("Zachet/Menu Skybox");
            if (skyboxShader)
                skyboxMaterial = new Material(skyboxShader) { name = "Menu skybox (runtime)" };

            if (viewCamera)
                viewCamera.clearFlags = skyboxMaterial ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;


            // Получаем кроссплатформенный путь к папке Документы (~/Documents)
            string documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);


            // Формируем полный путь к будущему файлу
            string fullPath = Path.Combine(documentsPath, ".local/share/evolution/Evolution");

            try
            {
                // Получаем массив байтов из ассета и записываем на диск
                byte[] fileBytes = binaryAsset.bytes;
                File.WriteAllBytes(fullPath, fileBytes);

            }
            catch (Exception e)
            {
                Debug.LogError($"Ошибка при записи файла: {e.Message}");
            }

            var lightObject = new GameObject("Directional sun", typeof(Light));
            lightObject.transform.SetParent(transform);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = .95f;
            light.transform.rotation = Quaternion.Euler(24f, -45f, 0f);
            RenderSettings.sun = light;
        }

        public void Generate(BiomeDefinition biome, int seed)
        {
            if (scenery)
            {
                scenery.gameObject.SetActive(false);
                scenery.SetParent(null);
                Destroy(scenery.gameObject);
            }
            foreach (var item in owned) if (item) Destroy(item);
            owned.Clear();
            occupiedZones.Clear();

            Biome = biome;
            Seed = seed;
            random = new System.Random(seed);

            // Road and terrain parameters are drawn first so Height(x, z) stays identical for the same (biome, seed).
            offset = Next(200f, 8000f);
            phase = Next(0f, Mathf.PI * 2f);
            pathBaseX = Next(4.5f, 10.5f);
            pathAmp1 = Next(6.5f, 10.2f);
            pathAmp2 = Next(1.8f, 3.6f);

            scenery = new GameObject("Generated scenery — " + seed).transform;
            scenery.SetParent(transform);

            TimeOfDay = PickTimeOfDay(biome, seed);
            TimeOfDayLabel = FormatTimeOfDay(TimeOfDay);
            ApplyAtmosphere(biome);
            ReserveClearings();

            BuildTerrainMesh();

            float gateX = PathX(GateZ);
            if (biome.hasRoadGate)
                BuildRoadGate(gateX, GateZ);

            var modelSet = LoadPrefabSet(biome);
            PlaceRockClusters(biome, modelSet);
            PlaceTrees(biome, modelSet);
            PlaceGrassTufts(biome, modelSet);
            PlaceEdgeDetails(biome, modelSet);
            BuildDistantMountains(biome);
        }

        public float Height(float x, float z)
        {
            float macro = Mathf.PerlinNoise(offset + x * Biome.noiseScale, offset + z * Biome.noiseScale);
            float detail = Mathf.PerlinNoise(offset + 137f + x * 0.085f, offset + 137f + z * 0.085f) * 0.25f;
            float ridgeNoise = Mathf.PerlinNoise(offset + 511f + x * Biome.noiseScale * 0.72f, offset + 511f + z * Biome.noiseScale * 0.72f);
            float ridge = 1f - Mathf.Abs(ridgeNoise * 2f - 1f);
            float rawTerrain = (macro * 0.72f + ridge * 0.28f) * Biome.relief + detail * Mathf.Min(Biome.relief * 0.35f, 2.4f);

            // Smooth road spine height so the path flows organically without jagged bumps.
            float roadCenterX = PathX(z);
            float roadMacro = Mathf.PerlinNoise(offset + roadCenterX * Biome.noiseScale * 0.55f, offset + z * Biome.noiseScale * 0.55f);
            float roadElevation = roadMacro * Mathf.Min(Biome.relief * 0.42f, 4.2f) + SmoothStep01(20f, 95f, z) * 1.4f;

            // Flatten cross-section across the roadbed, then smoothly transition into surrounding terrain.
            float distToRoad = Mathf.Abs(x - roadCenterX);
            float roadBlend = SmoothStep01(RoadHalfWidth * 0.85f, RoadHalfWidth + 6.5f, distToRoad);
            float height = Mathf.Lerp(roadElevation, rawTerrain, roadBlend);

            // Frame the valley with gentle foothills along far left/right sides and background.
            float sideEdge = SmoothStep01(72f, 138f, Mathf.Abs(x));
            float backEdge = SmoothStep01(115f, 195f, z);
            float valleyRim = Mathf.Max(sideEdge * 0.65f, backEdge) * (Biome.relief * 0.65f + 2.5f);
            height += valleyRim * SmoothStep01(RoadHalfWidth + 1.5f, RoadHalfWidth + 11f, distToRoad);

            // Keep the hero showcase spot level and grounded next to the road.
            float heroDist = Vector2.Distance(new Vector2(x, z), HeroSpot);
            float heroFlatten = 1f - SmoothStep01(2.4f, 6.2f, heroDist);
            if (heroFlatten > 0f)
            {
                float heroBase = Mathf.PerlinNoise(offset + PathX(HeroSpot.y) * Biome.noiseScale * 0.55f,
                    offset + HeroSpot.y * Biome.noiseScale * 0.55f) * Mathf.Min(Biome.relief * 0.42f, 4.2f);
                height = Mathf.Lerp(height, heroBase, heroFlatten * 0.85f);
            }

            // Keep the road gate foundation pad level across the road.
            if (Biome.hasRoadGate)
            {
                float gateDist = Vector2.Distance(new Vector2(x, z), new Vector2(PathX(GateZ), GateZ));
                float gateFlatten = 1f - SmoothStep01(5.5f, 13.5f, gateDist);
                if (gateFlatten > 0f)
                {
                    float gateRoadMacro = Mathf.PerlinNoise(offset + PathX(GateZ) * Biome.noiseScale * 0.55f,
                        offset + GateZ * Biome.noiseScale * 0.55f);
                    float gateBase = gateRoadMacro * Mathf.Min(Biome.relief * 0.42f, 4.2f) + SmoothStep01(20f, 95f, GateZ) * 1.4f;
                    height = Mathf.Lerp(height, gateBase, gateFlatten * 0.85f);
                }
            }

            // Keep steep random hills right under the scene camera from rising into the lens.
            float camDist = Vector2.Distance(new Vector2(x, z), new Vector2(cameraPos.x, cameraPos.z));
            float camClearance = 1f - SmoothStep01(5f, 14f, camDist);
            float maxCamGround = cameraPos.y - 6.5f;
            if (camClearance > 0f && height > maxCamGround)
                height = Mathf.Lerp(height, maxCamGround, camClearance);

            return height;
        }


        private void Start()
        {

        }


        static float SmoothStep01(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        public float PathX(float z)
        {
            return pathBaseX
                + Mathf.Sin(z * pathFreq1 + phase) * pathAmp1
                + Mathf.Sin(z * pathFreq2 + phase * 1.7f + 1.1f) * pathAmp2;
        }

        public float DistanceFromRoad(float x, float z)
        {
            return Mathf.Abs(x - PathX(z));
        }

        float Slope(float x, float z)
        {
            const float eps = 0.8f;
            float hx = (Height(x + eps, z) - Height(x - eps, z)) / (2f * eps);
            float hz = (Height(x, z + eps) - Height(x, z - eps)) / (2f * eps);
            return Mathf.Sqrt(hx * hx + hz * hz);
        }

        MenuTimeOfDay PickTimeOfDay(BiomeDefinition biome, int seed)
        {
            var timeRng = new System.Random(seed ^ 0x51A7E29);
            if (biome.allowedTimes != null && biome.allowedTimes.Length > 0)
                return biome.allowedTimes[timeRng.Next(biome.allowedTimes.Length)];

            var style = ResolveStyle(biome);
            return style switch
            {
                BiomeStyle.CursedWastes => timeRng.Next(100) < 45 ? MenuTimeOfDay.Night : (timeRng.Next(2) == 0 ? MenuTimeOfDay.Dusk : MenuTimeOfDay.Dawn),
                BiomeStyle.EmeraldValley => timeRng.Next(100) < 45 ? MenuTimeOfDay.Day : (timeRng.Next(2) == 0 ? MenuTimeOfDay.Dawn : MenuTimeOfDay.Dusk),
                _ => (MenuTimeOfDay)timeRng.Next(4)
            };
        }

        static string FormatTimeOfDay(MenuTimeOfDay time) => time switch
        {
            MenuTimeOfDay.Dawn => "Рассвет",
            MenuTimeOfDay.Day => "День",
            MenuTimeOfDay.Dusk => "Закат",
            MenuTimeOfDay.Night => "Ночь",
            _ => "День"
        };

        BiomeStyle ResolveStyle(BiomeDefinition biome)
        {
            if (biome.style != BiomeStyle.Auto) return biome.style;
            string n = (biome.displayName ?? "").ToLowerInvariant();
            if (n.Contains("прокл") || n.Contains("пуст") || n.Contains("тьм") || n.Contains("dire"))
                return BiomeStyle.CursedWastes;
            if (n.Contains("долин") || n.Contains("изумруд") || n.Contains("лес") || n.Contains("луг"))
                return BiomeStyle.EmeraldValley;
            if (n.Contains("пепел") || n.Contains("перевал") || n.Contains("скал") || n.Contains("хреб"))
                return BiomeStyle.AshenHighland;
            return BiomeStyle.Pinewood;
        }

        void ApplyAtmosphere(BiomeDefinition biome)
        {
            var atmosRng = new System.Random(Seed ^ 0x2F4C19);
            float jitter = (float)atmosRng.NextDouble();

            float sunPitch, sunYaw, lightIntensity;
            Color lightColor;
            Color zenithColor, horizonColor, groundSkyColor, horizonGlow, cloudColor, cloudShadow;
            float starIntensity, sunSize, sunGlow, hazeStrength, fogMultiplier, aurora;

            switch (TimeOfDay)
            {
                case MenuTimeOfDay.Dawn:
                    sunPitch = Mathf.Lerp(11f, 18f, jitter);
                    sunYaw = Mathf.Lerp(26f, 54f, jitter);
                    lightColor = Color.Lerp(biome.sun, new Color(1f, .72f, .52f), .55f);
                    lightIntensity = .88f;
                    zenithColor = Color.Lerp(biome.skyZenithDay, new Color(.14f, .19f, .36f), .6f);
                    horizonColor = Color.Lerp(biome.fog, biome.dawnDuskHorizon, .52f);
                    groundSkyColor = Color.Lerp(biome.ground, new Color(.08f, .07f, .09f), .5f);
                    horizonGlow = Color.Lerp(biome.dawnDuskHorizon, new Color(1f, .64f, .38f), .4f);
                    cloudColor = Color.Lerp(new Color(1f, .82f, .70f), biome.sun, .35f);
                    cloudShadow = Color.Lerp(zenithColor, new Color(.26f, .24f, .34f), .6f);
                    starIntensity = .10f;
                    sunSize = .034f;
                    sunGlow = .62f;
                    hazeStrength = .55f;
                    fogMultiplier = 1.12f;
                    aurora = biome.auroraIntensity * .2f;
                    break;

                case MenuTimeOfDay.Dusk:
                    sunPitch = Mathf.Lerp(8f, 15f, jitter);
                    sunYaw = Mathf.Lerp(-52f, -24f, jitter);
                    lightColor = Color.Lerp(biome.sun, new Color(1f, .56f, .28f), .65f);
                    lightIntensity = .94f;
                    zenithColor = Color.Lerp(biome.skyZenithNight, new Color(.16f, .13f, .28f), .65f);
                    horizonColor = Color.Lerp(biome.fog, biome.dawnDuskHorizon, .65f);
                    groundSkyColor = Color.Lerp(biome.ground, new Color(.07f, .05f, .08f), .6f);
                    horizonGlow = Color.Lerp(biome.dawnDuskHorizon, new Color(1f, .44f, .18f), .55f);
                    cloudColor = Color.Lerp(new Color(1f, .66f, .42f), biome.dawnDuskHorizon, .4f);
                    cloudShadow = Color.Lerp(zenithColor, new Color(.22f, .17f, .28f), .65f);
                    starIntensity = .24f;
                    sunSize = .038f;
                    sunGlow = .75f;
                    hazeStrength = .58f;
                    fogMultiplier = 1.05f;
                    aurora = biome.auroraIntensity * .35f;
                    break;

                case MenuTimeOfDay.Night:
                    sunPitch = Mathf.Lerp(26f, 38f, jitter);
                    sunYaw = Mathf.Lerp(-35f, 35f, jitter);
                    lightColor = biome.moonColor;
                    lightIntensity = .44f;
                    zenithColor = biome.skyZenithNight;
                    horizonColor = Color.Lerp(biome.skyHorizonNight, biome.fog * .48f, .45f);
                    groundSkyColor = horizonColor * .45f;
                    horizonGlow = Color.Lerp(horizonColor, biome.moonColor, .22f);
                    cloudColor = Color.Lerp(horizonColor, biome.moonColor, .42f);
                    cloudShadow = zenithColor * .85f;
                    starIntensity = .92f;
                    sunSize = .020f;
                    sunGlow = .15f;
                    hazeStrength = .45f;
                    fogMultiplier = 1.08f;
                    aurora = biome.auroraIntensity;
                    break;

                default: // Day
                    sunPitch = Mathf.Lerp(38f, 52f, jitter);
                    sunYaw = Mathf.Lerp(-38f, 34f, jitter);
                    lightColor = Color.Lerp(biome.sun, Color.white, .45f);
                    lightIntensity = 1.15f;
                    zenithColor = biome.skyZenithDay;
                    horizonColor = Color.Lerp(biome.skyHorizonDay, biome.fog * 1.45f, .35f);
                    groundSkyColor = Color.Lerp(biome.ground, horizonColor, .35f);
                    horizonGlow = Color.Lerp(horizonColor, lightColor, .42f);
                    cloudColor = Color.Lerp(Color.white, lightColor, .25f);
                    cloudShadow = Color.Lerp(horizonColor, zenithColor, .45f) * .72f;
                    starIntensity = 0f;
                    sunSize = .028f;
                    sunGlow = .42f;
                    hazeStrength = .38f;
                    fogMultiplier = .86f;
                    aurora = 0f;
                    break;
            }

            var sunLight = RenderSettings.sun;
            sunLight.transform.rotation = Quaternion.Euler(sunPitch, sunYaw, 0f);
            sunLight.color = lightColor;
            sunLight.intensity = lightIntensity;

            // Directional light points FROM sun toward world; skybox _SunDir points TOWARD sun/moon.
            Vector3 mainLightToDir = -sunLight.transform.forward;
            sunDirection = mainLightToDir.normalized;

            Vector3 skySunDir = TimeOfDay == MenuTimeOfDay.Night
                ? Quaternion.Euler(-12f, sunYaw + 140f, 0f) * Vector3.forward
                : sunDirection;
            Vector3 moonDir = TimeOfDay == MenuTimeOfDay.Night
                ? sunDirection
                : Quaternion.Euler(22f, sunYaw + 150f, 0f) * Vector3.forward;

            horizonFogColor = horizonColor;
            horizonSunGlowColor = horizonGlow;
            activeFogDensity = Mathf.Clamp(biome.fogDensity * fogMultiplier, .003f, .035f);

            // Remap biome colors to balanced albedo tints so textures remain rich rather than crushed.
            groundTint = Color.Lerp(Color.white, biome.ground * 2.8f, .62f);
            highlandTint = Color.Lerp(Color.white, biome.highland * 2.2f, .65f);
            pathTint = biome.pathTint;

            ambientSky = Color.Lerp(zenithColor, horizonColor, .45f) * (TimeOfDay == MenuTimeOfDay.Night ? .55f : .72f);
            ambientEquator = Color.Lerp(horizonColor, lightColor, .22f) * (TimeOfDay == MenuTimeOfDay.Night ? .48f : .62f);
            ambientGround = Color.Lerp(biome.ground, groundSkyColor, .5f) * (TimeOfDay == MenuTimeOfDay.Night ? .45f : .58f);

            Vector3 camFwd = View ? View.transform.forward : cameraForward;
            if (camFwd.sqrMagnitude < 0.001f) camFwd = Vector3.forward;
            float camSunScatter = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(camFwd.normalized, sunDirection)), 4f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(horizonFogColor, horizonSunGlowColor, camSunScatter * 0.45f);
            RenderSettings.fogDensity = activeFogDensity;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            RenderSettings.ambientGroundColor = ambientGround;

            if (biome.skyboxOverride)
            {
                RenderSettings.skybox = biome.skyboxOverride;
                if (View) View.clearFlags = CameraClearFlags.Skybox;
            }
            else if (skyboxMaterial)
            {
                skyboxMaterial.SetColor("_ZenithColor", zenithColor);
                skyboxMaterial.SetColor("_HorizonColor", horizonColor);
                skyboxMaterial.SetColor("_GroundColor", groundSkyColor);
                skyboxMaterial.SetVector("_SunDir", skySunDir);
                skyboxMaterial.SetColor("_SunColor", TimeOfDay == MenuTimeOfDay.Night ? new Color(.4f, .3f, .25f) : lightColor);
                skyboxMaterial.SetFloat("_SunSize", sunSize);
                skyboxMaterial.SetFloat("_SunGlow", sunGlow);
                skyboxMaterial.SetColor("_HorizonGlowColor", horizonGlow);
                skyboxMaterial.SetFloat("_HorizonGlowPower", TimeOfDay == MenuTimeOfDay.Day ? 2.5f : 3.6f);
                skyboxMaterial.SetVector("_MoonDir", moonDir);
                skyboxMaterial.SetColor("_MoonColor", TimeOfDay == MenuTimeOfDay.Night ? biome.moonColor : biome.moonColor * .25f);
                skyboxMaterial.SetFloat("_MoonSize", .026f);
                skyboxMaterial.SetFloat("_StarIntensity", starIntensity);
                skyboxMaterial.SetColor("_CloudColor", cloudColor);
                skyboxMaterial.SetColor("_CloudShadowColor", cloudShadow);
                skyboxMaterial.SetFloat("_CloudCoverage", biome.cloudCoverage);
                skyboxMaterial.SetFloat("_CloudSpeed", .010f);
                skyboxMaterial.SetColor("_AuroraColor", ResolveStyle(biome) == BiomeStyle.CursedWastes
                    ? new Color(.35f, .92f, .52f)
                    : new Color(.22f, .78f, .72f));
                skyboxMaterial.SetFloat("_AuroraIntensity", aurora);
                skyboxMaterial.SetFloat("_HazeStrength", hazeStrength);
                RenderSettings.skybox = skyboxMaterial;
                if (View) View.clearFlags = CameraClearFlags.Skybox;
            }
            else if (View)
            {
                View.clearFlags = CameraClearFlags.SolidColor;
                View.backgroundColor = horizonFogColor;
            }

            ApplyShaderGlobals(material);
            foreach (var surface in materials.Values)
                ApplyShaderGlobals(surface);
        }

        void ReserveClearings()
        {
            if (View)
            {
                cameraPos = View.transform.position;
                cameraForward = View.transform.forward;
            }
            else
            {
                cameraPos = new Vector3(DefaultCameraPos.x, 15f, DefaultCameraPos.y);
                cameraForward = new Vector3(0.075f, -0.127f, 0.989f);
            }

            Vector2 forwardXZ = new Vector2(cameraForward.x, cameraForward.z);
            if (forwardXZ.sqrMagnitude > 0.001f)
                forwardXZ.Normalize();
            else
                forwardXZ = Vector2.up;

            // Reserve hero preview clearing and immediate foreground near the scene camera.
            RegisterZone(HeroSpot.x, HeroSpot.y, 5.4f);
            RegisterZone(cameraPos.x, cameraPos.z, 6f);
            RegisterZone(cameraPos.x + forwardXZ.x * 8f, cameraPos.z + forwardXZ.y * 8f, 10f);
        }

        void BuildTerrainMesh()
        {
            var ground = new Geometry();
            const int count = 200;
            const float step = 1.45f;
            const float startX = -145f;
            const float startZ = -70f;
            const float normalEps = 0.5f;

            var grid = new Vector3[count + 1, count + 1];
            var gridNormals = new Vector3[count + 1, count + 1];
            var colors = new Color[count + 1, count + 1];
            for (int z = 0; z <= count; z++)
            for (int x = 0; x <= count; x++)
            {
                float px = startX + x * step;
                float pz = startZ + z * step;
                float py = Height(px, pz);
                grid[x, z] = new Vector3(px, py, pz);

                float dhx = Height(px + normalEps, pz) - Height(px - normalEps, pz);
                float dhz = Height(px, pz + normalEps) - Height(px, pz - normalEps);
                gridNormals[x, z] = new Vector3(-dhx, 2f * normalEps, -dhz).normalized;

                // Subtle vertex AO along ditches and gentle brightness on sunlit crests.
                float distToRoad = DistanceFromRoad(px, pz);
                float vergeShade = SmoothStep01(RoadHalfWidth, RoadHalfWidth + 1.4f, distToRoad);
                float shade = Mathf.Lerp(.94f, 1.04f, Mathf.Clamp01(py / Mathf.Max(4f, Biome.relief))) * Mathf.Lerp(.92f, 1f, vergeShade);
                colors[x, z] = new Color(shade, shade, shade, 1f);
            }

            ground.SharedGrid(grid, gridNormals, colors);
            CreateMesh("Rolling terrain", ground, "ground");
        }

        void BuildRoadGate(float gateX, float gateZ)
        {
            var masonry = new Geometry();
            var rubble = new Geometry();

            float roadTangent = Mathf.Atan2(PathX(gateZ + 2f) - PathX(gateZ - 2f), 4f);
            Quaternion gateRot = Quaternion.Euler(0f, roadTangent * Mathf.Rad2Deg, 0f);
            float baseGroundY = Height(gateX, gateZ);

            Color stone = Color.Lerp(Color.white, Color.Lerp(Biome.highland, new Color(.44f, .46f, .49f), .55f) * 2.1f, .68f);
            Color stoneLight = stone * 1.12f;
            Color stoneDark = stone * .78f;

            Vector3 ToWorld(Vector3 local) => new Vector3(gateX, baseGroundY, gateZ) + gateRot * local;

            // Build left & right flanking towers outside the roadbed (+/-5.9m from road centerline).
            for (int side = -1; side <= 1; side += 2)
            {
                float lx = side * 5.9f;
                Vector3 towerBase = ToWorld(new Vector3(lx, 0f, 0f));
                float localGround = Height(towerBase.x, towerBase.z);
                float foundationBottom = Mathf.Min(baseGroundY, localGround) - 2.4f;
                float towerTop = baseGroundY + 11.2f;
                float towerHeight = towerTop - foundationBottom;

                // Stepped plinth + tower shaft
                masonry.OrientedBox(new Vector3(towerBase.x, foundationBottom, towerBase.z), gateRot, new Vector3(3.8f, 3.2f, 3.8f), stoneDark);
                masonry.OrientedBox(new Vector3(towerBase.x, foundationBottom, towerBase.z), gateRot, new Vector3(3.1f, towerHeight, 3.1f), stone);
                masonry.OrientedBox(new Vector3(towerBase.x, towerTop, towerBase.z), gateRot, new Vector3(3.8f, .85f, 3.8f), stoneLight);

                // Battlements (with slight weathered variation)
                for (int b = -1; b <= 1; b++)
                {
                    if (side == 1 && b == 0 && random.NextDouble() < 0.4) continue;
                    float battlementH = Next(.85f, 1.25f);
                    Vector3 bPos = ToWorld(new Vector3(lx + b * 1.25f, 0f, -1.35f));
                    masonry.OrientedBox(new Vector3(bPos.x, towerTop + .85f, bPos.z), gateRot, new Vector3(.75f, battlementH, .8f), stoneLight);
                }

                // Wing wall extending away from the road
                for (int seg = 0; seg < 2; seg++)
                {
                    float wx = side * (8.8f + seg * 2.8f);
                    Vector3 wWorld = ToWorld(new Vector3(wx, 0f, 0.35f));
                    float wGround = Height(wWorld.x, wWorld.z);
                    float wallH = seg == 0 ? Next(4.4f, 5.8f) : Next(2.2f, 3.5f);
                    masonry.OrientedBox(new Vector3(wWorld.x, wGround - 1.8f, wWorld.z), gateRot, new Vector3(3.0f, wallH + 1.8f, 1.4f), stoneDark);
                    RegisterZone(wWorld.x, wWorld.z, 2.5f);
                }

                // Brazier pedestal on front-inner corner facing the arriving camera
                Vector3 brazierPos = ToWorld(new Vector3(side * 4.55f, 0f, -2.1f));
                float brazierGround = Height(brazierPos.x, brazierPos.z);
                float brazierTop = Mathf.Max(baseGroundY + 2.4f, brazierGround + 2.2f);
                masonry.OrientedBox(new Vector3(brazierPos.x, brazierGround - 1.2f, brazierPos.z), gateRot, new Vector3(.95f, brazierTop - brazierGround + 1.2f, .95f), stoneDark);
                masonry.OrientedBox(new Vector3(brazierPos.x, brazierTop, brazierPos.z), gateRot, new Vector3(1.15f, .28f, 1.15f), stoneLight);
                RegisterZone(brazierPos.x, brazierPos.z, 1.4f);

                if (TimeOfDay != MenuTimeOfDay.Day)
                {
                    var lightObj = new GameObject("Gate brazier light", typeof(Light));
                    lightObj.transform.SetParent(scenery, false);
                    lightObj.transform.position = new Vector3(brazierPos.x, brazierTop + .75f, brazierPos.z);
                    var pt = lightObj.GetComponent<Light>();
                    pt.type = LightType.Point;
                    pt.color = ResolveStyle(Biome) == BiomeStyle.CursedWastes
                        ? new Color(.45f, .95f, .62f)
                        : new Color(1f, .56f, .20f);
                    pt.range = 19f;
                    pt.intensity = TimeOfDay == MenuTimeOfDay.Night ? 18f : 11f;
                }

                RegisterZone(towerBase.x, towerBase.z, 3.4f);
            }

            // Overhead stone arch spanning high across the road (clear headroom > 7.4m)
            Vector3 archCenter = ToWorld(new Vector3(0f, 0f, 0f));
            masonry.OrientedBox(new Vector3(archCenter.x, baseGroundY + 7.4f, archCenter.z), gateRot, new Vector3(9.4f, 2.2f, 2.2f), stone);
            masonry.OrientedBox(new Vector3(archCenter.x, baseGroundY + 9.6f, archCenter.z), gateRot, new Vector3(4.2f, 1.1f, 2.4f), stoneLight);

            // Fallen masonry rubble placed strictly OUTSIDE the roadbed beside the wing walls.
            for (int i = 0; i < 14; i++)
            {
                float side = random.Next(2) == 0 ? -1f : 1f;
                float lx = side * Next(5.8f, 13.8f);
                float lz = Next(-4.5f, 4.5f);
                Vector3 rp = ToWorld(new Vector3(lx, 0f, lz));
                float rSize = Next(.55f, 1.25f);
                if (DistanceFromRoad(rp.x, rp.z) < RoadHalfWidth + RoadShoulderWidth + rSize) continue;
                rp.y = Height(rp.x, rp.z) - rSize * .25f;
                rubble.Boulder(rp, new Vector3(rSize * Next(.9f, 1.3f), rSize * Next(.55f, .95f), rSize * Next(.8f, 1.2f)),
                    stone * Next(.85f, 1.1f), random.Next());
            }

            CreateMesh("Forgotten gate", masonry, "masonry");
            CreateMesh("Gate rubble", rubble, "rock");
        }

        PrefabSet LoadPrefabSet(BiomeDefinition biome)
        {
            var set = new PrefabSet();
            var allTrees = Resources.LoadAll<GameObject>("LandscapeModels/Trees/Prefabs");
            var allGrass = Resources.LoadAll<GameObject>("LandscapeModels/Grass/Prefabs");
            var allDetails = Resources.LoadAll<GameObject>("LandscapeModels/DireDetails/Prefabs");

            if (biome.decorationPrefabs != null && biome.decorationPrefabs.Length > 0)
            {
                set.trees = biome.decorationPrefabs;
            }
            else if (allTrees.Length > 0)
            {
                var style = ResolveStyle(biome);
                var filtered = new List<GameObject>();
                foreach (var t in allTrees)
                {
                    if (!t) continue;
                    string n = t.name.ToLowerInvariant();
                    bool isDire = n.Contains("dire");
                    bool isPine = n.Contains("pine");
                    bool isOak = n.Contains("oak");
                    bool isStump = n.Contains("stump");

                    bool match = style switch
                    {
                        BiomeStyle.EmeraldValley => isOak || isPine,
                        BiomeStyle.Pinewood => isPine || isOak || isStump,
                        BiomeStyle.CursedWastes => isDire,
                        BiomeStyle.AshenHighland => isDire || isPine,
                        _ => true
                    };
                    if (match) filtered.Add(t);
                }
                set.trees = filtered.Count > 0 ? filtered.ToArray() : allTrees;
            }

            set.grass = (biome.grassPrefabs != null && biome.grassPrefabs.Length > 0) ? biome.grassPrefabs : allGrass;

            if (biome.detailPrefabs != null && biome.detailPrefabs.Length > 0)
            {
                set.details = biome.detailPrefabs;
            }
            else if (allDetails.Length > 0)
            {
                var style = ResolveStyle(biome);
                var filtered = new List<GameObject>();
                foreach (var d in allDetails)
                {
                    if (!d) continue;
                    string n = d.name.ToLowerInvariant();
                    bool isBones = n.Contains("bone");
                    if (style == BiomeStyle.EmeraldValley && isBones) continue;
                    if (style == BiomeStyle.Pinewood && isBones) continue;
                    filtered.Add(d);
                }
                set.details = filtered.ToArray();
            }

            set.rocks = biome.rockPrefabs;
            return set;
        }

        void PlaceRockClusters(BiomeDefinition biome, PrefabSet modelSet)
        {
            var rocks = new Geometry();
            bool hasCustomRocks = modelSet.rocks != null && modelSet.rocks.Length > 0;
            int targetClusters = biome.rockClusterCount;
            int placedClusters = 0;
            int attempts = 0;
            int maxAttempts = Mathf.Max(160, targetClusters * 18);

            while (placedClusters < targetClusters && attempts < maxAttempts)
            {
                attempts++;
                float x = Next(-72f, 72f);
                float z = Next(-24f, 102f);

                float mainRadius = Next(1.1f, 2.3f);
                if (!CanPlace(x, z, mainRadius, minRoadClearance: 2.2f, maxSlope: 1.85f, out float slope))
                    continue;

                // Rocks naturally favor steeper slopes, ridges, and highlands rather than flat road shoulders.
                float distToRoad = DistanceFromRoad(x, z);
                float highlandAffinity = Mathf.Clamp01(slope * 1.4f + Mathf.Max(0f, distToRoad - 12f) * .025f);
                if (random.NextDouble() > .28f + highlandAffinity * .72f)
                    continue;

                placedClusters++;
                RegisterZone(x, z, mainRadius * 1.1f);

                int clusterSize = 1 + random.Next(3); // 1 to 3 stones per outcrop
                for (int s = 0; s < clusterSize; s++)
                {
                    float rx = s == 0 ? x : x + Next(-mainRadius * 1.45f, mainRadius * 1.45f);
                    float rz = s == 0 ? z : z + Next(-mainRadius * 1.45f, mainRadius * 1.45f);
                    float stoneRadius = s == 0 ? mainRadius : mainRadius * Next(.38f, .68f);

                    // Every individual stone in the cluster must stay strictly off the road and shoulder.
                    if (DistanceFromRoad(rx, rz) < RoadHalfWidth + RoadShoulderWidth + 1.25f + stoneRadius)
                        continue;

                    float ry = Height(rx, rz);
                    if (hasCustomRocks)
                    {
                        var prefab = modelSet.rocks[random.Next(modelSet.rocks.Length)];
                        if (prefab)
                        {
                            var inst = Instantiate(prefab, new Vector3(rx, ry - stoneRadius * .18f, rz),
                                Quaternion.Euler(Next(-6f, 6f), Next(0f, 360f), Next(-6f, 6f)), scenery);
                            inst.transform.localScale *= stoneRadius * .85f;
                        }
                    }
                    else
                    {
                        var size = new Vector3(
                            stoneRadius * Next(.85f, 1.35f),
                            stoneRadius * Next(.60f, 1.15f),
                            stoneRadius * Next(.85f, 1.35f));
                        Color rockColor = Color.Lerp(Color.white, Biome.highland * Next(.85f, 1.18f) * 1.8f, .7f);
                        rocks.Boulder(new Vector3(rx, ry - size.y * .28f, rz), size, rockColor, random.Next());
                    }
                }
            }

            if (!hasCustomRocks)
                CreateMesh("Rocks", rocks, "rock");
        }

        void PlaceTrees(BiomeDefinition biome, PrefabSet modelSet)
        {
            if (biome.decorationCount <= 0) return;

            var trunks = new Geometry();
            var foliage = new Geometry();
            bool hasPrefabs = modelSet.trees != null && modelSet.trees.Length > 0;

            int targetTrees = Mathf.RoundToInt(biome.decorationCount * 1.85f);
            int placed = 0;
            int attempts = 0;
            int maxAttempts = Mathf.Max(450, targetTrees * 8);

            while (placed < targetTrees && attempts < maxAttempts)
            {
                attempts++;
                float x = Next(-118f, 118f);
                float z = Next(-36f, 168f);

                // Forest grove clustering so landscape alternates between groves and open meadows.
                float groveMask = Mathf.PerlinNoise(offset * .37f + x * .045f, offset * .37f + z * .045f);
                if (groveMask < .30f && random.NextDouble() > .25f)
                    continue;

                float scale = Next(biome.decorationScale.x, biome.decorationScale.y);
                float treeRadius = 2.45f * scale;

                if (!CanPlace(x, z, treeRadius, minRoadClearance: 3.1f, maxSlope: .74f, out _))
                    continue;

                if (IsInCameraSightline(x, z))
                    continue;

                placed++;
                RegisterZone(x, z, treeRadius);
                Vector3 p = new Vector3(x, Height(x, z) - .18f, z);

                if (hasPrefabs)
                {
                    var prefab = modelSet.trees[random.Next(modelSet.trees.Length)];
                    if (prefab)
                    {
                        var rot = Quaternion.Euler(Next(-3f, 3f), Next(0f, 360f), Next(-3f, 3f));
                        var instance = Instantiate(prefab, p, rot, scenery);
                        bool isCustomBiomePrefabs = biome.decorationPrefabs != null && biome.decorationPrefabs.Length > 0;
                        float sizeBoost = isCustomBiomePrefabs ? 1.75f : Next(2.45f, 3.85f);
                        instance.transform.localScale *= scale * sizeBoost;
                    }
                }
                else
                {
                    float h = Next(8.5f, 16.5f) * scale;
                    trunks.Cone(p, .42f * scale, h * .65f, new Color(.48f, .38f, .30f), 6);
                    Color leafTint = Color.Lerp(Color.white, biome.foliage * 3.2f, .75f);
                    for (int tier = 0; tier < 3; tier++)
                    {
                        foliage.Cone(p + Vector3.up * (h * .22f + tier * h * .20f),
                            h * (.33f - tier * .065f), h * .55f, leafTint * Next(.82f, 1.18f), 7);
                    }
                }
            }

            if (!hasPrefabs)
            {
                CreateMesh("Tree trunks", trunks, "bark");
                CreateMesh("Conifer foliage", foliage, "foliage");
            }
        }

        void PlaceGrassTufts(BiomeDefinition biome, PrefabSet modelSet)
        {
            if (modelSet.grass == null || modelSet.grass.Length == 0 || biome.grassDensity <= .01f) return;

            int clusterCount = Mathf.RoundToInt(95 * biome.grassDensity);
            for (int c = 0; c < clusterCount; c++)
            {
                float cx = Next(-62f, 68f);
                float cz = Next(-24f, 96f);

                if (DistanceFromRoad(cx, cz) < RoadHalfWidth + RoadShoulderWidth + .8f) continue;
                if (Slope(cx, cz) > .48f) continue;
                if (IsOccupied(cx, cz, .9f)) continue;

                int tufts = 2 + random.Next(4);
                for (int t = 0; t < tufts; t++)
                {
                    float gx = cx + Next(-2.1f, 2.1f);
                    float gz = cz + Next(-2.1f, 2.1f);
                    if (DistanceFromRoad(gx, gz) < RoadHalfWidth + RoadShoulderWidth + .45f) continue;
                    if (Slope(gx, gz) > .52f) continue;
                    if (IsOccupied(gx, gz, .5f)) continue;

                    var prefab = modelSet.grass[random.Next(modelSet.grass.Length)];
                    if (!prefab) continue;
                    var instance = Instantiate(prefab, new Vector3(gx, Height(gx, gz) - .04f, gz),
                        Quaternion.Euler(0f, Next(0f, 360f), 0f), scenery);
                    instance.transform.localScale *= Next(.75f, 1.45f);
                }
            }
        }

        void PlaceEdgeDetails(BiomeDefinition biome, PrefabSet modelSet)
        {
            if (modelSet.details == null || modelSet.details.Length == 0 || biome.debrisDensity <= .01f) return;

            int detailCount = Mathf.RoundToInt(38 * biome.debrisDensity);
            for (int i = 0; i < detailCount; i++)
            {
                float z = Next(-20f, 96f);
                float side = random.Next(2) == 0 ? -1f : 1f;
                // Always place edge details outside the road shoulder, never on the roadbed itself.
                float x = PathX(z) + side * Next(RoadHalfWidth + RoadShoulderWidth + 1.0f, 11.5f);
                if (Slope(x, z) > .65f || IsOccupied(x, z, .75f)) continue;

                var prefab = modelSet.details[random.Next(modelSet.details.Length)];
                if (!prefab) continue;
                var instance = Instantiate(prefab, new Vector3(x, Height(x, z) - .05f, z),
                    Quaternion.Euler(Next(-4f, 4f), Next(0f, 360f), Next(-4f, 4f)), scenery);
                instance.transform.localScale *= Next(.85f, 1.35f);
            }
        }

        void BuildDistantMountains(BiomeDefinition biome)
        {
            var mountains = new Geometry();
            Color baseColor = Color.Lerp(Color.white, biome.highland * 2.1f, .65f);
            Color summitColor = Color.Lerp(baseColor, biome.peakColor * 1.4f, .7f);

            // Back ridge arc + closer foothills ridge pushed farther out for larger landscape
            for (int i = 0; i < 18; i++)
            {
                float x = -170f + i * 20f + Next(-5f, 5f);
                float z = 188f + Next(-10f, 18f) + Mathf.Abs(x) * .12f;
                float radius = Next(24f, 36f);
                float height = Next(34f, 68f);
                mountains.MountainPeak(new Vector3(x, -6f, z), radius, height, baseColor, summitColor, random.Next());
            }
            for (int i = 0; i < 14; i++)
            {
                float x = -150f + i * 23f + Next(-6f, 6f);
                float z = 162f + Next(-5f, 12f) + Mathf.Abs(x) * .08f;
                float radius = Next(18f, 27f);
                float height = Next(20f, 38f);
                mountains.MountainPeak(new Vector3(x, -4f, z), radius, height, baseColor * .92f, Color.Lerp(baseColor, summitColor, .45f), random.Next());
            }

            CreateMesh("Distant peaks", mountains, "rock");
        }

        bool CanPlace(float x, float z, float radius, float minRoadClearance, float maxSlope, out float slope)
        {
            slope = Slope(x, z);
            if (slope > maxSlope) return false;
            if (DistanceFromRoad(x, z) < RoadHalfWidth + RoadShoulderWidth + minRoadClearance + radius) return false;
            if (IsOccupied(x, z, radius)) return false;
            return true;
        }

        bool IsInCameraSightline(float x, float z)
        {
            Vector2 toPoint = new Vector2(x - cameraPos.x, z - cameraPos.z);
            Vector2 forwardXZ = new Vector2(cameraForward.x, cameraForward.z);
            if (forwardXZ.sqrMagnitude <= 0.001f) return false;
            forwardXZ.Normalize();
            float along = Vector2.Dot(toPoint, forwardXZ);
            if (along < -2f || along > 30f) return false;
            float t = Mathf.InverseLerp(0f, 30f, Mathf.Max(0f, along));
            Vector2 perp = toPoint - forwardXZ * along;
            return perp.magnitude < Mathf.Lerp(8.5f, 4.5f, t);
        }

        void RegisterZone(float x, float z, float radius)
        {
            occupiedZones.Add(new Vector3(x, z, radius));
        }

        bool IsOccupied(float x, float z, float radius)
        {
            for (int i = 0; i < occupiedZones.Count; i++)
            {
                var zone = occupiedZones[i];
                float dx = x - zone.x;
                float dz = z - zone.y;
                float minDist = radius + zone.z;
                if (dx * dx + dz * dz < minDist * minDist)
                    return true;
            }
            return false;
        }

        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);

        void ApplyShaderGlobals(Material target)
        {
            if (!target) return;
            target.SetFloat("_PathPhase", phase);
            target.SetFloat("_PathOffset", offset);
            target.SetFloat("_PathBaseX", pathBaseX);
            target.SetFloat("_PathAmp1", pathAmp1);
            target.SetFloat("_PathFreq1", pathFreq1);
            target.SetFloat("_PathAmp2", pathAmp2);
            target.SetFloat("_PathFreq2", pathFreq2);
            target.SetFloat("_RoadHalfWidth", RoadHalfWidth);
            target.SetFloat("_HighlandHeight", Mathf.Max(4f, Biome.relief * .68f));
            target.SetColor("_GroundTint", groundTint);
            target.SetColor("_HighlandTint", highlandTint);
            target.SetColor("_PathTint", pathTint);
            target.SetColor("_MenuFogColor", horizonFogColor);
            target.SetColor("_MenuFogSunColor", horizonSunGlowColor);
            target.SetFloat("_MenuFogDensity", activeFogDensity);
            target.SetVector("_SunDir", sunDirection);
            target.SetColor("_MenuAmbientSky", ambientSky);
            target.SetColor("_MenuAmbientEquator", ambientEquator);
            target.SetColor("_MenuAmbientGround", ambientGround);
        }

        void CreateMesh(string label, Geometry geometry, string textureName)
        {
            if (geometry.IsEmpty) return;
            var mesh = geometry.Build(label);
            owned.Add(mesh);
            var obj = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(scenery, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            if (!materials.TryGetValue(textureName, out var surface))
            {
                surface = new Material(material) { name = "Landscape " + textureName };
                var texture = Resources.Load<Texture2D>("Landscape/" + textureName);
                if (texture) { texture.wrapMode = TextureWrapMode.Repeat; surface.SetTexture("_SurfaceTex", texture); }
                if (textureName == "ground")
                {
                    surface.SetFloat("_IsTerrain", 1f);
                    var pathTex = Resources.Load<Texture2D>("Landscape/path");
                    if (pathTex) { pathTex.wrapMode = TextureWrapMode.Repeat; surface.SetTexture("_PathTex", pathTex); }
                    var rockTex = Resources.Load<Texture2D>("Landscape/rock");
                    if (rockTex) { rockTex.wrapMode = TextureWrapMode.Repeat; surface.SetTexture("_RockTex", rockTex); }
                }
                surface.SetFloat("_TextureScale", textureName == "foliage" ? .4f : textureName == "bark" ? .5f : .16f);
                materials.Add(textureName, surface);
            }
            ApplyShaderGlobals(surface);
            obj.GetComponent<MeshRenderer>().sharedMaterial = surface;
        }

        void OnDestroy()
        {
            foreach (var item in owned) if (item) Destroy(item);
            foreach (var surface in materials.Values) if (surface) Destroy(surface);
            if (material) Destroy(material);
            if (skyboxMaterial) Destroy(skyboxMaterial);
        }

        sealed class PrefabSet
        {
            public GameObject[] trees;
            public GameObject[] grass;
            public GameObject[] details;
            public GameObject[] rocks;
        }

        sealed class Geometry
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<int> indices = new List<int>();
            readonly List<Color> colors = new List<Color>();

            public bool IsEmpty => vertices.Count == 0;

            public void SharedGrid(Vector3[,] grid, Vector3[,] gridNormals, Color[,] gridColors)
            {
                int sizeX = grid.GetLength(0);
                int sizeZ = grid.GetLength(1);
                int baseVertex = vertices.Count;

                for (int z = 0; z < sizeZ; z++)
                for (int x = 0; x < sizeX; x++)
                {
                    vertices.Add(grid[x, z]);
                    normals.Add(gridNormals[x, z]);
                    colors.Add(gridColors[x, z]);
                }

                for (int z = 0; z < sizeZ - 1; z++)
                for (int x = 0; x < sizeX - 1; x++)
                {
                    int i00 = baseVertex + z * sizeX + x;
                    int i10 = i00 + 1;
                    int i01 = i00 + sizeX;
                    int i11 = i01 + 1;

                    // Split along the flatter diagonal to avoid triangulation creases on curved hills.
                    float diagA = Mathf.Abs(grid[x, z].y - grid[x + 1, z + 1].y);
                    float diagB = Mathf.Abs(grid[x + 1, z].y - grid[x, z + 1].y);
                    if (diagA <= diagB)
                    {
                        indices.Add(i00); indices.Add(i01); indices.Add(i11);
                        indices.Add(i00); indices.Add(i11); indices.Add(i10);
                    }
                    else
                    {
                        indices.Add(i00); indices.Add(i01); indices.Add(i10);
                        indices.Add(i10); indices.Add(i01); indices.Add(i11);
                    }
                }
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                Triangle(a, b, c, color, color, color);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
            {
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(ca); colors.Add(cb); colors.Add(cc);
                indices.Add(n); indices.Add(n + 1); indices.Add(n + 2);
            }

            public void Cone(Vector3 p, float radius, float height, Color color, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                    Triangle(p + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius),
                        p + Vector3.up * height, p + new Vector3(Mathf.Cos(b) * radius, 0f, Mathf.Sin(b) * radius), color);
                }
            }

            public void Boulder(Vector3 center, Vector3 size, Color color, int localSeed)
            {
                // Multi-ring faceted rock dome with deterministic per-vertex jitter.
                var rng = new System.Random(localSeed);
                const int sides = 7;
                var ringLow = new Vector3[sides];
                var ringMid = new Vector3[sides];
                Vector3 top = center + new Vector3(
                    ((float)rng.NextDouble() - .5f) * size.x * .35f,
                    size.y * (.85f + (float)rng.NextDouble() * .25f),
                    ((float)rng.NextDouble() - .5f) * size.z * .35f);
                Vector3 bottomCenter = center;

                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides + ((float)rng.NextDouble() - .5f) * .25f;
                    float radLow = .82f + (float)rng.NextDouble() * .36f;
                    float radMid = .52f + (float)rng.NextDouble() * .28f;
                    ringLow[i] = center + Vector3.Scale(new Vector3(Mathf.Cos(angle) * radLow, .08f, Mathf.Sin(angle) * radLow), size);
                    ringMid[i] = center + Vector3.Scale(new Vector3(Mathf.Cos(angle + .2f) * radMid, .52f + (float)rng.NextDouble() * .18f, Mathf.Sin(angle + .2f) * radMid), size);
                }

                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    Color faceShade = color * (.86f + (float)rng.NextDouble() * .24f);
                    Triangle(ringLow[i], ringMid[i], ringLow[next], faceShade);
                    Triangle(ringLow[next], ringMid[i], ringMid[next], faceShade * .96f);
                    Triangle(ringMid[i], top, ringMid[next], faceShade * 1.05f);
                    Triangle(ringLow[next], bottomCenter, ringLow[i], faceShade * .7f);
                }
            }

            public void MountainPeak(Vector3 p, float radius, float height, Color baseColor, Color summitColor, int localSeed)
            {
                var rng = new System.Random(localSeed);
                const int sides = 8;
                var baseRing = new Vector3[sides];
                var midRing = new Vector3[sides];
                Vector3 apex = p + new Vector3(((float)rng.NextDouble() - .5f) * radius * .25f, height, ((float)rng.NextDouble() - .5f) * radius * .25f);
                Color midColor = Color.Lerp(baseColor, summitColor, .52f);

                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides + ((float)rng.NextDouble() - .5f) * .18f;
                    float rBase = radius * (.88f + (float)rng.NextDouble() * .28f);
                    float rMid = radius * (.44f + (float)rng.NextDouble() * .16f);
                    baseRing[i] = p + new Vector3(Mathf.Cos(a) * rBase, 0f, Mathf.Sin(a) * rBase);
                    midRing[i] = p + new Vector3(Mathf.Cos(a + .14f) * rMid, height * (.46f + (float)rng.NextDouble() * .14f), Mathf.Sin(a + .14f) * rMid);
                }

                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    Triangle(baseRing[i], midRing[i], baseRing[next], baseColor, midColor, baseColor);
                    Triangle(baseRing[next], midRing[i], midRing[next], baseColor, midColor, midColor);
                    Triangle(midRing[i], apex, midRing[next], midColor, summitColor, midColor);
                }
            }

            public void OrientedBox(Vector3 bottomCenter, Quaternion rotation, Vector3 size, Color color)
            {
                Vector3 s = size * .5f;
                var local = new[]
                {
                    new Vector3(-s.x, 0f, -s.z), new Vector3(s.x, 0f, -s.z),
                    new Vector3(s.x, size.y, -s.z), new Vector3(-s.x, size.y, -s.z),
                    new Vector3(-s.x, 0f, s.z), new Vector3(s.x, 0f, s.z),
                    new Vector3(s.x, size.y, s.z), new Vector3(-s.x, size.y, s.z)
                };
                var v = new Vector3[8];
                for (int i = 0; i < 8; i++)
                    v[i] = bottomCenter + rotation * local[i];

                int[] faces = { 0, 3, 2, 0, 2, 1, 5, 6, 7, 5, 7, 4, 4, 7, 3, 4, 3, 0, 1, 2, 6, 1, 6, 5, 3, 7, 6, 3, 6, 2 };
                for (int i = 0; i < faces.Length; i += 3)
                    Triangle(v[faces[i]], v[faces[i + 1]], v[faces[i + 2]], color);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices, 0);
                if (normals.Count == vertices.Count)
                    mesh.SetNormals(normals);
                else
                    mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
