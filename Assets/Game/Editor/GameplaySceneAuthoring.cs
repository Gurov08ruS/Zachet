using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Zachet.Gameplay;

namespace Zachet.Menu.Editor
{
    /// <summary>
    /// Explicit one-time scene authoring tool for Assets/Scenes/Gameplay.unity.
    /// Preserves existing authored UI when GameplayHudView already exists in the scene.
    /// </summary>
    public static class GameplaySceneAuthoring
    {
        public const string GameplayScenePath = "Assets/Scenes/Gameplay.unity";
        const string ArtPath = "Assets/Game/UI/Art/";
        const string FontPath = "Assets/Game/UI/Fonts/";
        const string IconsPath = "Assets/Game/Resources/PudgeWars/Icons/";

        static readonly Color Gold = new Color(0.94f, 0.79f, 0.43f, 1f);
        static readonly Color Muted = new Color(0.68f, 0.67f, 0.60f, 1f);

        [MenuItem("Zachet/Ensure gameplay scene")]
        public static void EnsureGameplayScene()
        {
            if (File.Exists(GameplayScenePath))
            {
                EnsureInBuildSettings();
                return;
            }
            RebuildGameplayScene();
        }

        [MenuItem("Zachet/Rebuild gameplay scene UI")]
        public static void RebuildGameplayScene()
        {
            EnsureIconSpritesImported();
            EnsureLichBossPrefab();
            var catalog = AssetDatabase.LoadAssetAtPath<MenuCatalog>(MenuProjectSetup.CatalogPath);
            var bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath + "Interface.asset");
            var panelSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "StonePanel.png");
            var btnNormal = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonNormal.png");
            var btnHover = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonHover.png");
            var btnPressed = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonPressed.png");
            var ctrlNormal = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ControlNormal.png");
            var whiteFill = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "WhiteFill.png");
            var slotBackdrop = EnsureUiArtSprite("SlotBackdrop", MenuArt.SlotBackdrop);
            var slotBorder = EnsureUiArtSprite("SlotFrameBorder", MenuArt.SlotFrameBorder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.009f;
            RenderSettings.fogColor = new Color(0.26f, 0.38f, 0.42f, 1f);

            var camObj = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener),
                typeof(UniversalAdditionalCameraData), typeof(ThirdPersonCamera));
            camObj.tag = "MainCamera";
            var cam = camObj.GetComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 450f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var tpCam = camObj.GetComponent<ThirdPersonCamera>();

            var sunObj = new GameObject("Directional Light", typeof(Light), typeof(UniversalAdditionalLightData));
            var sun = sunObj.GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.05f;
            sunObj.transform.rotation = Quaternion.Euler(42f, -32f, 0f);
            RenderSettings.sun = sun;

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var sessionObj = new GameObject("Gameplay Session",
                typeof(GameplayStageLandscape),
                typeof(HeroCommandController),
                typeof(GameplayHudView),
                typeof(GameplaySessionController));

            var stage = sessionObj.GetComponent<GameplayStageLandscape>();
            stage.viewCamera = cam;
            stage.directionalSun = sun;

            var cmd = sessionObj.GetComponent<HeroCommandController>();
            cmd.viewCamera = cam;
            cmd.thirdPersonCamera = tpCam;

            var hud = sessionObj.GetComponent<GameplayHudView>();
            var session = sessionObj.GetComponent<GameplaySessionController>();
            session.catalog = catalog;
            session.stageLandscape = stage;
            session.commandController = cmd;
            session.thirdPersonCamera = tpCam;
            session.mainCamera = cam;
            session.hud = hud;

            var canvasObj = new GameObject("Gameplay HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObj.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var root = canvasObj.GetComponent<RectTransform>();

            // Top stage header + currency + navigation buttons
            hud.stageTitleLabel = MakeLabel(root, "Stage title", "Переход к боссу · Этап 1", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -16f), new Vector2(720f, 34f), bodyFont, 22f, Gold, TextAlignmentOptions.Left);
            hud.goldAndJunkLabel = MakeLabel(root, "Gold and Junk", "Золото: 120   Трофеи: 0", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -50f), new Vector2(560f, 26f), bodyFont, 17f, new Color(0.98f, 0.86f, 0.44f, 1f), TextAlignmentOptions.Left);

            hud.saveButton = MakeMenuButton(root, "Save button", "Сохранить [F5]", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-494f, -16f), new Vector2(156f, 44f), bodyFont, btnNormal, btnHover, btnPressed, session.OnSaveGameClicked);
            hud.newRunButton = MakeMenuButton(root, "New run button", "Новый забег", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-344f, -16f), new Vector2(140f, 44f), bodyFont, btnNormal, btnHover, btnPressed, session.OnNewRunClicked);
            hud.nextTransitionButton = MakeMenuButton(root, "Next transition", "След. переход", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-176f, -16f), new Vector2(158f, 44f), bodyFont, btnNormal, btnHover, btnPressed, session.AdvanceToNextTransition);
            hud.returnToMenuButton = MakeMenuButton(root, "Return menu", "В меню [Esc]", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-20f, -16f), new Vector2(146f, 44f), bodyFont, btnNormal, btnHover, btnPressed, session.ReturnToMainMenu);

            // Status & combat log lines above bottom HUD
            hud.combatLogLabel = MakeLabel(root, "Combat log", "", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 188f), new Vector2(1100f, 28f), bodyFont, 19f, Color.white, TextAlignmentOptions.Center);
            hud.statusHintLabel = MakeLabel(root, "Status hint", "WASD / ПКМ — движение · [F] — атака · [Q] Хук · [E] Зловоние · [1-7] предметы · [B] Мешочек", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 158f), new Vector2(1380f, 26f), bodyFont, 16f, Muted, TextAlignmentOptions.Center);

            // Selected Hero Panel (bottom left-of-center)
            var unitPanel = MakePanel(root, "Selected Hero Panel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-516f, 14f), new Vector2(420f, 136f), panelSprite);
            hud.selectedUnitPanel = unitPanel.gameObject;

            var portraitSocket = MakeImage(unitPanel, "Portrait Frame", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), new Vector2(102f, 102f), slotBackdrop, Color.white, true);
            hud.unitPortraitImage = MakeImage(portraitSocket.rectTransform, "Portrait", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(90f, 90f), AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "pudge_portrait.png"), Color.white, false);
            hud.unitPortraitImage.preserveAspect = true;
            MakeImage(portraitSocket.rectTransform, "Portrait Border", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(102f, 102f), slotBorder, ItemBorderPalette.Gold, true);

            hud.unitNameLabel = MakeLabel(unitPanel, "Unit Name", "Мясник (Сила)", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(126f, -12f), new Vector2(284f, 28f), bodyFont, 21f, Gold, TextAlignmentOptions.Left);
            hud.unitAttributesLabel = MakeLabel(unitPanel, "Unit Attributes", "СИЛ 49  ЛОВ 20  ИНТ 20", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(126f, -40f), new Vector2(284f, 22f), bodyFont, 11.5f, Muted, TextAlignmentOptions.Left);

            BuildVitalBar(unitPanel, "HP Bar", -70f, new Color(0.18f, 0.68f, 0.24f, 1f), "1228 / 1228", "+5.9/с",
                bodyFont, whiteFill, out hud.hpBarFill, out hud.hpValueLabel, out hud.hpRegenLabel);
            BuildVitalBar(unitPanel, "Mana Bar", -101f, new Color(0.18f, 0.44f, 0.88f, 1f), "640 / 640", "+2.5/с",
                bodyFont, whiteFill, out hud.manaBarFill, out hud.manaValueLabel, out hud.manaRegenLabel);

            // Bottom Action Bar: Attack -> Actives -> Passives -> 7 Items -> Bag
            var actionPanel = MakePanel(root, "Action Bar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(216f, 14f), new Vector2(1012f, 136f), panelSprite);

            MakeLabel(actionPanel, "Hdr Attack", "АТАКА", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(66f, 18f), bodyFont, 12f, Muted, TextAlignmentOptions.Center);
            MakeLabel(actionPanel, "Hdr Actives", "АКТИВНЫЕ", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(96f, -10f), new Vector2(138f, 18f), bodyFont, 12f, Gold, TextAlignmentOptions.Center);
            MakeLabel(actionPanel, "Hdr Passives", "ПАССИВНЫЕ", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(248f, -10f), new Vector2(138f, 18f), bodyFont, 12f, Muted, TextAlignmentOptions.Center);
            MakeLabel(actionPanel, "Hdr Items", "ПРЕДМЕТЫ (1-7)", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(402f, -10f), new Vector2(498f, 18f), bodyFont, 12f, Gold, TextAlignmentOptions.Center);
            MakeLabel(actionPanel, "Hdr Bag", "СУМКА", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(916f, -10f), new Vector2(74f, 18f), bodyFont, 12f, Gold, TextAlignmentOptions.Center);

            hud.attackCommandSlot = BuildActionSlot(actionPanel, "Attack Command", 16f, -34f, 66f, "F",
                AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "attack_cmd.png"), slotBackdrop, slotBorder, whiteFill, bodyFont, session.OnAttackCommandClicked);

            hud.abilitySlots = new ActionSlotView[4];
            UnityAction[] abCallbacks = { session.OnAbility0Clicked, session.OnAbility1Clicked, session.OnAbility2Clicked, session.OnAbility3Clicked };
            string[] abIcons = { "hook.png", "rot_ability.png", "flesh_heap.png", "butcher_hide.png" };
            string[] abKeys = { "Q", "E", "ПАС", "ПАС" };
            float[] abX = { 96f, 168f, 248f, 320f };
            for (int i = 0; i < 4; i++)
            {
                hud.abilitySlots[i] = BuildActionSlot(actionPanel, "Ability " + i, abX[i], -34f, 66f, abKeys[i],
                    AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + abIcons[i]), slotBackdrop, slotBorder, whiteFill, bodyFont, abCallbacks[i]);
            }

            hud.itemSlots = new ActionSlotView[7];
            UnityAction[] itCallbacks = { session.OnItem0Clicked, session.OnItem1Clicked, session.OnItem2Clicked, session.OnItem3Clicked, session.OnItem4Clicked, session.OnItem5Clicked, session.OnItem6Clicked };
            string[] itKeys = { "1", "2", "3", "4", "5", "6", "7" };
            for (int i = 0; i < 7; i++)
            {
                hud.itemSlots[i] = BuildActionSlot(actionPanel, "Item " + i, 402f + i * 72f, -34f, 66f, itKeys[i],
                    null, slotBackdrop, slotBorder, whiteFill, bodyFont, itCallbacks[i]);
            }

            var bagSlot = BuildActionSlot(actionPanel, "Bag Pouch", 916f, -34f, 74f, "B",
                AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "bag_pouch.png"), slotBackdrop, slotBorder, whiteFill, bodyFont, session.OnBagToggleClicked);
            hud.bagButton = bagSlot.button;
            hud.bagBorderImage = bagSlot.borderImage;
            hud.bagIconImage = bagSlot.icon;
            hud.bagCountLabel = bagSlot.manaOrStackLabel;
            if (hud.bagCountLabel) hud.bagCountLabel.color = Gold;
            if (hud.bagBorderImage) hud.bagBorderImage.color = ItemBorderPalette.Gold;

            AuthorLootWindow(root, session, bodyFont, slotBackdrop, slotBorder, ctrlNormal);
            AuthorInventoryWindow(root, session, bodyFont, slotBackdrop, slotBorder);
            AuthorBossBarAndDamagePopups(root, hud, bodyFont, panelSprite, whiteFill);
            AuthorShop(root, session, bodyFont, ctrlNormal);

            EditorSceneManager.SaveScene(scene, GameplayScenePath);
            if (!Application.isBatchMode) EditorSceneManager.CloseScene(scene, true);
            EnsureInBuildSettings();
            AssetDatabase.SaveAssets();
        }

        static void EnsureInBuildSettings()
        {
            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(s => s.path == GameplayScenePath))
            {
                list.Add(new EditorBuildSettingsScene(GameplayScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
            }
        }

        static RectTransform MakePanel(RectTransform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            return rt;
        }

        static Image MakeImage(RectTransform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Sprite sprite, Color color, bool sliced)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = sliced && sprite ? Image.Type.Sliced : Image.Type.Simple;
            img.raycastTarget = false;
            return img;
        }

        static TMP_Text MakeLabel(RectTransform parent, string name, string text, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
            TMP_FontAsset font, float fontSize, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.text = text;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            var sh = go.GetComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
            sh.effectDistance = new Vector2(1f, -1.5f);
            return tmp;
        }

        static Button MakeMenuButton(RectTransform parent, string name, string caption, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
            TMP_FontAsset font, Sprite normal, Sprite hover, Sprite pressed, UnityAction onClick)
        {
            var img = MakeImage(parent, name, anchor, pivot, pos, size, normal, Color.white, true);
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState { highlightedSprite = hover, selectedSprite = hover, pressedSprite = pressed };
            UnityEventTools.AddPersistentListener(btn.onClick, onClick);
            var lbl = MakeLabel(img.rectTransform, "Caption", caption, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, size, font, 17f, Gold, TextAlignmentOptions.Center);
            return btn;
        }

        static void BuildVitalBar(RectTransform parent, string name, float y, Color fillColor, string valText, string regText,
            TMP_FontAsset font, Sprite whiteFill, out Image fillImg, out TMP_Text valLbl, out TMP_Text regLbl)
        {
            var bg = MakeImage(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(126f, y), new Vector2(278f, 24f),
                null, new Color(0.04f, 0.04f, 0.05f, 0.94f), false);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var frt = fillGo.GetComponent<RectTransform>();
            frt.SetParent(bg.rectTransform, false);
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = new Vector2(2f, 2f);
            frt.offsetMax = new Vector2(-2f, -2f);
            fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = whiteFill;
            fillImg.color = fillColor;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = 0;
            fillImg.fillAmount = 1f;
            fillImg.raycastTarget = false;

            valLbl = MakeLabel(bg.rectTransform, "Value", valText, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-22f, 0f), new Vector2(210f, 24f), font, 15f, Color.white, TextAlignmentOptions.Center);
            regLbl = MakeLabel(bg.rectTransform, "Regen", regText, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-6f, 0f), new Vector2(78f, 24f), font, 14f, new Color(0.86f, 0.98f, 0.84f, 1f), TextAlignmentOptions.Right);
        }

        static ActionSlotView BuildActionSlot(RectTransform parent, string name, float x, float y, float size, string keyText,
            Sprite iconSprite, Sprite backdropSprite, Sprite borderSprite, Sprite whiteFill, TMP_FontAsset font, UnityAction onClick)
        {
            var slot = new ActionSlotView();
            var frame = MakeImage(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(size, size),
                backdropSprite, Color.white, true);
            frame.raycastTarget = true;
            slot.frame = frame;

            var outline = frame.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.35f, 1f, 0.45f, 0.9f);
            outline.effectDistance = new Vector2(2f, 2f);
            outline.enabled = false;
            slot.highlightOutline = outline;

            var btn = frame.gameObject.AddComponent<Button>();
            btn.targetGraphic = frame;
            UnityEventTools.AddPersistentListener(btn.onClick, onClick);
            slot.button = btn;

            slot.icon = MakeImage(frame.rectTransform, "Icon", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size - 10f, size - 10f), iconSprite, iconSprite ? Color.white : new Color(1, 1, 1, 0), false);
            slot.icon.preserveAspect = true;

            var cd = MakeImage(frame.rectTransform, "Cooldown", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size - 10f, size - 10f), whiteFill, new Color(0f, 0f, 0f, 0.74f), false);
            cd.type = Image.Type.Filled;
            cd.fillMethod = Image.FillMethod.Vertical;
            cd.fillOrigin = 1;
            cd.fillAmount = 0f;
            slot.cooldownOverlay = cd;

            slot.borderImage = MakeImage(frame.rectTransform, "Border", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size, size), borderSprite, ItemBorderPalette.Empty, true);

            slot.hotkeyLabel = MakeLabel(frame.rectTransform, "Hotkey", keyText, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(6f, -4f), new Vector2(size - 10f, 20f), font, 12.5f, Gold, TextAlignmentOptions.Left);
            slot.cooldownLabel = MakeLabel(frame.rectTransform, "CooldownText", "", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size, 26f), font, 16f, Color.white, TextAlignmentOptions.Center);
            slot.manaOrStackLabel = MakeLabel(frame.rectTransform, "CostOrStack", "", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-6f, 4f), new Vector2(size - 10f, 20f), font, 13f, new Color(0.52f, 0.78f, 1f, 1f), TextAlignmentOptions.Right);

            return slot;
        }

        static Sprite EnsureUiArtSprite(string name, System.Func<Sprite> generator)
        {
            string path = ArtPath + name + ".png";
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing) return existing;

            Directory.CreateDirectory(ArtPath);
            var generated = generator();
            File.WriteAllBytes(path, generated.texture.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = generated.border;
            importer.spritePixelsPerUnit = generated.pixelsPerUnit;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            Object.DestroyImmediate(generated.texture);
            Object.DestroyImmediate(generated);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void EnsureIconSpritesImported()
        {
            if (!Directory.Exists(IconsPath)) return;
            foreach (string file in Directory.GetFiles(IconsPath, "*.png"))
            {
                string assetPath = file.Replace('\\', '/');
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (!importer) continue;
                bool changed = false;
                if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; changed = true; }
                if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; changed = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
                if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; changed = true; }
                if (changed) importer.SaveAndReimport();
            }
        }

        static void AuthorLootWindow(RectTransform canvas, GameplaySessionController session, TMP_FontAsset font,
            Sprite slotBackdrop, Sprite slotBorder, Sprite rowCardSprite)
        {
            var stonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/UI/Prefabs/StonePanel.prefab");
            var buttonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/UI/Prefabs/WarcraftButton.prefab");
            var hud = session.hud;

            var panel = (GameObject)PrefabUtility.InstantiatePrefab(stonePrefab, canvas);
            panel.name = "Loot Window";
            var panelRect = (RectTransform)panel.transform;
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(1f, 0.5f);
            panelRect.pivot = new Vector2(1f, 0.5f);
            panelRect.anchoredPosition = new Vector2(-36f, 20f);
            panelRect.sizeDelta = new Vector2(360f, 444f);
            hud.lootPanel = panel;

            hud.lootTitleLabel = MakeLabel(panelRect, "Loot Title", "Добыча", TopLeft, TopLeft,
                new Vector2(20f, -16f), new Vector2(320f, 30f), font, 20f, Gold, TextAlignmentOptions.Left);

            UnityAction[] rowCallbacks =
            {
                session.OnLootSlot0Clicked, session.OnLootSlot1Clicked, session.OnLootSlot2Clicked,
                session.OnLootSlot3Clicked, session.OnLootSlot4Clicked, session.OnLootSlot5Clicked
            };
            hud.lootRows = new LootRowView[6];
            for (int i = 0; i < 6; i++)
            {
                var rowBg = MakeImage(panelRect, "Loot Row " + i, TopLeft, TopLeft,
                    new Vector2(18f, -54f - i * 54f), new Vector2(324f, 48f), rowCardSprite, new Color(0.55f, 0.48f, 0.40f, 0.92f), true);
                rowBg.raycastTarget = true;
                var btn = rowBg.gameObject.AddComponent<Button>();
                btn.targetGraphic = rowBg;
                UnityEventTools.AddPersistentListener(btn.onClick, rowCallbacks[i]);

                var slotSocket = MakeImage(rowBg.rectTransform, "Icon Socket", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(6f, 0f), new Vector2(40f, 40f), slotBackdrop, Color.white, true);
                var icon = MakeImage(slotSocket.rectTransform, "Icon", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(34f, 34f), null, Color.white, false);
                icon.preserveAspect = true;
                var border = MakeImage(slotSocket.rectTransform, "Border", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(40f, 40f), slotBorder, ItemBorderPalette.Gold, true);

                var nameLbl = MakeLabel(rowBg.rectTransform, "Name", "Предмет", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(54f, 0f), new Vector2(204f, 32f), font, 16f, Color.white, TextAlignmentOptions.Left);
                var countLbl = MakeLabel(rowBg.rectTransform, "Count", "x1", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(-10f, 0f), new Vector2(56f, 32f), font, 16f, Gold, TextAlignmentOptions.Right);

                hud.lootRows[i] = new LootRowView
                {
                    root = rowBg.gameObject,
                    button = btn,
                    borderImage = border,
                    icon = icon,
                    nameLabel = nameLbl,
                    countLabel = countLbl
                };
            }

            hud.lootAllButton = PlaceShopButton(buttonPrefab, panelRect, "Loot All", "Забрать всё", Vector2.zero,
                new Vector2(18f, 16f), new Vector2(174f, 40f), font, session.OnLootAllClicked);
            hud.lootCloseButton = PlaceShopButton(buttonPrefab, panelRect, "Close Loot", "Закрыть", BottomRight,
                new Vector2(-18f, 16f), new Vector2(138f, 40f), font, session.OnLootCloseClicked);
            panel.SetActive(false);
        }

        static void AuthorInventoryWindow(RectTransform canvas, GameplaySessionController session, TMP_FontAsset font,
            Sprite slotBackdrop, Sprite slotBorder)
        {
            var stonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/UI/Prefabs/StonePanel.prefab");
            var buttonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/UI/Prefabs/WarcraftButton.prefab");
            var hud = session.hud;

            var panel = (GameObject)PrefabUtility.InstantiatePrefab(stonePrefab, canvas);
            panel.name = "Inventory Window";
            var panelRect = (RectTransform)panel.transform;
            PlaceRect(panelRect, Center, new Vector2(0f, 24f), new Vector2(660f, 520f));
            hud.inventoryPanel = panel;

            hud.inventoryTitleLabel = MakeLabel(panelRect, "Inventory Title", "Мешочек и экипировка", TopLeft, TopLeft,
                new Vector2(24f, -18f), new Vector2(520f, 32f), font, 23f, Gold, TextAlignmentOptions.Left);

            // Left column: 4 single-slot armor equipment (Шлем, Кираса, Поножи, Сапоги)
            MakeLabel(panelRect, "Equip Header", "ЭКИПИРОВКА", TopLeft, TopLeft,
                new Vector2(24f, -54f), new Vector2(130f, 20f), font, 12.5f, Gold, TextAlignmentOptions.Left);

            UnityAction[] eqCallbacks =
            {
                session.OnEquipSlot0Clicked, session.OnEquipSlot1Clicked,
                session.OnEquipSlot2Clicked, session.OnEquipSlot3Clicked
            };
            string[] eqNames = { "Шлем", "Кираса", "Поножи", "Сапоги" };
            hud.equipmentSlots = new InventorySlotView[4];
            hud.equipmentSlotLabels = new TMP_Text[4];
            for (int i = 0; i < 4; i++)
            {
                float y = -80f - i * 86f;
                var frame = MakeImage(panelRect, "Equip Slot " + i, TopLeft, TopLeft, new Vector2(26f, y), new Vector2(74f, 74f),
                    slotBackdrop, Color.white, true);
                frame.raycastTarget = true;
                var btn = frame.gameObject.AddComponent<Button>();
                btn.targetGraphic = frame;
                UnityEventTools.AddPersistentListener(btn.onClick, eqCallbacks[i]);

                var icon = MakeImage(frame.rectTransform, "Icon", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(62f, 62f), null, new Color(1, 1, 1, 0), false);
                icon.preserveAspect = true;

                var border = MakeImage(frame.rectTransform, "Border", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(74f, 74f), slotBorder, ItemBorderPalette.Empty, true);
                var countLbl = MakeLabel(frame.rectTransform, "Count", "", new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-6f, 4f), new Vector2(64f, 20f), font, 13f, Gold, TextAlignmentOptions.Right);

                hud.equipmentSlots[i] = new InventorySlotView
                {
                    button = btn,
                    frame = frame,
                    borderImage = border,
                    icon = icon,
                    countLabel = countLbl
                };

                hud.equipmentSlotLabels[i] = MakeLabel(panelRect, "Equip Label " + i, eqNames[i], TopLeft, TopLeft,
                    new Vector2(106f, y - 24f), new Vector2(72f, 24f), font, 14f, Muted, TextAlignmentOptions.Left);
            }

            // Right area: 5x4 bag grid of 20 slots
            MakeLabel(panelRect, "Bag Header", "МЕШОЧЕК", TopLeft, TopLeft,
                new Vector2(186f, -54f), new Vector2(220f, 20f), font, 12.5f, Gold, TextAlignmentOptions.Left);

            UnityAction[] invCallbacks =
            {
                session.OnInventorySlot0Clicked, session.OnInventorySlot1Clicked, session.OnInventorySlot2Clicked, session.OnInventorySlot3Clicked,
                session.OnInventorySlot4Clicked, session.OnInventorySlot5Clicked, session.OnInventorySlot6Clicked, session.OnInventorySlot7Clicked,
                session.OnInventorySlot8Clicked, session.OnInventorySlot9Clicked, session.OnInventorySlot10Clicked, session.OnInventorySlot11Clicked,
                session.OnInventorySlot12Clicked, session.OnInventorySlot13Clicked, session.OnInventorySlot14Clicked, session.OnInventorySlot15Clicked,
                session.OnInventorySlot16Clicked, session.OnInventorySlot17Clicked, session.OnInventorySlot18Clicked, session.OnInventorySlot19Clicked
            };

            hud.inventorySlots = new InventorySlotView[20];
            for (int i = 0; i < 20; i++)
            {
                int col = i % 5;
                int row = i / 5;
                float x = 186f + col * 90f;
                float y = -80f - row * 86f;

                var frame = MakeImage(panelRect, "Inv Slot " + i, TopLeft, TopLeft, new Vector2(x, y), new Vector2(78f, 78f),
                    slotBackdrop, Color.white, true);
                frame.raycastTarget = true;
                var btn = frame.gameObject.AddComponent<Button>();
                btn.targetGraphic = frame;
                UnityEventTools.AddPersistentListener(btn.onClick, invCallbacks[i]);

                var icon = MakeImage(frame.rectTransform, "Icon", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(66f, 66f), null, new Color(1, 1, 1, 0), false);
                icon.preserveAspect = true;

                var border = MakeImage(frame.rectTransform, "Border", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(78f, 78f), slotBorder, ItemBorderPalette.Empty, true);
                var countLbl = MakeLabel(frame.rectTransform, "Count", "", new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-6f, 4f), new Vector2(66f, 22f), font, 14f, Gold, TextAlignmentOptions.Right);

                hud.inventorySlots[i] = new InventorySlotView
                {
                    button = btn,
                    frame = frame,
                    borderImage = border,
                    icon = icon,
                    countLabel = countLbl
                };
            }

            hud.inventorySelectedInfoLabel = MakeLabel(panelRect, "Selected Info", "", Vector2.zero, Vector2.zero,
                new Vector2(26f, 66f), new Vector2(608f, 30f), font, 15.5f, ShopBody, TextAlignmentOptions.Left);

            // Currency bar (Gold / Silver / Copper)
            hud.invGoldIcon = MakeImage(panelRect, "Gold Coin Icon", Vector2.zero, Vector2.zero,
                new Vector2(26f, 20f), new Vector2(30f, 30f), AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "coin_gold.png"), Color.white, false);
            hud.invGoldIcon.preserveAspect = true;
            hud.invGoldLabel = MakeLabel(panelRect, "Gold Value", "0", Vector2.zero, Vector2.zero,
                new Vector2(62f, 20f), new Vector2(64f, 30f), font, 18f, ItemBorderPalette.Gold, TextAlignmentOptions.Left);

            hud.invSilverIcon = MakeImage(panelRect, "Silver Coin Icon", Vector2.zero, Vector2.zero,
                new Vector2(132f, 20f), new Vector2(30f, 30f), AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "coin_silver.png"), Color.white, false);
            hud.invSilverIcon.preserveAspect = true;
            hud.invSilverLabel = MakeLabel(panelRect, "Silver Value", "0", Vector2.zero, Vector2.zero,
                new Vector2(168f, 20f), new Vector2(56f, 30f), font, 18f, ItemBorderPalette.Silver, TextAlignmentOptions.Left);

            hud.invCopperIcon = MakeImage(panelRect, "Copper Coin Icon", Vector2.zero, Vector2.zero,
                new Vector2(232f, 20f), new Vector2(30f, 30f), AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "coin_copper.png"), Color.white, false);
            hud.invCopperIcon.preserveAspect = true;
            hud.invCopperLabel = MakeLabel(panelRect, "Copper Value", "0", Vector2.zero, Vector2.zero,
                new Vector2(268f, 20f), new Vector2(56f, 30f), font, 18f, ItemBorderPalette.Copper, TextAlignmentOptions.Left);

            hud.inventoryCloseButton = PlaceShopButton(buttonPrefab, panelRect, "Close Inventory", "Закрыть [B]", BottomRight,
                new Vector2(-24f, 16f), new Vector2(154f, 40f), font, session.OnInventoryCloseClicked);
            panel.SetActive(false);
        }

        static void AuthorBossBarAndDamagePopups(RectTransform canvas, GameplayHudView hud, TMP_FontAsset font, Sprite panelSprite, Sprite whiteFill)
        {
            // Top-center Boss Health Bar
            var bossPanel = MakePanel(canvas, "Boss Bar Panel", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -72f), new Vector2(540f, 64f), panelSprite);
            hud.bossBarPanel = bossPanel.gameObject;
            hud.bossNameLabel = MakeLabel(bossPanel, "Boss Name", "Король-Лич · Этап 1", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -8f), new Vector2(500f, 24f), font, 18f, new Color(0.56f, 0.90f, 1f, 1f), TextAlignmentOptions.Center);

            var bg = MakeImage(bossPanel, "Boss HP BG", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(500f, 22f),
                null, new Color(0.05f, 0.05f, 0.07f, 0.95f), false);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var frt = fillGo.GetComponent<RectTransform>();
            frt.SetParent(bg.rectTransform, false);
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = new Vector2(2f, 2f);
            frt.offsetMax = new Vector2(-2f, -2f);
            hud.bossHpFill = fillGo.GetComponent<Image>();
            hud.bossHpFill.sprite = whiteFill;
            hud.bossHpFill.color = new Color(0.22f, 0.68f, 0.95f, 1f);
            hud.bossHpFill.type = Image.Type.Filled;
            hud.bossHpFill.fillMethod = Image.FillMethod.Horizontal;
            hud.bossHpFill.fillOrigin = 0;
            hud.bossHpFill.fillAmount = 1f;
            hud.bossHpFill.raycastTarget = false;
            hud.bossHpValueLabel = MakeLabel(bg.rectTransform, "Boss HP Text", "1250 / 1250", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(220f, 22f), font, 14.5f, Color.white, TextAlignmentOptions.Center);
            bossPanel.gameObject.SetActive(false);

            // 24-element pre-authored Damage Popup Pool (behind HUD panels)
            var poolGo = new GameObject("Damage Popups", typeof(RectTransform));
            var poolRect = poolGo.GetComponent<RectTransform>();
            poolRect.SetParent(canvas, false);
            poolRect.SetAsFirstSibling();
            poolRect.anchorMin = Vector2.zero;
            poolRect.anchorMax = Vector2.one;
            poolRect.offsetMin = poolRect.offsetMax = Vector2.zero;

            var critSprite = AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "crit_lightning.png");
            hud.damagePopups = new DamagePopupView[24];
            for (int i = 0; i < 24; i++)
            {
                var itemGo = new GameObject("Popup_" + i, typeof(RectTransform));
                var itemRt = itemGo.GetComponent<RectTransform>();
                itemRt.SetParent(poolRect, false);
                itemRt.sizeDelta = new Vector2(180f, 44f);

                var valLbl = MakeLabel(itemRt, "Value", "100", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(-10f, 0f), new Vector2(120f, 42f), font, 28f, new Color(1f, 0.88f, 0.28f, 1f), TextAlignmentOptions.Right);
                var boltImg = MakeImage(itemRt, "CritLightning", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(68f, 2f), new Vector2(30f, 30f), critSprite, Color.white, false);
                boltImg.preserveAspect = true;
                boltImg.enabled = false;

                hud.damagePopups[i] = new DamagePopupView
                {
                    root = itemRt,
                    valueLabel = valLbl,
                    critLightningIcon = boltImg
                };
                itemGo.SetActive(false);
            }
        }

        static void EnsureLichBossPrefab()
        {
            const string artFolder = "Assets/Game/Art/Bosses/Lich";
            const string lichResFolder = "Assets/Game/Resources/Bosses/Lich";
            const string fbxPath = artFolder + "/LichBoss.fbx";
            const string spireFbxPath = artFolder + "/IceSpire.fbx";
            const string prefabPath = lichResFolder + "/LichBoss.prefab";
            const string spirePrefabPath = lichResFolder + "/IceSpire.prefab";
            const string controllerPath = lichResFolder + "/Lich.controller";
            const string matsFolder = lichResFolder + "/Materials";
            const string texFolder = lichResFolder + "/Textures";
            if (!File.Exists(fbxPath)) return;

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var fbxImporter = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (fbxImporter)
            {
                bool reimport = false;
                if (fbxImporter.animationType != ModelImporterAnimationType.Generic)
                {
                    fbxImporter.animationType = ModelImporterAnimationType.Generic;
                    reimport = true;
                }
                if (!fbxImporter.bakeAxisConversion)
                {
                    fbxImporter.bakeAxisConversion = true;
                    reimport = true;
                }
                if (reimport) fbxImporter.SaveAndReimport();
            }

            var fbxModel = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (!fbxModel) return;

            Directory.CreateDirectory(matsFolder);
            var urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Material BuildPartMat(string partName, string texPrefix)
            {
                string matPath = $"{matsFolder}/{partName}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (!mat)
                {
                    mat = new Material(urpLit) { name = partName };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                var colTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_color.png");
                var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_normal.png");
                if (colTex)
                {
                    mat.SetTexture("_BaseMap", colTex);
                    mat.SetTexture("_MainTex", colTex);
                }
                if (normTex)
                {
                    string normPath = AssetDatabase.GetAssetPath(normTex);
                    var imp = AssetImporter.GetAtPath(normPath) as TextureImporter;
                    if (imp && imp.textureType != TextureImporterType.NormalMap)
                    {
                        imp.textureType = TextureImporterType.NormalMap;
                        imp.SaveAndReimport();
                    }
                    mat.SetTexture("_BumpMap", normTex);
                    mat.EnableKeyword("_NORMALMAP");
                }
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Smoothness", 0.25f);
                mat.SetColor("_EmissionColor", new Color(0.03f, 0.10f, 0.18f, 1f));
                mat.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(mat);
                return mat;
            }

            var baseMat = BuildPartMat("lich_base", "lich_base");
            var dressMat = BuildPartMat("lich_dress", "lich_dress");
            var hornMat = BuildPartMat("lich_horns", "lich_horn");
            var bracerMat = BuildPartMat("lich_bracer", "lich_bracer");
            var neckMat = BuildPartMat("lich_neck_rock", "lich_neck_rock");
            var spireMat = BuildPartMat("ice_spire", "ice_spire");

            // Build Lich AnimatorController from all AnimationClips in LichBoss.fbx
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .OrderBy(c => c.name)
                .ToList();

            AnimatorController controller = null;
            if (clips.Count > 0)
            {
                if (File.Exists(controllerPath)) AssetDatabase.DeleteAsset(controllerPath);
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
                var sm = controller.layers[0].stateMachine;
                AnimatorState defaultIdle = null;
                var seenStates = new HashSet<string>();
                for (int i = 0; i < clips.Count; i++)
                {
                    var clip = clips[i];
                    string shortName = clip.name.Contains("|")
                        ? clip.name.Substring(clip.name.LastIndexOf('|') + 1)
                        : clip.name;
                    shortName = shortName.Replace("/", "_").Replace(".", "_");
                    if (!seenStates.Add(shortName)) continue;

                    string lower = shortName.ToLowerInvariant();
                    if (lower.Contains("idle") || lower.Contains("run"))
                    {
                        var settings = AnimationUtility.GetAnimationClipSettings(clip);
                        settings.loopTime = true;
                        AnimationUtility.SetAnimationClipSettings(clip, settings);
                    }
                    var st = sm.AddState(shortName, new Vector3(300f + (i % 4) * 220f, (i / 4) * 60f, 0f));
                    st.motion = clip;
                    if (defaultIdle == null && lower.Contains("idle"))
                        defaultIdle = st;
                }
                if (defaultIdle != null) sm.defaultState = defaultIdle;
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
            }

            var fbxAvatar = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxModel);
            try
            {
                foreach (var mr in instance.GetComponentsInChildren<Renderer>(true))
                {
                    string n = mr.gameObject.name.ToLowerInvariant();
                    if (n.Contains("dress")) mr.sharedMaterial = dressMat;
                    else if (n.Contains("horn")) mr.sharedMaterial = hornMat;
                    else if (n.Contains("bracer")) mr.sharedMaterial = bracerMat;
                    else if (n.Contains("neck")) mr.sharedMaterial = neckMat;
                    else mr.sharedMaterial = baseMat;
                }
                var anim = instance.GetComponentInChildren<Animator>(true);
                if (!anim) anim = instance.AddComponent<Animator>();
                if (controller) anim.runtimeAnimatorController = controller;
                if (fbxAvatar) anim.avatar = fbxAvatar;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }

            if (File.Exists(spireFbxPath))
            {
                var spireModel = AssetDatabase.LoadAssetAtPath<GameObject>(spireFbxPath);
                if (spireModel)
                {
                    var spInst = (GameObject)PrefabUtility.InstantiatePrefab(spireModel);
                    try
                    {
                        foreach (var mr in spInst.GetComponentsInChildren<Renderer>(true))
                            mr.sharedMaterial = spireMat;
                        PrefabUtility.SaveAsPrefabAsset(spInst, spirePrefabPath);
                    }
                    finally
                    {
                        Object.DestroyImmediate(spInst);
                    }
                }
            }

            AssetDatabase.SaveAssets();
        }

        [MenuItem("Zachet/Add shop to gameplay scene")]
        public static void AddShopToGameplayScene()
        {
            var scene = SceneManager.GetSceneByPath(GameplayScenePath);
            bool alreadyOpen = scene.isLoaded;
            if (!alreadyOpen)
                scene = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Additive);

            try
            {
                var roots = scene.GetRootGameObjects();
                var session = roots.Select(go => go.GetComponent<GameplaySessionController>()).First(component => component);
                if (session.hud.shopPanel) return;

                var canvas = roots.Select(go => go.GetComponent<Canvas>()).First(component => component);
                AuthorShop((RectTransform)canvas.transform, session,
                    AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath + "Interface.asset"),
                    AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ControlNormal.png"));
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        static readonly Vector2 TopRight = new Vector2(1f, 1f);
        static readonly Vector2 BottomRight = new Vector2(1f, 0f);
        static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        static readonly Color ShopBody = new Color(0.90f, 0.86f, 0.76f);
        static readonly Color ShopMuted = new Color(0.76f, 0.71f, 0.63f);

        static void AuthorShop(RectTransform canvas, GameplaySessionController session, TMP_FontAsset font, Sprite cardSprite)
        {
            var stall = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Shop/Merchant Stall.prefab");
            var stonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/UI/Prefabs/StonePanel.prefab");
            var buttonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/UI/Prefabs/WarcraftButton.prefab");
            if (!stall || !stonePrefab || !buttonPrefab || !font || !cardSprite)
                throw new System.InvalidOperationException("The gameplay shop requires its stall prefab and existing gameplay UI assets.");

            var stage = new SerializedObject(session.stageLandscape);
            stage.FindProperty("merchantStallPrefab").objectReferenceValue = stall;
            stage.ApplyModifiedPropertiesWithoutUndo();

            var hud = session.hud;
            var shopButtonAnchor = hud.saveButton ? new Vector2(-660f, -16f) : new Vector2(-424f, -14f);
            hud.shopButton = PlaceShopButton(buttonPrefab, canvas, "Shop Button", "Лавка [G]", TopRight,
                shopButtonAnchor, new Vector2(136f, 44f), font, session.OnShopToggleClicked);
            hud.shopButton.interactable = false;
            if (!hud.goldAndJunkLabel)
                hud.goldAndJunkLabel = MakeLabel(canvas, "Gold and Trophies", "Золото: 120   Трофеи: 0", TopLeft, TopLeft,
                    new Vector2(24f, -50f), new Vector2(560f, 26f), font, 17f, Gold, TextAlignmentOptions.Left);

            hud.shopBackground = canvas.GetComponent<CanvasGroup>();
            if (!hud.shopBackground)
                hud.shopBackground = canvas.gameObject.AddComponent<CanvasGroup>();
            var overlay = new GameObject("Shop Screen", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            var overlayRect = (RectTransform)overlay.transform;
            overlayRect.SetParent(canvas, false);
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = overlayRect.offsetMax = Vector2.zero;
            overlay.GetComponent<CanvasGroup>().ignoreParentGroups = true;
            overlay.GetComponent<Image>().color = new Color(0.013f, 0.012f, 0.010f, 0.96f);
            hud.shopPanel = overlay;

            var panel = (GameObject)PrefabUtility.InstantiatePrefab(stonePrefab, overlayRect);
            panel.name = "Merchant Counter";
            var panelRect = (RectTransform)panel.transform;
            PlaceRect(panelRect, Center, Vector2.zero, new Vector2(1240f, 720f));
            panel.GetComponent<Image>().raycastTarget = false;

            MakeLabel(panelRect, "Title", "Лавка", TopLeft, TopLeft, new Vector2(36f, -24f),
                new Vector2(640f, 50f), font, 38f, Gold, TextAlignmentOptions.Left);
            hud.shopMerchantLabel = MakeLabel(panelRect, "Merchant", "Торговец · Этап 1", TopLeft, TopLeft, new Vector2(38f, -75f),
                new Vector2(690f, 28f), font, 19f, ShopMuted, TextAlignmentOptions.Left);
            hud.shopGoldLabel = MakeLabel(panelRect, "Balance", "120 золота", TopRight, TopRight, new Vector2(-36f, -34f),
                new Vector2(240f, 42f), font, 29f, Gold, TextAlignmentOptions.Right);

            MakeImage(panelRect, "Header Rule", TopLeft, TopLeft, new Vector2(36f, -113f), new Vector2(1168f, 2f),
                null, new Color(0.63f, 0.43f, 0.22f, 0.65f), false);
            ShopSection(panelRect, font, "РАСХОДНИКИ", 36f, 332f);
            ShopSection(panelRect, font, "ПАССИВНЫЕ ПРЕДМЕТЫ", 384f, 472f);
            ShopSection(panelRect, font, "УЛУЧШЕНИЯ ГЕРОЯ", 872f, 332f);

            var callbacks = new UnityAction[]
            {
                session.OnShopBuy0Clicked, session.OnShopBuy1Clicked, session.OnShopBuy2Clicked,
                session.OnShopBuy3Clicked, session.OnShopBuy4Clicked, session.OnShopBuy5Clicked
            };
            var previews = new[] { "healing_salve", "buckler", "evasion_talisman", "mantle_int", "vitality_upgrade", "weapon_upgrade" };
            hud.shopOffers = new ShopOfferSlotView[previews.Length];
            for (int i = 0; i < previews.Length; i++)
            {
                float x = i == 0 ? 36f : i < 4 ? 384f : 872f;
                float width = i is >= 1 and < 4 ? 472f : 332f;
                int row = i == 0 ? 0 : i < 4 ? i - 1 : i - 4;
                hud.shopOffers[i] = PlaceOffer(panelRect, buttonPrefab, cardSprite, font,
                    LootAndShopCatalog.CreateOfferDefinition(previews[i]), callbacks[i], x, -164f - row * 150f, width);
            }

            var trophies = MakePanel(panelRect, "Trophy Trade", TopLeft, TopLeft, new Vector2(36f, -314f),
                new Vector2(332f, 286f), cardSprite);
            StyleShopCard(trophies);
            MakeLabel(trophies, "Trophy Title", "Скупка трофеев", TopLeft, TopLeft, new Vector2(18f, -16f),
                new Vector2(296f, 32f), font, 22f, Gold, TextAlignmentOptions.Left);
            hud.shopJunkPolicyLabel = ShopText(trophies, "Trade Policy", "Торговец скупает любые трофеи.", font,
                new Vector2(18f, -58f), new Vector2(292f, 75f), 17f);
            hud.shopJunkBagLabel = ShopText(trophies, "Trophy Stock", "В сумке: 0", font,
                new Vector2(18f, -141f), new Vector2(292f, 66f), 18f);
            hud.sellJunkButton = PlaceShopButton(buttonPrefab, trophies, "Sell Trophies", "Продать трофеи", Vector2.zero,
                new Vector2(18f, 22f), new Vector2(296f, 44f), font, session.OnSellJunkClicked);
            hud.sellJunkButtonLabel = hud.sellJunkButton.GetComponentInChildren<TMP_Text>();

            MakeImage(panelRect, "Footer Rule", Vector2.zero, Vector2.zero, new Vector2(36f, 88f), new Vector2(1168f, 2f),
                null, new Color(0.63f, 0.43f, 0.22f, 0.65f), false);
            hud.shopFeedbackLabel = MakeLabel(panelRect, "Trade Feedback", "", Vector2.zero, Vector2.zero,
                new Vector2(36f, 30f), new Vector2(700f, 44f), font, 19f, Gold, TextAlignmentOptions.Left);
            hud.shopNextStageButton = PlaceShopButton(buttonPrefab, panelRect, "Next Stage", "Следующий этап", BottomRight,
                new Vector2(-222f, 30f), new Vector2(208f, 44f), font, session.OnShopNextStageClicked);
            hud.shopCloseButton = PlaceShopButton(buttonPrefab, panelRect, "Close Shop", "Закрыть [Esc]", BottomRight,
                new Vector2(-36f, 30f), new Vector2(172f, 44f), font, session.OnShopCloseClicked);
            overlay.SetActive(false);

            EditorUtility.SetDirty(hud);
        }

        static void ShopSection(RectTransform parent, TMP_FontAsset font, string title, float x, float width)
        {
            var label = MakeLabel(parent, title, title, TopLeft, TopLeft, new Vector2(x, -124f),
                new Vector2(width, 32f), font, 17f, Gold, TextAlignmentOptions.Left);
            label.characterSpacing = 3f;
        }

        static TMP_Text ShopText(RectTransform parent, string name, string text, TMP_FontAsset font, Vector2 pos, Vector2 size, float fontSize)
        {
            var label = MakeLabel(parent, name, text, TopLeft, TopLeft, pos, size, font, fontSize, ShopBody, TextAlignmentOptions.TopLeft);
            label.textWrappingMode = TextWrappingModes.Normal;
            return label;
        }

        static ShopOfferSlotView PlaceOffer(RectTransform parent, GameObject buttonPrefab, Sprite cardSprite, TMP_FontAsset font,
            ShopOffer preview, UnityAction callback, float x, float y, float width)
        {
            var card = MakePanel(parent, preview.title, TopLeft, TopLeft, new Vector2(x, y), new Vector2(width, 136f), cardSprite);
            StyleShopCard(card);

            var view = new ShopOfferSlotView { root = card.gameObject };
            view.icon = MakeImage(card, "Item Icon", TopLeft, TopLeft, new Vector2(16f, -16f), new Vector2(48f, 48f),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Resources/" + preview.iconResource + ".png"), Color.white, false);
            view.icon.preserveAspect = true;
            view.titleLabel = MakeLabel(card, "Name", preview.title, TopLeft, TopLeft, new Vector2(76f, -10f),
                new Vector2(width - 91f, 30f), font, 20f, Gold, TextAlignmentOptions.Left);
            view.descriptionLabel = ShopText(card, "Effect", preview.description, font,
                new Vector2(76f, -43f), new Vector2(width - 90f, 50f), 16f);
            view.priceLabel = MakeLabel(card, "Price", $"{preview.price} золота", Vector2.zero, Vector2.zero,
                new Vector2(16f, 13f), new Vector2(140f, 36f), font, 18f, Gold, TextAlignmentOptions.Left);
            view.buyButton = PlaceShopButton(buttonPrefab, card, "Buy", "Купить", BottomRight,
                new Vector2(-13f, 11f), new Vector2(154f, 39f), font, callback);
            view.buyLabel = view.buyButton.GetComponentInChildren<TMP_Text>();
            return view;
        }

        static void StyleShopCard(RectTransform card)
        {
            var image = card.GetComponent<Image>();
            image.color = new Color(0.65f, 0.57f, 0.47f);
            image.raycastTarget = false;
        }

        static Button PlaceShopButton(GameObject prefab, RectTransform parent, string name, string title, Vector2 anchor,
            Vector2 pos, Vector2 size, TMP_FontAsset font, UnityAction callback)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            PlaceRect((RectTransform)instance.transform, anchor, pos, size);
            var button = instance.GetComponent<Button>();
            var label = instance.GetComponentInChildren<TMP_Text>();
            label.text = title;
            label.font = font;
            label.fontSharedMaterial = font.material;
            label.enableAutoSizing = false;
            label.fontSize = 17f;
            label.color = Gold;
            var captionRect = label.rectTransform;
            captionRect.anchorMin = Vector2.zero;
            captionRect.anchorMax = Vector2.one;
            captionRect.offsetMin = new Vector2(5f, 2f);
            captionRect.offsetMax = new Vector2(-5f, -2f);
            UnityEventTools.AddPersistentListener(button.onClick, callback);
            return button;
        }

        static void PlaceRect(RectTransform rect, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }
    }
}
