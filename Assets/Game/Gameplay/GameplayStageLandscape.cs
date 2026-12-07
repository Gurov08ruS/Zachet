using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zachet.Menu;

namespace Zachet.Gameplay
{
    public enum TransitionLayoutArchetype
    {
        WindingValley = 0,
        NarrowGorge = 1,
        SwitchbackPass = 2,
        OpenMeadow = 3,
        RuinedCauseway = 4
    }

    /// <summary>
    /// Large randomly generated Boss-Transition landscape (320m x 460m) with towering trees,
    /// winding expedition road, trunk/rock collision obstacles, skybox/fog atmosphere, and a Boss Threshold Gate.
    /// </summary>
    public sealed class GameplayStageLandscape : MonoBehaviour
    {
        public static GameplayStageLandscape Instance { get; private set; }

        public const float RoadHalfWidth = 3.8f;
        public const float RoadShoulderWidth = 2.1f;
        public const float StartZ = 0f;
        public const float BossGateZ = 330f;
        public const float MinX = -210f;
        public const float MaxX = 210f;
        public const float MinZ = -96f;
        public const float MaxZ = 464f;
        public const float PlayableHalfWidth = 108f;

        public Camera viewCamera;
        public Light directionalSun;
        [SerializeField] GameObject merchantStallPrefab;

        public int Seed { get; private set; }
        public int StageNumber { get; private set; }
        public BiomeDefinition Biome { get; private set; }
        public MenuTimeOfDay TimeOfDay { get; private set; }
        public string TimeOfDayLabel { get; private set; } = "День";
        public TransitionLayoutArchetype LayoutArchetype { get; private set; }
        public string LayoutArchetypeLabel { get; private set; } = "Извилистая долина";
        public int SolidObstacleCount => solidObstacles.Count;
        public int GrassTuftCount { get; private set; }
        public int StreetLightCount { get; private set; }
        public bool IsBossFortressGateClosed { get; private set; }
        public Vector3 StartSpawnPosition => new Vector3(PathX(StartZ), Height(PathX(StartZ), StartZ), StartZ);
        public Vector3 BossGatePosition => new Vector3(PathX(BossGateZ), Height(PathX(BossGateZ), BossGateZ), BossGateZ);

        struct SolidObstacle
        {
            public float x;
            public float z;
            public float radius;
            public bool isTree;
        }

        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        readonly List<Vector3> occupiedZones = new List<Vector3>();
        readonly List<SolidObstacle> solidObstacles = new List<SolidObstacle>();

        Transform sceneryRoot;
        Material baseLandscapeMaterial;
        Material skyboxMaterial;
        LineRenderer portalRing;
        Material portalMaterial;
        Transform fortressGateTransform;
        float fortressGateOpenY;
        float fortressGateClosedY;
        float fortressEntranceZ;
        System.Random random;
        Vector3 startMerchantPosition;
        Vector3 gateMerchantPosition;
        bool hasMerchantStalls;

        float offset;
        float phase;
        float pathBaseX;
        float pathAmp1 = 19f;
        float pathFreq1 = 0.021f;
        float pathAmp2 = 6.5f;
        float pathFreq2 = 0.053f;
        float elevationSlope = 3.5f;
        float activePlayableHalfWidth = PlayableHalfWidth;
        bool startMerchantOnLeft = true;
        bool gateMerchantOnLeft = false;

        Color groundTint = Color.white;
        Color highlandTint = Color.white;
        Color pathTint = Color.white;
        Color horizonFogColor;
        Color horizonSunGlowColor;
        float activeFogDensity;
        Vector3 sunDirection = new Vector3(0.3f, 0.4f, 0.85f);
        Color ambientSky;
        Color ambientEquator;
        Color ambientGround;

        void Awake()
        {
            Instance = this;
        }

        public void Initialize(Shader landscapeShader, Shader customSkyboxShader)
        {
            if (!viewCamera)
                viewCamera = Camera.main ? Camera.main : FindFirstObjectByType<Camera>();

            if (!landscapeShader) landscapeShader = Shader.Find("Zachet/Menu Landscape");
            baseLandscapeMaterial = new Material(landscapeShader) { name = "Gameplay landscape (runtime)" };

            var skyShader = customSkyboxShader ? customSkyboxShader : Shader.Find("Zachet/Menu Skybox");
            if (skyShader)
                skyboxMaterial = new Material(skyShader) { name = "Gameplay skybox (runtime)" };

            if (!directionalSun)
            {
                var existingLight = RenderSettings.sun;
                if (existingLight)
                {
                    directionalSun = existingLight;
                }
                else
                {
                    var lightObj = new GameObject("Directional sun", typeof(Light));
                    lightObj.transform.SetParent(transform, false);
                    directionalSun = lightObj.GetComponent<Light>();
                    directionalSun.type = LightType.Directional;
                    directionalSun.shadows = LightShadows.Soft;
                }
            }
            RenderSettings.sun = directionalSun;
        }

        internal Vector3 GetMerchantPosition(bool nearGate) => nearGate ? gateMerchantPosition : startMerchantPosition;

        public bool IsNearMerchant(Vector3 position)
        {
            const float interactionRadius = 8.5f;
            if (!hasMerchantStalls) return false;
            Vector2 hero = new Vector2(position.x, position.z);
            return (hero - new Vector2(startMerchantPosition.x, startMerchantPosition.z)).sqrMagnitude <= interactionRadius * interactionRadius
                || (hero - new Vector2(gateMerchantPosition.x, gateMerchantPosition.z)).sqrMagnitude <= interactionRadius * interactionRadius;
        }

        Vector3 FindMerchantPosition(bool nearGate)
        {
            float z = nearGate ? BossGateZ - 11f : StartZ + 10f;
            bool onLeft = nearGate ? gateMerchantOnLeft : startMerchantOnLeft;
            float x = PathX(z) + (onLeft ? -7f : 7f);
            return new Vector3(x, NaturalHeight(x, z), z);
        }

        void SpawnMerchantStall(bool nearGate)
        {
            Vector3 position = GetMerchantPosition(nearGate);
            bool onLeft = nearGate ? gateMerchantOnLeft : startMerchantOnLeft;
            Vector3 facing = onLeft ? Vector3.right : Vector3.left;
            var stall = Instantiate(merchantStallPrefab, position, Quaternion.LookRotation(facing), sceneryRoot);
            stall.name = nearGate ? "Лавка перед вратами" : "Лавка на привале";
            RegisterZone(position.x, position.z, 4f, blocking: false);
            RegisterZone(position.x, position.z - 1.6f, 1.6f, blocking: true);
            RegisterZone(position.x, position.z + 1.6f, 1.6f, blocking: true);
        }

        public void GenerateTransition(BiomeDefinition biome, int seed, int stageNumber, MenuTimeOfDay? forcedTimeOfDay = null)
        {
            if (sceneryRoot)
            {
                sceneryRoot.gameObject.SetActive(false);
                sceneryRoot.SetParent(null);
                Destroy(sceneryRoot.gameObject);
            }
            foreach (var item in owned) if (item) Destroy(item);
            owned.Clear();
            occupiedZones.Clear();
            solidObstacles.Clear();
            GrassTuftCount = 0;
            StreetLightCount = 0;
            IsBossFortressGateClosed = false;
            fortressGateTransform = null;

            Biome = biome;
            Seed = seed;
            StageNumber = stageNumber;
            random = new System.Random(seed);

            offset = Next(200f, 9000f);
            phase = Next(0f, Mathf.PI * 2f);
            ConfigureRandomLayout();

            sceneryRoot = new GameObject($"Boss transition {stageNumber} — {seed:X8}").transform;
            sceneryRoot.SetParent(transform, false);

            TimeOfDay = forcedTimeOfDay ?? PickTimeOfDay(biome, seed);
            TimeOfDayLabel = FormatTimeOfDay(TimeOfDay);
            ApplyAtmosphere(biome);

            // Reserve start sanctuary and boss threshold plaza
            RegisterZone(PathX(StartZ), StartZ, 11f, blocking: false);
            RegisterZone(PathX(BossGateZ), BossGateZ, 13f, blocking: false);

            hasMerchantStalls = merchantStallPrefab;
            if (hasMerchantStalls)
            {
                startMerchantPosition = FindMerchantPosition(false);
                gateMerchantPosition = FindMerchantPosition(true);
                SpawnMerchantStall(false);
                SpawnMerchantStall(true);
            }
            BuildLargeTerrainMesh();
            BuildBossFortress(biome, PathX(BossGateZ), BossGateZ);
            PlaceRockOutcrops(biome);
            PlaceGiantTrees(biome);
            PlaceBorderBarricades(biome);
            PlaceGrassAndDetails(biome);
            PlaceStreetLighting(biome);
            BuildSurroundingMountainRange(biome);
        }

        void ConfigureRandomLayout()
        {
            LayoutArchetype = (TransitionLayoutArchetype)random.Next(5);
            pathBaseX = Next(-12f, 12f);
            startMerchantOnLeft = random.Next(2) == 0;
            gateMerchantOnLeft = random.Next(2) == 0;

            switch (LayoutArchetype)
            {
                case TransitionLayoutArchetype.NarrowGorge:
                    LayoutArchetypeLabel = "Тесное ущелье";
                    pathAmp1 = Next(11f, 18f);
                    pathFreq1 = Next(0.018f, 0.025f);
                    pathAmp2 = Next(4f, 7f);
                    pathFreq2 = Next(0.048f, 0.062f);
                    elevationSlope = Next(4.5f, 8.5f);
                    activePlayableHalfWidth = 76f;
                    break;

                case TransitionLayoutArchetype.SwitchbackPass:
                    LayoutArchetypeLabel = "Серпантинный перевал";
                    pathAmp1 = Next(24f, 34f);
                    pathFreq1 = Next(0.024f, 0.032f);
                    pathAmp2 = Next(8f, 13f);
                    pathFreq2 = Next(0.055f, 0.072f);
                    elevationSlope = Next(5.5f, 10.5f);
                    activePlayableHalfWidth = 104f;
                    break;

                case TransitionLayoutArchetype.OpenMeadow:
                    LayoutArchetypeLabel = "Просторные луга";
                    pathAmp1 = Next(10f, 16f);
                    pathFreq1 = Next(0.014f, 0.020f);
                    pathAmp2 = Next(3f, 6f);
                    pathFreq2 = Next(0.036f, 0.048f);
                    elevationSlope = Next(-1.5f, 2.5f);
                    activePlayableHalfWidth = PlayableHalfWidth;
                    break;

                case TransitionLayoutArchetype.RuinedCauseway:
                    LayoutArchetypeLabel = "Древний тракт";
                    pathAmp1 = Next(14f, 22f);
                    pathFreq1 = Next(0.019f, 0.026f);
                    pathAmp2 = Next(7f, 11f);
                    pathFreq2 = Next(0.050f, 0.066f);
                    elevationSlope = Next(2f, 6f);
                    activePlayableHalfWidth = 94f;
                    break;

                case TransitionLayoutArchetype.WindingValley:
                default:
                    LayoutArchetypeLabel = "Извилистая долина";
                    pathAmp1 = Next(16f, 25f);
                    pathFreq1 = Next(0.018f, 0.025f);
                    pathAmp2 = Next(5f, 9f);
                    pathFreq2 = Next(0.046f, 0.060f);
                    elevationSlope = Next(2f, 5f);
                    activePlayableHalfWidth = PlayableHalfWidth;
                    break;
            }
        }

        void Update()
        {
            if (viewCamera && RenderSettings.fog)
            {
                Vector3 fwd = viewCamera.transform.forward;
                if (fwd.sqrMagnitude > 0.001f)
                {
                    float scatter = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(fwd.normalized, sunDirection)), 4f);
                    RenderSettings.fogColor = Color.Lerp(horizonFogColor, horizonSunGlowColor, scatter * 0.45f);
                }
            }

            if (fortressGateTransform)
            {
                Vector3 gp = fortressGateTransform.position;
                float targetY = IsBossFortressGateClosed ? fortressGateClosedY : fortressGateOpenY;
                gp.y = Mathf.MoveTowards(gp.y, targetY, 18f * Time.deltaTime);
                fortressGateTransform.position = gp;
            }

            if (portalRing && portalRing.enabled)
            {
                Vector3 gateCenter = BossGatePosition;
                float pulse = 1f + Mathf.Sin(Time.time * 3.2f) * 0.06f;
                int n = portalRing.positionCount;
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    float r = 4.2f * pulse;
                    float wx = gateCenter.x + Mathf.Cos(a) * r;
                    float wz = gateCenter.z + Mathf.Sin(a) * r;
                    portalRing.SetPosition(i, new Vector3(wx, Height(wx, wz) + 0.16f, wz));
                }
            }
        }

        public float PathX(float z)
        {
            return pathBaseX
                + Mathf.Sin(z * pathFreq1 + phase) * pathAmp1
                + Mathf.Sin(z * pathFreq2 + phase * 1.7f + 1.1f) * pathAmp2;
        }

        public float DistanceFromRoad(float x, float z) => Mathf.Abs(x - PathX(z));

        static float SmoothStep01(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        public float Height(float x, float z)
        {
            float height = NaturalHeight(x, z);
            if (!hasMerchantStalls) return height;
            height = BlendMerchantPad(height, x, z, startMerchantPosition);
            return BlendMerchantPad(height, x, z, gateMerchantPosition);
        }

        static float BlendMerchantPad(float height, float x, float z, Vector3 pad)
        {
            float offsetZ = Mathf.Abs(z - pad.z);
            if (offsetZ >= 6.8f) return height;
            // Include the terrain mesh's 1.6 m grid beyond the 3.16 × 6.43 m rotated stall footprint.
            float fade = Mathf.Max(SmoothStep01(3.2f, 5.2f, Mathf.Abs(x - pad.x)), SmoothStep01(4.8f, 6.8f, offsetZ));
            return Mathf.Lerp(pad.y, height, fade);
        }

        float NaturalHeight(float x, float z)
        {
            if (!Biome) return 0f;

            float macro = Mathf.PerlinNoise(offset + x * Biome.noiseScale * 0.8f, offset + z * Biome.noiseScale * 0.8f);
            float detail = Mathf.PerlinNoise(offset + 137f + x * 0.075f, offset + 137f + z * 0.075f) * 0.28f;
            float ridgeNoise = Mathf.PerlinNoise(offset + 511f + x * Biome.noiseScale * 0.6f, offset + 511f + z * Biome.noiseScale * 0.6f);
            float ridge = 1f - Mathf.Abs(ridgeNoise * 2f - 1f);
            float rawTerrain = (macro * 0.72f + ridge * 0.28f) * (Biome.relief * 1.15f) + detail * Mathf.Min(Biome.relief * 0.35f, 2.5f);

            float roadCenterX = PathX(z);
            float roadMacro = Mathf.PerlinNoise(offset + roadCenterX * Biome.noiseScale * 0.42f, offset + z * Biome.noiseScale * 0.42f);
            float roadElevation = roadMacro * Mathf.Min(Biome.relief * 0.45f, 4.8f) + SmoothStep01(0f, BossGateZ, z) * elevationSlope;

            float distToRoad = Mathf.Abs(x - roadCenterX);
            float roadBlend = SmoothStep01(RoadHalfWidth * 0.9f, RoadHalfWidth + 9.5f, distToRoad);
            float height = Mathf.Lerp(roadElevation, rawTerrain, roadBlend);

            // Valley walls framing the wide expedition corridor
            float sideWall = SmoothStep01(activePlayableHalfWidth - 18f, MaxX - 6f, Mathf.Abs(x));
            float startWall = SmoothStep01(-16f, MinZ + 4f, z);
            float endWall = SmoothStep01(BossGateZ + 22f, MaxZ - 8f, z);
            float rim = Mathf.Max(sideWall, Mathf.Max(startWall, endWall)) * (Biome.relief * 1.15f + 7f);
            height += rim * SmoothStep01(RoadHalfWidth + 2f, RoadHalfWidth + 14f, distToRoad);

            // Level start clearing
            float startDist = Vector2.Distance(new Vector2(x, z), new Vector2(PathX(StartZ), StartZ));
            float startFlat = 1f - SmoothStep01(5f, 13f, startDist);
            if (startFlat > 0f)
            {
                float startBase = Mathf.PerlinNoise(offset + PathX(StartZ) * Biome.noiseScale * 0.42f, offset + StartZ * Biome.noiseScale * 0.42f)
                    * Mathf.Min(Biome.relief * 0.45f, 4.8f);
                height = Mathf.Lerp(height, startBase, startFlat * 0.9f);
            }

            // Level boss gate arena pad (wide 24m fighting arena for Lich Boss)
            float gateDist = Vector2.Distance(new Vector2(x, z), new Vector2(PathX(BossGateZ), BossGateZ));
            float gateFlat = 1f - SmoothStep01(12f, 24f, gateDist);
            if (gateFlat > 0f)
            {
                float gateBase = Mathf.PerlinNoise(offset + PathX(BossGateZ) * Biome.noiseScale * 0.42f, offset + BossGateZ * Biome.noiseScale * 0.42f)
                    * Mathf.Min(Biome.relief * 0.45f, 4.8f) + elevationSlope;
                height = Mathf.Lerp(height, gateBase, gateFlat * 0.9f);
            }

            return height;
        }

        public Vector3 ClampToPlayableBounds(Vector3 pos, float radius)
        {
            pos.x = Mathf.Clamp(pos.x, -activePlayableHalfWidth + radius, activePlayableHalfWidth - radius);
            pos.z = Mathf.Clamp(pos.z, -20f + radius, BossGateZ + 16f - radius);
            return pos;
        }

        public void SetBossFortressGateClosed(bool closed)
        {
            IsBossFortressGateClosed = closed;
        }

        public bool IsInsideBossFortress(Vector3 pos)
        {
            float cx = PathX(BossGateZ);
            return pos.z >= BossGateZ - 19.5f && pos.z <= BossGateZ + 20.5f && Mathf.Abs(pos.x - cx) <= 22f;
        }

        public Vector3 ResolveTreeAndRockCollisions(Vector3 candidate, Vector3 previous, float unitRadius)
        {
            if (IsBossFortressGateClosed && previous.z >= BossGateZ - 20.5f && candidate.z < BossGateZ - 19.6f)
                candidate.z = BossGateZ - 19.6f;

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < solidObstacles.Count; i++)
                {
                    var obs = solidObstacles[i];
                    float minD = obs.radius + unitRadius;
                    float dx = candidate.x - obs.x;
                    float dz = candidate.z - obs.z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq < minD * minD)
                    {
                        float d = Mathf.Sqrt(dSq);
                        if (d > 1e-4f)
                        {
                            candidate.x = obs.x + (dx / d) * minD;
                            candidate.z = obs.z + (dz / d) * minD;
                        }
                        else
                        {
                            candidate.x = previous.x;
                            candidate.z = previous.z;
                        }
                    }
                }
            }
            return candidate;
        }

        public bool TryGetAnyTreeObstacle(out Vector3 worldPos, out float radius)
        {
            for (int i = 0; i < solidObstacles.Count; i++)
            {
                var obs = solidObstacles[i];
                if (!obs.isTree) continue;
                worldPos = new Vector3(obs.x, Height(obs.x, obs.z), obs.z);
                radius = obs.radius;
                return true;
            }
            worldPos = Vector3.zero;
            radius = 0f;
            return false;
        }

        float Slope(float x, float z)
        {
            const float eps = 0.8f;
            float hx = (Height(x + eps, z) - Height(x - eps, z)) / (2f * eps);
            float hz = (Height(x, z + eps) - Height(x, z - eps)) / (2f * eps);
            return Mathf.Sqrt(hx * hx + hz * hz);
        }

        void BuildLargeTerrainMesh()
        {
            const int countX = 210; // 210 * 2.0 = 420m (-210..+210)
            const int countZ = 280; // 280 * 2.0 = 560m (-96..+464)
            const float step = 2.0f;
            const float normalEps = 0.65f;

            int sizeX = countX + 1;
            int sizeZ = countZ + 1;
            int vertCount = sizeX * sizeZ;

            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[countX * countZ * 6];

            for (int z = 0; z < sizeZ; z++)
            {
                float pz = MinZ + z * step;
                for (int x = 0; x < sizeX; x++)
                {
                    float px = MinX + x * step;
                    float py = Height(px, pz);
                    int idx = z * sizeX + x;
                    vertices[idx] = new Vector3(px, py, pz);

                    float dhx = Height(px + normalEps, pz) - Height(px - normalEps, pz);
                    float dhz = Height(px, pz + normalEps) - Height(px, pz - normalEps);
                    normals[idx] = new Vector3(-dhx, 2f * normalEps, -dhz).normalized;

                    float distToRoad = DistanceFromRoad(px, pz);
                    float vergeShade = SmoothStep01(RoadHalfWidth, RoadHalfWidth + 1.8f, distToRoad);
                    float shade = Mathf.Lerp(0.94f, 1.04f, Mathf.Clamp01(py / Mathf.Max(4f, Biome.relief))) * Mathf.Lerp(0.92f, 1f, vergeShade);
                    colors[idx] = new Color(shade, shade, shade, 1f);
                }
            }

            int tri = 0;
            for (int z = 0; z < countZ; z++)
            for (int x = 0; x < countX; x++)
            {
                int i00 = z * sizeX + x;
                int i10 = i00 + 1;
                int i01 = i00 + sizeX;
                int i11 = i01 + 1;

                float diagA = Mathf.Abs(vertices[i00].y - vertices[i11].y);
                float diagB = Mathf.Abs(vertices[i10].y - vertices[i01].y);
                if (diagA <= diagB)
                {
                    indices[tri++] = i00; indices[tri++] = i01; indices[tri++] = i11;
                    indices[tri++] = i00; indices[tri++] = i11; indices[tri++] = i10;
                }
                else
                {
                    indices[tri++] = i00; indices[tri++] = i01; indices[tri++] = i10;
                    indices[tri++] = i10; indices[tri++] = i01; indices[tri++] = i11;
                }
            }

            var mesh = new Mesh { name = "Boss transition terrain", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            owned.Add(mesh);

            var obj = new GameObject("Boss transition terrain", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(sceneryRoot, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateSurfaceMaterial("ground");
        }

        void BuildBossFortress(BiomeDefinition biome, float gateX, float gateZ)
        {
            var masonryVerts = new List<Vector3>();
            var masonryColors = new List<Color>();
            var masonryIndices = new List<int>();

            float baseGroundY = Height(gateX, gateZ);
            Color stone = Color.Lerp(new Color(0.24f, 0.27f, 0.34f), biome.highland * 1.4f, 0.45f);
            Color stoneLight = stone * 1.18f;
            Color stoneDark = stone * 0.72f;

            const float halfW = 24f;
            const float frontZ = -22f;
            const float backZ = 18f;
            fortressEntranceZ = gateZ + frontZ;

            Vector3 ToWorld(float lx, float ly, float lz) => new Vector3(gateX + lx, baseGroundY + ly, gateZ + lz);

            void AddWallSegment(float cx, float cz, float wx, float h, float wz, bool registerSolid = true)
            {
                Vector3 wp = ToWorld(cx, -3.0f, cz);
                AddBox(masonryVerts, masonryColors, masonryIndices, wp, Quaternion.identity, new Vector3(wx, h + 3.0f, wz), stone);
                AddBox(masonryVerts, masonryColors, masonryIndices, ToWorld(cx, h, cz), Quaternion.identity, new Vector3(wx + 0.5f, 0.9f, wz + 0.5f), stoneLight);
                if (!registerSolid) return;
                float step = 3.2f;
                if (wx >= wz)
                {
                    for (float sx = -wx * 0.5f + 1.5f; sx <= wx * 0.5f - 1.5f; sx += step)
                        RegisterZone(gateX + cx + sx, gateZ + cz, 1.8f, blocking: true, solidRadius: 1.75f);
                }
                else
                {
                    for (float sz = -wz * 0.5f + 1.5f; sz <= wz * 0.5f - 1.5f; sz += step)
                        RegisterZone(gateX + cx, gateZ + cz + sz, 1.8f, blocking: true, solidRadius: 1.75f);
                }
            }

            void AddWatchtower(float tx, float tz, float h, bool withBrazier)
            {
                AddBox(masonryVerts, masonryColors, masonryIndices, ToWorld(tx, -3.2f, tz), Quaternion.identity, new Vector3(5.2f, 4.0f, 5.2f), stoneDark);
                AddBox(masonryVerts, masonryColors, masonryIndices, ToWorld(tx, -3.2f, tz), Quaternion.identity, new Vector3(4.2f, h + 3.2f, 4.2f), stone);
                AddBox(masonryVerts, masonryColors, masonryIndices, ToWorld(tx, h, tz), Quaternion.identity, new Vector3(5.0f, 1.3f, 5.0f), stoneLight);
                RegisterZone(gateX + tx, gateZ + tz, 3.0f, blocking: true, solidRadius: 2.8f);

                if (withBrazier)
                {
                    var brazierLightObj = new GameObject("FortressFrostFlame", typeof(Light));
                    brazierLightObj.transform.SetParent(sceneryRoot, false);
                    brazierLightObj.transform.position = ToWorld(tx, 5.2f, tz);
                    var pt = brazierLightObj.GetComponent<Light>();
                    pt.type = LightType.Point;
                    pt.color = new Color(0.36f, 0.80f, 1.0f);
                    pt.range = 24f;
                    pt.intensity = 18f;
                }
            }

            // Enclosing fortress walls (with 10m wide front entrance archway at z = frontZ)
            AddWallSegment(-14.5f, frontZ, 19f, 9.5f, 3.2f);
            AddWallSegment(14.5f, frontZ, 19f, 9.5f, 3.2f);
            AddBox(masonryVerts, masonryColors, masonryIndices, ToWorld(0f, 8.8f, frontZ), Quaternion.identity, new Vector3(13f, 2.4f, 3.4f), stoneDark);

            // Side walls
            float sideLen = backZ - frontZ;
            float sideMidZ = (frontZ + backZ) * 0.5f;
            AddWallSegment(-halfW, sideMidZ, 3.2f, 10.5f, sideLen);
            AddWallSegment(halfW, sideMidZ, 3.2f, 10.5f, sideLen);

            // Back wall behind the portal
            AddWallSegment(0f, backZ, halfW * 2f + 3.2f, 11.5f, 3.2f);

            // 6 Watchtowers (2 front entrance towers, 2 mid-flank, 2 rear portal towers)
            AddWatchtower(-6.8f, frontZ, 14.5f, true);
            AddWatchtower(6.8f, frontZ, 14.5f, true);
            AddWatchtower(-halfW, frontZ, 16.5f, false);
            AddWatchtower(halfW, frontZ, 16.5f, false);
            AddWatchtower(-7.4f, 1.5f, 15.0f, true);
            AddWatchtower(7.4f, 1.5f, 15.0f, true);

            // Rear portal arch
            AddBox(masonryVerts, masonryColors, masonryIndices, ToWorld(0f, 10.2f, 1.5f), Quaternion.identity, new Vector3(12.2f, 2.6f, 2.8f), stone);
            AddBox(masonryVerts, masonryColors, masonryIndices, ToWorld(0f, 12.8f, 1.5f), Quaternion.identity, new Vector3(5.6f, 1.4f, 3.0f), stoneLight);

            var gateMesh = BuildRawMesh("Boss fortress", masonryVerts, masonryColors, masonryIndices);
            owned.Add(gateMesh);
            var gateObj = new GameObject("Boss frost fortress", typeof(MeshFilter), typeof(MeshRenderer));
            gateObj.transform.SetParent(sceneryRoot, false);
            gateObj.GetComponent<MeshFilter>().sharedMesh = gateMesh;
            gateObj.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateSurfaceMaterial("masonry");

            // Animated closing portcullis gate at front entrance
            var portcullis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(portcullis.GetComponent<Collider>());
            portcullis.name = "FortressPortcullisGate";
            portcullis.transform.SetParent(sceneryRoot, false);
            portcullis.transform.localScale = new Vector3(10.2f, 8.2f, 0.8f);
            fortressGateClosedY = baseGroundY + 3.8f;
            fortressGateOpenY = baseGroundY + 13.5f;
            portcullis.transform.position = new Vector3(gateX, fortressGateOpenY, fortressEntranceZ);
            var gateMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            gateMat.SetColor("_BaseColor", new Color(0.18f, 0.24f, 0.34f, 1f));
            gateMat.SetColor("_EmissionColor", new Color(0.08f, 0.28f, 0.45f, 1f));
            gateMat.EnableKeyword("_EMISSION");
            owned.Add(gateMat);
            portcullis.GetComponent<MeshRenderer>().sharedMaterial = gateMat;
            fortressGateTransform = portcullis.transform;

            // Decorative Ice Spires around the fortress courtyard
            var spirePrefab = Resources.Load<GameObject>("Bosses/Lich/IceSpire");
            if (spirePrefab)
            {
                Vector3[] spireOffsets =
                {
                    new Vector3(-16f, 0f, -12f), new Vector3(16f, 0f, -12f),
                    new Vector3(-17f, 0f, 8f), new Vector3(17f, 0f, 8f)
                };
                for (int i = 0; i < spireOffsets.Length; i++)
                {
                    Vector3 sp = ToWorld(spireOffsets[i].x, 0f, spireOffsets[i].z);
                    sp.y = Height(sp.x, sp.z);
                    var inst = Instantiate(spirePrefab, sp, Quaternion.Euler(0f, i * 75f, 0f), sceneryRoot);
                    inst.transform.localScale = Vector3.one * 2.1f;
                }
            }

            // Glowing threshold portal ring on the ground inside the Boss Gate
            var ringObj = new GameObject("BossPortalRing");
            ringObj.transform.SetParent(sceneryRoot, false);
            ringObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            portalRing = ringObj.AddComponent<LineRenderer>();
            if (!portalMaterial)
            {
                var sh = Resources.Load<Shader>("Effects/SelectionRing");
                if (!sh) sh = Shader.Find("Sprites/Default");
                portalMaterial = new Material(sh);
            }
            portalRing.sharedMaterial = portalMaterial;
            portalRing.useWorldSpace = true;
            portalRing.loop = true;
            portalRing.positionCount = 64;
            portalRing.widthMultiplier = 0.22f;
            portalRing.alignment = LineAlignment.TransformZ;
            portalRing.shadowCastingMode = ShadowCastingMode.Off;
            portalRing.startColor = portalRing.endColor = new Color(1f, 0.72f, 0.24f, 0.88f);
            portalRing.enabled = true;
        }

        void PlaceGiantTrees(BiomeDefinition biome)
        {
            var allTrees = Resources.LoadAll<GameObject>("LandscapeModels/Trees/Prefabs");
            var style = ResolveStyle(biome);
            var candidates = new List<GameObject>();
            if (biome.decorationPrefabs != null && biome.decorationPrefabs.Length > 0)
            {
                candidates.AddRange(biome.decorationPrefabs);
            }
            else
            {
                for (int i = 0; i < allTrees.Length; i++)
                {
                    var t = allTrees[i];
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
                    if (match) candidates.Add(t);
                }
                if (candidates.Count == 0) candidates.AddRange(allTrees);
            }

            if (candidates.Count == 0) return;

            // Large dense forest across the 320m x 440m corridor with towering trees
            int targetCount = Mathf.RoundToInt(Mathf.Max(140, biome.decorationCount) * 3.4f);
            int placed = 0;
            int attempts = 0;
            int maxAttempts = targetCount * 8;

            while (placed < targetCount && attempts < maxAttempts)
            {
                attempts++;
                float x = Next(-138f, 138f);
                float z = Next(-30f, 378f);

                float grove = Mathf.PerlinNoise(offset * 0.31f + x * 0.036f, offset * 0.31f + z * 0.036f);
                if (grove < 0.27f && random.NextDouble() > 0.22f)
                    continue;

                float baseScale = Next(biome.decorationScale.x, biome.decorationScale.y);
                // Giant trees (2.8x - 4.5x boost) as requested by user
                float giantMultiplier = Next(2.85f, 4.55f);
                float finalScale = baseScale * giantMultiplier;
                float canopySpacing = 2.6f * baseScale;

                if (Slope(x, z) > 0.78f) continue;

                var prefab = candidates[random.Next(candidates.Count)];
                if (!prefab) continue;
                bool isStump = prefab.name.IndexOf("stump", StringComparison.OrdinalIgnoreCase) >= 0;
                float trunkCollisionRadius = isStump
                    ? Mathf.Clamp(0.65f * baseScale, 0.55f, 1.15f)
                    : Mathf.Clamp(0.42f * finalScale, 1.0f, 2.35f);

                if (DistanceFromRoad(x, z) < RoadHalfWidth + RoadShoulderWidth + 2.4f + trunkCollisionRadius) continue;
                if (IsOccupied(x, z, canopySpacing)) continue;

                placed++;
                RegisterZone(x, z, canopySpacing, blocking: true, solidRadius: trunkCollisionRadius, isTree: true);

                Vector3 pos = new Vector3(x, Height(x, z) - 0.22f, z);
                Quaternion rot = Quaternion.Euler(Next(-2.5f, 2.5f), Next(0f, 360f), Next(-2.5f, 2.5f));
                var inst = Instantiate(prefab, pos, rot, sceneryRoot);
                inst.transform.localScale *= finalScale;

                float invScale = 1f / Mathf.Max(0.1f, finalScale);
                var col = inst.GetComponent<CapsuleCollider>();
                if (!col) col = inst.AddComponent<CapsuleCollider>();
                col.radius = trunkCollisionRadius * invScale;
                col.height = 12f * invScale;
                col.center = new Vector3(0f, 4f * invScale, 0f);
            }
        }

        void PlaceRockOutcrops(BiomeDefinition biome)
        {
            var rockVerts = new List<Vector3>();
            var rockColors = new List<Color>();
            var rockIndices = new List<int>();

            int targetClusters = Mathf.RoundToInt(Mathf.Max(20, biome.rockClusterCount) * 2.8f);
            int placed = 0;
            int attempts = 0;
            int maxAttempts = targetClusters * 14;

            while (placed < targetClusters && attempts < maxAttempts)
            {
                attempts++;
                float x = Next(-132f, 132f);
                float z = Next(-24f, 372f);
                float mainRadius = Next(1.4f, 3.1f);

                if (Slope(x, z) > 1.85f) continue;
                if (DistanceFromRoad(x, z) < RoadHalfWidth + RoadShoulderWidth + 2.2f + mainRadius) continue;
                if (IsOccupied(x, z, mainRadius * 1.15f)) continue;

                placed++;
                RegisterZone(x, z, mainRadius * 1.15f, blocking: true, solidRadius: mainRadius * 0.95f);

                int stones = 1 + random.Next(3);
                for (int s = 0; s < stones; s++)
                {
                    float rx = s == 0 ? x : x + Next(-mainRadius * 1.4f, mainRadius * 1.4f);
                    float rz = s == 0 ? z : z + Next(-mainRadius * 1.4f, mainRadius * 1.4f);
                    float r = s == 0 ? mainRadius : mainRadius * Next(0.42f, 0.72f);
                    if (DistanceFromRoad(rx, rz) < RoadHalfWidth + RoadShoulderWidth + 1.5f + r) continue;

                    float ry = Height(rx, rz);
                    Vector3 size = new Vector3(r * Next(0.9f, 1.35f), r * Next(0.65f, 1.2f), r * Next(0.9f, 1.35f));
                    Color col = Color.Lerp(Color.white, Biome.highland * Next(0.85f, 1.18f) * 1.8f, 0.7f);
                    AddBoulder(rockVerts, rockColors, rockIndices, new Vector3(rx, ry - size.y * 0.28f, rz), size, col, random.Next());
                }
            }

            if (rockVerts.Count > 0)
            {
                var mesh = BuildRawMesh("Rocks", rockVerts, rockColors, rockIndices);
                owned.Add(mesh);
                var obj = new GameObject("Rock outcrops", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(sceneryRoot, false);
                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                obj.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateSurfaceMaterial("rock");
            }
        }

        void PlaceGrassAndDetails(BiomeDefinition biome)
        {
            var allGrass = Resources.LoadAll<GameObject>("LandscapeModels/Grass/Prefabs");
            var allDetails = Resources.LoadAll<GameObject>("LandscapeModels/DireDetails/Prefabs");

            if (allGrass.Length > 0)
            {
                float density = Mathf.Max(0.75f, biome.grassDensity);
                int clusters = Mathf.RoundToInt(820 * density);
                var batches = new Dictionary<Material, List<CombineInstance>>();

                for (int c = 0; c < clusters; c++)
                {
                    float cz = Next(-22f, 362f);
                    bool nearRoad = random.Next(100) < 75;
                    float cx = nearRoad
                        ? PathX(cz) + (random.Next(2) == 0 ? -1f : 1f) * Next(RoadHalfWidth + 0.6f, 46f)
                        : Next(-activePlayableHalfWidth + 6f, activePlayableHalfWidth - 6f);
                    if (DistanceFromRoad(cx, cz) < RoadHalfWidth + 0.6f || Slope(cx, cz) > 0.58f) continue;

                    int tufts = 3 + random.Next(4);
                    for (int t = 0; t < tufts; t++)
                    {
                        float gx = cx + Next(-2.8f, 2.8f);
                        float gz = cz + Next(-2.8f, 2.8f);
                        if (DistanceFromRoad(gx, gz) < RoadHalfWidth + 0.45f) continue;
                        var prefab = allGrass[random.Next(allGrass.Length)];
                        if (!prefab) continue;
                        var mf = prefab.GetComponentInChildren<MeshFilter>(true);
                        var mr = prefab.GetComponentInChildren<MeshRenderer>(true);
                        if (!mf || !mf.sharedMesh || !mr || !mr.sharedMaterial) continue;

                        Vector3 pos = new Vector3(gx, Height(gx, gz) - 0.04f, gz);
                        Quaternion rot = Quaternion.Euler(0f, Next(0f, 360f), 0f);
                        Vector3 scl = prefab.transform.localScale * Next(1.05f, 1.95f);
                        Matrix4x4 mtx = Matrix4x4.TRS(pos, rot, scl);

                        if (!batches.TryGetValue(mr.sharedMaterial, out var list))
                        {
                            list = new List<CombineInstance>();
                            batches[mr.sharedMaterial] = list;
                        }
                        list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = mtx });
                        GrassTuftCount++;
                    }
                }

                int batchIdx = 0;
                foreach (var kv in batches)
                {
                    var list = kv.Value;
                    if (list.Count == 0) continue;
                    const int maxPerMesh = 2500;
                    for (int start = 0; start < list.Count; start += maxPerMesh)
                    {
                        int count = Mathf.Min(maxPerMesh, list.Count - start);
                        var slice = list.GetRange(start, count);
                        var combined = new Mesh { name = $"GrassBatch_{batchIdx++}", indexFormat = IndexFormat.UInt32 };
                        combined.CombineMeshes(slice.ToArray(), mergeSubMeshes: true, useMatrices: true);
                        owned.Add(combined);
                        var go = new GameObject(combined.name, typeof(MeshFilter), typeof(MeshRenderer));
                        go.transform.SetParent(sceneryRoot, false);
                        go.GetComponent<MeshFilter>().sharedMesh = combined;
                        var mr = go.GetComponent<MeshRenderer>();
                        mr.sharedMaterial = kv.Key;
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                    }
                }
            }

            if (allDetails.Length > 0 && biome.debrisDensity > 0.01f)
            {
                var style = ResolveStyle(biome);
                int count = Mathf.RoundToInt(95 * biome.debrisDensity);
                for (int i = 0; i < count; i++)
                {
                    float z = Next(-12f, 355f);
                    float side = random.Next(2) == 0 ? -1f : 1f;
                    float x = PathX(z) + side * Next(RoadHalfWidth + RoadShoulderWidth + 1.2f, 16f);
                    if (Slope(x, z) > 0.65f || IsOccupied(x, z, 0.8f)) continue;
                    var prefab = allDetails[random.Next(allDetails.Length)];
                    if (!prefab) continue;
                    if ((style == BiomeStyle.EmeraldValley || style == BiomeStyle.Pinewood) &&
                        prefab.name.IndexOf("bone", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    var inst = Instantiate(prefab, new Vector3(x, Height(x, z) - 0.05f, z),
                        Quaternion.Euler(Next(-4f, 4f), Next(0f, 360f), Next(-4f, 4f)), sceneryRoot);
                    inst.transform.localScale *= Next(1.0f, 1.65f);
                }
            }
        }

        void PlaceStreetLighting(BiomeDefinition biome)
        {
            if (TimeOfDay != MenuTimeOfDay.Night && TimeOfDay != MenuTimeOfDay.Dusk) return;

            var style = ResolveStyle(biome);
            Color lanternColor = style == BiomeStyle.CursedWastes
                ? new Color(0.36f, 0.96f, 0.78f, 1f)
                : new Color(1.0f, 0.72f, 0.34f, 1f);
            float pointIntensity = TimeOfDay == MenuTimeOfDay.Night ? 20f : 10f;
            float pointRange = TimeOfDay == MenuTimeOfDay.Night ? 22f : 16f;

            var unlitSh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!unlitSh) unlitSh = Shader.Find("Standard");
            var orbMat = new Material(unlitSh) { name = "StreetLanternOrb (Runtime)" };
            orbMat.SetColor("_BaseColor", lanternColor * 1.4f);
            orbMat.SetColor("_Color", lanternColor * 1.4f);
            owned.Add(orbMat);

            var postMat = GetOrCreateSurfaceMaterial("masonry");

            void SpawnLantern(float lx, float lz, float yawDeg)
            {
                float ly = Height(lx, lz);
                var lamp = new GameObject($"StreetLantern_{StreetLightCount}");
                lamp.transform.SetParent(sceneryRoot, false);
                lamp.transform.SetPositionAndRotation(new Vector3(lx, ly, lz), Quaternion.Euler(0f, yawDeg, 0f));

                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(post.GetComponent<Collider>());
                post.transform.SetParent(lamp.transform, false);
                post.transform.localPosition = new Vector3(0f, 1.85f, 0f);
                post.transform.localScale = new Vector3(0.18f, 1.85f, 0.18f);
                post.GetComponent<MeshRenderer>().sharedMaterial = postMat;

                var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(arm.GetComponent<Collider>());
                arm.transform.SetParent(lamp.transform, false);
                arm.transform.localPosition = new Vector3(0f, 3.55f, 0.38f);
                arm.transform.localScale = new Vector3(0.12f, 0.12f, 0.95f);
                arm.GetComponent<MeshRenderer>().sharedMaterial = postMat;

                var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(orb.GetComponent<Collider>());
                orb.transform.SetParent(lamp.transform, false);
                orb.transform.localPosition = new Vector3(0f, 3.28f, 0.78f);
                orb.transform.localScale = Vector3.one * 0.38f;
                orb.GetComponent<MeshRenderer>().sharedMaterial = orbMat;

                var ptObj = new GameObject("LanternPointLight", typeof(Light));
                ptObj.transform.SetParent(lamp.transform, false);
                ptObj.transform.localPosition = new Vector3(0f, 3.22f, 0.78f);
                var pt = ptObj.GetComponent<Light>();
                pt.type = LightType.Point;
                pt.color = lanternColor;
                pt.range = pointRange;
                pt.intensity = pointIntensity;
                pt.shadows = LightShadows.None;

                RegisterZone(lx, lz, 0.45f, blocking: true, solidRadius: 0.35f);
                StreetLightCount++;
            }

            // Road lampposts every 22m on alternating sides
            int idx = 0;
            for (float z = StartZ + 8f; z <= BossGateZ - 16f; z += 22f)
            {
                float side = (idx++ % 2 == 0) ? -1f : 1f;
                float lx = PathX(z) + side * (RoadHalfWidth + 1.15f);
                float yaw = side < 0f ? 90f : -90f;
                SpawnLantern(lx, z, yaw);
            }

            // Start sanctuary lantern
            SpawnLantern(PathX(StartZ) + 4.8f, StartZ + 1.5f, -120f);
            // Merchant stall lanterns
            if (hasMerchantStalls)
            {
                SpawnLantern(startMerchantPosition.x + (startMerchantOnLeft ? 2.4f : -2.4f), startMerchantPosition.z, startMerchantOnLeft ? 90f : -90f);
                SpawnLantern(gateMerchantPosition.x + (gateMerchantOnLeft ? 2.4f : -2.4f), gateMerchantPosition.z, gateMerchantOnLeft ? 90f : -90f);
            }
        }

        void PlaceBorderBarricades(BiomeDefinition biome)
        {
            var barVerts = new List<Vector3>();
            var barColors = new List<Color>();
            var barIndices = new List<int>();

            Color rockCol = Color.Lerp(Color.white, biome.highland * 1.85f, 0.72f);

            void AddBarrierCluster(float bx, float bz, float r)
            {
                float by = Height(bx, bz);
                Vector3 sz = new Vector3(r * Next(1.1f, 1.45f), r * Next(0.95f, 1.55f), r * Next(1.1f, 1.45f));
                AddBoulder(barVerts, barColors, barIndices, new Vector3(bx, by - sz.y * 0.25f, bz), sz, rockCol * Next(0.85f, 1.12f), random.Next());
                RegisterZone(bx, bz, r * 0.9f, blocking: true, solidRadius: r * 0.85f);
            }

            // Left & Right natural canyon rockslides along playable boundary
            for (float z = -22f; z <= BossGateZ + 18f; z += 6.5f)
            {
                AddBarrierCluster(-activePlayableHalfWidth - Next(1.0f, 3.2f), z + Next(-1.5f, 1.5f), Next(2.4f, 3.8f));
                AddBarrierCluster(activePlayableHalfWidth + Next(1.0f, 3.2f), z + Next(-1.5f, 1.5f), Next(2.4f, 3.8f));
            }

            // Behind StartZ & behind BossGateZ
            for (float x = -activePlayableHalfWidth; x <= activePlayableHalfWidth; x += 6.2f)
            {
                AddBarrierCluster(x + Next(-1.2f, 1.2f), -22.5f - Next(0f, 2.5f), Next(2.5f, 3.8f));
                AddBarrierCluster(x + Next(-1.2f, 1.2f), BossGateZ + 18.5f + Next(0f, 2.5f), Next(2.5f, 3.8f));
            }

            if (barVerts.Count > 0)
            {
                var mesh = BuildRawMesh("BorderBarricades", barVerts, barColors, barIndices);
                owned.Add(mesh);
                var obj = new GameObject("Natural border barricades", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(sceneryRoot, false);
                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                obj.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateSurfaceMaterial("rock");
            }
        }

        void BuildSurroundingMountainRange(BiomeDefinition biome)
        {
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();

            Color baseColor = Color.Lerp(Color.white, biome.highland * 2.1f, 0.65f);
            Color summitColor = Color.Lerp(baseColor, biome.peakColor * 1.4f, 0.7f);

            // Far horizon behind Boss Gate
            for (int i = 0; i < 20; i++)
            {
                float x = -205f + i * 21.5f + Next(-5f, 5f);
                float z = 428f + Next(-10f, 20f) + Mathf.Abs(x) * 0.08f;
                AddMountainPeak(verts, cols, tris, new Vector3(x, -6f, z), Next(26f, 40f), Next(40f, 78f), baseColor, summitColor, random.Next());
            }
            // Far horizon behind StartZ (360-degree enclosure so RMB orbit never sees map void!)
            for (int i = 0; i < 20; i++)
            {
                float x = -205f + i * 21.5f + Next(-5f, 5f);
                float z = -76f + Next(-12f, 10f) - Mathf.Abs(x) * 0.06f;
                AddMountainPeak(verts, cols, tris, new Vector3(x, -6f, z), Next(26f, 40f), Next(36f, 68f), baseColor, summitColor, random.Next());
            }
            // Flanking left and right mountain ranges along the entire 560m corridor
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 20; i++)
                {
                    float z = -75f + i * 26.5f + Next(-6f, 6f);
                    float x = side * (172f + Next(-8f, 18f));
                    AddMountainPeak(verts, cols, tris, new Vector3(x, -5f, z), Next(24f, 36f), Next(34f, 68f), baseColor, summitColor, random.Next());
                }
            }

            var mesh = BuildRawMesh("Distant mountains", verts, cols, tris);
            owned.Add(mesh);
            var obj = new GameObject("Surrounding peaks", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(sceneryRoot, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateSurfaceMaterial("rock");
        }

        Material GetOrCreateSurfaceMaterial(string textureName)
        {
            if (!materials.TryGetValue(textureName, out var surface))
            {
                surface = new Material(baseLandscapeMaterial) { name = "Gameplay " + textureName };
                var tex = Resources.Load<Texture2D>("Landscape/" + textureName);
                if (tex) { tex.wrapMode = TextureWrapMode.Repeat; surface.SetTexture("_SurfaceTex", tex); }
                if (textureName == "ground")
                {
                    surface.SetFloat("_IsTerrain", 1f);
                    var pathTex = Resources.Load<Texture2D>("Landscape/path");
                    if (pathTex) { pathTex.wrapMode = TextureWrapMode.Repeat; surface.SetTexture("_PathTex", pathTex); }
                    var rockTex = Resources.Load<Texture2D>("Landscape/rock");
                    if (rockTex) { rockTex.wrapMode = TextureWrapMode.Repeat; surface.SetTexture("_RockTex", rockTex); }
                }
                surface.SetFloat("_TextureScale", 0.16f);
                materials.Add(textureName, surface);
            }
            ApplyShaderProperties(surface);
            return surface;
        }

        void ApplyShaderProperties(Material target)
        {
            if (!target || !Biome) return;
            target.SetFloat("_PathPhase", phase);
            target.SetFloat("_PathOffset", offset);
            target.SetFloat("_PathBaseX", pathBaseX);
            target.SetFloat("_PathAmp1", pathAmp1);
            target.SetFloat("_PathFreq1", pathFreq1);
            target.SetFloat("_PathAmp2", pathAmp2);
            target.SetFloat("_PathFreq2", pathFreq2);
            target.SetFloat("_RoadHalfWidth", RoadHalfWidth);
            target.SetFloat("_HighlandHeight", Mathf.Max(4.5f, Biome.relief * 0.72f));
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

        void ApplyAtmosphere(BiomeDefinition biome)
        {
            var atmosRng = new System.Random(Seed ^ 0x2F4C19);
            float jitter = (float)atmosRng.NextDouble();

            float sunPitch, sunYaw, lightIntensity;
            Color lightColor, zenithColor, horizonColor, groundSkyColor, horizonGlow, cloudColor, cloudShadow;
            float starIntensity, sunSize, sunGlow, hazeStrength, fogMultiplier, aurora;

            switch (TimeOfDay)
            {
                case MenuTimeOfDay.Dawn:
                    sunPitch = Mathf.Lerp(12f, 19f, jitter);
                    sunYaw = Mathf.Lerp(26f, 54f, jitter);
                    lightColor = Color.Lerp(biome.sun, new Color(1f, 0.72f, 0.52f), 0.55f);
                    lightIntensity = 0.92f;
                    zenithColor = Color.Lerp(biome.skyZenithDay, new Color(0.14f, 0.19f, 0.36f), 0.6f);
                    horizonColor = Color.Lerp(biome.fog, biome.dawnDuskHorizon, 0.52f);
                    groundSkyColor = Color.Lerp(biome.ground, new Color(0.08f, 0.07f, 0.09f), 0.5f);
                    horizonGlow = Color.Lerp(biome.dawnDuskHorizon, new Color(1f, 0.64f, 0.38f), 0.4f);
                    cloudColor = Color.Lerp(new Color(1f, 0.82f, 0.70f), biome.sun, 0.35f);
                    cloudShadow = Color.Lerp(zenithColor, new Color(0.26f, 0.24f, 0.34f), 0.6f);
                    starIntensity = 0.10f; sunSize = 0.034f; sunGlow = 0.62f; hazeStrength = 0.55f; fogMultiplier = 0.82f;
                    aurora = biome.auroraIntensity * 0.2f;
                    break;

                case MenuTimeOfDay.Dusk:
                    sunPitch = Mathf.Lerp(9f, 16f, jitter);
                    sunYaw = Mathf.Lerp(-52f, -24f, jitter);
                    lightColor = Color.Lerp(biome.sun, new Color(1f, 0.56f, 0.28f), 0.65f);
                    lightIntensity = 0.96f;
                    zenithColor = Color.Lerp(biome.skyZenithNight, new Color(0.16f, 0.13f, 0.28f), 0.65f);
                    horizonColor = Color.Lerp(biome.fog, biome.dawnDuskHorizon, 0.65f);
                    groundSkyColor = Color.Lerp(biome.ground, new Color(0.07f, 0.05f, 0.08f), 0.6f);
                    horizonGlow = Color.Lerp(biome.dawnDuskHorizon, new Color(1f, 0.44f, 0.18f), 0.55f);
                    cloudColor = Color.Lerp(new Color(1f, 0.66f, 0.42f), biome.dawnDuskHorizon, 0.4f);
                    cloudShadow = Color.Lerp(zenithColor, new Color(0.22f, 0.17f, 0.28f), 0.65f);
                    starIntensity = 0.24f; sunSize = 0.038f; sunGlow = 0.75f; hazeStrength = 0.58f; fogMultiplier = 0.80f;
                    aurora = biome.auroraIntensity * 0.35f;
                    break;

                case MenuTimeOfDay.Night:
                    sunPitch = Mathf.Lerp(28f, 40f, jitter);
                    sunYaw = Mathf.Lerp(-35f, 35f, jitter);
                    lightColor = biome.moonColor;
                    lightIntensity = 0.62f;
                    zenithColor = biome.skyZenithNight;
                    horizonColor = Color.Lerp(biome.skyHorizonNight, biome.fog * 0.55f, 0.45f);
                    groundSkyColor = horizonColor * 0.45f;
                    horizonGlow = Color.Lerp(horizonColor, biome.moonColor, 0.22f);
                    cloudColor = Color.Lerp(horizonColor, biome.moonColor, 0.42f);
                    cloudShadow = zenithColor * 0.85f;
                    starIntensity = 0.92f; sunSize = 0.020f; sunGlow = 0.15f; hazeStrength = 0.45f; fogMultiplier = 0.82f;
                    aurora = biome.auroraIntensity;
                    break;

                default:
                    sunPitch = Mathf.Lerp(40f, 54f, jitter);
                    sunYaw = Mathf.Lerp(-38f, 34f, jitter);
                    lightColor = Color.Lerp(biome.sun, Color.white, 0.45f);
                    lightIntensity = 1.15f;
                    zenithColor = biome.skyZenithDay;
                    horizonColor = Color.Lerp(biome.skyHorizonDay, biome.fog * 1.45f, 0.35f);
                    groundSkyColor = Color.Lerp(biome.ground, horizonColor, 0.35f);
                    horizonGlow = Color.Lerp(horizonColor, lightColor, 0.42f);
                    cloudColor = Color.Lerp(Color.white, lightColor, 0.25f);
                    cloudShadow = Color.Lerp(horizonColor, zenithColor, 0.45f) * 0.72f;
                    starIntensity = 0f; sunSize = 0.028f; sunGlow = 0.42f; hazeStrength = 0.38f; fogMultiplier = 0.70f;
                    aurora = 0f;
                    break;
            }

            if (directionalSun)
            {
                directionalSun.transform.rotation = Quaternion.Euler(sunPitch, sunYaw, 0f);
                directionalSun.color = lightColor;
                directionalSun.intensity = lightIntensity;
                sunDirection = (-directionalSun.transform.forward).normalized;
            }

            Vector3 skySunDir = TimeOfDay == MenuTimeOfDay.Night
                ? Quaternion.Euler(-12f, sunYaw + 140f, 0f) * Vector3.forward
                : sunDirection;
            Vector3 moonDir = TimeOfDay == MenuTimeOfDay.Night
                ? sunDirection
                : Quaternion.Euler(22f, sunYaw + 150f, 0f) * Vector3.forward;

            horizonFogColor = horizonColor;
            horizonSunGlowColor = horizonGlow;
            // Slightly gentler fog density on the huge 450m corridor so distant giant trees remain majestic in haze
            activeFogDensity = Mathf.Clamp(biome.fogDensity * fogMultiplier, 0.003f, 0.022f);

            groundTint = Color.Lerp(Color.white, biome.ground * 2.8f, 0.62f);
            highlandTint = Color.Lerp(Color.white, biome.highland * 2.2f, 0.65f);
            pathTint = biome.pathTint;

            ambientSky = Color.Lerp(zenithColor, horizonColor, 0.45f) * (TimeOfDay == MenuTimeOfDay.Night ? 0.68f : 0.76f);
            ambientEquator = Color.Lerp(horizonColor, lightColor, 0.22f) * (TimeOfDay == MenuTimeOfDay.Night ? 0.58f : 0.66f);
            ambientGround = Color.Lerp(biome.ground, groundSkyColor, 0.5f) * (TimeOfDay == MenuTimeOfDay.Night ? 0.50f : 0.60f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = horizonFogColor;
            RenderSettings.fogDensity = activeFogDensity;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            RenderSettings.ambientGroundColor = ambientGround;

            if (biome.skyboxOverride)
            {
                RenderSettings.skybox = biome.skyboxOverride;
                if (viewCamera) viewCamera.clearFlags = CameraClearFlags.Skybox;
            }
            else if (skyboxMaterial)
            {
                skyboxMaterial.SetColor("_ZenithColor", zenithColor);
                skyboxMaterial.SetColor("_HorizonColor", horizonColor);
                skyboxMaterial.SetColor("_GroundColor", groundSkyColor);
                skyboxMaterial.SetVector("_SunDir", skySunDir);
                skyboxMaterial.SetColor("_SunColor", TimeOfDay == MenuTimeOfDay.Night ? new Color(0.4f, 0.3f, 0.25f) : lightColor);
                skyboxMaterial.SetFloat("_SunSize", sunSize);
                skyboxMaterial.SetFloat("_SunGlow", sunGlow);
                skyboxMaterial.SetColor("_HorizonGlowColor", horizonGlow);
                skyboxMaterial.SetFloat("_HorizonGlowPower", TimeOfDay == MenuTimeOfDay.Day ? 2.5f : 3.6f);
                skyboxMaterial.SetVector("_MoonDir", moonDir);
                skyboxMaterial.SetColor("_MoonColor", TimeOfDay == MenuTimeOfDay.Night ? biome.moonColor : biome.moonColor * 0.25f);
                skyboxMaterial.SetFloat("_MoonSize", 0.026f);
                skyboxMaterial.SetFloat("_StarIntensity", starIntensity);
                skyboxMaterial.SetColor("_CloudColor", cloudColor);
                skyboxMaterial.SetColor("_CloudShadowColor", cloudShadow);
                skyboxMaterial.SetFloat("_CloudCoverage", biome.cloudCoverage);
                skyboxMaterial.SetFloat("_CloudSpeed", 0.010f);
                skyboxMaterial.SetColor("_AuroraColor", ResolveStyle(biome) == BiomeStyle.CursedWastes
                    ? new Color(0.35f, 0.92f, 0.52f)
                    : new Color(0.22f, 0.78f, 0.72f));
                skyboxMaterial.SetFloat("_AuroraIntensity", aurora);
                skyboxMaterial.SetFloat("_HazeStrength", hazeStrength);
                RenderSettings.skybox = skyboxMaterial;
                if (viewCamera) viewCamera.clearFlags = CameraClearFlags.Skybox;
            }

            ApplyShaderProperties(baseLandscapeMaterial);
            foreach (var mat in materials.Values)
                ApplyShaderProperties(mat);
        }

        MenuTimeOfDay PickTimeOfDay(BiomeDefinition biome, int seed)
        {
            var rng = new System.Random(seed ^ 0x51A7E29);
            if (biome.allowedTimes != null && biome.allowedTimes.Length > 0)
                return biome.allowedTimes[rng.Next(biome.allowedTimes.Length)];
            var style = ResolveStyle(biome);
            return style switch
            {
                BiomeStyle.CursedWastes => rng.Next(100) < 45 ? MenuTimeOfDay.Night : (rng.Next(2) == 0 ? MenuTimeOfDay.Dusk : MenuTimeOfDay.Dawn),
                BiomeStyle.EmeraldValley => rng.Next(100) < 45 ? MenuTimeOfDay.Day : (rng.Next(2) == 0 ? MenuTimeOfDay.Dawn : MenuTimeOfDay.Dusk),
                _ => (MenuTimeOfDay)rng.Next(4)
            };
        }

        static string FormatTimeOfDay(MenuTimeOfDay t) => t switch
        {
            MenuTimeOfDay.Dawn => "Рассвет",
            MenuTimeOfDay.Day => "День",
            MenuTimeOfDay.Dusk => "Закат",
            MenuTimeOfDay.Night => "Ночь",
            _ => "День"
        };

        static BiomeStyle ResolveStyle(BiomeDefinition biome)
        {
            if (biome.style != BiomeStyle.Auto) return biome.style;
            string n = (biome.displayName ?? "").ToLowerInvariant();
            if (n.Contains("прокл") || n.Contains("пуст") || n.Contains("тьм") || n.Contains("dire")) return BiomeStyle.CursedWastes;
            if (n.Contains("долин") || n.Contains("изумруд") || n.Contains("лес") || n.Contains("луг")) return BiomeStyle.EmeraldValley;
            if (n.Contains("пепел") || n.Contains("перевал") || n.Contains("скал") || n.Contains("хреб")) return BiomeStyle.AshenHighland;
            return BiomeStyle.Pinewood;
        }

        void RegisterZone(float x, float z, float spacingRadius, bool blocking, float solidRadius = 0f, bool isTree = false)
        {
            occupiedZones.Add(new Vector3(x, z, spacingRadius));
            if (blocking)
                solidObstacles.Add(new SolidObstacle { x = x, z = z, radius = solidRadius > 0f ? solidRadius : spacingRadius, isTree = isTree });
        }

        bool IsOccupied(float x, float z, float radius)
        {
            for (int i = 0; i < occupiedZones.Count; i++)
            {
                var zone = occupiedZones[i];
                float dx = x - zone.x;
                float dz = z - zone.y;
                float minD = radius + zone.z;
                if (dx * dx + dz * dz < minD * minD) return true;
            }
            return false;
        }

        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);

        static void AddTriangle(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
        {
            int n = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            cols.Add(ca); cols.Add(cb); cols.Add(cc);
            tris.Add(n); tris.Add(n + 1); tris.Add(n + 2);
        }

        static void AddBox(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 bottomCenter, Quaternion rot, Vector3 size, Color color)
        {
            Vector3 s = size * 0.5f;
            var local = new[]
            {
                new Vector3(-s.x, 0f, -s.z), new Vector3(s.x, 0f, -s.z),
                new Vector3(s.x, size.y, -s.z), new Vector3(-s.x, size.y, -s.z),
                new Vector3(-s.x, 0f, s.z), new Vector3(s.x, 0f, s.z),
                new Vector3(s.x, size.y, s.z), new Vector3(-s.x, size.y, s.z)
            };
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++) v[i] = bottomCenter + rot * local[i];
            int[] faces = { 0, 3, 2, 0, 2, 1, 5, 6, 7, 5, 7, 4, 4, 7, 3, 4, 3, 0, 1, 2, 6, 1, 6, 5, 3, 7, 6, 3, 6, 2 };
            for (int i = 0; i < faces.Length; i += 3)
                AddTriangle(verts, cols, tris, v[faces[i]], v[faces[i + 1]], v[faces[i + 2]], color, color, color);
        }

        static void AddBoulder(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 center, Vector3 size, Color color, int seed)
        {
            var rng = new System.Random(seed);
            const int sides = 7;
            var low = new Vector3[sides];
            var mid = new Vector3[sides];
            Vector3 top = center + new Vector3(((float)rng.NextDouble() - 0.5f) * size.x * 0.35f, size.y * (0.85f + (float)rng.NextDouble() * 0.25f), ((float)rng.NextDouble() - 0.5f) * size.z * 0.35f);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides + ((float)rng.NextDouble() - 0.5f) * 0.25f;
                float rl = 0.82f + (float)rng.NextDouble() * 0.36f;
                float rm = 0.52f + (float)rng.NextDouble() * 0.28f;
                low[i] = center + Vector3.Scale(new Vector3(Mathf.Cos(a) * rl, 0.08f, Mathf.Sin(a) * rl), size);
                mid[i] = center + Vector3.Scale(new Vector3(Mathf.Cos(a + 0.2f) * rm, 0.52f + (float)rng.NextDouble() * 0.18f, Mathf.Sin(a + 0.2f) * rm), size);
            }
            for (int i = 0; i < sides; i++)
            {
                int nx = (i + 1) % sides;
                Color sh = color * (0.86f + (float)rng.NextDouble() * 0.24f);
                AddTriangle(verts, cols, tris, low[i], mid[i], low[nx], sh, sh, sh);
                AddTriangle(verts, cols, tris, low[nx], mid[i], mid[nx], sh * 0.96f, sh * 0.96f, sh * 0.96f);
                AddTriangle(verts, cols, tris, mid[i], top, mid[nx], sh * 1.05f, sh * 1.05f, sh * 1.05f);
                AddTriangle(verts, cols, tris, low[nx], center, low[i], sh * 0.7f, sh * 0.7f, sh * 0.7f);
            }
        }

        static void AddMountainPeak(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 p, float radius, float height, Color baseCol, Color topCol, int seed)
        {
            var rng = new System.Random(seed);
            const int sides = 8;
            var bRing = new Vector3[sides];
            var mRing = new Vector3[sides];
            Vector3 apex = p + new Vector3(((float)rng.NextDouble() - 0.5f) * radius * 0.25f, height, ((float)rng.NextDouble() - 0.5f) * radius * 0.25f);
            Color midCol = Color.Lerp(baseCol, topCol, 0.52f);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides + ((float)rng.NextDouble() - 0.5f) * 0.18f;
                float rb = radius * (0.88f + (float)rng.NextDouble() * 0.28f);
                float rm = radius * (0.44f + (float)rng.NextDouble() * 0.16f);
                bRing[i] = p + new Vector3(Mathf.Cos(a) * rb, 0f, Mathf.Sin(a) * rb);
                mRing[i] = p + new Vector3(Mathf.Cos(a + 0.14f) * rm, height * (0.46f + (float)rng.NextDouble() * 0.14f), Mathf.Sin(a + 0.14f) * rm);
            }
            for (int i = 0; i < sides; i++)
            {
                int nx = (i + 1) % sides;
                AddTriangle(verts, cols, tris, bRing[i], mRing[i], bRing[nx], baseCol, midCol, baseCol);
                AddTriangle(verts, cols, tris, bRing[nx], mRing[i], mRing[nx], baseCol, midCol, midCol);
                AddTriangle(verts, cols, tris, mRing[i], apex, mRing[nx], midCol, topCol, midCol);
            }
        }

        static Mesh BuildRawMesh(string label, List<Vector3> verts, List<Color> cols, List<int> tris)
        {
            var mesh = new Mesh { name = label, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var item in owned) if (item) Destroy(item);
            foreach (var mat in materials.Values) if (mat) Destroy(mat);
            if (baseLandscapeMaterial) Destroy(baseLandscapeMaterial);
            if (skyboxMaterial) Destroy(skyboxMaterial);
            if (portalMaterial) Destroy(portalMaterial);
        }
    }
}
