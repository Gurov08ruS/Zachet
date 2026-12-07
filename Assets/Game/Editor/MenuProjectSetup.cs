using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Zachet.Menu.Editor
{
    public static class MenuProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/MainMenu.unity";
        public const string CatalogPath = "Assets/Game/Data/MenuCatalog.asset";

        [UnityEditor.Callbacks.DidReloadScripts]
        public static void SyncProjectSettingsInMemory()
        {
            if (PlayerSettings.forceSingleInstance != true)
                PlayerSettings.forceSingleInstance = true;
            if (PlayerSettings.defaultIsNativeResolution != true)
                PlayerSettings.defaultIsNativeResolution = true;
            if (PlayerSettings.fullScreenMode != FullScreenMode.FullScreenWindow)
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;

            var graphicsAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            if (graphicsAsset != null)
            {
                var so = new SerializedObject(graphicsAsset);
                var fogStripping = so.FindProperty("m_FogStripping");
                if (fogStripping != null && fogStripping.intValue != 1)
                {
                    fogStripping.intValue = 1;
                    var keepLinear = so.FindProperty("m_FogKeepLinear");
                    var keepExp = so.FindProperty("m_FogKeepExp");
                    var keepExp2 = so.FindProperty("m_FogKeepExp2");
                    if (keepLinear != null) keepLinear.boolValue = true;
                    if (keepExp != null) keepExp.boolValue = true;
                    if (keepExp2 != null) keepExp2.boolValue = true;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(graphicsAsset);
                }
            }

            if (!Application.isPlaying)
            {
                var activeScene = SceneManager.GetActiveScene();
                if (activeScene.path == ScenePath && !RenderSettings.fog)
                {
                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    RenderSettings.fogDensity = 0.011f;
                    RenderSettings.fogColor = new Color(0.26f, 0.38f, 0.42f, 1f);
                    EditorSceneManager.MarkSceneDirty(activeScene);
                }
            }
        }

        [MenuItem("Zachet/Rebuild menu assets")]
        public static void Setup()
        {
            SyncProjectSettingsInMemory();
            Directory.CreateDirectory("Assets/Game/Data/Heroes");
            Directory.CreateDirectory("Assets/Game/Data/Biomes");
            AssetDatabase.Refresh();
            if (!AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset"))
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TMP_Settings).Assembly);
                AssetDatabase.ImportPackage(Path.Combine(package.resolvedPath, "Package Resources/TMP Essential Resources.unitypackage"), false);
            }
            var catalog = AssetDatabase.LoadAssetAtPath<MenuCatalog>(CatalogPath);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<MenuCatalog>();
                catalog.interfaceFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Game/Fonts/fritzquadratacyrillic.ttf");
                catalog.titleFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Game/Fonts/Warcraft.ttf");
                catalog.fallbackFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Game/Fonts/DejaVuSerif.ttf");
                catalog.landscapeShader = Shader.Find("Zachet/Menu Landscape");
                catalog.skyboxShader = Shader.Find("Zachet/Menu Skybox");
                catalog.biomes = CreateDefaultBiomes();
                catalog.heroes = new[]
                {
                    CreateHero("warden", "Страж", "Сталь и стойкость", "Тот, кто первым входит в темноту. Заготовка героя ближнего боя.", new Color(.52f,.37f,.21f), 140, 40),
                    CreateHero("arcanist", "Чародей", "Тайное знание", "Ищет истоки искажения в забытой магии. Заготовка героя с заклинаниями.", new Color(.31f,.42f,.65f), 80, 120),
                    CreateHero("ranger", "Следопыт", "Точность и ловкость", "Находит путь там, где остальные видят лишь туман. Заготовка подвижного героя.", new Color(.3f,.5f,.36f), 100, 70)
                };
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            if (!catalog.skyboxShader)
            {
                catalog.skyboxShader = Shader.Find("Zachet/Menu Skybox");
                EditorUtility.SetDirty(catalog);
            }
            if (catalog.biomes == null || catalog.biomes.Length == 0)
            {
                catalog.biomes = CreateDefaultBiomes();
                EditorUtility.SetDirty(catalog);
            }
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
                var controller = new GameObject("Main Menu", typeof(MainMenuController)).GetComponent<MainMenuController>();
                controller.catalog = catalog;
                EditorSceneManager.SaveScene(scene, ScenePath);
                if (!Application.isBatchMode) EditorSceneManager.CloseScene(scene, true);
            }
            MenuSceneAuthoring.EnsureScene(catalog);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("Menu setup complete. Open " + ScenePath);
        }

        static BiomeDefinition[] CreateDefaultBiomes()
        {
            return new[]
            {
                CreateBiome("Pinewood", "Сумеречный бор", BiomeStyle.Pinewood,
                    new Color(.12f, .20f, .14f), new Color(.24f, .28f, .26f), new Color(.84f, .77f, .67f), new Color(.66f, .72f, .78f),
                    new Color(.05f, .12f, .09f), new Color(.18f, .26f, .30f), new Color(1f, .82f, .58f),
                    9f, .034f, 175, 24, 1.05f, .55f, .011f,
                    new Color(.14f, .31f, .54f), new Color(.48f, .64f, .74f), new Color(.03f, .05f, .12f), new Color(.08f, .14f, .23f), new Color(.86f, .46f, .28f),
                    .45f, .25f),
                CreateBiome("EmeraldValley", "Изумрудная долина", BiomeStyle.EmeraldValley,
                    new Color(.16f, .27f, .14f), new Color(.28f, .31f, .26f), new Color(.92f, .84f, .70f), new Color(.70f, .76f, .82f),
                    new Color(.08f, .18f, .09f), new Color(.26f, .38f, .42f), new Color(1f, .90f, .68f),
                    7.5f, .030f, 150, 18, 1.35f, .35f, .009f,
                    new Color(.16f, .40f, .72f), new Color(.62f, .79f, .92f), new Color(.04f, .07f, .15f), new Color(.11f, .18f, .30f), new Color(.94f, .56f, .32f),
                    .38f, 0f),
                CreateBiome("CursedWastes", "Проклятая пустошь", BiomeStyle.CursedWastes,
                    new Color(.11f, .13f, .12f), new Color(.20f, .22f, .24f), new Color(.72f, .68f, .64f), new Color(.42f, .48f, .52f),
                    new Color(.04f, .07f, .06f), new Color(.12f, .18f, .20f), new Color(.82f, .72f, .58f),
                    10.5f, .038f, 125, 34, .45f, 1.15f, .014f,
                    new Color(.11f, .20f, .30f), new Color(.28f, .38f, .42f), new Color(.02f, .04f, .08f), new Color(.06f, .14f, .18f), new Color(.74f, .38f, .34f),
                    .60f, .65f),
                CreateBiome("AshenHighland", "Пепельный перевал", BiomeStyle.AshenHighland,
                    new Color(.18f, .17f, .16f), new Color(.32f, .30f, .29f), new Color(.78f, .73f, .68f), new Color(.78f, .80f, .84f),
                    new Color(.07f, .09f, .08f), new Color(.24f, .25f, .28f), new Color(1f, .76f, .54f),
                    13.5f, .042f, 95, 48, .35f, .70f, .012f,
                    new Color(.18f, .28f, .44f), new Color(.50f, .56f, .64f), new Color(.04f, .05f, .10f), new Color(.11f, .14f, .20f), new Color(.92f, .44f, .24f),
                    .52f, .30f)
            };
        }

        static BiomeDefinition CreateBiome(string fileName, string title, BiomeStyle style,
            Color ground, Color highland, Color pathTint, Color peakColor, Color foliage, Color fog, Color sun,
            float relief, float noiseScale, int decorationCount, int rockClusterCount, float grassDensity, float debrisDensity, float fogDensity,
            Color zenithDay, Color horizonDay, Color zenithNight, Color horizonNight, Color dawnDuskHorizon,
            float cloudCoverage, float auroraIntensity)
        {
            string path = "Assets/Game/Data/Biomes/" + fileName + ".asset";
            var biome = AssetDatabase.LoadAssetAtPath<BiomeDefinition>(path);
            if (biome) return biome;
            biome = ScriptableObject.CreateInstance<BiomeDefinition>();
            biome.displayName = title;
            biome.style = style;
            biome.ground = ground;
            biome.highland = highland;
            biome.pathTint = pathTint;
            biome.peakColor = peakColor;
            biome.foliage = foliage;
            biome.fog = fog;
            biome.sun = sun;
            biome.relief = relief;
            biome.noiseScale = noiseScale;
            biome.decorationCount = decorationCount;
            biome.rockClusterCount = rockClusterCount;
            biome.grassDensity = grassDensity;
            biome.debrisDensity = debrisDensity;
            biome.fogDensity = fogDensity;
            biome.skyZenithDay = zenithDay;
            biome.skyHorizonDay = horizonDay;
            biome.skyZenithNight = zenithNight;
            biome.skyHorizonNight = horizonNight;
            biome.dawnDuskHorizon = dawnDuskHorizon;
            biome.cloudCoverage = cloudCoverage;
            biome.auroraIntensity = auroraIntensity;
            AssetDatabase.CreateAsset(biome, path);
            return biome;
        }

        static HeroDefinition CreateHero(string id, string title, string role, string description, Color accent, int health, int mana)
        {
            string path = "Assets/Game/Data/Heroes/" + id + ".asset";
            var hero = AssetDatabase.LoadAssetAtPath<HeroDefinition>(path);
            if (hero) return hero;
            hero = ScriptableObject.CreateInstance<HeroDefinition>();
            hero.id = id;
            hero.displayName = title;
            hero.role = role;
            hero.description = description;
            hero.accent = accent;
            hero.health = health;
            hero.mana = mana;
            AssetDatabase.CreateAsset(hero, path);
            return hero;
        }

        public static void PolishAndBuildLinux()
        {
            Setup();
            MenuSceneAuthoring.PolishSavedScene();
            BuildLinux();
        }

        public static void BuildLinux()
        {
            Setup();
            Directory.CreateDirectory("Build");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = BuildTarget.StandaloneLinux64,
                locationPathName = "Build/Zachet.x86_64",
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Menu build failed: " + report.summary.result);
            Debug.Log("MENU_BUILD_SUCCESS " + report.summary.totalSize);
        }
    }
}
