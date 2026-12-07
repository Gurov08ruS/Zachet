using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Zachet.Menu;

namespace Zachet.Gameplay
{
    public sealed class GameplaySessionController : MonoBehaviour
    {
        public MenuCatalog catalog;
        public GameplayStageLandscape stageLandscape;
        public HeroCommandController commandController;
        public ThirdPersonCamera thirdPersonCamera;
        public Camera mainCamera;
        public GameplayHudView hud;

        public GameplayUnit PlayerHero { get; private set; }
        public GameplayUnit ActiveBoss { get; private set; }
        public int CurrentStage { get; private set; }
        public ShopMerchantState CurrentMerchant { get; private set; }
        public bool IsShopOpen { get; private set; }
        public bool IsLootWindowOpen { get; private set; }
        public bool IsInventoryOpen { get; private set; }
        public CorpseLootContainer ActiveLootCorpse { get; private set; }

        readonly List<GameObject> spawnedEnemies = new List<GameObject>();
        readonly List<BiomeDefinition> runtimeExtraBiomes = new List<BiomeDefinition>();
        int selectedInventoryIndex = -1;
        int selectedEquipIndex = -1;
        BiomeDefinition fallbackBiome;
        string lastBiomeName = "";
        Sprite fallbackEnemyPortrait;
        float portalCooldownUntil;
        float bossPromptCooldownUntil;

        struct ActiveDamagePopup
        {
            public bool active;
            public Vector3 worldOrigin;
            public float startTime;
            public float duration;
            public bool isCrit;
            public float driftX;
        }
        ActiveDamagePopup[] activePopups;
        int nextPopupIndex;
        string lastCombatLog = "";
        float lastCombatLogUntil;
        bool gateShopPromptedThisStage;
        float timeScaleBeforeShop;
        System.Random lootRng = new System.Random();

        static readonly Color NormalFrameTint = new Color(0.82f, 0.80f, 0.76f, 1f);
        static readonly Color PassiveFrameTint = new Color(0.62f, 0.56f, 0.44f, 1f);
        static readonly Color ActiveHighlightTint = new Color(0.45f, 1f, 0.52f, 1f);
        static readonly Color NoManaIconTint = new Color(0.24f, 0.34f, 0.78f, 1f);
        static readonly Color EmptySlotIconTint = new Color(1f, 1f, 1f, 0f);

        void OnEnable()
        {
            GameplayUnit.AnyDamageDealt += OnAnyDamageDealt;
            GameplayUnit.AnyAttackEvaded += OnAnyAttackEvaded;
            GameplayUnit.AnyUnitKilled += OnAnyUnitKilled;
            WorldLootDrop.AnyLootPickedUp += OnAnyLootPickedUp;
        }

        void OnDisable()
        {
            GameplayUnit.AnyDamageDealt -= OnAnyDamageDealt;
            GameplayUnit.AnyAttackEvaded -= OnAnyAttackEvaded;
            GameplayUnit.AnyUnitKilled -= OnAnyUnitKilled;
            WorldLootDrop.AnyLootPickedUp -= OnAnyLootPickedUp;
            if (commandController) commandController.CorpseLootReached -= OnCorpseLootReached;
            CloseShop();
            CloseLootWindow();
            CloseInventory();
        }

        void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 1f;

            if (!mainCamera) mainCamera = Camera.main ? Camera.main : FindFirstObjectByType<Camera>();
            if (!thirdPersonCamera && mainCamera) thirdPersonCamera = mainCamera.GetComponent<ThirdPersonCamera>();
            if (!stageLandscape) stageLandscape = GetComponent<GameplayStageLandscape>();
            if (!commandController) commandController = GetComponent<HeroCommandController>();
            if (!hud) hud = GetComponent<GameplayHudView>();

            fallbackEnemyPortrait = Resources.Load<Sprite>("PudgeWars/Icons/enemy_portrait");

            var landscapeShader = catalog && catalog.landscapeShader ? catalog.landscapeShader : Shader.Find("Zachet/Menu Landscape");
            var skyboxShader = catalog && catalog.skyboxShader ? catalog.skyboxShader : Shader.Find("Zachet/Menu Skybox");
            stageLandscape.viewCamera = mainCamera;
            stageLandscape.Initialize(landscapeShader, skyboxShader);

            if (GameplayKeybinds.ValidateNoMovementOverlap(out string keyErr))
                Debug.Log("Gameplay keybinds verified: no WASD overlaps.");
            else
                Debug.LogError("Gameplay keybind conflict: " + keyErr);

            SpawnPlayerHero();
            if (commandController)
            {
                commandController.CorpseLootReached -= OnCorpseLootReached;
                commandController.CorpseLootReached += OnCorpseLootReached;
            }

            if (hud && hud.shopPanel) hud.shopPanel.SetActive(false);
            if (hud && hud.lootPanel) hud.lootPanel.SetActive(false);
            if (hud && hud.inventoryPanel) hud.inventoryPanel.SetActive(false);
            if (hud && hud.bossBarPanel) hud.bossBarPanel.SetActive(false);
            if (hud && hud.damagePopups != null)
            {
                activePopups = new ActiveDamagePopup[hud.damagePopups.Length];
                for (int i = 0; i < hud.damagePopups.Length; i++)
                {
                    if (hud.damagePopups[i].root) hud.damagePopups[i].root.gameObject.SetActive(false);
                }
            }

            if (!GameplaySaveSystem.SuppressPersistence && GameplaySaveSystem.TryLoad(out var saved))
            {
                LoadSavedRun(saved);
            }
            else
            {
                AdvanceToNextTransition();
            }
        }

        static GameObject LoadPudgePrefab()
        {
            var candidates = Resources.LoadAll<GameObject>("PudgeWars/Characters/Pudge");
            GameObject fallback = null;
            if (candidates != null)
            {
                for (int i = 0; i < candidates.Length; i++)
                {
                    var c = candidates[i];
                    if (!c || c.name != "Pudge") continue;
                    var anim = c.GetComponentInChildren<Animator>(true);
                    if (anim && anim.runtimeAnimatorController)
                        return c;
                    if (!fallback) fallback = c;
                }
            }
            return fallback ? fallback : Resources.Load<GameObject>("PudgeWars/Characters/Pudge/Pudge");
        }

        void SpawnPlayerHero()
        {
            HeroDefinition heroDef = RunSelection.Hero;
            if (!heroDef && catalog && catalog.heroes != null && catalog.heroes.Length > 0)
                heroDef = catalog.heroes[0];

            var root = new GameObject("Hero — Мясник (Сила)");
            GameObject visualPrefab = (heroDef && heroDef.previewPrefab)
                ? heroDef.previewPrefab
                : LoadPudgePrefab();

            if (visualPrefab)
            {
                var model = Instantiate(visualPrefab, root.transform);
                model.name = "PudgeModel";
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.transform.localScale = Vector3.one;
            }
            else
            {
                var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(capsule.GetComponent<Collider>());
                capsule.transform.SetParent(root.transform, false);
                capsule.transform.localPosition = Vector3.up;
            }

            var heroAnim = root.AddComponent<HeroAnimation>();
            heroAnim.RefreshAnimator();
            var unit = root.AddComponent<GameplayUnit>();
            unit.team = UnitTeam.Player;
            unit.primaryAttribute = HeroPrimaryAttribute.Strength;
            unit.portrait = Resources.Load<Sprite>("PudgeWars/Icons/pudge_portrait");
            var motor = root.AddComponent<HeroMotor>();
            root.AddComponent<MeatHookAbility>();
            var loadout = root.AddComponent<HeroLoadout>();

            if (heroDef)
            {
                unit.ConfigureFromHero(heroDef);
                if (!unit.portrait) unit.portrait = Resources.Load<Sprite>("PudgeWars/Icons/pudge_portrait");
                loadout.RecomputeBonuses();
                unit.InitializeVitals();
            }

            PlayerHero = unit;
            commandController.viewCamera = mainCamera;
            commandController.thirdPersonCamera = thirdPersonCamera;
            commandController.BindPlayerHero(PlayerHero);

            if (thirdPersonCamera)
            {
                thirdPersonCamera.target = PlayerHero.transform;
            }
        }

        public void AdvanceToNextTransition()
        {
            CloseShop();
            int nextStage = CurrentStage + 1;
            int seed = Guid.NewGuid().GetHashCode() & int.MaxValue;
            GenerateStage(nextStage, seed, null, restorePlayerOnTransition: true);
            if (!GameplaySaveSystem.SuppressPersistence)
                SaveCurrentProgress(silent: true);
        }

        public void StartNewRun()
        {
            if (!GameplaySaveSystem.SuppressPersistence)
                GameplaySaveSystem.DeleteSave();
            CloseShop();
            CurrentStage = 0;
            if (PlayerHero)
            {
                if (PlayerHero.TryGetComponent<HeroLoadout>(out var loadout))
                {
                    loadout.SetGold(120);
                    loadout.junkBag.Clear();
                    loadout.SetFleshHeapKills(0);
                    loadout.InitializeDefaultStrengthKit();
                }
                PlayerHero.InitializeVitals();
            }
            AdvanceToNextTransition();
            SetCombatLog("Начат новый забег!", "#FFE074");
        }

        void LoadSavedRun(GameSaveData save)
        {
            if (save == null)
            {
                AdvanceToNextTransition();
                return;
            }

            HeroDefinition matchedHero = FindHeroById(save.heroId);
            if (matchedHero && PlayerHero)
            {
                RunSelection.Hero = matchedHero;
                PlayerHero.ConfigureFromHero(matchedHero);
            }

            if (PlayerHero && PlayerHero.TryGetComponent<HeroLoadout>(out var loadout))
                loadout.RestoreFromSave(save);

            int seed = save.stageSeed != 0 ? save.stageSeed : (Guid.NewGuid().GetHashCode() & int.MaxValue);
            GenerateStage(Mathf.Max(1, save.currentStage), seed, save.biomeName, restorePlayerOnTransition: false);
            if (save.purchasedShopOffers != null)
                foreach (var offer in CurrentMerchant.offers)
                    offer.purchased = !offer.repeatable && save.purchasedShopOffers.Contains(offer.itemId);

            if (PlayerHero)
            {
                Vector3 pos = new Vector3(save.posX, save.posY, save.posZ);
                if (stageLandscape)
                {
                    pos = stageLandscape.ClampToPlayableBounds(pos, PlayerHero.collisionRadius);
                    pos.y = stageLandscape.Height(pos.x, pos.z);
                }
                PlayerHero.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, save.rotY, 0f));
                PlayerHero.RestoreVitals(save.currentHealth, save.currentMana);
                if (thirdPersonCamera)
                {
                    thirdPersonCamera.yaw = save.rotY;
                    thirdPersonCamera.SnapToTarget();
                }
            }

            SetCombatLog($"Загружено сохранение: Этап {CurrentStage}", "#8CE89A");
        }

        HeroDefinition FindHeroById(string heroId)
        {
            if (string.IsNullOrEmpty(heroId) || !catalog || catalog.heroes == null) return null;
            for (int i = 0; i < catalog.heroes.Length; i++)
            {
                var h = catalog.heroes[i];
                if (h && h.id == heroId) return h;
            }
            return null;
        }

        void GenerateStage(int stageNumber, int seed, string forcedBiomeName, bool restorePlayerOnTransition)
        {
            CloseLootWindow();
            CloseInventory();
            for (int i = 0; i < spawnedEnemies.Count; i++)
                if (spawnedEnemies[i]) Destroy(spawnedEnemies[i]);
            spawnedEnemies.Clear();

            WorldLootDrop.ClearAll();
            CorpseLootContainer.ClearAll();

            CurrentStage = Mathf.Max(1, stageNumber);
            gateShopPromptedThisStage = false;
            lootRng = new System.Random(seed ^ (CurrentStage * 1013));
            var rng = new System.Random(seed);
            var biome = PickBiome(rng, forcedBiomeName);

            stageLandscape.GenerateTransition(biome, seed, CurrentStage);
            CurrentMerchant = LootAndShopCatalog.GenerateMerchant(CurrentStage, seed);

            if (PlayerHero)
            {
                if (!PlayerHero.IsAlive)
                {
                    PlayerHero.InitializeVitals();
                    PlayerHero.GetComponent<HeroAnimation>()?.PlayAction(HeroAnimation.Spawn, 1.3f, 0.05f);
                }
                else if (restorePlayerOnTransition)
                {
                    PlayerHero.Heal(PlayerHero.MaxHealth * 0.35f);
                    PlayerHero.RestoreMana(PlayerHero.MaxMana * 0.45f);
                    PlayerHero.GetComponent<HeroAnimation>()?.PlayAction(HeroAnimation.Spawn, 1.15f, 0.05f, canCancelByMove: true);
                }

                Vector3 spawn = stageLandscape.StartSpawnPosition;
                float forwardAngle = Mathf.Atan2(stageLandscape.PathX(12f) - stageLandscape.PathX(0f), 12f) * Mathf.Rad2Deg;
                PlayerHero.transform.SetPositionAndRotation(spawn, Quaternion.Euler(0f, forwardAngle, 0f));
                if (thirdPersonCamera)
                {
                    thirdPersonCamera.yaw = forwardAngle;
                    thirdPersonCamera.SnapToTarget();
                }
            }

            SpawnTransitionCreeps(rng);
            SpawnTransitionEnemies(rng);
            SpawnLichBoss();
            portalCooldownUntil = Time.time + 2.5f;

            if (hud && hud.stageTitleLabel)
            {
                hud.stageTitleLabel.text =
                    $"Переход · Этап {CurrentStage} · {biome.displayName} · {stageLandscape.LayoutArchetypeLabel} ({stageLandscape.TimeOfDayLabel})";
            }
        }

        void EnsureExtraBiomes()
        {
            if (runtimeExtraBiomes.Count > 0) return;

            var snowy = ScriptableObject.CreateInstance<BiomeDefinition>();
            snowy.displayName = "Снежный перевал";
            snowy.style = BiomeStyle.Pinewood;
            snowy.ground = new Color(0.56f, 0.64f, 0.72f);
            snowy.highland = new Color(0.36f, 0.44f, 0.54f);
            snowy.pathTint = new Color(0.74f, 0.78f, 0.84f);
            snowy.peakColor = new Color(0.92f, 0.96f, 1.0f);
            snowy.fog = new Color(0.42f, 0.52f, 0.64f);
            snowy.sun = new Color(0.95f, 0.92f, 1.0f);
            snowy.relief = 12.5f;
            snowy.noiseScale = 0.036f;
            snowy.decorationCount = 145;
            snowy.rockClusterCount = 36;
            snowy.grassDensity = 0.85f;
            snowy.debrisDensity = 0.4f;
            snowy.fogDensity = 0.010f;
            snowy.auroraIntensity = 0.75f;
            snowy.skyZenithDay = new Color(0.18f, 0.42f, 0.76f);
            snowy.skyHorizonDay = new Color(0.72f, 0.84f, 0.95f);
            snowy.skyZenithNight = new Color(0.03f, 0.06f, 0.16f);
            snowy.skyHorizonNight = new Color(0.10f, 0.18f, 0.30f);
            snowy.decorationScale = new Vector2(0.85f, 1.45f);
            runtimeExtraBiomes.Add(snowy);

            var mire = ScriptableObject.CreateInstance<BiomeDefinition>();
            mire.displayName = "Багровые топи";
            mire.style = BiomeStyle.CursedWastes;
            mire.ground = new Color(0.18f, 0.11f, 0.10f);
            mire.highland = new Color(0.26f, 0.16f, 0.15f);
            mire.pathTint = new Color(0.68f, 0.56f, 0.48f);
            mire.peakColor = new Color(0.46f, 0.32f, 0.30f);
            mire.fog = new Color(0.24f, 0.13f, 0.14f);
            mire.sun = new Color(1.0f, 0.62f, 0.38f);
            mire.relief = 9.5f;
            mire.noiseScale = 0.033f;
            mire.decorationCount = 135;
            mire.rockClusterCount = 28;
            mire.grassDensity = 1.15f;
            mire.debrisDensity = 1.1f;
            mire.fogDensity = 0.013f;
            mire.auroraIntensity = 0.45f;
            mire.skyZenithDay = new Color(0.22f, 0.16f, 0.24f);
            mire.skyHorizonDay = new Color(0.52f, 0.32f, 0.28f);
            mire.skyZenithNight = new Color(0.06f, 0.03f, 0.06f);
            mire.skyHorizonNight = new Color(0.18f, 0.08f, 0.10f);
            mire.decorationScale = new Vector2(0.90f, 1.50f);
            runtimeExtraBiomes.Add(mire);
        }

        BiomeDefinition PickBiome(System.Random rng, string forcedName)
        {
            EnsureExtraBiomes();
            var list = new List<BiomeDefinition>();
            if (catalog && catalog.biomes != null)
            {
                for (int i = 0; i < catalog.biomes.Length; i++)
                {
                    var b = catalog.biomes[i];
                    if (!b) continue;
                    if (!string.IsNullOrEmpty(forcedName) && b.displayName == forcedName)
                    {
                        lastBiomeName = b.displayName;
                        return b;
                    }
                    list.Add(b);
                }
            }
            for (int i = 0; i < runtimeExtraBiomes.Count; i++)
            {
                var b = runtimeExtraBiomes[i];
                if (!b) continue;
                if (!string.IsNullOrEmpty(forcedName) && b.displayName == forcedName)
                {
                    lastBiomeName = b.displayName;
                    return b;
                }
                list.Add(b);
            }

            if (list.Count > 1 && !string.IsNullOrEmpty(lastBiomeName))
            {
                var nonRepeat = list.FindAll(b => b.displayName != lastBiomeName);
                if (nonRepeat.Count > 0)
                {
                    var picked = nonRepeat[rng.Next(nonRepeat.Count)];
                    lastBiomeName = picked.displayName;
                    return picked;
                }
            }
            if (list.Count > 0)
            {
                var picked = list[rng.Next(list.Count)];
                lastBiomeName = picked.displayName;
                return picked;
            }

            if (!fallbackBiome)
            {
                fallbackBiome = ScriptableObject.CreateInstance<BiomeDefinition>();
                fallbackBiome.displayName = "Сумеречный тракт";
            }
            lastBiomeName = fallbackBiome.displayName;
            return fallbackBiome;
        }

        void SpawnTransitionCreeps(System.Random rng)
        {
            var creepModelPrefab = LoadPudgePrefab();
            float[] packZ = { 26f, 76f, 134f, 196f, 258f, 306f };
            string[] creepTitles = { "Лесной крип", "Болотный бегун", "Гончая искажения", "Мелкий мародёр" };

            for (int p = 0; p < packZ.Length; p++)
            {
                float baseZ = packZ[p];
                int count = 3 + rng.Next(2);
                for (int e = 0; e < count; e++)
                {
                    float offsetZ = baseZ + (e - count * 0.5f) * 2.3f + ((float)rng.NextDouble() - 0.5f) * 1.4f;
                    float offsetX = stageLandscape.PathX(offsetZ) + ((float)rng.NextDouble() - 0.5f) * 8.2f;
                    float y = stageLandscape.Height(offsetX, offsetZ);

                    string title = creepTitles[(p + e) % creepTitles.Length];
                    var go = new GameObject($"Крип — {title} #{p + 1}_{e + 1}");
                    go.transform.SetPositionAndRotation(
                        new Vector3(offsetX, y, offsetZ),
                        Quaternion.Euler(0f, 180f + ((float)rng.NextDouble() - 0.5f) * 80f, 0f));

                    if (creepModelPrefab)
                    {
                        var visual = Instantiate(creepModelPrefab, go.transform);
                        visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                        float scale = 0.52f + (float)rng.NextDouble() * 0.12f;
                        visual.transform.localScale = Vector3.one * scale;
                        TintEnemyRenderers(visual, new Color(0.56f, 0.72f, 0.46f));
                    }

                    var enemyAnim = go.AddComponent<HeroAnimation>();
                    enemyAnim.RefreshAnimator();
                    enemyAnim.SetRunVariant(2);
                    enemyAnim.PlayAction(HeroAnimation.Spawn, 0.8f, 0.05f, canCancelByMove: true);

                    var unit = go.AddComponent<GameplayUnit>();
                    unit.unitName = title;
                    unit.team = UnitTeam.Enemy;
                    unit.isCreep = true;
                    unit.portrait = fallbackEnemyPortrait;
                    unit.collisionRadius = 0.44f;
                    unit.baseStrength = 4f + CurrentStage * 1.5f;
                    unit.baseAgility = 6f;
                    unit.baseIntelligence = 4f;
                    unit.baseHealth = 58f + CurrentStage * 12f;
                    unit.baseMana = 0f;
                    unit.baseArmor = 0f;
                    unit.baseMagicResistancePercent = 0f;
                    unit.baseEvasionPercent = 0f;
                    unit.baseAttackDamage = 7f + CurrentStage * 1.5f;
                    unit.baseAttackSpeed = 105f;
                    unit.baseAttackTime = 1.35f;
                    unit.attackRange = 1.6f;
                    unit.goldRewardMin = 8;
                    unit.goldRewardMax = 16;
                    unit.junkDropChance = 0.48f;
                    unit.InitializeVitals();

                    var motor = go.AddComponent<HeroMotor>();
                    motor.baseMoveSpeed = 4.6f;

                    var ai = go.AddComponent<EnemyGruntAI>();
                    ai.guardPost = go.transform.position;
                    ai.aggroRadius = 11.5f;
                    ai.leashRadius = 22f;

                    spawnedEnemies.Add(go);
                }
            }
        }

        void SpawnTransitionEnemies(System.Random rng)
        {
            var enemyModelPrefab = LoadPudgePrefab();
            float[] packZ = { 46f, 102f, 165f, 228f, 290f, 322f };
            string[] titles = { "Осквернённый громила", "Страж тракта", "Пепельный палач", "Хранитель врат" };

            for (int p = 0; p < packZ.Length; p++)
            {
                float baseZ = packZ[p];
                int count = 1 + rng.Next(2);
                for (int e = 0; e < count; e++)
                {
                    float offsetZ = baseZ + (e - 0.5f) * 4.5f;
                    float offsetX = stageLandscape.PathX(offsetZ) + ((float)rng.NextDouble() - 0.5f) * 7.5f;
                    float y = stageLandscape.Height(offsetX, offsetZ);

                    bool isGateGuard = p == packZ.Length - 1;
                    string title = isGateGuard ? titles[3] : titles[p % 3];
                    var go = new GameObject($"{title} #{p + 1}_{e + 1}");
                    go.transform.SetPositionAndRotation(
                        new Vector3(offsetX, y, offsetZ),
                        Quaternion.Euler(0f, 180f + ((float)rng.NextDouble() - 0.5f) * 50f, 0f));

                    if (enemyModelPrefab)
                    {
                        var visual = Instantiate(enemyModelPrefab, go.transform);
                        visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                        float scale = isGateGuard ? 1.28f : 0.96f;
                        visual.transform.localScale = Vector3.one * scale;
                        TintEnemyRenderers(visual, isGateGuard ? new Color(0.85f, 0.36f, 0.32f) : new Color(0.72f, 0.55f, 0.52f));
                    }

                    var enemyAnim = go.AddComponent<HeroAnimation>();
                    enemyAnim.RefreshAnimator();
                    enemyAnim.PlayAction(HeroAnimation.Spawn, 1.2f, 0.05f);
                    var unit = go.AddComponent<GameplayUnit>();
                    unit.unitName = title;
                    unit.team = UnitTeam.Enemy;
                    unit.portrait = fallbackEnemyPortrait;
                    unit.collisionRadius = isGateGuard ? 0.85f : 0.65f;
                    unit.baseStrength = (isGateGuard ? 18f : 10f) + CurrentStage * 3f;
                    unit.baseAgility = isGateGuard ? 15f : 8f;
                    unit.baseIntelligence = isGateGuard ? 24f : 12f;
                    unit.baseHealth = isGateGuard ? 260f : 140f;
                    unit.baseMana = 80f;
                    unit.baseArmor = isGateGuard ? 5f : 2f;
                    unit.baseMagicResistancePercent = isGateGuard ? 20f : 10f;
                    unit.baseEvasionPercent = 0f;
                    unit.baseAttackDamage = (isGateGuard ? 24f : 14f) + CurrentStage * 3f;
                    unit.baseAttackSpeed = 85f;
                    unit.baseAttackTime = 1.85f;
                    unit.attackRange = 2.2f;
                    unit.goldRewardMin = isGateGuard ? 36 : 18;
                    unit.goldRewardMax = isGateGuard ? 55 : 32;
                    unit.junkDropChance = isGateGuard ? 0.85f : 0.65f;
                    unit.InitializeVitals();

                    var motor = go.AddComponent<HeroMotor>();
                    motor.baseMoveSpeed = isGateGuard ? 3.5f : 3.8f;

                    var ai = go.AddComponent<EnemyGruntAI>();
                    ai.guardPost = go.transform.position;

                    spawnedEnemies.Add(go);
                }
            }
        }

        void SpawnLichBoss()
        {
            ActiveBoss = null;
            Vector3 bossPos = stageLandscape.BossGatePosition - Vector3.forward * 6.5f;
            bossPos.y = stageLandscape.Height(bossPos.x, bossPos.z);

            var bossObj = new GameObject($"Босс — Король-Лич (Этап {CurrentStage})");
            bossObj.transform.SetPositionAndRotation(bossPos, Quaternion.Euler(0f, 180f, 0f));

            Transform visualTransform = null;
            var lichPrefab = Resources.Load<GameObject>("Bosses/Lich/LichBoss");
            if (lichPrefab)
            {
                var model = Instantiate(lichPrefab, bossObj.transform);
                model.name = "LichBossModel";
                model.transform.SetLocalPositionAndRotation(new Vector3(0f, 0.35f, 0f), Quaternion.identity);
                model.transform.localScale = Vector3.one * 2.6f;
                visualTransform = model.transform;
            }
            else
            {
                var fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(fallback.GetComponent<Collider>());
                fallback.transform.SetParent(bossObj.transform, false);
                fallback.transform.localScale = new Vector3(1.8f, 2.4f, 1.8f);
                fallback.transform.localPosition = new Vector3(0f, 2.4f, 0f);
                visualTransform = fallback.transform;
            }

            var unit = bossObj.AddComponent<GameplayUnit>();
            unit.unitName = "Король-Лич";
            unit.team = UnitTeam.Enemy;
            unit.isBoss = true;
            unit.portrait = fallbackEnemyPortrait;
            unit.collisionRadius = 1.35f;
            unit.baseStrength = 26f + CurrentStage * 4f;
            unit.baseAgility = 14f;
            unit.baseIntelligence = 36f;
            unit.baseHealth = 950f + CurrentStage * 300f;
            unit.baseMana = 400f;
            unit.baseArmor = 4f + CurrentStage;
            unit.baseMagicResistancePercent = 25f;
            unit.baseAttackDamage = 28f + CurrentStage * 4f;
            unit.baseAttackSpeed = 90f;
            unit.baseAttackTime = 1.75f;
            unit.attackRange = 13.5f;
            unit.goldRewardMin = 120;
            unit.goldRewardMax = 180;
            unit.junkDropChance = 1f;
            unit.InitializeVitals();

            var motor = bossObj.AddComponent<HeroMotor>();
            motor.baseMoveSpeed = 3.9f;

            var ai = bossObj.AddComponent<LichBossAI>();
            ai.stageLevel = CurrentStage;
            ai.visualModel = visualTransform;

            ActiveBoss = unit;
            spawnedEnemies.Add(bossObj);
        }

        static void TintEnemyRenderers(GameObject visual, Color tint)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", tint);
            block.SetColor("_Color", tint);
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                r.SetPropertyBlock(block);
        }

        void OnAnyDamageDealt(GameplayUnit victim, DamageInfo info, float finalDmg)
        {
            if (!victim) return;
            if (victim != PlayerHero && info.attacker != PlayerHero) return;

            string colorHex = info.type switch
            {
                DamageType.Physical => "#E87A54",
                DamageType.Magical => "#66B8FF",
                DamageType.Pure => "#FFE074",
                _ => "#FFFFFF"
            };
            string src = string.IsNullOrEmpty(info.sourceName) ? "Урон" : info.sourceName;
            SetCombatLog(
                $"{src} -> {victim.unitName}: -{finalDmg:0.#} ({CombatRules.FormatDamageType(info.type)})",
                colorHex);
            SpawnDamagePopup(victim, finalDmg, info.isCrit);
        }

        void SpawnDamagePopup(GameplayUnit victim, float finalDmg, bool isCrit)
        {
            if (!hud || hud.damagePopups == null || hud.damagePopups.Length == 0 || activePopups == null || !victim)
                return;
            int idx = nextPopupIndex % hud.damagePopups.Length;
            nextPopupIndex++;

            var view = hud.damagePopups[idx];
            if (!view.root || !view.valueLabel) return;

            float heightOffset = victim.isBoss ? 3.8f : 1.95f;
            activePopups[idx] = new ActiveDamagePopup
            {
                active = true,
                worldOrigin = victim.transform.position + Vector3.up * heightOffset,
                startTime = Time.unscaledTime,
                duration = isCrit ? 1.15f : 0.85f,
                isCrit = isCrit,
                driftX = UnityEngine.Random.Range(-22f, 22f)
            };

            view.valueLabel.text = Mathf.RoundToInt(finalDmg).ToString();
            view.valueLabel.color = isCrit ? new Color(1f, 0.16f, 0.16f, 1f) : new Color(1f, 0.88f, 0.28f, 1f);
            view.valueLabel.fontSize = isCrit ? 36f : 26f;
            if (view.critLightningIcon)
            {
                view.critLightningIcon.enabled = isCrit && view.critLightningIcon.sprite != null;
                view.critLightningIcon.color = Color.white;
            }
            view.root.gameObject.SetActive(true);
        }

        void UpdateDamagePopups()
        {
            if (!hud || hud.damagePopups == null || activePopups == null) return;
            Camera cam = mainCamera ? mainCamera : Camera.main;
            float now = Time.unscaledTime;

            for (int i = 0; i < activePopups.Length && i < hud.damagePopups.Length; i++)
            {
                if (!activePopups[i].active) continue;
                var view = hud.damagePopups[i];
                if (!view.root) { activePopups[i].active = false; continue; }

                float t = (now - activePopups[i].startTime) / Mathf.Max(0.1f, activePopups[i].duration);
                if (t >= 1f || !cam)
                {
                    activePopups[i].active = false;
                    view.root.gameObject.SetActive(false);
                    continue;
                }

                Vector3 world = activePopups[i].worldOrigin + Vector3.up * (t * (activePopups[i].isCrit ? 1.65f : 1.15f));
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z < 0.05f)
                {
                    view.root.gameObject.SetActive(false);
                    continue;
                }
                if (!view.root.gameObject.activeSelf) view.root.gameObject.SetActive(true);

                view.root.position = new Vector3(sp.x + activePopups[i].driftX * t, sp.y + t * 26f, 0f);
                float popScale = activePopups[i].isCrit ? (t < 0.16f ? Mathf.Lerp(1.45f, 1.0f, t / 0.16f) : 1.0f) : 1.0f;
                view.root.localScale = Vector3.one * popScale;

                float alpha = t < 0.65f ? 1f : Mathf.Clamp01((1f - t) / 0.35f);
                if (view.valueLabel)
                {
                    Color c = view.valueLabel.color;
                    c.a = alpha;
                    view.valueLabel.color = c;
                }
                if (view.critLightningIcon && view.critLightningIcon.enabled)
                {
                    Color c = view.critLightningIcon.color;
                    c.a = alpha;
                    view.critLightningIcon.color = c;
                }
            }
        }

        void OnAnyAttackEvaded(GameplayUnit victim, DamageInfo info)
        {
            if (!victim) return;
            if (victim != PlayerHero && info.attacker != PlayerHero) return;
            SetCombatLog($"ПРОМАХ! {victim.unitName} уклонился от атаки", "#9EE6FF");
        }

        void OnAnyUnitKilled(GameplayUnit victim, GameplayUnit killer)
        {
            if (!victim || victim.team == UnitTeam.Player) return;
            CorpseLootContainer.AttachToCorpse(victim, lootRng);
        }

        void OnCorpseLootReached(CorpseLootContainer corpse)
        {
            OpenLootWindow(corpse);
        }

        void OnAnyLootPickedUp(WorldLootDrop drop, GameplayUnit collector)
        {
            if (!drop || collector != PlayerHero) return;
            if (drop.isGold)
                SetCombatLog($"Подобрано золото: +{drop.goldAmount}", "#FFE074");
            else
                SetCombatLog($"Найден трофей: {drop.displayTitle}", "#D6A8FF");
        }

        void SetCombatLog(string text, string colorHex)
        {
            lastCombatLog = $"<color={colorHex}>{text}</color>";
            lastCombatLogUntil = Time.unscaledTime + 4.5f;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (IsShopOpen)
                    CloseShop();
                else if (IsLootWindowOpen)
                    CloseLootWindow();
                else if (IsInventoryOpen)
                    CloseInventory();
                else if (commandController && commandController.CursorMode != CommandCursorMode.Normal)
                    commandController.CancelCursorTargeting();
                else
                    ReturnToMainMenu();
                return;
            }

            if (kb != null)
            {
                if (kb[GameplayKeybinds.ShopKey].wasPressedThisFrame)
                {
                    bool wasOpen = IsShopOpen;
                    ToggleShop();
                    if (wasOpen || IsShopOpen) return;
                }
                if (!IsShopOpen && kb[GameplayKeybinds.InventoryKey].wasPressedThisFrame)
                {
                    ToggleInventory();
                }
                if (!IsShopOpen && kb[GameplayKeybinds.SaveKey].wasPressedThisFrame)
                    SaveCurrentProgress(silent: false);
                if (PlayerHero && !PlayerHero.IsAlive && kb.enterKey.wasPressedThisFrame)
                {
                    PlayerHero.InitializeVitals();
                    Vector3 spawn = stageLandscape ? stageLandscape.StartSpawnPosition : PlayerHero.transform.position;
                    PlayerHero.transform.position = spawn;
                    SetCombatLog("Герой возродился на начале этапа", "#8CE89A");
                }
            }

            if (IsShopOpen) return;

            if (IsLootWindowOpen)
            {
                bool corpseInvalid = !ActiveLootCorpse || ActiveLootCorpse.IsEmpty;
                bool tooFar = !corpseInvalid && PlayerHero && Vector2.Distance(
                    new Vector2(PlayerHero.transform.position.x, PlayerHero.transform.position.z),
                    new Vector2(ActiveLootCorpse.transform.position.x, ActiveLootCorpse.transform.position.z)) > 5.5f;
                if (corpseInvalid || tooFar)
                    CloseLootWindow();
                else
                    RefreshLootWindow();
            }

            if (IsInventoryOpen)
                RefreshInventoryWindow();

            // Auto-close Boss Fortress gate when hero enters while Lich Boss is alive; reopen when Lich dies
            if (stageLandscape && PlayerHero && PlayerHero.IsAlive)
            {
                bool bossAlive = ActiveBoss && ActiveBoss.IsAlive;
                if (bossAlive && !stageLandscape.IsBossFortressGateClosed &&
                    stageLandscape.IsInsideBossFortress(PlayerHero.transform.position))
                {
                    stageLandscape.SetBossFortressGateClosed(true);
                    SetCombatLog("Врата крепости захлопнулись! Победите Короля-Лича!", "#66D2FF");
                }
                else if (!bossAlive && stageLandscape.IsBossFortressGateClosed)
                {
                    stageLandscape.SetBossFortressGateClosed(false);
                }
            }

            UpdateHoveredHudSlot();

            // Stepping into the Boss Gate portal opens between-locations shop once, then advances (once Lich Boss is defeated!)
            if (PlayerHero && PlayerHero.IsAlive && stageLandscape && Time.time >= portalCooldownUntil)
            {
                Vector3 gate = stageLandscape.BossGatePosition;
                float dist = Vector2.Distance(
                    new Vector2(PlayerHero.transform.position.x, PlayerHero.transform.position.z),
                    new Vector2(gate.x, gate.z));
                if (dist <= 4.6f)
                {
                    if (ActiveBoss && ActiveBoss.IsAlive)
                    {
                        if (Time.unscaledTime >= bossPromptCooldownUntil)
                        {
                            bossPromptCooldownUntil = Time.unscaledTime + 2.5f;
                            SetCombatLog("Победите Короля-Лича, чтобы открыть портал!", "#66D2FF");
                        }
                    }
                    else if (!gateShopPromptedThisStage && hud && hud.shopPanel)
                    {
                        gateShopPromptedThisStage = true;
                        portalCooldownUntil = Time.time + 2.5f;
                        OpenShop(fromPortal: true);
                        return;
                    }
                    else
                    {
                        AdvanceToNextTransition();
                    }
                }
            }

            UpdateDamagePopups();
            RefreshHud();
        }

        void UpdateHoveredHudSlot()
        {
            if (!commandController || !hud) return;
            int hoveredAb = -1;
            int hoveredIt = -1;
            var mouse = Mouse.current;
            if (mouse != null && !IsShopOpen)
            {
                Vector2 mPos = mouse.position.ReadValue();
                if (hud.abilitySlots != null)
                {
                    for (int i = 0; i < hud.abilitySlots.Length; i++)
                    {
                        var btn = hud.abilitySlots[i].button;
                        if (btn && btn.gameObject.activeInHierarchy &&
                            RectTransformUtility.RectangleContainsScreenPoint(btn.GetComponent<RectTransform>(), mPos, null))
                        {
                            hoveredAb = i;
                            break;
                        }
                    }
                }
                if (hoveredAb < 0 && hud.itemSlots != null)
                {
                    for (int i = 0; i < hud.itemSlots.Length; i++)
                    {
                        var btn = hud.itemSlots[i].button;
                        if (btn && btn.gameObject.activeInHierarchy &&
                            RectTransformUtility.RectangleContainsScreenPoint(btn.GetComponent<RectTransform>(), mPos, null))
                        {
                            hoveredIt = i;
                            break;
                        }
                    }
                }
            }
            commandController.HoveredAbilitySlot = hoveredAb;
            commandController.HoveredItemSlot = hoveredIt;
        }

        void RefreshHud()
        {
            if (!hud) return;

            bool nearMerchant = CanVisitMerchant;
            if (hud.shopButton) hud.shopButton.interactable = nearMerchant;

            // Status hint & Damage breakdown log
            if (hud.statusHintLabel)
            {
                if (PlayerHero && !PlayerHero.IsAlive)
                {
                    hud.statusHintLabel.text = "Герой пал · Нажмите [Enter], чтобы возродиться на начале этапа";
                }
                else if (commandController && !string.IsNullOrEmpty(commandController.StatusMessage))
                {
                    hud.statusHintLabel.text = commandController.StatusMessage;
                }
                else if (nearMerchant)
                {
                    hud.statusHintLabel.text = "[G] Торговать в лавке";
                }
                else if (commandController && commandController.SelectedUnit == null)
                {
                    hud.statusHintLabel.text = "Герой не выбран · ЛКМ по герою или F1 / Пробел для выбора";
                }
                else
                {
                    hud.statusHintLabel.text =
                        "WASD / ПКМ — движение · [Space] прыжок · ПКМ-зажатие — камера · [Q] Хук · [E] Зловоние · [B] Мешочек";
                }
            }

            if (hud.bossBarPanel)
            {
                bool showBoss = ActiveBoss && ActiveBoss.IsAlive && PlayerHero &&
                                (Vector3.Distance(PlayerHero.transform.position, ActiveBoss.transform.position) <= 48f ||
                                 ActiveBoss.CurrentHealth < ActiveBoss.MaxHealth - 0.5f);
                if (hud.bossBarPanel.activeSelf != showBoss)
                    hud.bossBarPanel.SetActive(showBoss);
                if (showBoss)
                {
                    if (hud.bossNameLabel) hud.bossNameLabel.text = $"{ActiveBoss.unitName} · Этап {CurrentStage}";
                    if (hud.bossHpFill) hud.bossHpFill.fillAmount = Mathf.Clamp01(ActiveBoss.CurrentHealth / Mathf.Max(1f, ActiveBoss.MaxHealth));
                    if (hud.bossHpValueLabel) hud.bossHpValueLabel.text = $"{Mathf.CeilToInt(ActiveBoss.CurrentHealth)} / {Mathf.RoundToInt(ActiveBoss.MaxHealth)}";
                }
            }

            if (PlayerHero && PlayerHero.TryGetComponent<HeroLoadout>(out var playerLoadout))
            {
                if (hud.goldAndJunkLabel)
                    hud.goldAndJunkLabel.text = $"Золото: {playerLoadout.Gold}   Серебро: {playerLoadout.Silver}   Медь: {playerLoadout.Copper}   Мешочек: {playerLoadout.TotalJunkCount()}";
                if (hud.bagCountLabel)
                {
                    int bagTotal = playerLoadout.TotalJunkCount();
                    hud.bagCountLabel.text = bagTotal > 0 ? bagTotal.ToString() : "";
                }
                if (hud.bagBorderImage)
                    hud.bagBorderImage.color = IsInventoryOpen ? ActiveHighlightTint : ItemBorderPalette.Gold;
            }

            if (hud.combatLogLabel)
            {
                hud.combatLogLabel.text = Time.unscaledTime < lastCombatLogUntil ? lastCombatLog : "";
            }

            // Selected Unit Panel (shown ONLY when a unit/hero is selected!)
            var selected = commandController ? commandController.SelectedUnit : null;
            bool hasSelection = selected != null && selected.IsAlive;
            if (hud.selectedUnitPanel && hud.selectedUnitPanel.activeSelf != hasSelection)
                hud.selectedUnitPanel.SetActive(hasSelection);

            if (hasSelection)
            {
                if (hud.unitPortraitImage)
                {
                    hud.unitPortraitImage.sprite = selected.portrait ? selected.portrait : fallbackEnemyPortrait;
                    hud.unitPortraitImage.enabled = hud.unitPortraitImage.sprite != null;
                }
                if (hud.unitNameLabel)
                {
                    string teamTag = selected.team == UnitTeam.Player
                        ? $" ({CombatRules.FormatPrimaryAttribute(selected.primaryAttribute)})"
                        : (selected.isCreep ? " (Крип)" : " (Враг)");
                    hud.unitNameLabel.text = selected.unitName + teamTag;
                }
                if (hud.unitAttributesLabel)
                {
                    float physRed = selected.PhysicalDamageReductionPercent;
                    string armorSign = physRed >= 0f ? "-" : "+";
                    hud.unitAttributesLabel.text =
                        $"СИЛ {selected.TotalStrength:0} ЛОВ {selected.TotalAgility:0} ИНТ {selected.TotalIntelligence:0} | " +
                        $"Броня {selected.Armor:0.1} ({armorSign}{Mathf.Abs(physRed):0}%) Укл {selected.EvasionPercent:0}% Маг {selected.MagicResistancePercent:0}%";
                }

                float hpRatio = Mathf.Clamp01(selected.CurrentHealth / Mathf.Max(1f, selected.MaxHealth));
                if (hud.hpBarFill) hud.hpBarFill.fillAmount = hpRatio;
                if (hud.hpValueLabel)
                    hud.hpValueLabel.text = $"{Mathf.CeilToInt(selected.CurrentHealth)} / {Mathf.RoundToInt(selected.MaxHealth)}";
                if (hud.hpRegenLabel)
                    hud.hpRegenLabel.text = $"+{selected.HealthRegen:0.1}/с";

                float mpRatio = selected.MaxMana > 0.01f ? Mathf.Clamp01(selected.CurrentMana / selected.MaxMana) : 0f;
                if (hud.manaBarFill) hud.manaBarFill.fillAmount = mpRatio;
                if (hud.manaValueLabel)
                    hud.manaValueLabel.text = $"{Mathf.FloorToInt(selected.CurrentMana)} / {Mathf.RoundToInt(selected.MaxMana)}";
                if (hud.manaRegenLabel)
                    hud.manaRegenLabel.text = $"+{selected.ManaRegen:0.1}/с";
            }

            // Action Bar displays the selected player hero's abilities & items (dimmed if hero unselected)
            bool controllable = commandController && commandController.IsControllableHeroSelected;
            var barOwner = (selected && selected.TryGetComponent<HeroLoadout>(out var selLoadout))
                ? selLoadout
                : (PlayerHero ? PlayerHero.GetComponent<HeroLoadout>() : null);
            var barUnit = barOwner ? barOwner.GetComponent<GameplayUnit>() : PlayerHero;

            // Attack Command Slot
            RefreshAttackSlot(hud.attackCommandSlot, controllable && commandController.CursorMode == CommandCursorMode.AttackTarget, controllable);

            // Ability Slots (Actives 0..1 first, Passives 2..3 next)
            if (hud.abilitySlots != null)
            {
                for (int i = 0; i < hud.abilitySlots.Length; i++)
                    RefreshAbilitySlot(hud.abilitySlots[i], barOwner, barUnit, i, controllable);
            }

            // Item Slots (0..5 after abilities)
            if (hud.itemSlots != null)
            {
                for (int i = 0; i < hud.itemSlots.Length; i++)
                    RefreshItemSlot(hud.itemSlots[i], barOwner, barUnit, i, controllable);
            }
        }

        static void RefreshAttackSlot(ActionSlotView slot, bool isTargeting, bool interactable)
        {
            if (slot.button) slot.button.interactable = interactable;
            if (slot.frame) slot.frame.color = isTargeting ? ActiveHighlightTint : NormalFrameTint;
            if (slot.borderImage) slot.borderImage.color = isTargeting ? ItemBorderPalette.SelectedHighlight : ItemBorderPalette.Strength;
            if (slot.highlightOutline) slot.highlightOutline.enabled = isTargeting;
            if (slot.cooldownOverlay) slot.cooldownOverlay.fillAmount = 0f;
            if (slot.cooldownLabel) slot.cooldownLabel.text = "";
        }

        void RefreshAbilitySlot(ActionSlotView slot, HeroLoadout loadout, GameplayUnit owner, int index, bool controllable)
        {
            if (!loadout || loadout.abilities == null || index >= loadout.abilities.Length)
            {
                if (slot.button) slot.button.interactable = false;
                if (slot.icon) slot.icon.color = EmptySlotIconTint;
                return;
            }

            var ab = loadout.abilities[index];
            if (slot.icon)
            {
                if (ab.icon) slot.icon.sprite = ab.icon;
                bool lacksMana = !ab.isPassive && owner && owner.CurrentMana + 0.001f < ab.manaCost;
                slot.icon.color = !ab.icon ? EmptySlotIconTint : (lacksMana ? NoManaIconTint : (controllable ? Color.white : new Color(0.55f, 0.55f, 0.55f, 1f)));
            }

            if (slot.hotkeyLabel)
                slot.hotkeyLabel.text = ab.isPassive ? "ПАС" : ab.hotkey;

            float cdLeft = loadout.AbilityCooldownRemaining(index);
            bool cooling = !ab.isPassive && cdLeft > 0.02f;
            if (slot.cooldownOverlay)
                slot.cooldownOverlay.fillAmount = cooling && ab.cooldown > 0.01f ? Mathf.Clamp01(cdLeft / ab.cooldown) : 0f;
            if (slot.cooldownLabel)
                slot.cooldownLabel.text = cooling ? cdLeft.ToString("0.0") : "";

            if (slot.manaOrStackLabel)
            {
                if (ab.isPassive)
                    slot.manaOrStackLabel.text = ab.stacks > 0 ? $"+{ab.stacks * 2}" : "";
                else
                    slot.manaOrStackLabel.text = ab.manaCost > 0f ? Mathf.CeilToInt(ab.manaCost).ToString() : (ab.isToggledOn ? "ВКЛ" : "");
            }

            bool isSelected = controllable &&
                              ((commandController.CursorMode == CommandCursorMode.AbilityTarget && commandController.PendingSlotIndex == index) ||
                               ab.isToggledOn);
            if (slot.frame)
                slot.frame.color = isSelected ? ActiveHighlightTint : (ab.isPassive ? PassiveFrameTint : NormalFrameTint);
            if (slot.borderImage)
                slot.borderImage.color = isSelected ? ItemBorderPalette.SelectedHighlight : ItemBorderPalette.GetAbilityBorderColor(ab);
            if (slot.highlightOutline)
                slot.highlightOutline.enabled = isSelected;
            if (slot.button)
                slot.button.interactable = controllable && !ab.isPassive;
        }

        void RefreshItemSlot(ActionSlotView slot, HeroLoadout loadout, GameplayUnit owner, int index, bool controllable)
        {
            if (slot.hotkeyLabel)
                slot.hotkeyLabel.text = GameplayKeybinds.ItemLabel(index);

            if (!loadout || loadout.items == null || index >= loadout.items.Length || !loadout.items[index].hasItem)
            {
                if (slot.icon) slot.icon.color = EmptySlotIconTint;
                if (slot.cooldownOverlay) slot.cooldownOverlay.fillAmount = 0f;
                if (slot.cooldownLabel) slot.cooldownLabel.text = "";
                if (slot.manaOrStackLabel) slot.manaOrStackLabel.text = "";
                if (slot.frame) slot.frame.color = new Color(0.55f, 0.53f, 0.50f, 0.85f);
                if (slot.borderImage) slot.borderImage.color = ItemBorderPalette.Empty;
                if (slot.highlightOutline) slot.highlightOutline.enabled = false;
                if (slot.button) slot.button.interactable = false;
                return;
            }

            var it = loadout.items[index];
            bool isUsable = it.targeting != SlotTargetingMode.Passive;
            bool lacksMana = isUsable && owner && owner.CurrentMana + 0.001f < it.manaCost;
            if (slot.icon)
            {
                if (it.icon) slot.icon.sprite = it.icon;
                slot.icon.color = !it.icon ? EmptySlotIconTint : (lacksMana ? NoManaIconTint : (controllable ? Color.white : new Color(0.55f, 0.55f, 0.55f, 1f)));
            }

            float cdLeft = loadout.ItemCooldownRemaining(index);
            bool cooling = isUsable && cdLeft > 0.02f;
            if (slot.cooldownOverlay)
                slot.cooldownOverlay.fillAmount = cooling && it.cooldown > 0.01f ? Mathf.Clamp01(cdLeft / it.cooldown) : 0f;
            if (slot.cooldownLabel)
                slot.cooldownLabel.text = cooling ? cdLeft.ToString("0.0") : "";
            if (slot.manaOrStackLabel)
            {
                if (it.isConsumable)
                    slot.manaOrStackLabel.text = "x" + it.charges;
                else
                    slot.manaOrStackLabel.text = it.manaCost > 0f ? Mathf.CeilToInt(it.manaCost).ToString() : "";
            }

            bool isSelected = controllable && commandController.CursorMode == CommandCursorMode.ItemTarget && commandController.PendingSlotIndex == index;
            if (slot.frame)
                slot.frame.color = isSelected ? ActiveHighlightTint : (isUsable ? NormalFrameTint : PassiveFrameTint);
            if (slot.borderImage)
                slot.borderImage.color = isSelected ? ItemBorderPalette.SelectedHighlight : ItemBorderPalette.GetItemBorderColor(it);
            if (slot.highlightOutline)
                slot.highlightOutline.enabled = isSelected;
            if (slot.button)
                slot.button.interactable = controllable && isUsable;
        }

        bool CanVisitMerchant => PlayerHero && PlayerHero.IsAlive && stageLandscape &&
            stageLandscape.IsNearMerchant(PlayerHero.transform.position);

        void OpenShop(bool fromPortal = false)
        {
            if (IsShopOpen || !hud || !hud.shopPanel || CurrentMerchant == null || !PlayerHero || !PlayerHero.IsAlive)
                return;
            if (!fromPortal && !CanVisitMerchant)
            {
                SetCombatLog("Подойдите к лавке, чтобы начать торговлю.", "#FFE074");
                return;
            }

            if (commandController)
            {
                commandController.CancelCursorTargeting();
                commandController.HoveredAbilitySlot = -1;
                commandController.HoveredItemSlot = -1;
                commandController.InputBlockedByModal = true;
            }

            timeScaleBeforeShop = Time.timeScale;
            Time.timeScale = 0f;
            IsShopOpen = true;
            hud.shopBackground.interactable = false;
            hud.shopNextStageButton.gameObject.SetActive(fromPortal);
            hud.shopFeedbackLabel.text = "";
            hud.shopPanel.SetActive(true);
            RefreshShopPanel();
            if (EventSystem.current)
                EventSystem.current.SetSelectedGameObject(hud.shopCloseButton.gameObject);
        }

        public void CloseShop()
        {
            if (!IsShopOpen) return;

            if (EventSystem.current)
                EventSystem.current.SetSelectedGameObject(null);
            IsShopOpen = false;
            if (hud && hud.shopPanel) hud.shopPanel.SetActive(false);
            if (hud && hud.shopBackground) hud.shopBackground.interactable = true;
            if (commandController)
                commandController.InputBlockedByModal = false;
            Time.timeScale = timeScaleBeforeShop;
        }

        public void ToggleShop()
        {
            if (IsShopOpen) CloseShop();
            else OpenShop();
        }

        public void OpenLootWindow(CorpseLootContainer corpse)
        {
            if (!hud || !hud.lootPanel || !corpse || corpse.IsEmpty || !PlayerHero || !PlayerHero.IsAlive) return;
            ActiveLootCorpse = corpse;
            IsLootWindowOpen = true;
            hud.lootPanel.SetActive(true);
            RefreshLootWindow();
        }

        public void CloseLootWindow()
        {
            IsLootWindowOpen = false;
            ActiveLootCorpse = null;
            if (hud && hud.lootPanel) hud.lootPanel.SetActive(false);
        }

        void RefreshLootWindow()
        {
            if (!hud || !hud.lootPanel || !ActiveLootCorpse) return;
            if (hud.lootTitleLabel)
                hud.lootTitleLabel.text = $"Добыча: {ActiveLootCorpse.corpseName}";
            if (hud.lootAllButton)
                hud.lootAllButton.interactable = !ActiveLootCorpse.IsEmpty;

            if (hud.lootRows == null) return;
            for (int i = 0; i < hud.lootRows.Length; i++)
            {
                var row = hud.lootRows[i];
                bool hasEntry = i < ActiveLootCorpse.entries.Count;
                if (row.root) row.root.SetActive(hasEntry);
                if (!hasEntry) continue;

                var e = ActiveLootCorpse.entries[i];
                if (row.icon)
                {
                    row.icon.sprite = e.icon;
                    row.icon.enabled = e.icon != null;
                    row.icon.preserveAspect = true;
                }
                if (row.borderImage)
                    row.borderImage.color = e.borderColor;
                if (row.nameLabel)
                    row.nameLabel.text = e.title;
                if (row.countLabel)
                    row.countLabel.text = e.amount > 1 ? $"x{e.amount}" : "1";
                if (row.button)
                    row.button.interactable = true;
            }
        }

        public bool LootSingleSlot(int index)
        {
            if (!IsLootWindowOpen || !ActiveLootCorpse || !PlayerHero || !PlayerHero.TryGetComponent<HeroLoadout>(out var loadout))
                return false;
            var taken = ActiveLootCorpse.TakeEntry(index, loadout);
            if (taken == null) return false;

            string hex = taken.kind == LootEntryKind.Gold ? "#FFE074" : (taken.kind == LootEntryKind.Silver ? "#D8E4F0" : "#E8A064");
            SetCombatLog($"Получено: {taken.title} x{taken.amount}", hex);
            if (ActiveLootCorpse.IsEmpty)
                CloseLootWindow();
            else
                RefreshLootWindow();
            return true;
        }

        public int LootAllFromActiveCorpse()
        {
            if (!IsLootWindowOpen || !ActiveLootCorpse || !PlayerHero || !PlayerHero.TryGetComponent<HeroLoadout>(out var loadout))
                return 0;
            int taken = ActiveLootCorpse.TakeAll(loadout);
            if (taken > 0)
                SetCombatLog($"Собрана вся добыча ({taken} поз.)", "#FFE074");
            CloseLootWindow();
            return taken;
        }

        public void ToggleInventory()
        {
            if (IsInventoryOpen) CloseInventory();
            else OpenInventory();
        }

        public void OpenInventory()
        {
            if (!hud || !hud.inventoryPanel || !PlayerHero || !PlayerHero.IsAlive) return;
            IsInventoryOpen = true;
            hud.inventoryPanel.SetActive(true);
            RefreshInventoryWindow();
        }

        public void CloseInventory()
        {
            IsInventoryOpen = false;
            selectedInventoryIndex = -1;
            selectedEquipIndex = -1;
            if (hud && hud.inventoryPanel) hud.inventoryPanel.SetActive(false);
        }

        void RefreshInventoryWindow()
        {
            if (!hud || !hud.inventoryPanel || !PlayerHero || !PlayerHero.TryGetComponent<HeroLoadout>(out var loadout)) return;
            if (hud.inventoryTitleLabel)
                hud.inventoryTitleLabel.text = $"Мешочек и экипировка ({loadout.TotalJunkCount()} предм.)";
            if (hud.invGoldLabel) hud.invGoldLabel.text = loadout.Gold.ToString();
            if (hud.invSilverLabel) hud.invSilverLabel.text = loadout.Silver.ToString();
            if (hud.invCopperLabel) hud.invCopperLabel.text = loadout.Copper.ToString();

            if (hud.equipmentSlots != null)
            {
                for (int i = 0; i < hud.equipmentSlots.Length; i++)
                {
                    var slot = hud.equipmentSlots[i];
                    var eq = loadout.equipment != null && i < loadout.equipment.Length ? loadout.equipment[i] : null;
                    bool hasEq = eq != null && eq.hasItem;
                    if (slot.icon)
                    {
                        slot.icon.sprite = hasEq ? eq.icon : null;
                        slot.icon.color = (hasEq && eq.icon) ? Color.white : EmptySlotIconTint;
                        slot.icon.preserveAspect = true;
                    }
                    if (slot.countLabel) slot.countLabel.text = "";
                    if (slot.borderImage)
                    {
                        slot.borderImage.color = i == selectedEquipIndex
                            ? ItemBorderPalette.SelectedHighlight
                            : (hasEq ? ItemBorderPalette.GetItemBorderColor(eq) : ItemBorderPalette.Empty);
                    }
                    if (slot.button) slot.button.interactable = hasEq;
                }
            }

            if (hud.inventorySlots != null)
            {
                for (int i = 0; i < hud.inventorySlots.Length; i++)
                {
                    var slot = hud.inventorySlots[i];
                    bool hasStack = i < loadout.junkBag.Count && loadout.junkBag[i] != null && loadout.junkBag[i].count > 0;
                    if (!hasStack)
                    {
                        if (slot.icon) { slot.icon.sprite = null; slot.icon.color = EmptySlotIconTint; }
                        if (slot.countLabel) slot.countLabel.text = "";
                        if (slot.borderImage) slot.borderImage.color = i == selectedInventoryIndex ? ItemBorderPalette.SelectedHighlight : ItemBorderPalette.Empty;
                        if (slot.button) slot.button.interactable = false;
                        continue;
                    }

                    var stack = loadout.junkBag[i];
                    var def = LootAndShopCatalog.GetJunk(stack.id);
                    if (slot.icon)
                    {
                        slot.icon.sprite = def != null ? def.Icon : null;
                        slot.icon.color = slot.icon.sprite ? Color.white : EmptySlotIconTint;
                        slot.icon.preserveAspect = true;
                    }
                    if (slot.countLabel)
                        slot.countLabel.text = "x" + stack.count;
                    if (slot.borderImage)
                        slot.borderImage.color = i == selectedInventoryIndex
                            ? ItemBorderPalette.SelectedHighlight
                            : ItemBorderPalette.GetJunkBorderColor(def);
                    if (slot.button) slot.button.interactable = true;
                }
            }

            if (hud.inventorySelectedInfoLabel)
            {
                if (selectedEquipIndex >= 0 && loadout.equipment != null && selectedEquipIndex < loadout.equipment.Length &&
                    loadout.equipment[selectedEquipIndex] != null && loadout.equipment[selectedEquipIndex].hasItem)
                {
                    hud.inventorySelectedInfoLabel.text = $"Экипировано: {loadout.equipment[selectedEquipIndex].title}";
                }
                else if (selectedInventoryIndex >= 0 && selectedInventoryIndex < loadout.junkBag.Count)
                {
                    var st = loadout.junkBag[selectedInventoryIndex];
                    var def = LootAndShopCatalog.GetJunk(st.id);
                    hud.inventorySelectedInfoLabel.text = def != null
                        ? $"{def.title} (x{st.count}) · Базовая цена: {def.baseSellPrice} зол."
                        : "";
                }
                else
                {
                    hud.inventorySelectedInfoLabel.text = loadout.junkBag.Count > 0
                        ? "Выберите предмет или броню, чтобы посмотреть описание."
                        : "Мешочек пуст. Покупайте броню в лавке и собирайте трофеи.";
                }
            }
        }

        public void SelectInventorySlot(int index)
        {
            selectedInventoryIndex = index;
            selectedEquipIndex = -1;
            RefreshInventoryWindow();
        }

        public void SelectEquipmentSlot(int index)
        {
            selectedEquipIndex = index;
            selectedInventoryIndex = -1;
            RefreshInventoryWindow();
        }

        void RefreshShopPanel()
        {
            var loadout = PlayerHero.GetComponent<HeroLoadout>();
            hud.RefreshShop(CurrentMerchant, loadout, CurrentStage);
        }

        public bool BuyShopOffer(int index)
        {
            if (!IsShopOpen || !PlayerHero || !PlayerHero.IsAlive || index < 0 || index >= CurrentMerchant.offers.Count)
                return false;
            var offer = CurrentMerchant.offers[index];
            var loadout = PlayerHero.GetComponent<HeroLoadout>();
            string unavailable = offer.UnavailableReason(loadout, out int price);
            if (unavailable != null)
            {
                hud.shopFeedbackLabel.text = unavailable;
                return false;
            }

            if (!loadout.TrySpendGold(price)) return false;
            bool granted = offer.upgrade != ShopUpgrade.None
                ? loadout.TryUpgrade(offer.upgrade)
                : (offer.equipSlot != EquipmentSlotType.None
                    ? loadout.TryEquipItem(LootAndShopCatalog.CreateItemById(offer.itemId), out _)
                    : loadout.TryAddItem(LootAndShopCatalog.CreateItemById(offer.itemId), out _));
            if (!granted)
            {
                loadout.AddGold(price);
                hud.shopFeedbackLabel.text = "Покупка не удалась.";
                return false;
            }

            offer.purchased = !offer.repeatable;
            hud.shopFeedbackLabel.text = $"Куплено: {offer.title} · -{price} золота";
            if (!GameplaySaveSystem.SuppressPersistence)
                SaveCurrentProgress(silent: true);
            RefreshShopPanel();
            return true;
        }

        public int SellJunkAtMerchant()
        {
            if (!IsShopOpen || !PlayerHero || !PlayerHero.IsAlive) return 0;
            var loadout = PlayerHero.GetComponent<HeroLoadout>();
            int earned = loadout.SellMatchingJunk(CurrentMerchant, out int soldCount);
            if (earned > 0)
            {
                hud.shopFeedbackLabel.text = $"Продано трофеев: {soldCount} · +{earned} золота";
                if (!GameplaySaveSystem.SuppressPersistence)
                    SaveCurrentProgress(silent: true);
            }
            RefreshShopPanel();
            return earned;
        }

        public bool SaveCurrentProgress(bool silent = false)
        {
            var data = GameplaySaveSystem.Capture(this);
            bool ok = GameplaySaveSystem.Save(data);
            if (!silent)
            {
                SetCombatLog(ok
                    ? $"Прогресс сохранён (Этап {CurrentStage})"
                    : "Не удалось сохранить прогресс", ok ? "#8CE89A" : "#E87A54");
            }
            return ok;
        }

        // Persistent serialized Inspector Button callbacks (no runtime AddListener needed!)
        public void OnAttackCommandClicked() => commandController?.EnterAttackTargetMode();
        public void OnAbility0Clicked() => commandController?.ActivateAbilitySlot(0);
        public void OnAbility1Clicked() => commandController?.ActivateAbilitySlot(1);
        public void OnAbility2Clicked() => commandController?.ActivateAbilitySlot(2);
        public void OnAbility3Clicked() => commandController?.ActivateAbilitySlot(3);
        public void OnItem0Clicked() => commandController?.ActivateItemSlot(0);
        public void OnItem1Clicked() => commandController?.ActivateItemSlot(1);
        public void OnItem2Clicked() => commandController?.ActivateItemSlot(2);
        public void OnItem3Clicked() => commandController?.ActivateItemSlot(3);
        public void OnItem4Clicked() => commandController?.ActivateItemSlot(4);
        public void OnItem5Clicked() => commandController?.ActivateItemSlot(5);
        public void OnItem6Clicked() => commandController?.ActivateItemSlot(6);

        public void OnBagToggleClicked() => ToggleInventory();
        public void OnInventoryCloseClicked() => CloseInventory();
        public void OnLootAllClicked() => LootAllFromActiveCorpse();
        public void OnLootCloseClicked() => CloseLootWindow();
        public void OnLootSlot0Clicked() => LootSingleSlot(0);
        public void OnLootSlot1Clicked() => LootSingleSlot(1);
        public void OnLootSlot2Clicked() => LootSingleSlot(2);
        public void OnLootSlot3Clicked() => LootSingleSlot(3);
        public void OnLootSlot4Clicked() => LootSingleSlot(4);
        public void OnLootSlot5Clicked() => LootSingleSlot(5);

        public void OnInventorySlot0Clicked() => SelectInventorySlot(0);
        public void OnInventorySlot1Clicked() => SelectInventorySlot(1);
        public void OnInventorySlot2Clicked() => SelectInventorySlot(2);
        public void OnInventorySlot3Clicked() => SelectInventorySlot(3);
        public void OnInventorySlot4Clicked() => SelectInventorySlot(4);
        public void OnInventorySlot5Clicked() => SelectInventorySlot(5);
        public void OnInventorySlot6Clicked() => SelectInventorySlot(6);
        public void OnInventorySlot7Clicked() => SelectInventorySlot(7);
        public void OnInventorySlot8Clicked() => SelectInventorySlot(8);
        public void OnInventorySlot9Clicked() => SelectInventorySlot(9);
        public void OnInventorySlot10Clicked() => SelectInventorySlot(10);
        public void OnInventorySlot11Clicked() => SelectInventorySlot(11);
        public void OnInventorySlot12Clicked() => SelectInventorySlot(12);
        public void OnInventorySlot13Clicked() => SelectInventorySlot(13);
        public void OnInventorySlot14Clicked() => SelectInventorySlot(14);
        public void OnInventorySlot15Clicked() => SelectInventorySlot(15);
        public void OnInventorySlot16Clicked() => SelectInventorySlot(16);
        public void OnInventorySlot17Clicked() => SelectInventorySlot(17);
        public void OnInventorySlot18Clicked() => SelectInventorySlot(18);
        public void OnInventorySlot19Clicked() => SelectInventorySlot(19);
        public void OnEquipSlot0Clicked() => SelectEquipmentSlot(0);
        public void OnEquipSlot1Clicked() => SelectEquipmentSlot(1);
        public void OnEquipSlot2Clicked() => SelectEquipmentSlot(2);
        public void OnEquipSlot3Clicked() => SelectEquipmentSlot(3);

        public void OnShopToggleClicked() => ToggleShop();
        public void OnShopCloseClicked() => CloseShop();
        public void OnShopNextStageClicked()
        {
            if (IsShopOpen && hud.shopNextStageButton.gameObject.activeSelf)
                AdvanceToNextTransition();
        }
        public void OnSellJunkClicked() => SellJunkAtMerchant();
        public void OnShopBuy0Clicked() => BuyShopOffer(0);
        public void OnShopBuy1Clicked() => BuyShopOffer(1);
        public void OnShopBuy2Clicked() => BuyShopOffer(2);
        public void OnShopBuy3Clicked() => BuyShopOffer(3);
        public void OnShopBuy4Clicked() => BuyShopOffer(4);
        public void OnShopBuy5Clicked() => BuyShopOffer(5);
        public void OnSaveGameClicked() => SaveCurrentProgress(silent: false);
        public void OnNewRunClicked() => StartNewRun();

        public void ReturnToMainMenu()
        {
            if (!GameplaySaveSystem.SuppressPersistence)
                SaveCurrentProgress(silent: true);
            SceneManager.LoadScene("Assets/Scenes/MainMenu.unity");
        }

        void OnDestroy()
        {
            WorldLootDrop.ClearAll();
            CorpseLootContainer.ClearAll();
            if (fallbackBiome) Destroy(fallbackBiome);
            for (int i = 0; i < runtimeExtraBiomes.Count; i++)
                if (runtimeExtraBiomes[i]) Destroy(runtimeExtraBiomes[i]);
            runtimeExtraBiomes.Clear();
        }
    }
}
