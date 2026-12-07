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
            var catalog = AssetDatabase.LoadAssetAtPath<MenuCatalog>(MenuProjectSetup.CatalogPath);
            var bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath + "Interface.asset");
            var panelSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "StonePanel.png");
            var btnNormal = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonNormal.png");
            var btnHover = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonHover.png");
            var btnPressed = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ButtonPressed.png");
            var ctrlNormal = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "ControlNormal.png");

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

            hud.shopButton = MakeMenuButton(root, "Shop button", "Лавка [G]", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-660f, -16f), new Vector2(136f, 44f), bodyFont, btnNormal, btnHover, btnPressed, session.OnShopToggleClicked);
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
            hud.statusHintLabel = MakeLabel(root, "Status hint", "WASD / ПКМ — движение · [F] — атака · [Q] Хук · [E] Зловоние · [1-6] предметы · [G] Лавка", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 158f), new Vector2(1320f, 26f), bodyFont, 16f, Muted, TextAlignmentOptions.Center);

            // Selected Hero Panel (bottom side closer to center)
            var unitPanel = MakePanel(root, "Selected Hero Panel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-468f, 14f), new Vector2(440f, 136f), panelSprite);
            hud.selectedUnitPanel = unitPanel.gameObject;

            var portraitSocket = MakeImage(unitPanel, "Portrait Frame", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), new Vector2(106f, 106f), ctrlNormal, new Color(0.85f, 0.8f, 0.7f, 1f), true);
            hud.unitPortraitImage = MakeImage(portraitSocket.rectTransform, "Portrait", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(92f, 92f), AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "pudge_portrait.png"), Color.white, false);

            hud.unitNameLabel = MakeLabel(unitPanel, "Unit Name", "Мясник (Сила)", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(132f, -12f), new Vector2(294f, 28f), bodyFont, 21f, Gold, TextAlignmentOptions.Left);
            hud.unitAttributesLabel = MakeLabel(unitPanel, "Unit Attributes", "СИЛ 49  ЛОВ 20  ИНТ 20", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(132f, -40f), new Vector2(296f, 22f), bodyFont, 13.5f, Muted, TextAlignmentOptions.Left);

            BuildVitalBar(unitPanel, "HP Bar", -70f, new Color(0.18f, 0.68f, 0.24f, 1f), "1228 / 1228", "+5.9/с",
                bodyFont, out hud.hpBarFill, out hud.hpValueLabel, out hud.hpRegenLabel);
            BuildVitalBar(unitPanel, "Mana Bar", -101f, new Color(0.18f, 0.44f, 0.88f, 1f), "640 / 640", "+2.5/с",
                bodyFont, out hud.manaBarFill, out hud.manaValueLabel, out hud.manaRegenLabel);

            // Bottom Action Bar: Attack -> Actives -> Passives -> Items
            var actionPanel = MakePanel(root, "Action Bar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(224f, 14f), new Vector2(920f, 136f), panelSprite);

            MakeLabel(actionPanel, "Hdr Attack", "АТАКА", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -10f), new Vector2(72f, 18f), bodyFont, 12f, Muted, TextAlignmentOptions.Center);
            MakeLabel(actionPanel, "Hdr Actives", "АКТИВНЫЕ", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(106f, -10f), new Vector2(152f, 18f), bodyFont, 12f, Gold, TextAlignmentOptions.Center);
            MakeLabel(actionPanel, "Hdr Passives", "ПАССИВНЫЕ", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(270f, -10f), new Vector2(152f, 18f), bodyFont, 12f, Muted, TextAlignmentOptions.Center);
            MakeLabel(actionPanel, "Hdr Items", "ПРЕДМЕТЫ", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(444f, -10f), new Vector2(456f, 18f), bodyFont, 12f, Gold, TextAlignmentOptions.Center);

            hud.attackCommandSlot = BuildActionSlot(actionPanel, "Attack Command", 18f, -34f, 72f, "F",
                AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + "attack_cmd.png"), ctrlNormal, bodyFont, session.OnAttackCommandClicked);

            hud.abilitySlots = new ActionSlotView[4];
            UnityAction[] abCallbacks = { session.OnAbility0Clicked, session.OnAbility1Clicked, session.OnAbility2Clicked, session.OnAbility3Clicked };
            string[] abIcons = { "hook.png", "rot_ability.png", "flesh_heap.png", "butcher_hide.png" };
            string[] abKeys = { "Q", "E", "ПАС", "ПАС" };
            float[] abX = { 106f, 186f, 270f, 350f };
            for (int i = 0; i < 4; i++)
            {
                hud.abilitySlots[i] = BuildActionSlot(actionPanel, "Ability " + i, abX[i], -34f, 72f, abKeys[i],
                    AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + abIcons[i]), ctrlNormal, bodyFont, abCallbacks[i]);
            }

            hud.itemSlots = new ActionSlotView[6];
            UnityAction[] itCallbacks = { session.OnItem0Clicked, session.OnItem1Clicked, session.OnItem2Clicked, session.OnItem3Clicked, session.OnItem4Clicked, session.OnItem5Clicked };
            string[] itKeys = { "1", "2", "3", "4", "5", "6" };
            string[] itIcons = { "ogre_axe.png", "overwhelming_blink.png", "arcane_boots.png", "sange.png", "", "" };
            for (int i = 0; i < 6; i++)
            {
                Sprite sp = string.IsNullOrEmpty(itIcons[i]) ? null : AssetDatabase.LoadAssetAtPath<Sprite>(IconsPath + itIcons[i]);
                hud.itemSlots[i] = BuildActionSlot(actionPanel, "Item " + i, 444f + i * 76f, -34f, 70f, itKeys[i],
                    sp, ctrlNormal, bodyFont, itCallbacks[i]);
            }

            BuildShopPanel(root, hud, session, bodyFont, panelSprite, ctrlNormal, btnNormal, btnHover, btnPressed);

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
            TMP_FontAsset font, out Image fillImg, out TMP_Text valLbl, out TMP_Text regLbl)
        {
            var bg = MakeImage(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(132f, y), new Vector2(292f, 24f),
                null, new Color(0.04f, 0.04f, 0.05f, 0.94f), false);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var frt = fillGo.GetComponent<RectTransform>();
            frt.SetParent(bg.rectTransform, false);
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = new Vector2(2f, 2f);
            frt.offsetMax = new Vector2(-2f, -2f);
            fillImg = fillGo.GetComponent<Image>();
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
            Sprite iconSprite, Sprite frameSprite, TMP_FontAsset font, UnityAction onClick)
        {
            var slot = new ActionSlotView();
            var frame = MakeImage(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(size, size),
                frameSprite, Color.white, true);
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
                Vector2.zero, new Vector2(size - 12f, size - 12f), iconSprite, iconSprite ? Color.white : new Color(1, 1, 1, 0), false);

            var cd = MakeImage(frame.rectTransform, "Cooldown", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size - 10f, size - 10f), null, new Color(0f, 0f, 0f, 0.74f), false);
            cd.type = Image.Type.Filled;
            cd.fillMethod = Image.FillMethod.Vertical;
            cd.fillOrigin = 1;
            cd.fillAmount = 0f;
            slot.cooldownOverlay = cd;

            slot.hotkeyLabel = MakeLabel(frame.rectTransform, "Hotkey", keyText, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(6f, -4f), new Vector2(size - 10f, 20f), font, 13f, Gold, TextAlignmentOptions.Left);
            slot.cooldownLabel = MakeLabel(frame.rectTransform, "CooldownText", "", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size, 26f), font, 17f, Color.white, TextAlignmentOptions.Center);
            slot.manaOrStackLabel = MakeLabel(frame.rectTransform, "CostOrStack", "", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-6f, 4f), new Vector2(size - 10f, 20f), font, 13.5f, new Color(0.52f, 0.78f, 1f, 1f), TextAlignmentOptions.Right);

            return slot;
        }

        static void BuildShopPanel(RectTransform root, GameplayHudView hud, GameplaySessionController session, TMP_FontAsset font,
            Sprite panelSprite, Sprite ctrlNormal, Sprite btnNormal, Sprite btnHover, Sprite btnPressed)
        {
            var shopRt = MakePanel(root, "Shop Panel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 40f), new Vector2(960f, 560f), panelSprite);
            hud.shopPanel = shopRt.gameObject;

            hud.shopTitleLabel = MakeLabel(shopRt, "Shop Title", "Лавка между локациями", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -20f), new Vector2(680f, 34f), font, 23f, Gold, TextAlignmentOptions.Left);
            hud.shopGoldLabel = MakeLabel(shopRt, "Shop Gold", "Золото: 120", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-28f, -20f), new Vector2(220f, 34f), font, 21f, new Color(0.98f, 0.86f, 0.44f, 1f), TextAlignmentOptions.Right);

            hud.shopJunkPolicyLabel = MakeLabel(shopRt, "Shop Junk Policy", "Политика скупки трофеев", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -60f), new Vector2(900f, 26f), font, 16f, Muted, TextAlignmentOptions.Left);
            hud.shopJunkBagLabel = MakeLabel(shopRt, "Shop Junk Bag", "Трофеи в сумке: пусто", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -88f), new Vector2(900f, 26f), font, 15.5f, Color.white, TextAlignmentOptions.Left);

            UnityAction[] buyCallbacks = { session.OnShopBuy0Clicked, session.OnShopBuy1Clicked, session.OnShopBuy2Clicked, session.OnShopBuy3Clicked };
            hud.shopOffers = new ShopOfferSlotView[4];
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float cardX = 28f + col * 458f;
                float cardY = -126f - row * 166f;

                var cardRt = MakePanel(shopRt, "Offer " + i, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(cardX, cardY), new Vector2(442f, 150f), ctrlNormal);
                var offer = new ShopOfferSlotView { root = cardRt.gameObject };

                offer.icon = MakeImage(cardRt, "Icon", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(16f, -16f), new Vector2(68f, 68f), null, Color.white, false);
                offer.titleLabel = MakeLabel(cardRt, "Title", "Предмет", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(98f, -14f), new Vector2(326f, 28f), font, 18f, Gold, TextAlignmentOptions.Left);
                offer.descriptionLabel = MakeLabel(cardRt, "Description", "Описание", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(98f, -44f), new Vector2(326f, 48f), font, 14f, Muted, TextAlignmentOptions.TopLeft);
                offer.descriptionLabel.textWrappingMode = TextWrappingModes.Normal;
                offer.priceLabel = MakeLabel(cardRt, "Price", "100 золота", new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(16f, 18f), new Vector2(210f, 28f), font, 17f, new Color(0.98f, 0.86f, 0.44f, 1f), TextAlignmentOptions.Left);
                offer.buyButton = MakeMenuButton(cardRt, "Buy", "Купить", new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-14f, 14f), new Vector2(150f, 40f), font, btnNormal, btnHover, btnPressed, buyCallbacks[i]);

                hud.shopOffers[i] = offer;
            }

            hud.sellJunkButton = MakeMenuButton(shopRt, "Sell Junk", "Продать трофеи", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(28f, 22f), new Vector2(280f, 46f), font, btnNormal, btnHover, btnPressed, session.OnSellJunkClicked);
            hud.sellJunkButtonLabel = hud.sellJunkButton.GetComponentInChildren<TMP_Text>();

            hud.shopNextStageButton = MakeMenuButton(shopRt, "Next Stage", "Следующий этап", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-216f, 22f), new Vector2(220f, 46f), font, btnNormal, btnHover, btnPressed, session.OnShopNextStageClicked);
            hud.shopCloseButton = MakeMenuButton(shopRt, "Close Shop", "Закрыть [Esc]", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-28f, 22f), new Vector2(174f, 46f), font, btnNormal, btnHover, btnPressed, session.OnShopCloseClicked);

            hud.shopPanel.SetActive(false);
        }
    }
}
