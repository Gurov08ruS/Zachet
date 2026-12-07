#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Zachet.Menu
{
    // Opt-in integration verification for a development player; never runs in normal play.
    public sealed class MenuVerification : MonoBehaviour
    {
        string output;
        readonly List<string> errors = new List<string>();
        readonly List<string> checks = new List<string>();
        MenuSettings previous;
        int previousHero;
        bool hadHero;
        bool completed;
        MainMenuController menu;
        HashSet<RectTransform> authoredUI;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var argument = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--verify-menu="));
            if (argument == null) return;
            var runner = new GameObject("Menu verification").AddComponent<MenuVerification>();
            runner.output = argument.Substring("--verify-menu=".Length);
            runner.authoredUI = new HashSet<RectTransform>(FindObjectsByType<RectTransform>(FindObjectsInactive.Include)
                .Where(r => !r.GetComponent<TMP_SubMeshUI>()));
        }

        void OnEnable() => Application.logMessageReceived += Log;
        void OnDisable() => Application.logMessageReceived -= Log;
        void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors.Add(message + "\n" + stack);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            // Native input must not race the scripted pointer/keyboard events during verification.
            foreach (var device in InputSystem.devices.ToArray()) InputSystem.DisableDevice(device);
            InputSystem.AddDevice<Keyboard>("Menu verification keyboard");
            float deadline = Time.realtimeSinceStartup + 30;
            while (!(menu = FindFirstObjectByType<MainMenuController>()) || !menu.Landscape)
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("Menu did not initialize"); yield break; }
                yield return null;
            }
            previous = JsonUtility.FromJson<MenuSettings>(JsonUtility.ToJson(menu.Settings));
            hadHero = PlayerPrefs.HasKey("Zachet.Menu.Hero");
            previousHero = PlayerPrefs.GetInt("Zachet.Menu.Hero", 0);
            yield return new WaitForSecondsRealtime(1);
            Check(authoredUI.Count > 100, "Full UI hierarchy exists in the loaded scene before Start");
            Check(menu.view != null && menu.view.homeFocus.onClick.GetPersistentEventCount() > 0,
                "Buttons have serialized Inspector event bindings");
            Check(menu.CurrentPage == "main", "Main page opens");
            Check(FindObjectsByType<Camera>(FindObjectsSortMode.None).Length == 1, "One background camera");
            Check(FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length == 1, "One audio listener");
            Check(FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Any(a => a.loop && a.isPlaying), "Ambient audio plays");
            var body = FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).First(t => t.text == "Начать путешествие");
            Check(body.font.HasCharacters("ЁёЙйЪъЫыЬьЭэЮю", out uint[] missing, true, true), "Cyrillic and Ё fallback coverage");
            yield return Capture("main");
            if (Environment.GetCommandLineArgs().Contains("--menu-visual-only"))
            {
                menu.OpenHeroes();
                menu.SelectHero(2);
                yield return Capture("heroes");
                menu.ReturnToMain();
                menu.OpenSettings();
                yield return Capture("settings");
                menu.ReturnToMain();
                Finish(null);
                yield break;
            }

            // Enter exercises the Input System UI module rather than calling a page method directly.
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.Enter));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return null;
            Check(menu.CurrentPage == "heroes", "Keyboard submit opens hero selection");
            if (menu.CurrentPage != "heroes") menu.OpenHeroes();
            Check(menu.catalog.heroes.Length == 3, "Three hero definitions");
            for (int i = 0; i < 3; i++)
            {
                Click("Hero " + menu.catalog.heroes[i].id);
                Check(menu.SelectedHeroIndex == i, "Select hero " + i);
            }
            Click("Подтвердить выбор");
            Check(RunSelection.Hero == menu.catalog.heroes[2], "Confirmed hero reaches gameplay handoff");
            Check(menu.CurrentPage == "heroes", "Missing gameplay scene is handled without loading a placeholder");
            yield return Capture("heroes");
            Click("Назад");
            Click("Настройки");
            var sliders = ActiveSliders();
            Check(sliders.Length == 3, "Three independent volume controls");
            foreach (var slider in sliders)
            {
                Check(slider.fillRect.rect.width <= 390 && slider.fillRect.rect.height <= 10,
                    "Volume fill stays inside its rail");
                Check(slider.handleRect.rect.height <= 40, "Volume handle stays inside its row");
            }
            sliders[0].value = .31f;
            Click("Отмена");
            Check(Mathf.Approximately(menu.Settings.master, previous.master), "Cancel restores saved audio settings");
            Click("Настройки");
            ActiveSliders()[0].value = .42f;
            yield return Capture("settings");
            Click("Применить");
            Check(Mathf.Approximately(MenuSettings.Load().master, .42f), "Applied audio settings persist");



            Click("Настройки");
            ToggleDisplayMode();
            Click("Применить");
            Check(FindButton("Вернуть") != null, "Display changes require confirmation");
            yield return Capture("display-confirmation");
            Click("Вернуть");
            Check(menu.Settings.fullscreen == previous.fullscreen, "Display rejection restores original mode");
            checks.Add("INFO before second toggle: " + JsonUtility.ToJson(menu.Settings) + " draft=" + DraftJson());
            ToggleDisplayMode();
            checks.Add("INFO after second toggle: " + DraftJson());
            Click("Применить");
            Check(FindButton("Вернуть") != null, "Repeated display changes require confirmation (page=" + menu.CurrentPage + ")");
            float revertDeadline = Time.realtimeSinceStartup + 18;
            while (FindButton("Вернуть") != null && Time.realtimeSinceStartup < revertDeadline) yield return null;
            Check(menu.CurrentPage == "settings" && FindButton("Вернуть") == null, "Display confirmation automatically times out (page=" + menu.CurrentPage + ")");
            Click("Отмена");

            int seed = menu.Landscape.Seed;
            var biome = menu.Landscape.Biome;
            float height = menu.Landscape.Height(23, 19);
            menu.Landscape.Generate(biome, seed);
            Check(Mathf.Approximately(height, menu.Landscape.Height(23, 19)), "Landscape seed reproduces terrain");
            var oldBiomes = menu.catalog.biomes;
            var testBiome = ScriptableObject.CreateInstance<BiomeDefinition>();
            testBiome.displayName = "Verification biome";
            testBiome.decorationCount = 0;
            menu.catalog.biomes = new[] { testBiome };
            menu.RegenerateLandscape();
            Check(menu.Landscape.Biome == testBiome, "Catalog biome is selected without generator edits");
            menu.catalog.biomes = oldBiomes;
            menu.RegenerateLandscape();
            Destroy(testBiome);
            for (int i = 0; i < 4; i++)
            {
                menu.RegenerateLandscape();
                yield return null;
            }
            Check(menu.Landscape.transform.Cast<Transform>().Count(t => t.name.StartsWith("Generated scenery")) == 1,
                "Regeneration removes previous scenery");
            Click("Выход из игры");
            Check(FindButton("Остаться") != null, "Exit confirmation opens");
            Click("Остаться");
            Check(menu.CurrentPage == "main", "Exit can be cancelled");
            Check(authoredUI.SetEquals(FindObjectsByType<RectTransform>(FindObjectsInactive.Include)
                .Where(r => !r.GetComponent<TMP_SubMeshUI>())), "Authored UI hierarchy is reused across page/dialog transitions");
            yield return Capture("main-final");
            Finish(null);
        }

        string DraftJson() => JsonUtility.ToJson(typeof(MainMenuController)
            .GetField("draft", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(menu));
        Slider[] ActiveSliders() => FindObjectsByType<Slider>(FindObjectsSortMode.None)
            .OrderByDescending(s => s.transform.position.y).ToArray();
        void ToggleDisplayMode()
        {
            var button = FindButton("Next display mode");
            Check(button, "Display mode selector exists");
            if (button) button.onClick.Invoke();
        }
        Button FindButton(string name) => FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.name == name || b.GetComponentInChildren<TMP_Text>().text == name);
        void Click(string name)
        {
            var button = FindButton(name);
            Check(button && button.IsInteractable(), "Button available: " + name);
            if (!button) return;
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerExitHandler);
        }
        IEnumerator Capture(string name)
        {
            if (Application.isBatchMode) yield break;
            yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null;
        }
        void Check(bool success, string description)
        {
            checks.Add((success ? "PASS " : "FAIL ") + description);
            if (!success) errors.Add(description);
            WriteReport();
        }
        void WriteReport()
        {
            File.WriteAllText(Path.Combine(output, "results.txt"), string.Join("\n", checks) + "\n\n" + string.Join("\n", errors));
        }
        void OnApplicationQuit()
        {
            if (!completed) Finish("Application closed before verification completed");
        }
        void Finish(string error)
        {
            completed = true;
            if (error != null) errors.Add(error);
            if (previous != null)
            {
                previous.Save();
                previous.ApplyDisplay();
                if (hadHero) PlayerPrefs.SetInt("Zachet.Menu.Hero", previousHero);
                else PlayerPrefs.DeleteKey("Zachet.Menu.Hero");
                PlayerPrefs.Save();
            }
            WriteReport();
            Debug.Log("MENU_VERIFICATION_" + (errors.Count == 0 ? "PASS" : "FAIL") + " " + checks.Count + " checks");
            Application.Quit(errors.Count == 0 ? 0 : 1);
        }
        void Update()
        {
            if (!completed && Time.realtimeSinceStartup > 90) Finish("Verification timed out");
        }
    }
}
#endif
