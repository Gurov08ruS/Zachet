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

        [MenuItem("Zachet/Rebuild menu assets")]
        public static void Setup()
        {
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
                catalog.biomes = Array.Empty<BiomeDefinition>();
                catalog.heroes = new[]
                {
                    CreateHero("warden", "Страж", "Сталь и стойкость", "Тот, кто первым входит в темноту. Заготовка героя ближнего боя.", new Color(.52f,.37f,.21f), 140, 40),
                    CreateHero("arcanist", "Чародей", "Тайное знание", "Ищет истоки искажения в забытой магии. Заготовка героя с заклинаниями.", new Color(.31f,.42f,.65f), 80, 120),
                    CreateHero("ranger", "Следопыт", "Точность и ловкость", "Находит путь там, где остальные видят лишь туман. Заготовка подвижного героя.", new Color(.3f,.5f,.36f), 100, 70)
                };
                AssetDatabase.CreateAsset(catalog, CatalogPath);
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
