using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Zachet.Menu
{
    public sealed class MainMenuController : MonoBehaviour
    {
        public MenuCatalog catalog;
        public MenuLandscape Landscape { get; private set; }
        public int SelectedHeroIndex { get; private set; }
        public string CurrentPage { get; private set; } = "main";
        public MenuSettings Settings { get; private set; }
        public event Action<HeroDefinition> HeroConfirmed;
        [SerializeField] public MainMenuView view;
        GameObject home => view.home;
        GameObject heroes => view.heroes;
        GameObject settingsPage => view.settings;
        GameObject modal => view.modal;
        TMP_Text biomeLabel => view.biomeLabel;
        TMP_Text heroDescription => view.heroDescription;
        TMP_Text heroStatus => view.heroStatus;
        Button startButton => view.startButton;
        MenuAudio menuAudio => view.audioFeedback;
        Button homeFocus => view.homeFocus;
        Button heroesFocus => view.heroesFocus;
        Button settingsFocus => view.settingsFocus;
        bool IsModalOpen => modal.activeSelf;
        Action acceptDialog;
        Action cancelDialog;
        MenuSettings draft;
        MenuSettings rollback;
        readonly List<Vector2Int> resolutions = new List<Vector2Int>();
        int resolutionIndex;
        int savedHero;
        float displayDeadline;
        TMP_Text displayTimer;
        BiomeDefinition fallbackBiome;
        GameObject heroPreview;
        Coroutine launchRoutine;
        bool previousRunInBackground;

        void Awake()
        {
            previousRunInBackground = Application.runInBackground;
            // Display confirmation must keep counting even when a mode switch loses focus.
            Application.runInBackground = true;
        }

        void Start()
        {
            if (!catalog || !view || !view.content || !view.landscape || !view.audioFeedback || !catalog.landscapeShader)
            {
                Debug.LogError("Main menu scene references are incomplete. Check MainMenuView in the scene.");
                enabled = false;
                return;
            }
            if (!view.landscape.viewCamera && view.mainCamera)
                view.landscape.viewCamera = view.mainCamera;
            if (!view.landscape.viewCamera)
                view.landscape.viewCamera = Camera.main ? Camera.main : FindFirstObjectByType<Camera>();
            if (!view.landscape.viewCamera)
            {
                Debug.LogError("Main menu scene has no Camera. Place a Camera in the scene and assign it in MainMenuView / MenuLandscape.");
                enabled = false;
                return;
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 1;
            Settings = MenuSettings.Load();
            Settings.ApplyDisplay();
            menuAudio.Initialize(catalog);
            menuAudio.SetVolumes(Settings);
            Landscape = view.landscape;
            Landscape.Initialize(catalog.landscapeShader, catalog.skyboxShader);
            BindHeroData();
            RegenerateLandscape();
            ReturnToMain();
        }

        public void OpenHeroes()
        {
            if (catalog.heroes == null || catalog.heroes.Length == 0) return;
            HidePages();
            CurrentPage = "heroes";
            heroes.SetActive(true);
            savedHero = Mathf.Clamp(PlayerPrefs.GetInt("Zachet.Menu.Hero", 0), 0, Mathf.Min(3, catalog.heroes.Length) - 1);
            SelectHero(savedHero);
            Focus(heroesFocus);
        }

        public void SelectHero(int index)
        {
            if (catalog.heroes == null || index < 0 || index >= Mathf.Min(3, catalog.heroes.Length) || !catalog.heroes[index]) return;
            SelectedHeroIndex = index;
            var hero = catalog.heroes[index];
            for (int i = 0; i < view.heroSlots.Length; i++)
                view.heroSlots[i].frame.color = i == index ? Color.white : new Color(.62f,.65f,.68f);
            heroDescription.text = hero.description;
            bool hasSave = File.Exists(Path.Combine(Application.persistentDataPath, "zachet_save.json"));
            heroStatus.text = string.IsNullOrWhiteSpace(catalog.gameplayScene)
                ? "Герои подготовлены к выбору. Игровая сцена появится позже."
                : (hasSave ? "Найдено сохранение забега — прогресс восстановится при входе." : "Герой готов к путешествию.");
            startButton.interactable = true;
            if (heroPreview) Destroy(heroPreview);
            if (hero.previewPrefab)
            {
                var position = new Vector3(12, Landscape.Height(12, -3), -3);
                heroPreview = Instantiate(hero.previewPrefab, position, Quaternion.Euler(hero.previewRotation), transform);
                heroPreview.transform.localScale *= hero.previewScale;
            }
        }

        public void ConfirmHero()
        {
            var hero = catalog.heroes[SelectedHeroIndex];
            RunSelection.Hero = hero;
            PlayerPrefs.SetInt("Zachet.Menu.Hero", SelectedHeroIndex);
            PlayerPrefs.Save();
            HeroConfirmed?.Invoke(hero);
            if (string.IsNullOrWhiteSpace(catalog.gameplayScene))
            {
                heroStatus.text = "Выбран герой: " + hero.displayName + ". Игровая сцена ещё не подключена.";
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(catalog.gameplayScene))
            {
                heroStatus.text = "Игровая сцена недоступна. Добавьте её в список сцен сборки.";
                return;
            }
            if (launchRoutine != null) return;
            startButton.interactable = false;
            heroStatus.text = "Открываем путь…";
            launchRoutine = StartCoroutine(Launch());
        }

        IEnumerator Launch()
        {
            yield return new WaitForSecondsRealtime(.18f);
            yield return SceneManager.LoadSceneAsync(catalog.gameplayScene);
        }

        public void ReturnToMain()
        {
            if (rollback != null) RevertDisplay();
            CloseModal();
            if (draft != null) { draft = null; menuAudio.SetVolumes(Settings); }
            HidePages();
            CurrentPage = "main";
            home.SetActive(true);
            Focus(homeFocus);
        }

        void HidePages()
        {
            if (home) home.SetActive(false);
            if (heroes) heroes.SetActive(false);
            if (settingsPage) settingsPage.SetActive(false);
            if (view.graphics) view.graphics.SetActive(false);
            if (heroPreview) { Destroy(heroPreview); heroPreview = null; }
        }

        public void RegenerateLandscape()
        {
            var available = new List<BiomeDefinition>();
            if (catalog.biomes != null)
                foreach (var biome in catalog.biomes) if (biome) available.Add(biome);
            if (available.Count == 0)
            {
                if (!fallbackBiome)
                {
                    fallbackBiome = ScriptableObject.CreateInstance<BiomeDefinition>();
                    fallbackBiome.displayName = "Безымянные земли · временный биом";
                }
                available.Add(fallbackBiome);
            }
            int seed = Guid.NewGuid().GetHashCode() & int.MaxValue;
            var random = new System.Random(seed);
            Landscape.Generate(available[random.Next(available.Count)], seed);
            menuAudio.SetBiome(Landscape.Biome);
            biomeLabel.text = Landscape.Biome.displayName + " · " + Landscape.TimeOfDayLabel + "\n" + "Пейзаж " + seed.ToString("X8");
        }

        public void OpenSettings()
        {
            HidePages();
            CurrentPage = "settings";
            draft = JsonUtility.FromJson<MenuSettings>(JsonUtility.ToJson(Settings));
            RefreshSettings();
            settingsPage.SetActive(true);
            Focus(settingsFocus);
        }

        void BindHeroData()
        {
            for (int i = 0; i < view.heroSlots.Length; i++)
            {
                var slot = view.heroSlots[i];
                var hero = catalog.heroes != null && i < catalog.heroes.Length ? catalog.heroes[i] : null;
                slot.button.interactable = hero;
                if (!hero) continue;
                slot.title.text = hero.displayName;
                slot.role.text = hero.role;
                slot.stats.text = $"Здоровье  {hero.health}     Мана  {hero.mana}";
                slot.portrait.sprite = hero.portrait ? hero.portrait : slot.fallbackPortrait;
            }
        }

        void RefreshSettings()
        {
            resolutions.Clear();
            var native = MenuSettings.GetNativeResolution();
            resolutions.Add(native);
            var currentWindow = new Vector2Int(Mathf.Max(640, Screen.width), Mathf.Max(480, Screen.height));
            if (!resolutions.Contains(currentWindow)) resolutions.Add(currentWindow);
            foreach (var resolution in Screen.resolutions)
            {
                var value = new Vector2Int(resolution.width, resolution.height);
                if (value.x >= 1024 && value.y >= 576 && !resolutions.Contains(value)) resolutions.Add(value);
            }
            var requested = new Vector2Int(Mathf.Max(640, draft.width), Mathf.Max(480, draft.height));
            if (!resolutions.Contains(requested)) resolutions.Add(requested);
            resolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            resolutionIndex = resolutions.IndexOf(requested);
            if (resolutionIndex < 0) resolutionIndex = resolutions.Count - 1;
            draft.width = resolutions[resolutionIndex].x;
            draft.height = resolutions[resolutionIndex].y;
            view.masterSlider.SetValueWithoutNotify(draft.master);
            view.effectsSlider.SetValueWithoutNotify(draft.effects);
            view.ambienceSlider.SetValueWithoutNotify(draft.ambience);
            view.renderScaleSlider.SetValueWithoutNotify(draft.renderScale * 100);
            RefreshSettingLabels();
        }

        void RefreshSettingLabels()
        {
            view.masterValue.text = Mathf.RoundToInt(draft.master * 100) + "%";
            view.effectsValue.text = Mathf.RoundToInt(draft.effects * 100) + "%";
            view.ambienceValue.text = Mathf.RoundToInt(draft.ambience * 100) + "%";
            view.resolutionValue.text = $"{draft.width} x {draft.height}";
            view.displayModeValue.text = draft.fullscreen ? "Полный экран" : "Оконный";
            view.qualityValue.text = QualityName(draft.quality);
            view.renderScaleValue.text = Mathf.RoundToInt(draft.renderScale * 100) + "%";
            view.shadowsValue.text = new[] { "Выключены", "Низкие", "Средние", "Высокие" }[draft.shadows];
            view.shadowDistanceValue.text = new[] { "Близко", "Средне", "Далеко", "Очень далеко" }[draft.shadowDistance];
            view.texturesValue.text = new[] { "Низкие", "Средние", "Высокие" }[draft.textures];
            view.filteringValue.text = new[] { "Выкл.", "По текстуре", "Принудительно" }[draft.filtering];
            view.antialiasingValue.text = new[] { "Выкл.", "MSAA 2x", "MSAA 4x", "MSAA 8x" }[draft.antialiasing];
            view.lodValue.text = new[] { "Низкая", "Средняя", "Высокая" }[draft.lod];
            view.vsyncValue.text = draft.vsync ? "Вкл." : "Выкл.";
        }

        public void OpenGraphics() { if (draft == null) return; settingsPage.SetActive(false); view.graphics.SetActive(true); }
        public void CloseGraphics() { view.graphics.SetActive(false); settingsPage.SetActive(true); Focus(settingsFocus); }
        public void SetRenderScale(float value) { if (draft == null) return; draft.renderScale = Mathf.Clamp(value / 100f, .75f, 1f); RefreshSettingLabels(); }
        public void ChangeShadows(int d) { if (draft == null) return; draft.shadows = (draft.shadows + d + 4) % 4; RefreshSettingLabels(); }
        public void ChangeShadowDistance(int d) { if (draft == null) return; draft.shadowDistance = (draft.shadowDistance + d + 4) % 4; RefreshSettingLabels(); }
        public void ChangeTextures(int d) { if (draft == null) return; draft.textures = (draft.textures + d + 3) % 3; RefreshSettingLabels(); }
        public void ChangeFiltering(int d) { if (draft == null) return; draft.filtering = (draft.filtering + d + 3) % 3; RefreshSettingLabels(); }
        public void ChangeAntialiasing(int d) { if (draft == null) return; draft.antialiasing = (draft.antialiasing + d + 4) % 4; RefreshSettingLabels(); }
        public void ChangeLod(int d) { if (draft == null) return; draft.lod = (draft.lod + d + 3) % 3; RefreshSettingLabels(); }
        public void ToggleVsync() { if (draft == null) return; draft.vsync = !draft.vsync; RefreshSettingLabels(); }
        public void PreviousShadows() => ChangeShadows(-1);
        public void NextShadows() => ChangeShadows(1);
        public void PreviousShadowDistance() => ChangeShadowDistance(-1);
        public void NextShadowDistance() => ChangeShadowDistance(1);
        public void PreviousTextures() => ChangeTextures(-1);
        public void NextTextures() => ChangeTextures(1);
        public void PreviousFiltering() => ChangeFiltering(-1);
        public void NextFiltering() => ChangeFiltering(1);
        public void PreviousAntialiasing() => ChangeAntialiasing(-1);
        public void NextAntialiasing() => ChangeAntialiasing(1);
        public void PreviousLod() => ChangeLod(-1);
        public void NextLod() => ChangeLod(1);
        public void SetMaster(float value) { if (draft == null) return; draft.master = value; PreviewAudio(); }
        public void SetEffects(float value) { if (draft == null) return; draft.effects = value; PreviewAudio(); }
        public void SetAmbience(float value) { if (draft == null) return; draft.ambience = value; PreviewAudio(); }
        void PreviewAudio() { menuAudio.SetVolumes(draft); RefreshSettingLabels(); }
        public void PreviousResolution() => ChangeResolution(-1);
        public void NextResolution() => ChangeResolution(1);
        void ChangeResolution(int direction)
        {
            if (draft == null || resolutions.Count == 0) return;
            resolutionIndex = (resolutionIndex + direction + resolutions.Count) % resolutions.Count;
            draft.width = resolutions[resolutionIndex].x;
            draft.height = resolutions[resolutionIndex].y;
            draft.customDisplay = true;
            RefreshSettingLabels();
        }
        public void ToggleDisplayMode() { if (draft == null) return; draft.fullscreen = !draft.fullscreen; draft.customDisplay = true; RefreshSettingLabels(); }
        public void PreviousQuality() => ChangeQuality(-1);
        public void NextQuality() => ChangeQuality(1);
        void ChangeQuality(int direction)
        {
            if (draft == null) return;
            draft.quality = (draft.quality + direction + QualitySettings.names.Length) % QualitySettings.names.Length;
            RefreshSettingLabels();
        }
        public void ResetSettings()
        {
            var native = MenuSettings.GetNativeResolution();
            draft = new MenuSettings
            {
                width = native.x,
                height = native.y,
                fullscreen = true,
                customDisplay = false,
                quality = QualitySettings.GetQualityLevel()
            };
            menuAudio.SetVolumes(draft);
            RefreshSettings();
        }
        public void SelectFirstHero() => SelectHero(0);
        public void SelectSecondHero() => SelectHero(1);
        public void SelectThirdHero() => SelectHero(2);

        static string QualityName(int index)
        {
            string name = QualitySettings.names[index];
            return name == "Mobile" ? "Экономное" : name == "PC" ? "Высокое" : name == "Performant" ? "Производительность" : name == "Balanced" ? "Баланс" : name == "High Fidelity" ? "Высокое" : name;
        }

        public void ApplySettings()
        {
            if (draft == null || rollback != null) return;
            bool displayChanged = Settings.width != draft.width || Settings.height != draft.height || Settings.fullscreen != draft.fullscreen;
            if (!displayChanged)
            {
                Settings = draft;
                draft = null;
                Settings.ApplyDisplay();
                Settings.Save();
                ReturnToMain();
                return;
            }
            rollback = Settings;
            draft.ApplyDisplay();
            ShowModal("СОХРАНИТЬ ИЗОБРАЖЕНИЕ?", "", "Сохранить", () =>
            {
                Settings = draft;
                draft = null;
                rollback = null;
                Settings.Save();
                CloseModal();
                ReturnToMain();
            }, "Вернуть", RevertDisplay);
            displayDeadline = Time.realtimeSinceStartup + 15;
            displayTimer = view.dialogMessage;
        }

        public void RevertDisplay()
        {
            if (rollback == null) return;
            rollback.ApplyDisplay();
            Settings = rollback;
            rollback = null;
            CloseModal();
            menuAudio.SetVolumes(Settings);
            OpenSettings();
        }

        public void ConfirmQuit()
        {
            ShowModal("ВЫЙТИ ИЗ ИГРЫ?", "Вы уверены, что хотите выйти?", "Выйти", () => StartCoroutine(Quit()), "Отмена", CloseModal);
        }

        IEnumerator Quit()
        {
            yield return new WaitForSecondsRealtime(.18f);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void ShowModal(string title, string message, string yes, Action accept, string no, Action cancel)
        {
            view.dialogTitle.text = title;
            view.dialogMessage.text = message;
            view.acceptCaption.text = yes;
            view.cancelCaption.text = no;
            acceptDialog = accept;
            cancelDialog = cancel;
            SetUnderlyingInteraction(false);
            modal.SetActive(true);
            Focus(view.dialogCancel);
        }

        public void AcceptDialog() => acceptDialog?.Invoke();
        public void CancelDialog() => cancelDialog?.Invoke();

        public void CloseModal()
        {
            modal.SetActive(false);
            acceptDialog = cancelDialog = null;
            displayTimer = null;
            SetUnderlyingInteraction(true);
            if (CurrentPage == "main") Focus(homeFocus);
            else if (CurrentPage == "settings") Focus(settingsFocus);
        }

        void SetUnderlyingInteraction(bool value)
        {
            view.content.interactable = value;
            view.content.blocksRaycasts = value;
        }

        void Update()
        {
            if (rollback != null && IsModalOpen && displayTimer)
            {
                float left = displayDeadline - Time.realtimeSinceStartup;
                displayTimer.text = $"Возврат к прежним настройкам через {Mathf.Max(0, Mathf.CeilToInt(left))} сек.";
                if (left <= 0) RevertDisplay();
            }
            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame && EventSystem.current)
            {
                var items = new List<Selectable>();
                foreach (var item in Selectable.allSelectablesArray)
                    if (item.IsActive() && item.IsInteractable()) items.Add(item);
                items.Sort((a, b) =>
                {
                    int vertical = b.transform.position.y.CompareTo(a.transform.position.y);
                    return Mathf.Abs(a.transform.position.y - b.transform.position.y) > 5
                        ? vertical : a.transform.position.x.CompareTo(b.transform.position.x);
                });
                int current = items.FindIndex(item => item.gameObject == EventSystem.current.currentSelectedGameObject);
                int direction = Keyboard.current.shiftKey.isPressed ? -1 : 1;
                if (items.Count > 0) EventSystem.current.SetSelectedGameObject(items[(current + direction + items.Count) % items.Count].gameObject);
            }
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (rollback != null) RevertDisplay();
                else if (IsModalOpen) CancelDialog();
                else if (CurrentPage != "main") ReturnToMain();
                else ConfirmQuit();
            }
        }

        static void Focus(Button button)
        {
            if (EventSystem.current && button) EventSystem.current.SetSelectedGameObject(button.gameObject);
        }

        void OnDestroy()
        {
            Application.runInBackground = previousRunInBackground;
            if (rollback != null) rollback.ApplyDisplay();
            if (fallbackBiome) Destroy(fallbackBiome);

        }

    }
}
