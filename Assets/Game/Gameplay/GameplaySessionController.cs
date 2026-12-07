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

        readonly List<GameObject> spawnedEnemies = new List<GameObject>();
        BiomeDefinition fallbackBiome;
        Sprite fallbackEnemyPortrait;
        float portalCooldownUntil;
        string lastCombatLog = "";
        float lastCombatLogUntil;

        static readonly Color NormalFrameTint = new Color(0.82f, 0.80f, 0.76f, 1f);
        static readonly Color PassiveFrameTint = new Color(0.62f, 0.56f, 0.44f, 1f);
        static readonly Color ActiveHighlightTint = new Color(0.45f, 1f, 0.52f, 1f);
        static readonly Color NoManaIconTint = new Color(0.24f, 0.34f, 0.78f, 1f);
        static readonly Color EmptySlotIconTint = new Color(1f, 1f, 1f, 0f);

        void OnEnable()
        {
            GameplayUnit.AnyDamageDealt += OnAnyDamageDealt;
        }

        void OnDisable()
        {
            GameplayUnit.AnyDamageDealt -= OnAnyDamageDealt;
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

            SpawnPlayerHero();
            AdvanceToNextTransition();
        }

        void SpawnPlayerHero()
        {
            HeroDefinition heroDef = RunSelection.Hero;
            if (!heroDef && catalog && catalog.heroes != null && catalog.heroes.Length > 0)
                heroDef = catalog.heroes[0];

            var root = new GameObject("Hero — Мясник (Сила)");
            GameObject visualPrefab = (heroDef && heroDef.previewPrefab)
                ? heroDef.previewPrefab
                : Resources.Load<GameObject>("PudgeWars/Characters/Pudge/Pudge");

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

            root.AddComponent<HeroAnimation>();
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
            for (int i = 0; i < spawnedEnemies.Count; i++)
                if (spawnedEnemies[i]) Destroy(spawnedEnemies[i]);
            spawnedEnemies.Clear();

            CurrentStage++;
            int seed = Guid.NewGuid().GetHashCode() & int.MaxValue;
            var rng = new System.Random(seed);
            var biome = PickRandomBiome(rng);

            stageLandscape.GenerateTransition(biome, seed, CurrentStage);

            if (PlayerHero)
            {
                if (!PlayerHero.IsAlive)
                    PlayerHero.InitializeVitals();
                PlayerHero.GetComponent<HeroAnimation>()?.PlayAction(HeroAnimation.Spawn, 1.3f, 0.05f);
                else
                {
                    PlayerHero.Heal(PlayerHero.MaxHealth * 0.35f);
                    PlayerHero.RestoreMana(PlayerHero.MaxMana * 0.45f);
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

            SpawnTransitionEnemies(rng);
            portalCooldownUntil = Time.time + 2.5f;

            if (hud && hud.stageTitleLabel)
            {
                hud.stageTitleLabel.text =
                    $"Переход к боссу · Этап {CurrentStage} · {biome.displayName} ({stageLandscape.TimeOfDayLabel})";
            }
        }

        BiomeDefinition PickRandomBiome(System.Random rng)
        {
            var list = new List<BiomeDefinition>();
            if (catalog && catalog.biomes != null)
            {
                for (int i = 0; i < catalog.biomes.Length; i++)
                    if (catalog.biomes[i]) list.Add(catalog.biomes[i]);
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

        void SpawnTransitionEnemies(System.Random rng)
        {
            var enemyModelPrefab = Resources.Load<GameObject>("PudgeWars/Characters/Pudge/Pudge");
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
                    unit.baseAttackDamage = (isGateGuard ? 24f : 14f) + CurrentStage * 3f;
                    unit.baseAttackSpeed = 85f;
                    unit.baseAttackTime = 1.85f;
                    unit.attackRange = 2.2f;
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
            lastCombatLog =
                $"{src} → {victim.unitName}: <color={colorHex}>-{finalDmg:0.#} ({CombatRules.FormatDamageType(info.type)})</color>";
            lastCombatLogUntil = Time.unscaledTime + 4.5f;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (commandController && commandController.CursorMode != CommandCursorMode.Normal)
                    commandController.CancelCursorTargeting();
                else
                    ReturnToMainMenu();
                return;
            }

            // Stepping into the Boss Gate portal advances to the next random transition
            if (PlayerHero && PlayerHero.IsAlive && stageLandscape && Time.time >= portalCooldownUntil)
            {
                Vector3 gate = stageLandscape.BossGatePosition;
                float dist = Vector2.Distance(
                    new Vector2(PlayerHero.transform.position.x, PlayerHero.transform.position.z),
                    new Vector2(gate.x, gate.z));
                if (dist <= 4.6f)
                    AdvanceToNextTransition();
            }

            RefreshHud();
        }

        void RefreshHud()
        {
            if (!hud) return;

            // Status hint & Damage breakdown log
            if (hud.statusHintLabel)
            {
                if (commandController && !string.IsNullOrEmpty(commandController.StatusMessage))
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
                        "WASD / ПКМ — движение · [F] — атака (Warcraft) · [Q] — Хук · [W] — Зловоние · СКМ/Alt — камера · Дойдите до врат босса";
                }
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
                        : " (Враг)";
                    hud.unitNameLabel.text = selected.unitName + teamTag;
                }
                if (hud.unitAttributesLabel)
                {
                    hud.unitAttributesLabel.text =
                        $"СИЛ {selected.TotalStrength:0}  ЛОВ {selected.TotalAgility:0}  ИНТ {selected.TotalIntelligence:0}  |  " +
                        $"Урон {selected.BasicAttackDamage:0}  Броня {selected.Armor:0.1}  Маг.защ {selected.MagicResistancePercent:0.1}%  " +
                        $"+Скиллы {selected.AbilityAndItemDamageBonus:0}";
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
                slot.manaOrStackLabel.text = it.manaCost > 0f ? Mathf.CeilToInt(it.manaCost).ToString() : "";

            bool isSelected = controllable && commandController.CursorMode == CommandCursorMode.ItemTarget && commandController.PendingSlotIndex == index;
            if (slot.frame)
                slot.frame.color = isSelected ? ActiveHighlightTint : (isUsable ? NormalFrameTint : PassiveFrameTint);
            if (slot.highlightOutline)
                slot.highlightOutline.enabled = isSelected;
            if (slot.button)
                slot.button.interactable = controllable && isUsable;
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

        public void ReturnToMainMenu()
        {
            SceneManager.LoadScene("Assets/Scenes/MainMenu.unity");
        }

        void OnDestroy()
        {
            if (fallbackBiome) Destroy(fallbackBiome);
        }
    }
}
