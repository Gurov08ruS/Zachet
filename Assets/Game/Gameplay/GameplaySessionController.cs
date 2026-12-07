using System;
using System.Collections.Generic;
using UnityEngine;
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
        public int CurrentStage { get; private set; }
        public ShopMerchantState CurrentMerchant { get; private set; }
        public bool IsShopOpen => hud && hud.shopPanel && hud.shopPanel.activeSelf;

        readonly List<GameObject> spawnedEnemies = new List<GameObject>();
        readonly List<GameObject> spawnedMerchants = new List<GameObject>();
        readonly List<Material> merchantMaterials = new List<Material>();
        BiomeDefinition fallbackBiome;
        Sprite fallbackEnemyPortrait;
        float portalCooldownUntil;
        string lastCombatLog = "";
        float lastCombatLogUntil;
        bool gateShopPromptedThisStage;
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
            for (int i = 0; i < spawnedEnemies.Count; i++)
                if (spawnedEnemies[i]) Destroy(spawnedEnemies[i]);
            spawnedEnemies.Clear();

            ClearMerchantProps();
            WorldLootDrop.ClearAll();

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
            SpawnBetweenLocationMerchants();
            portalCooldownUntil = Time.time + 2.5f;

            if (hud && hud.stageTitleLabel)
            {
                hud.stageTitleLabel.text =
                    $"Переход к боссу · Этап {CurrentStage} · {biome.displayName} ({stageLandscape.TimeOfDayLabel})";
            }
        }

        BiomeDefinition PickBiome(System.Random rng, string forcedName)
        {
            var list = new List<BiomeDefinition>();
            if (catalog && catalog.biomes != null)
            {
                for (int i = 0; i < catalog.biomes.Length; i++)
                {
                    var b = catalog.biomes[i];
                    if (!b) continue;
                    if (!string.IsNullOrEmpty(forcedName) && b.displayName == forcedName)
                        return b;
                    list.Add(b);
                }
            }
            if (list.Count > 0)
                return list[rng.Next(list.Count)];

            if (!fallbackBiome)
            {
                fallbackBiome = ScriptableObject.CreateInstance<BiomeDefinition>();
                fallbackBiome.displayName = "Сумеречный тракт";
            }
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
                int count = p == packZ.Length - 1 ? 2 : (1 + rng.Next(2));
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

        static void TintEnemyRenderers(GameObject visual, Color tint)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", tint);
            block.SetColor("_Color", tint);
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                r.SetPropertyBlock(block);
        }

        void SpawnBetweenLocationMerchants()
        {
            CreateMerchantStall("Лавка на привале (старт)", GameplayStageLandscape.StartZ + 11f, -6.2f);
            CreateMerchantStall("Лавка перед вратами", GameplayStageLandscape.BossGateZ - 11f, 6.2f);
        }

        void CreateMerchantStall(string stallName, float z, float lateralOffset)
        {
            float x = stageLandscape.PathX(z) + lateralOffset;
            float y = stageLandscape.Height(x, z);
            var root = new GameObject(stallName);
            root.transform.position = new Vector3(x, y, z);

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (!lit) lit = Shader.Find("Standard");

            Material woodMat = new Material(lit);
            woodMat.SetColor("_BaseColor", new Color(0.32f, 0.21f, 0.13f, 1f));
            woodMat.SetColor("_Color", new Color(0.32f, 0.21f, 0.13f, 1f));
            merchantMaterials.Add(woodMat);

            Material canopyMat = new Material(lit);
            canopyMat.SetColor("_BaseColor", new Color(0.68f, 0.18f, 0.14f, 1f));
            canopyMat.SetColor("_Color", new Color(0.68f, 0.18f, 0.14f, 1f));
            merchantMaterials.Add(canopyMat);

            var counter = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(counter.GetComponent<Collider>());
            counter.transform.SetParent(root.transform, false);
            counter.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            counter.transform.localScale = new Vector3(2.8f, 1.2f, 1.3f);
            counter.GetComponent<MeshRenderer>().sharedMaterial = woodMat;

            var canopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(canopy.GetComponent<Collider>());
            canopy.transform.SetParent(root.transform, false);
            canopy.transform.localPosition = new Vector3(0f, 2.65f, 0f);
            canopy.transform.localScale = new Vector3(3.2f, 0.22f, 1.9f);
            canopy.GetComponent<MeshRenderer>().sharedMaterial = canopyMat;

            var keeper = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(keeper.GetComponent<Collider>());
            keeper.transform.SetParent(root.transform, false);
            keeper.transform.localPosition = new Vector3(0f, 1.2f, -0.55f);
            keeper.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            keeper.GetComponent<MeshRenderer>().sharedMaterial = canopyMat;

            spawnedMerchants.Add(root);
        }

        void ClearMerchantProps()
        {
            for (int i = 0; i < spawnedMerchants.Count; i++)
                if (spawnedMerchants[i]) Destroy(spawnedMerchants[i]);
            spawnedMerchants.Clear();
            for (int i = 0; i < merchantMaterials.Count; i++)
                if (merchantMaterials[i]) Destroy(merchantMaterials[i]);
            merchantMaterials.Clear();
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

            int minG = Mathf.Max(1, victim.goldRewardMin);
            int maxG = Mathf.Max(minG, victim.goldRewardMax);
            int goldDrop = lootRng.Next(minG, maxG + 1);
            WorldLootDrop.SpawnGold(victim.transform.position, goldDrop, lootRng);

            if (lootRng.NextDouble() <= victim.junkDropChance)
            {
                var junk = LootAndShopCatalog.PickRandomJunk(lootRng, victim.isCreep);
                WorldLootDrop.SpawnJunk(victim.transform.position, junk, lootRng);
            }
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
                else if (commandController && commandController.CursorMode != CommandCursorMode.Normal)
                    commandController.CancelCursorTargeting();
                else
                    ReturnToMainMenu();
                return;
            }

            if (kb != null)
            {
                if (kb[GameplayKeybinds.ShopKey].wasPressedThisFrame)
                    ToggleShop();
                if (kb[GameplayKeybinds.SaveKey].wasPressedThisFrame)
                    SaveCurrentProgress(silent: false);
                if (PlayerHero && !PlayerHero.IsAlive && kb.enterKey.wasPressedThisFrame)
                {
                    PlayerHero.InitializeVitals();
                    Vector3 spawn = stageLandscape ? stageLandscape.StartSpawnPosition : PlayerHero.transform.position;
                    PlayerHero.transform.position = spawn;
                    SetCombatLog("Герой возродился на начале этапа", "#8CE89A");
                }
            }

            UpdateHoveredHudSlot();

            // Stepping into the Boss Gate portal opens between-locations shop once, then advances
            if (!IsShopOpen && PlayerHero && PlayerHero.IsAlive && stageLandscape && Time.time >= portalCooldownUntil)
            {
                Vector3 gate = stageLandscape.BossGatePosition;
                float dist = Vector2.Distance(
                    new Vector2(PlayerHero.transform.position.x, PlayerHero.transform.position.z),
                    new Vector2(gate.x, gate.z));
                if (dist <= 4.6f)
                {
                    if (!gateShopPromptedThisStage && hud && hud.shopPanel)
                    {
                        gateShopPromptedThisStage = true;
                        portalCooldownUntil = Time.time + 2.5f;
                        OpenShop(fromPortal: true);
                    }
                    else
                    {
                        AdvanceToNextTransition();
                    }
                }
            }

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
                else if (commandController && commandController.SelectedUnit == null)
                {
                    hud.statusHintLabel.text = "Герой не выбран · ЛКМ по герою или F1 / Пробел для выбора";
                }
                else
                {
                    hud.statusHintLabel.text =
                        "WASD / ПКМ — движение · [F] — атака · [Q] Хук · [E] Зловоние · [1-6] предметы · [G] Лавка · [F5] Сохранить";
                }
            }

            if (hud.goldAndJunkLabel && PlayerHero && PlayerHero.TryGetComponent<HeroLoadout>(out var playerLoadout))
            {
                hud.goldAndJunkLabel.text = $"Золото: {playerLoadout.Gold}   Трофеи: {playerLoadout.TotalJunkCount()}";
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

            if (IsShopOpen)
                RefreshShopPanel();
        }

        static void RefreshAttackSlot(ActionSlotView slot, bool isTargeting, bool interactable)
        {
            if (slot.button) slot.button.interactable = interactable;
            if (slot.frame) slot.frame.color = isTargeting ? ActiveHighlightTint : NormalFrameTint;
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
            if (slot.highlightOutline)
                slot.highlightOutline.enabled = isSelected;
            if (slot.button)
                slot.button.interactable = controllable && isUsable;
        }

        public void OpenShop(bool fromPortal = false)
        {
            if (CurrentMerchant == null)
                CurrentMerchant = LootAndShopCatalog.GenerateMerchant(Mathf.Max(1, CurrentStage), Environment.TickCount);
            if (commandController)
            {
                commandController.CancelCursorTargeting();
                commandController.InputBlockedByModal = true;
            }
            if (hud && hud.shopPanel)
            {
                hud.shopPanel.SetActive(true);
                if (hud.shopNextStageButton)
                    hud.shopNextStageButton.gameObject.SetActive(true);
                RefreshShopPanel();
            }
        }

        public void CloseShop()
        {
            if (hud && hud.shopPanel)
                hud.shopPanel.SetActive(false);
            if (commandController)
                commandController.InputBlockedByModal = false;
        }

        public void ToggleShop()
        {
            if (IsShopOpen) CloseShop();
            else OpenShop(false);
        }

        void RefreshShopPanel()
        {
            if (!hud || !hud.shopPanel || CurrentMerchant == null) return;
            var loadout = PlayerHero ? PlayerHero.GetComponent<HeroLoadout>() : null;
            int gold = loadout ? loadout.Gold : 0;

            if (hud.shopTitleLabel)
                hud.shopTitleLabel.text = $"Лавка между локациями · {CurrentMerchant.merchantName} (Этап {CurrentStage})";
            if (hud.shopGoldLabel)
                hud.shopGoldLabel.text = $"Золото: {gold}";
            if (hud.shopJunkPolicyLabel)
                hud.shopJunkPolicyLabel.text = CurrentMerchant.DescribeJunkPolicy();

            if (hud.shopJunkBagLabel)
            {
                if (loadout == null || loadout.TotalJunkCount() == 0)
                {
                    hud.shopJunkBagLabel.text = "Трофеи в сумке: пусто";
                }
                else
                {
                    var parts = new List<string>();
                    int sellableSum = 0;
                    for (int i = 0; i < loadout.junkBag.Count; i++)
                    {
                        var st = loadout.junkBag[i];
                        var def = LootAndShopCatalog.GetJunk(st.id);
                        if (def == null || st.count <= 0) continue;
                        int price = CurrentMerchant.GetSellPrice(def);
                        string tag = price > 0 ? $"{price}з" : "не берёт";
                        parts.Add($"{def.title} x{st.count} ({tag})");
                        if (price > 0) sellableSum += price * st.count;
                    }
                    hud.shopJunkBagLabel.text = "Трофеи: " + string.Join(", ", parts) + (sellableSum > 0 ? $"  [+{sellableSum}з]" : "");
                }
            }

            if (hud.sellJunkButton)
            {
                int sellableGold = 0;
                if (loadout != null && CurrentMerchant.acceptsJunk)
                {
                    for (int i = 0; i < loadout.junkBag.Count; i++)
                    {
                        var st = loadout.junkBag[i];
                        var def = LootAndShopCatalog.GetJunk(st.id);
                        int p = CurrentMerchant.GetSellPrice(def);
                        if (p > 0) sellableGold += p * st.count;
                    }
                }
                hud.sellJunkButton.interactable = sellableGold > 0;
                if (hud.sellJunkButtonLabel)
                {
                    hud.sellJunkButtonLabel.text = !CurrentMerchant.acceptsJunk
                        ? "Скупка закрыта"
                        : (sellableGold > 0 ? $"Продать трофеи (+{sellableGold}з)" : "Нет подходящих трофеев");
                }
            }

            if (hud.shopOffers != null)
            {
                for (int i = 0; i < hud.shopOffers.Length; i++)
                {
                    var slot = hud.shopOffers[i];
                    bool hasOffer = i < CurrentMerchant.offers.Count;
                    if (slot.root) slot.root.SetActive(hasOffer);
                    if (!hasOffer) continue;

                    var offer = CurrentMerchant.offers[i];
                    if (slot.titleLabel) slot.titleLabel.text = offer.title;
                    if (slot.descriptionLabel) slot.descriptionLabel.text = offer.description;
                    if (slot.priceLabel) slot.priceLabel.text = offer.purchased ? "Куплено" : $"{offer.price} золота";
                    if (slot.icon)
                    {
                        var sp = string.IsNullOrEmpty(offer.iconResource) ? null : Resources.Load<Sprite>(offer.iconResource);
                        slot.icon.sprite = sp;
                        slot.icon.enabled = sp != null;
                    }
                    if (slot.buyButton)
                        slot.buyButton.interactable = !offer.purchased && gold >= offer.price;
                }
            }
        }

        public bool BuyShopOffer(int index)
        {
            if (CurrentMerchant == null || !PlayerHero || index < 0 || index >= CurrentMerchant.offers.Count) return false;
            var offer = CurrentMerchant.offers[index];
            if (offer.purchased) return false;

            var loadout = PlayerHero.GetComponent<HeroLoadout>();
            if (!loadout || loadout.Gold < offer.price)
            {
                SetCombatLog("Недостаточно золота для покупки", "#E87A54");
                return false;
            }

            var item = LootAndShopCatalog.CreateItemById(offer.itemId);
            if (item == null || !loadout.TryAddItem(item, out _))
            {
                SetCombatLog("Инвентарь полон (6/6 слотов занято)", "#E87A54");
                return false;
            }

            loadout.TrySpendGold(offer.price);
            offer.purchased = true;
            SetCombatLog($"Куплено: {offer.title} (-{offer.price}з)", "#FFE074");
            if (!GameplaySaveSystem.SuppressPersistence)
                SaveCurrentProgress(silent: true);
            RefreshShopPanel();
            return true;
        }

        public int SellJunkAtMerchant()
        {
            if (CurrentMerchant == null || !PlayerHero) return 0;
            var loadout = PlayerHero.GetComponent<HeroLoadout>();
            if (!loadout) return 0;

            int earned = loadout.SellMatchingJunk(CurrentMerchant, out int soldCount);
            if (earned > 0)
            {
                SetCombatLog($"Продано трофеев: {soldCount} шт. (+{earned} золота)", "#FFE074");
                if (!GameplaySaveSystem.SuppressPersistence)
                    SaveCurrentProgress(silent: true);
            }
            else
            {
                SetCombatLog(CurrentMerchant.acceptsJunk
                    ? "Нет трофеев, которые интересуют этого торговца"
                    : "Этот торговец не покупает трофейный мусор", "#E87A54");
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

        public void OnShopToggleClicked() => ToggleShop();
        public void OnShopCloseClicked() => CloseShop();
        public void OnShopNextStageClicked() => AdvanceToNextTransition();
        public void OnSellJunkClicked() => SellJunkAtMerchant();
        public void OnShopBuy0Clicked() => BuyShopOffer(0);
        public void OnShopBuy1Clicked() => BuyShopOffer(1);
        public void OnShopBuy2Clicked() => BuyShopOffer(2);
        public void OnShopBuy3Clicked() => BuyShopOffer(3);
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
            ClearMerchantProps();
            WorldLootDrop.ClearAll();
            if (fallbackBiome) Destroy(fallbackBiome);
        }
    }
}
