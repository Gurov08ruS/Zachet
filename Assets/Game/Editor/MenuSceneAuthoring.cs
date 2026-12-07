using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Zachet.Menu.Editor
{
    // One-time authoring/migration only. Builds and play mode never rebuild an existing UI.
    public sealed class MenuSceneAuthoring
    {
        const string ArtPath = "Assets/Game/UI/Art/";
        const string FontPath = "Assets/Game/UI/Fonts/";
        static readonly Color Gold = new Color(.94f,.79f,.43f);
        static readonly Color Muted = new Color(.64f,.64f,.57f);
        MainMenuController controller;
        MainMenuView view;
        MenuCatalog catalog;
        TMP_FontAsset body, title;
        Sprite panel, normal, hover, pressed, disabled, shade;
        Sprite compactNormal, compactHover, compactPressed;
        readonly Sprite[] sigils = new Sprite[3];

        static Scene LoadSceneForAuthoring()
        {
            var scene = SceneManager.GetSceneByPath(MenuProjectSetup.ScenePath);
            if (scene.IsValid() && scene.isLoaded) return scene;
            return EditorSceneManager.OpenScene(MenuProjectSetup.ScenePath,
                Application.isBatchMode ? OpenSceneMode.Single : OpenSceneMode.Additive);
        }

        public static void ValidateSavedScene()
        {
            var scene = LoadSceneForAuthoring();
            var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MainMenuView>(true)).Single();
            var cameras = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>(true)).ToArray();
            if (cameras.Length != 1 || !view.mainCamera || !view.landscape || !view.landscape.viewCamera)
                throw new InvalidOperationException("Scene Camera is missing or not assigned.");
            var rects = view.GetComponentsInChildren<RectTransform>(true);
            if (rects.Length < 100 || view.heroSlots.Length != 3 || !view.modal || !view.settings)
                throw new InvalidOperationException("Scene UI hierarchy is incomplete.");
            foreach (var button in view.GetComponentsInChildren<Button>(true))
                if (button.onClick.GetPersistentEventCount() < 2)
                    throw new InvalidOperationException("Missing Inspector events: " + button.name);
            foreach (string name in new[] {"Interface","Title","Fallback"})
            {
                var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath+name+".asset");
                if (!font || font.characterTable.Count==0 || font.atlasTexture.width<=1)
                    throw new InvalidOperationException("Font is not prepared for Editor preview: " + name);
            }
            string saved = File.ReadAllText(MenuProjectSetup.ScenePath);
            MenuProjectSetup.Setup();
            if (saved != File.ReadAllText(MenuProjectSetup.ScenePath))
                throw new InvalidOperationException("Setup rewrote the authored scene.");
            Debug.Log("SERIALIZED_UI_VALIDATION_PASS: authored hierarchy, event bindings, font atlases and non-destructive Setup.");
        }

        public static void EnsureScene(MenuCatalog catalog)
        {
            var scene = LoadSceneForAuthoring();
            var existing = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MainMenuView>(true)).FirstOrDefault();
            if (existing) return; // Inspector edits are authoritative.
            var author = new MenuSceneAuthoring { catalog = catalog };
            author.controller = UnityEngine.Object.FindFirstObjectByType<MainMenuController>();
            author.CreateAssets();
            author.Compose();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Scene-authored menu saved: all pages, controls and dialogs exist before Play.");
        }

        // Explicit finishing pass for this migration; normal Setup does not invoke it.
        public static void PolishSavedScene()
        {
            var scene = LoadSceneForAuthoring();
            var view = UnityEngine.Object.FindFirstObjectByType<MainMenuView>();
            var compact = SaveSprite("ControlNormal",MenuArt.SmallButton(0));
            var bright = SaveSprite("ControlHover",MenuArt.SmallButton(1));
            var down = SaveSprite("ControlPressed",MenuArt.SmallButton(2));
            foreach (var button in view.GetComponentsInChildren<Button>(true))
            {
                if (button.GetComponent<RectTransform>().rect.width>=100) continue;
                button.GetComponent<Image>().sprite=compact;
                button.spriteState=new SpriteState { highlightedSprite=bright,selectedSprite=bright,pressedSprite=down };
                var label=button.GetComponentInChildren<TMP_Text>(true);
                if (label.text=="‹") label.text="<";
                if (label.text=="›") label.text=">";
            }
            foreach (var slider in view.GetComponentsInChildren<Slider>(true)) slider.handleRect.GetComponent<Image>().sprite=compact;
            foreach (string name in new[] {"Interface","Title","Fallback"})
            {
                var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath+name+".asset");
                var serialized=new SerializedObject(font);
                serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue=false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                string chars="Ёё«»–—…·‹›×";
                for (int c=32;c<=126;c++) chars+=(char)c;
                for (int c=0x410;c<=0x44f;c++) chars+=(char)c;
                font.TryAddCharacters(chars,out string missing);
                EditorUtility.SetDirty(font);
                EditorUtility.SetDirty(font.material);
                foreach (var texture in font.atlasTextures) EditorUtility.SetDirty(texture);
            }
            foreach (var label in view.GetComponentsInChildren<TMP_Text>(true)) label.ForceMeshUpdate(true,true);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        // Explicit visual migration. Never called by Setup or a build.
        [MenuItem("Zachet/Apply fantasy menu art")]
        public static void ApplyFantasyMenuArt()
        {
            var scene = LoadSceneForAuthoring();
            var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MainMenuView>(true)).Single();
            SaveSprite("StonePanel", MenuArt.Frame(false));
            SaveSprite("ButtonNormal", MenuArt.Frame(true));
            SaveSprite("ButtonHover", MenuArt.Frame(true, 1));
            SaveSprite("ButtonPressed", MenuArt.Frame(true, 2));
            SaveSprite("ButtonDisabled", MenuArt.Frame(true, 3));
            SaveSprite("ControlNormal", MenuArt.SmallButton(0));
            SaveSprite("ControlHover", MenuArt.SmallButton(1));
            SaveSprite("ControlPressed", MenuArt.SmallButton(2));
            foreach (var rect in view.GetComponentsInChildren<RectTransform>(true))
                if (rect.name == "Upper stone border" || rect.name == "Lower stone border")
                    rect.gameObject.SetActive(false);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        void CreateAssets()
        {
            Directory.CreateDirectory(ArtPath);
            Directory.CreateDirectory(FontPath);
            AssetDatabase.Refresh();
            panel = SaveSprite("StonePanel", MenuArt.Frame(false));
            normal = SaveSprite("ButtonNormal", MenuArt.Frame(true));
            hover = SaveSprite("ButtonHover", MenuArt.Frame(true, 1));
            pressed = SaveSprite("ButtonPressed", MenuArt.Frame(true, 2));
            disabled = SaveSprite("ButtonDisabled", MenuArt.Frame(true, 3));
            shade = SaveSprite("LandscapeShade", MenuArt.Shade());
            compactNormal = SaveSprite("ControlNormal", MenuArt.SmallButton(0));
            compactHover = SaveSprite("ControlHover", MenuArt.SmallButton(1));
            compactPressed = SaveSprite("ControlPressed", MenuArt.SmallButton(2));
            SaveSprite("SlotBackdrop", MenuArt.SlotBackdrop());
            SaveSprite("SlotFrameBorder", MenuArt.SlotFrameBorder());
            for (int i = 0; i < 3; i++) sigils[i] = SaveSprite("HeroSigil" + i, MenuArt.Crest(i));
            var fallback = SaveFont("Fallback", catalog.fallbackFont);
            body = SaveFont("Interface", catalog.interfaceFont);
            title = SaveFont("Title", catalog.titleFont);
            body.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { fallback };
            title.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { body };
            EditorUtility.SetDirty(body); EditorUtility.SetDirty(title);
        }

        static Sprite SaveSprite(string name, Sprite generated)
        {
            string path = ArtPath + name + ".png";
            File.WriteAllBytes(path, generated.texture.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = generated.border;
            importer.spritePixelsPerUnit = generated.pixelsPerUnit;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.ignoreMipmapLimit = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            var standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = true;
            standalone.maxTextureSize = 2048;
            standalone.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(standalone);
            importer.SaveAndReimport();
            UnityEngine.Object.DestroyImmediate(generated.texture);
            UnityEngine.Object.DestroyImmediate(generated);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static TMP_FontAsset SaveFont(string name, Font font)
        {
            string path = FontPath + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing) return existing;
            var asset = TMP_FontAsset.CreateFontAsset(font, 64, 8,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
            asset.name = name;
            string chars = "";
            for (int i = 32; i <= 126; i++) chars += (char)i;
            for (int i = 0x410; i <= 0x44f; i++) chars += (char)i;
            chars += "Ёё«»–—…·‹›×";
            asset.TryAddCharacters(chars, out string missing);
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            foreach (var texture in asset.atlasTextures) AssetDatabase.AddObjectToAsset(texture, asset);
            return asset;
        }

        [MenuItem("Zachet/Ensure scene camera")]
        public static void EnsureSceneCamera()
        {
            var scene = LoadSceneForAuthoring();
            var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MainMenuView>(true)).Single();
            var camera = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>(true)).FirstOrDefault();
            if (!camera)
                camera = CreateSceneCamera();
            view.mainCamera = camera;
            if (view.landscape) view.landscape.viewCamera = camera;
            EditorUtility.SetDirty(view);
            if (view.landscape) EditorUtility.SetDirty(view.landscape);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static Camera CreateSceneCamera()
        {
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(UniversalAdditionalCameraData));
            var camera = cameraObject.GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 52f;
            camera.nearClipPlane = .3f;
            camera.farClipPlane = 280f;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.backgroundColor = new Color(.14f, .18f, .24f, 1f);
            cameraObject.transform.position = new Vector3(0f, 15f, -38f);
            cameraObject.transform.LookAt(new Vector3(5f, 6.5f, 28f));
            return camera;
        }

        void Compose()
        {
            controller.catalog = catalog;
            view = controller.gameObject.AddComponent<MainMenuView>();
            controller.view = view;
            view.audioFeedback = controller.gameObject.AddComponent<MenuAudio>();
            var camera = UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (!camera) camera = CreateSceneCamera();
            view.mainCamera = camera;
            var scenery = new GameObject("Menu landscape", typeof(MenuLandscape));
            scenery.transform.SetParent(controller.transform, false);
            view.landscape = scenery.GetComponent<MenuLandscape>();
            view.landscape.viewCamera = camera;
            var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetParent(controller.transform, false);
            var canvas = new GameObject("Menu UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(controller.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600,900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var root = canvas.GetComponent<RectTransform>();
            var content = Rect(root, "Menu content", 0,0,0,0);
            Stretch(content);
            view.content = content.gameObject.AddComponent<CanvasGroup>();
            var veil = Image(content,"Landscape veil",0,0,1050,900,Color.white,shade);
            veil.rectTransform.anchorMin = Vector2.zero; veil.rectTransform.anchorMax = new Vector2(.76f,1);
            veil.rectTransform.offsetMin = veil.rectTransform.offsetMax = Vector2.zero;
            Label(content,"",46,35,1000,30,16,Muted);
            var footer = Rect(content,"Footer",46,0,900,40);
            footer.anchorMin = footer.anchorMax = Vector2.zero; footer.anchoredPosition = new Vector2(46,66);
            Label(footer,"",0,0,850,30,17,Gold);
            var info = Rect(content,"Landscape information",0,0,510,100);
            info.anchorMin = info.anchorMax = new Vector2(1,0); info.pivot = new Vector2(1,0);
            info.anchoredPosition = new Vector2(-40,48);
            view.biomeLabel = Label(info,"Безымянные земли\nСлучайный пейзаж",0,0,510,46,17,Gold,TextAlignmentOptions.Right);
            var reroll = Button(info,"Другой пейзаж",270,48,240,46,controller.RegenerateLandscape,19);
            reroll.name = "Regenerate landscape";
            reroll.gameObject.AddComponent<DevelopmentOnlyUI>();
            BuildHome(content);
            BuildHeroes(content);
            BuildSettings(content);
            BuildDialog(root);
            ExportPrefabs();
        }

        void BuildHome(RectTransform root)
        {
            var home = Rect(root,"Main page",60,0,560,690);
            home.anchorMin = home.anchorMax = new Vector2(0,.5f); home.pivot = new Vector2(0,.5f);
            home.anchoredPosition = new Vector2(60,0);
            view.home = home.gameObject;
            Image(home,"Carved menu frame",0,0,540,690,Color.white,panel);
            Label(home,"",35,30,470,30,22,Gold,TextAlignmentOptions.Center);
            var heading = Label(home,"PROJECT\nGREEN",30,78,480,155,66,Gold,TextAlignmentOptions.Center);
            heading.font = title; heading.lineSpacing = -12;
            Label(home,"",40,252,460,65,21,Muted,TextAlignmentOptions.Center);
            Ornament(home,270,337);
            view.homeFocus = Button(home,"Играть",30,373,480,76,controller.OpenHeroes,28);
            Button(home,"Настройки",30,467,480,70,controller.OpenSettings,26);
            Button(home,"Выход из игры",30,555,480,70,controller.ConfirmQuit,26);
            Label(home,"",35,644,470,27,17,Muted,TextAlignmentOptions.Center);
        }

        void BuildHeroes(RectTransform root)
        {
            var page = Panel(root,"Hero selection",1190,770);
            view.heroes = page.gameObject;
            Label(page,"ВЫБОР ГЕРОЯ",40,34,1110,48,34,Gold,TextAlignmentOptions.Center);
            Label(page,"",40,91,1110,30,20,Muted,TextAlignmentOptions.Center);
            view.heroSlots = new MainMenuView.HeroSlot[3];
            UnityAction[] actions = { controller.SelectFirstHero, controller.SelectSecondHero, controller.SelectThirdHero };
            for (int i=0;i<3;i++)
            {
                var hero = catalog.heroes[i];
                var button = Button(page,"",40+i*375,155,360,375,actions[i]);
                button.name = "Hero " + hero.id;
                button.GetComponent<Image>().sprite = panel;
                button.transition = Selectable.Transition.ColorTint;
                var rect = button.GetComponent<RectTransform>();
                var inset = Image(rect,"Portrait socket",63,28,234,205,new Color(.7f,.7f,.7f),panel);
                var portrait = Image(rect,"Portrait",104,53,152,152,Color.white,hero.portrait ? hero.portrait : sigils[i]);
                portrait.preserveAspect = true;
                var slot = new MainMenuView.HeroSlot { button=button,frame=button.GetComponent<Image>(),portrait=portrait,fallbackPortrait=sigils[i] };
                slot.title = Label(rect,hero.displayName,20,240,320,40,29,Gold,TextAlignmentOptions.Center);
                slot.role = Label(rect,hero.role,20,285,320,30,20,Muted,TextAlignmentOptions.Center);
                slot.stats = Label(rect,$"Здоровье  {hero.health}     Мана  {hero.mana}",20,329,320,27,18,Gold,TextAlignmentOptions.Center);
                view.heroSlots[i] = slot;
            }
            view.heroesFocus = view.heroSlots[0].button;
            view.heroDescription = Label(page,catalog.heroes[0].description,55,550,1080,62,21,Color.white,TextAlignmentOptions.Center);
            view.heroDescription.textWrappingMode = TextWrappingModes.Normal;
            view.heroStatus = Label(page,"Выберите героя",50,619,1090,30,17,Muted,TextAlignmentOptions.Center);
            Button(page,"Назад",40,675,300,58,controller.ReturnToMain);
            view.startButton = Button(page,"Выбрать",750,675,400,58,controller.ConfirmHero);
            page.gameObject.SetActive(false);
        }

        void BuildSettings(RectTransform root)
        {
            var page = Panel(root,"Settings page",920,770);
            view.settings = page.gameObject;
            Label(page,"НАСТРОЙКИ",40,28,840,50,34,Gold,TextAlignmentOptions.Center);
            Ornament(page,460,94);
            Label(page,"ЗВУК",45,108,830,26,18,Gold);
            view.masterSlider = VolumeRow(page,"Общая громкость",150,.8f,controller.SetMaster,out view.masterValue);
            view.effectsSlider = VolumeRow(page,"Звуки интерфейса",210,.8f,controller.SetEffects,out view.effectsValue);
            view.ambienceSlider = VolumeRow(page,"Атмосфера",270,.45f,controller.SetAmbience,out view.ambienceValue);
            Label(page,"ИЗОБРАЖЕНИЕ",45,358,830,28,18,Gold);
            view.resolutionValue = CycleRow(page,"Разрешение",405,"1600 x 900",controller.PreviousResolution,controller.NextResolution);
            view.displayModeValue = CycleRow(page,"Режим экрана",469,"Полный экран",controller.ToggleDisplayMode,controller.ToggleDisplayMode);
            view.qualityValue = CycleRow(page,"Качество",533,"Высокое",controller.PreviousQuality,controller.NextQuality);
            Label(page,"Изменения экрана потребуют подтверждения в течение 15 секунд.",45,615,830,32,17,Muted,TextAlignmentOptions.Center);
            view.settingsFocus = Button(page,"Отмена",45,683,240,55,controller.ReturnToMain);
            Button(page,"По умолчанию",322,683,250,55,controller.ResetSettings);
            Button(page,"Применить",610,683,265,55,controller.ApplySettings);
            page.gameObject.SetActive(false);
            BuildGraphics(root);
            Button(page, "Расширенная графика", 260, 610, 400, 55, controller.OpenGraphics, 21);
        }

        // Explicit one-time migration: only adds the new controls to the existing authored scene.
        [MenuItem("Zachet/Add advanced graphics settings")]
        public static void AddAdvancedGraphics()
        {
            var scene = LoadSceneForAuthoring();
            var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MainMenuView>(true)).Single();
            if (view.graphics) return;
            var author = new MenuSceneAuthoring { view = view, controller = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MainMenuController>(true)).Single() };
            author.body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath + "Interface.asset");
            author.panel = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "StonePanel.png");
            author.normal = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonNormal.png");
            author.hover = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonHover.png");
            author.pressed = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonPressed.png");
            author.disabled = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonDisabled.png");
            author.compactNormal = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ControlNormal.png");
            author.compactHover = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ControlHover.png");
            author.compactPressed = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ControlPressed.png");
            var hint = view.settings.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.text.StartsWith("Изменения экрана"));
            if (hint) hint.gameObject.SetActive(false);
            author.Button((RectTransform)view.settings.transform, "Расширенная графика", 260, 610, 400, 55, author.controller.OpenGraphics, 21);
            author.BuildGraphics((RectTransform)view.settings.transform.parent);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        void BuildGraphics(RectTransform root)
        {
            var page = Panel(root, "Advanced graphics", 920, 770);
            view.graphics = page.gameObject;
            Label(page, "РАСШИРЕННАЯ ГРАФИКА", 40, 20, 840, 42, 30, Gold, TextAlignmentOptions.Center);
            view.renderScaleSlider = VolumeRow(page, "Масштаб рендера", 76, 100, controller.SetRenderScale, out view.renderScaleValue);
            view.renderScaleSlider.minValue = 75; view.renderScaleSlider.maxValue = 100;
            view.renderScaleSlider.wholeNumbers = true; view.renderScaleSlider.SetValueWithoutNotify(100);
            view.renderScaleValue.text = "100%";
            Label(page, "Апскейл: FSR 1 (при поддержке видеокарты)", 45, 122, 830, 25, 16, Muted, TextAlignmentOptions.Center);
            view.shadowsValue = CycleRow(page, "Тени", 155, "Средние", controller.PreviousShadows, controller.NextShadows);
            view.shadowDistanceValue = CycleRow(page, "Дальность теней", 220, "Далеко", controller.PreviousShadowDistance, controller.NextShadowDistance);
            view.texturesValue = CycleRow(page, "Текстуры", 285, "Высокие", controller.PreviousTextures, controller.NextTextures);
            view.filteringValue = CycleRow(page, "Анизотропная фильтрация", 350, "Принудительно", controller.PreviousFiltering, controller.NextFiltering);
            view.antialiasingValue = CycleRow(page, "Сглаживание", 415, "MSAA 2x", controller.PreviousAntialiasing, controller.NextAntialiasing);
            view.lodValue = CycleRow(page, "Детализация объектов", 480, "Высокая", controller.PreviousLod, controller.NextLod);
            view.vsyncValue = CycleRow(page, "Вертикальная синхронизация", 545, "Вкл.", controller.ToggleVsync, controller.ToggleVsync);
            Label(page, "Изменения применяются на странице настроек.", 45, 610, 830, 28, 17, Muted, TextAlignmentOptions.Center);
            Button(page, "Назад", 260, 675, 400, 55, controller.CloseGraphics);
            page.gameObject.SetActive(false);
        }

        Slider VolumeRow(RectTransform parent,string name,float y,float value,UnityAction<float> action,out TMP_Text number)
        {
            Label(parent,name,45,y+3,300,38,22,Color.white);
            var area = Rect(parent,name,380,y,380,40);
            var hit = area.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            Image(area,"Rail",0,14,380,12,new Color(.025f,.02f,.015f));
            var fillArea = Rect(area,"Fill area",6,15,368,10);
            var fill = Image(fillArea,"Fill",0,0,0,0,Gold); Stretch(fill.rectTransform);
            var handleArea = Rect(area,"Handle area",10,0,360,40);
            var handle = Image(handleArea,"Handle",0,0,18,0,Color.white,compactNormal);
            handle.rectTransform.pivot = new Vector2(.5f,.5f);
            handle.rectTransform.anchoredPosition = Vector2.zero;
            handle.rectTransform.sizeDelta = new Vector2(18,-10);
            var slider = area.gameObject.AddComponent<Slider>();
            slider.targetGraphic = handle; slider.fillRect = fill.rectTransform; slider.handleRect = handle.rectTransform;
            slider.SetValueWithoutNotify(value);
            UnityEventTools.AddPersistentListener(slider.onValueChanged,action);
            number = Label(parent,Mathf.RoundToInt(value*100)+"%",790,y+3,85,36,20,Gold,TextAlignmentOptions.Right);
            return slider;
        }

        TMP_Text CycleRow(RectTransform parent,string title,float y,string value,UnityAction previous,UnityAction next)
        {
            Label(parent,title,45,y+5,270,38,22,Color.white);
            var label = Label(parent,value,408,y+5,370,38,21,Gold,TextAlignmentOptions.Center);
            Button(parent,"<",350,y,52,48,previous,30);
            var button = Button(parent,">",820,y,52,48,next,30);
            if (title=="Режим экрана") button.name = "Next display mode";
            return label;
        }

        void BuildDialog(RectTransform root)
        {
            var modal = Rect(root,"Modal",0,0,0,0); Stretch(modal);
            var blocker = modal.gameObject.AddComponent<Image>(); blocker.color = new Color(0,0,0,.78f);
            view.modal = modal.gameObject;
            var box = Panel(modal,"Dialog",850,350);
            view.dialogTitle = Label(box,"ВЫЙТИ ИЗ ИГРЫ?",35,35,780,50,29,Gold,TextAlignmentOptions.Center);
            view.dialogMessage = Label(box,"Вы уверены, что хотите выйти?",45,110,760,75,22,Color.white,TextAlignmentOptions.Center);
            var accept = Button(box,"Выйти",50,245,350,60,controller.AcceptDialog);
            view.acceptCaption = accept.GetComponentInChildren<TMP_Text>();
            view.dialogCancel = Button(box,"Отмена",450,245,350,60,controller.CancelDialog);
            view.cancelCaption = view.dialogCancel.GetComponentInChildren<TMP_Text>();
            modal.gameObject.SetActive(false);
        }

        void Ornament(RectTransform parent,float x,float y)
        {
            Image(parent,"Golden rule left",x-190,y,166,2,new Color(.5f,.36f,.15f));
            Image(parent,"Golden rule right",x+24,y,166,2,new Color(.5f,.36f,.15f));
            var diamond = Image(parent,"Forged ornament",x-8,y-7,16,16,Gold,normal).rectTransform;
            diamond.localRotation = Quaternion.Euler(0,0,45);
        }

        void ExportPrefabs()
        {
            const string path = "Assets/Game/UI/Prefabs/";
            Directory.CreateDirectory(path); AssetDatabase.Refresh();
            var button = UnityEngine.Object.Instantiate(view.homeFocus.gameObject);
            button.name = "WarcraftButton";
            button.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
            button.GetComponent<MenuButtonFeedback>().audioFeedback = null;
            PrefabUtility.SaveAsPrefabAsset(button,path+"WarcraftButton.prefab");
            UnityEngine.Object.DestroyImmediate(button);
            var plate = new GameObject("StonePanel",typeof(RectTransform),typeof(Image));
            plate.GetComponent<RectTransform>().sizeDelta = new Vector2(700,500);
            plate.GetComponent<Image>().sprite = panel; plate.GetComponent<Image>().type = UnityEngine.UI.Image.Type.Sliced;
            PrefabUtility.SaveAsPrefabAsset(plate,path+"StonePanel.prefab");
            UnityEngine.Object.DestroyImmediate(plate);
        }

        RectTransform Panel(RectTransform parent,string name,float width,float height)
        {
            var rect = Rect(parent,name,0,0,width,height);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f); rect.anchoredPosition = Vector2.zero;
            var image = rect.gameObject.AddComponent<Image>(); image.sprite=panel; image.type=UnityEngine.UI.Image.Type.Sliced;
            return rect;
        }
        static RectTransform Rect(RectTransform parent,string name,float x,float y,float w,float h)
        {
            var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false); rect.anchorMin=rect.anchorMax=new Vector2(0,1); rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(x,-y); rect.sizeDelta=new Vector2(w,h); return rect;
        }
        static void Stretch(RectTransform rect)
        {
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one; rect.offsetMin=rect.offsetMax=Vector2.zero;
        }
        TMP_Text Label(RectTransform parent,string text,float x,float y,float w,float h,float size,Color color,TextAlignmentOptions align=TextAlignmentOptions.Left)
        {
            var rect = Rect(parent,text.Length>30 ? text.Substring(0,30) : text,x,y,w,h);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>(); label.font=body;
            label.fontSize=size; label.color=color; label.text=text; label.alignment=align;
            label.raycastTarget=false; label.textWrappingMode=TextWrappingModes.NoWrap; label.overflowMode=TextOverflowModes.Ellipsis;
            var shadow = rect.gameObject.AddComponent<Shadow>(); shadow.effectColor=new Color(0,0,0,.9f); shadow.effectDistance=new Vector2(1,-2);
            return label;
        }
        static Image Image(RectTransform parent,string name,float x,float y,float w,float h,Color color,Sprite sprite=null)
        {
            var image = Rect(parent,name,x,y,w,h).gameObject.AddComponent<Image>(); image.color=color; image.sprite=sprite;
            if (sprite && sprite.border!=Vector4.zero) image.type=UnityEngine.UI.Image.Type.Sliced;
            image.raycastTarget=false; return image;
        }
        Button Button(RectTransform parent,string text,float x,float y,float w,float h,UnityAction action,float size=23)
        {
            var image = Image(parent,text,x,y,w,h,Color.white,w<100 ? compactNormal : normal); image.raycastTarget=true;
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic=image;
            button.transition=Selectable.Transition.SpriteSwap;
            button.spriteState = w<100 ? new SpriteState { highlightedSprite=compactHover,selectedSprite=compactHover,pressedSprite=compactPressed } :
                new SpriteState { highlightedSprite=hover,selectedSprite=hover,pressedSprite=pressed,disabledSprite=disabled };
            var label = Label(image.rectTransform,text,0,0,w,h,size,Gold,TextAlignmentOptions.Center); Stretch(label.rectTransform);
            label.margin=w<100 ? new Vector4(3,2,3,2) : new Vector4(24,4,24,4);
            var outline=image.gameObject.AddComponent<Outline>(); outline.effectColor=new Color(1,.66f,.18f,.6f); outline.effectDistance=new Vector2(1,1); outline.enabled=false;
            var feedback=image.gameObject.AddComponent<MenuButtonFeedback>(); feedback.audioFeedback=view.audioFeedback; feedback.caption=label.rectTransform; feedback.outline=outline;
            UnityEventTools.AddPersistentListener(button.onClick,view.audioFeedback.Click);
            UnityEventTools.AddPersistentListener(button.onClick,action);
            return button;
        }
    }
}
