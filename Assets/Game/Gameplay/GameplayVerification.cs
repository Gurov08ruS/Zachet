#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Zachet.Gameplay
{
    // Opt-in smoke test: run the player with --verify-gameplay=<output dir>.
    public sealed class GameplayVerification : MonoBehaviour
    {
        string output;
        readonly List<string> checks = new List<string>();
        readonly List<string> errors = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var arg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--verify-gameplay="));
            if (arg == null) return;
            GameplaySaveSystem.SuppressPersistence = true;
            Application.runInBackground = true;
            new GameObject("Gameplay verification").AddComponent<GameplayVerification>().output = arg.Substring("--verify-gameplay=".Length);
        }

        void OnEnable() => Application.logMessageReceived += Log;
        void OnDisable() => Application.logMessageReceived -= Log;
        void Log(string m, string s, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) errors.Add(m + "\n" + s);
        }

        void Check(bool ok, string what)
        {
            checks.Add((ok ? "PASS " : "FAIL ") + what);
            if (!ok) errors.Add("FAIL " + what);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            GameplaySessionController session = null;
            float deadline = Time.realtimeSinceStartup + 40f;
            while (!(session = FindAnyObjectByType<GameplaySessionController>()) || !session.PlayerHero)
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("Session did not start"); yield break; }
                yield return null;
            }
            yield return new WaitForSeconds(1.5f);
            var hero = session.PlayerHero;
            var unit = hero;
            var loadout = hero.GetComponent<HeroLoadout>();
            var anim = hero.GetComponent<HeroAnimation>();

            Check(hero.IsAlive, "Hero alive");
            Check(!Cursor.visible == false && Cursor.lockState == CursorLockMode.None, "Cursor unlocked");
            Check(hero.GetComponentInChildren<Animator>() != null, "Hero has Animator");
            Check(anim.ActiveController != null, "Hero AnimatorController assigned");
            Check(anim.ActiveController != null && anim.ActiveController.animationClips.Length >= 10, "PudgeWars animation clips bound");
            foreach (var s in new[]
            {
                HeroAnimation.Idle, HeroAnimation.Walk, HeroAnimation.Run, HeroAnimation.RunAlt1, HeroAnimation.RunAlt2,
                HeroAnimation.HookStart, HeroAnimation.HookEnd, HeroAnimation.HookEndAlt, HeroAnimation.Hooked,
                HeroAnimation.AttackSwing, HeroAnimation.Stun, HeroAnimation.Spawn, HeroAnimation.Taunt,
                HeroAnimation.Death, HeroAnimation.Defeat
            })
                Check(anim.HasState(s), "Animator state exists: " + s);

            // Keybinds must never overlap WASD/Arrow movement keys
            Check(GameplayKeybinds.ValidateNoMovementOverlap(out string keyErr), "Keybinds never overlap movement: " + (keyErr ?? "OK"));

            // Attribute rules
            float str = unit.TotalStrength, agi = unit.TotalAgility, intl = unit.TotalIntelligence;
            Check(Mathf.Abs(unit.MaxHealth - (unit.baseHealth + unit.bonusFlatHealth + str * 22f)) < 0.01f, "+22 HP per strength");
            Check(Mathf.Abs(unit.HealthRegen - (unit.baseHealthRegen + str * 0.1f)) < 0.01f, "+0.1 HP regen per strength");
            Check(Mathf.Abs(unit.MaxMana - (unit.baseMana + unit.bonusFlatMana + intl * 22f)) < 0.01f, "+22 mana per intelligence");
            Check(Mathf.Abs(unit.ManaRegen - (unit.baseManaRegen + intl * 0.1f)) < 0.01f, "+0.1 mana regen per intelligence");
            Check(Mathf.Abs(unit.MagicResistancePercent - (unit.baseMagicResistancePercent + unit.bonusMagicResistancePercent + intl * 0.125f)) < 0.01f, "+0.125% magic resist per intelligence");
            Check(Mathf.Abs(unit.Armor - (unit.baseArmor + unit.bonusArmor + agi * 0.2f)) < 0.01f, "+0.2 armor per agility");
            Check(Mathf.Abs(unit.AttackSpeed - (unit.baseAttackSpeed + unit.bonusAttackSpeed + agi)) < 0.01f, "+1 attack speed per agility");
            Check(Mathf.Abs(unit.AbilityAndItemDamageBonus - str) < 0.01f, "Strength hero: +1 ability/item damage per strength");
            Check(Mathf.Abs(loadout.EffectiveAbilityDamage(0) - (loadout.abilities[0].baseDamage + str)) < 0.01f, "Hook damage includes strength bonus");
            Check(!loadout.abilities[0].isPassive && !loadout.abilities[1].isPassive && loadout.abilities[2].isPassive && loadout.abilities[3].isPassive, "Actives come before passives");

            // Damage types, armor reduction/amplification, and evasion (0% default)
            var probe = new GameObject("probe").AddComponent<GameplayUnit>();
            probe.team = UnitTeam.Enemy; probe.baseArmor = 0f; probe.baseMagicResistancePercent = 50f; probe.baseHealth = 5000f;
            probe.baseStrength = 0; probe.baseAgility = 0; probe.baseIntelligence = 0; probe.baseHealthRegen = 0;
            probe.baseEvasionPercent = 0f; probe.InitializeVitals();
            Check(Mathf.Abs(probe.EvasionPercent) < 0.001f, "Default evasion is 0%");

            float physZero = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Physical, null), 0f, 0f);
            float physPos = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Physical, null), 10f, 0f);
            float physNeg = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Physical, null), -10f, 0f);
            float mag = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Magical, null), 10f, probe.MagicResistancePercent);
            float pure = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Pure, null), 10f, probe.MagicResistancePercent);
            Check(Mathf.Abs(physZero - 100f) < 0.01f, "0 armor deals 100% physical damage");
            Check(physPos < 70f && physPos > 55f, "Positive armor reduces physical damage (" + physPos + ")");
            Check(physNeg > 125f, "Negative armor increases physical damage (" + physNeg + ")");
            Check(Mathf.Abs(mag - 50f) < 0.1f, "Magical damage reduced by magic resist (" + mag + ")");
            Check(Mathf.Abs(pure - 100f) < 0.01f, "Pure damage ignores defenses");

            Check(CombatRules.RollEvaded(0f, 0f) == false, "0% evasion never dodges");
            Check(CombatRules.RollEvaded(75f, 0.50f) == true, "75% evasion dodges roll 0.50");
            Check(CombatRules.RollEvaded(75f, 0.90f) == false, "75% evasion fails roll 0.90");
            Check(Mathf.Abs(CombatRules.CombineEvasionPercent(20f, 20f) - 36f) < 0.01f, "Multiplicative evasion stacking (20%+20%=36%)");

            probe.bonusEvasionPercent = 75f;
            Check(Mathf.Abs(probe.EvasionPercent - 75f) < 0.01f, "Unit evasion capped at 75%");
            int dodgedCount = 0;
            for (int i = 0; i < 40; i++)
            {
                if (probe.TakeDamage(new DamageInfo(100f, DamageType.Physical, null, "Test", canBeEvaded: true)) < 0.01f)
                    dodgedCount++;
            }
            float unEvadedSpell = probe.TakeDamage(new DamageInfo(100f, DamageType.Pure, null, "Hook", canBeEvaded: false));
            Check(dodgedCount > 0, "75% evasion dodged attacks (" + dodgedCount + "/40)");
            Check(Mathf.Abs(unEvadedSpell - 100f) < 0.01f, "Spells cannot be evaded");
            Destroy(probe.gameObject);

            // Creeps, loot drops, shop & save/load checks
            int creepCount = GameplayUnit.All.Count(u => u && u.isCreep && u.IsAlive);
            Check(creepCount >= 10, "Between-location creeps spawned (" + creepCount + ")");

            int goldBefore = loadout.Gold;
            var testRng = new System.Random(1234);
            var goldDrop = WorldLootDrop.SpawnGold(hero.transform.position + Vector3.right * 3f, 25, testRng);
            var junkDrop = WorldLootDrop.SpawnJunk(hero.transform.position + Vector3.left * 3f, LootAndShopCatalog.GetJunk("fang"), testRng);
            Check(goldDrop != null && junkDrop != null, "Loot drops spawned");
            if (goldDrop) goldDrop.CollectBy(hero);
            if (junkDrop) junkDrop.CollectBy(hero);
            Check(loadout.Gold == goldBefore + 25, "Gold loot pickup adds gold");
            Check(loadout.TotalJunkCount() >= 1, "Junk loot pickup adds trophy");

            var acceptingMerchant = new ShopMerchantState { merchantName = "Test", acceptsJunk = true, acceptsAllJunk = true, sellMultiplier = 1f };
            int soldEarned = loadout.SellMatchingJunk(acceptingMerchant, out int soldQty);
            Check(soldEarned > 0 && soldQty >= 1, "Accepting merchant buys junk");

            loadout.AddJunk("pelt", 1);
            var pickyMerchant = new ShopMerchantState { merchantName = "Refuse", acceptsJunk = false };
            int refusedEarned = loadout.SellMatchingJunk(pickyMerchant, out _);
            Check(refusedEarned == 0, "Refusing merchant does not buy junk");

            string tmpSave = Path.Combine(output, "test_save.json");
            var snap = GameplaySaveSystem.Capture(session);
            Check(GameplaySaveSystem.Save(snap, tmpSave), "Save written");
            Check(GameplaySaveSystem.TryLoad(out var loadedSave, tmpSave) && loadedSave.currentStage == snap.currentStage && loadedSave.gold == snap.gold, "Save loaded and verified");

            // HUD: portrait panel only with selection, 7 item slots, bag button, preserveAspect
            var hud = session.hud;
            Check(hud.selectedUnitPanel.activeSelf, "Selected hero panel visible when hero selected");
            Check(HeroLoadout.ItemSlotCount == 7 && hud.itemSlots != null && hud.itemSlots.Length == 7, "7 item slots on action bar");
            Check(hud.bagButton != null && hud.lootPanel != null && hud.inventoryPanel != null, "Bag button, Loot Window, and Inventory Window authored");
            Check(hud.equipmentSlots != null && hud.equipmentSlots.Length == 4, "4 single-slot armor equipment slots authored");
            Check(hud.itemSlots[0].icon.preserveAspect && hud.lootRows[0].icon.preserveAspect &&
                  hud.inventorySlots[0].icon.preserveAspect && hud.equipmentSlots[0].icon.preserveAspect,
                "All slot icons preserveAspect");
            Check(hud.hpBarFill.sprite != null && hud.manaBarFill.sprite != null && hud.bossHpFill.sprite != null,
                "Filled UI bars have WhiteFill sprite");
            Check(loadout.items.All(it => it == null || !it.hasItem), "Hero starts with 0 items in quickbar");
            Check(loadout.equipment.All(eq => eq == null || !eq.hasItem), "Hero starts with 0 armor equipped");
            Check(session.stageLandscape.GrassTuftCount >= 1500, $"Dense grass spawned ({session.stageLandscape.GrassTuftCount} tufts)");
            Check(session.stageLandscape.TryGetAnyTreeObstacle(out Vector3 treePos, out float treeRadius), "Tree solid obstacle registered");
            Vector3 resolvedTree = session.stageLandscape.ResolveTreeAndRockCollisions(treePos, treePos + Vector3.forward * 4f, hero.collisionRadius);
            float treePushDist = Vector2.Distance(new Vector2(resolvedTree.x, resolvedTree.z), new Vector2(treePos.x, treePos.z));
            Check(treePushDist >= treeRadius + hero.collisionRadius - 0.02f, $"Tree collision pushes hero out ({treePushDist:0.2}m)");
            Check(FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None).Length >= 20, "Trees have CapsuleColliders");

            // 4 single-slot armor equipment (Helmet, Cuirass, Greaves, Boots)
            float armorBeforeEq = hero.Armor;
            float speedBeforeEq = hero.bonusMoveSpeedFraction;
            Check(loadout.TryEquipItem(LootAndShopCatalog.CreateItemById("iron_helm"), out _), "Equipped Helmet");
            Check(loadout.TryEquipItem(LootAndShopCatalog.CreateItemById("steel_cuirass"), out _), "Equipped Cuirass");
            Check(loadout.TryEquipItem(LootAndShopCatalog.CreateItemById("chain_greaves"), out _), "Equipped Greaves");
            Check(loadout.TryEquipItem(LootAndShopCatalog.CreateItemById("leather_boots"), out _), "Equipped Boots");
            Check(hero.Armor > armorBeforeEq + 10f && hero.bonusMoveSpeedFraction >= speedBeforeEq + 0.09f, "Armor equipment bonuses applied");
            Check(loadout.TryEquipItem(LootAndShopCatalog.CreateItemById("power_treads"), out var oldBoots) && oldBoots != null && oldBoots.id == "leather_boots",
                "Equipping second Boots replaces single Boots slot");
            Check(loadout.equipment.Count(eq => eq != null && eq.hasItem) == 4 && loadout.GetEquipped(EquipmentSlotType.Boots).id == "power_treads",
                "Only 1 slot per armor type enforced");
            loadout.InitializeDefaultStrengthKit();
            yield return Capture("01-start");

            // Movement
            var motor = hero.GetComponent<HeroMotor>();
            session.commandController.enabled = false;
            Vector3 p0 = hero.transform.position;
            const float roadOffset = 6f;
            float roadX = session.stageLandscape.PathX(p0.z - roadOffset);
            motor.SetMoveInput(new Vector3(roadX - p0.x, 0f, -roadOffset).normalized);
            yield return new WaitForSeconds(1.5f);
            motor.SetMoveInput(Vector3.zero);
            session.commandController.enabled = true;
            float movedDistance = Vector3.Distance(p0, hero.transform.position);
            Check(movedDistance > 2f, $"Hero moves ({movedDistance:0.0} m)");
            Check(Mathf.Abs(hero.transform.position.y - GameplayStageLandscape.Instance.Height(hero.transform.position.x, hero.transform.position.z)) < 0.05f, "Hero stays on terrain");
            Check(motor.TryJump(), "Hero jump triggered");
            yield return new WaitForSeconds(0.12f);
            Check(!motor.IsGrounded, "Hero is airborne during jump");
            float jumpLandTimeout = Time.time + 2.0f;
            while (!motor.IsGrounded && Time.time < jumpLandTimeout) yield return null;
            Check(motor.IsGrounded, "Hero lands cleanly on terrain");
            yield return Capture("02-moved");

            // Hook an enemy placed in front
            var enemy = GameplayUnit.All.FirstOrDefault(u => u.team == UnitTeam.Enemy && u.IsAlive);
            Check(enemy != null, "Enemies spawned");
            if (enemy)
            {
                enemy.GetComponent<EnemyGruntAI>().enabled = false;
                enemy.GetComponent<HeroMotor>().SetMoveInput(Vector3.zero);
                Vector3 spot = hero.transform.position + hero.transform.forward * 7f;
                spot.y = GameplayStageLandscape.Instance.Height(spot.x, spot.z);
                enemy.transform.position = spot;
                float hp0 = enemy.CurrentHealth, mana0 = hero.CurrentMana;
                var hook = hero.GetComponent<MeatHookAbility>();
                Check(hook.TryCast(spot), "Hook cast accepted");
                yield return new WaitForSeconds(0.75f);
                yield return Capture("03-hook-flying");
                yield return new WaitForSeconds(0.6f);
                Check(enemy.IsHooked || enemy.CurrentHealth < hp0, "Hook caught enemy");
                Check(enemy.CurrentHealth < hp0, "Hook dealt damage (" + (hp0 - enemy.CurrentHealth) + ")");
                Check(hero.CurrentMana < mana0, "Hook spent mana");
                float t = Time.time + 6f;
                while (hook.IsBusy && Time.time < t) yield return null;
                Check(!hook.IsBusy && !enemy.IsHooked, "Hook finished, enemy released");
                Check(Vector3.Distance(enemy.transform.position, hero.transform.position) < 4f, "Enemy pulled to hero");

                // Melee basic attack windup -> impact -> normal/crit damage popups -> corpse loot + white sparkles -> Loot Window -> Bag Inventory
                float enemyHpBeforeMelee = enemy.CurrentHealth;
                Check(hero.TryBasicAttack(enemy), "Melee basic attack windup started");
                float meleeWait = Time.time + 1.2f;
                while (enemy.IsAlive && enemy.CurrentHealth >= enemyHpBeforeMelee && Time.time < meleeWait)
                    yield return null;
                Check(enemy.CurrentHealth < enemyHpBeforeMelee, "Melee basic attack dealt damage after windup");

                if (enemy.IsAlive)
                {
                    enemy.TakeDamage(new DamageInfo(25f, DamageType.Physical, hero, "TestHit", canBeEvaded: false, isCrit: false));
                    yield return null;
                    bool hasYellowPopup = hud.damagePopups.Any(p => p.root && p.root.gameObject.activeSelf && !p.critLightningIcon.enabled &&
                        p.valueLabel.color.r > 0.8f && p.valueLabel.color.g > 0.7f);
                    Check(hasYellowPopup, "Normal hit shows yellow damage popup");

                    enemy.TakeDamage(new DamageInfo(65f, DamageType.Physical, hero, "TestCrit", canBeEvaded: false, isCrit: true));
                    yield return null;
                    bool hasRedCritPopup = hud.damagePopups.Any(p => p.root && p.root.gameObject.activeSelf && p.critLightningIcon.enabled &&
                        p.valueLabel.color.r > 0.8f && p.valueLabel.color.g < 0.35f);
                    Check(hasRedCritPopup, "Critical hit shows red damage popup with lightning icon");

                    if (enemy.IsAlive)
                    {
                        session.commandController.SelectUnit(enemy);
                        yield return null;
                        Check(hud.hpBarFill.fillAmount < 0.99f && hud.hpBarFill.fillAmount > 0f,
                            $"Selected damaged enemy HP bar reflects damage ({hud.hpBarFill.fillAmount:0.00})");
                        session.commandController.SelectOwnHero();
                    }
                }

                // Finish enemy off to test CorpseLootContainer + white sparkles
                if (enemy.IsAlive)
                    enemy.TakeDamage(new DamageInfo(enemy.CurrentHealth + 50f, DamageType.Pure, hero, "TestFinisher"));
                yield return null;

                var corpse = enemy.GetComponent<CorpseLootContainer>();
                Check(corpse != null && !corpse.IsEmpty, "Slain enemy has CorpseLootContainer");
                Check(corpse != null && corpse.SparkleParticles != null && corpse.SparkleParticles.isPlaying,
                    "Corpse has active bright white sparkle ParticleSystem");

                session.OpenLootWindow(corpse);
                yield return null;
                Check(session.IsLootWindowOpen && hud.lootPanel.activeSelf, "Loot window opens for slain corpse");
                yield return Capture("08-corpse-loot");

                int entriesBefore = corpse.entries.Count;
                int goldBeforeLoot = loadout.Gold;
                int silverBeforeLoot = loadout.Silver;
                int copperBeforeLoot = loadout.Copper;
                int junkBeforeLoot = loadout.TotalJunkCount();
                Check(session.LootSingleSlot(0), "Loot single slot works");
                if (entriesBefore > 1)
                    Check(session.LootAllFromActiveCorpse() > 0, "Loot All takes remaining entries");
                yield return null;
                Check(!session.IsLootWindowOpen && corpse.IsEmpty, "Loot window closes when corpse emptied");
                Check(corpse.SparkleParticles == null || !corpse.SparkleParticles.isEmitting, "Sparkles stop emitting after looting");
                bool gainedLoot = loadout.Gold > goldBeforeLoot || loadout.Silver > silverBeforeLoot ||
                                  loadout.Copper > copperBeforeLoot || loadout.TotalJunkCount() > junkBeforeLoot;
                Check(gainedLoot, "Looted currency/junk transferred to HeroLoadout");

                hud.bagButton.onClick.Invoke();
                yield return null;
                Check(session.IsInventoryOpen && hud.inventoryPanel.activeSelf, "Bag button opens full Inventory window");
                yield return Capture("09-inventory-bag");
                hud.inventoryCloseButton.onClick.Invoke();
                yield return null;
                Check(!session.IsInventoryOpen && !hud.inventoryPanel.activeSelf, "Inventory closes cleanly");
            }

            // Rot toggle & item
            Check(loadout.TriggerInstantOrToggleAbility(1), "Rot toggled on");
            yield return new WaitForSeconds(0.6f);
            loadout.TriggerInstantOrToggleAbility(1);

            // Selection routing: deselect -> hotkeys inactive
            session.commandController.SelectUnit(null);
            Check(!session.commandController.IsControllableHeroSelected, "No hero selected");
            yield return null; yield return null;
            Check(!hud.selectedUnitPanel.activeSelf, "Panel hidden without selection");
            session.commandController.SelectOwnHero();
            yield return null;
            Check(hud.selectedUnitPanel.activeSelf, "Panel shown after reselect");
            session.commandController.EnterAttackTargetMode();
            Check(session.commandController.CursorMode == CommandCursorMode.AttackTarget, "Attack target mode");
            yield return null;
            yield return Capture("04-attack-mode");
            session.commandController.CancelCursorTargeting();

            // Upgraded Hook skill range & corridor visual
            hero.RestoreVitals(hero.MaxHealth, hero.MaxMana);
            session.commandController.ActivateAbilitySlot(0);
            yield return null;
            yield return Capture("12-range-visual");
            session.commandController.CancelCursorTargeting();

            yield return VerifyShop(session, loadout);

            // Big Lich Boss check: textured + animated + fortress gate closes + 10-bounce Chain Frost + defeat opens gate
            var boss = session.ActiveBoss;
            var lichAi = boss ? boss.GetComponent<LichBossAI>() : null;
            Check(boss != null && boss.IsAlive && boss.isBoss && lichAi != null, "Big Lich Boss spawned at Boss Arena");
            if (boss)
            {
                var lichAnim = boss.GetComponentInChildren<Animator>(true);
                var lichRenderers = boss.GetComponentsInChildren<Renderer>(true);
                Check(lichAnim != null && lichAnim.runtimeAnimatorController != null && lichAnim.runtimeAnimatorController.animationClips.Length >= 5,
                    "Lich Boss has AnimatorController with animations");
                Check(lichRenderers.Any(r => r.sharedMaterial && r.sharedMaterial.GetTexture("_BaseMap") != null),
                    "Lich Boss has textured materials");

                hero.transform.position = boss.transform.position - Vector3.forward * 8f;
                session.thirdPersonCamera.SnapToTarget();
                yield return null;
                Check(hud.bossBarPanel != null && hud.bossBarPanel.activeSelf, "Boss HP bar visible near Lich Boss");
                Check(session.stageLandscape.IsBossFortressGateClosed, "Boss Fortress gate slams closed when hero enters");
                lichAi.CastChainFrostNow();
                Check(lichAi.IsChainFrostActive && lichAi.ChainFrostBouncesRemaining == 10, "Lich Chain Frost launched with 10 bounces");
                boss.TakeDamage(new DamageInfo(260f, DamageType.Physical, hero, "Крит", canBeEvaded: false, isCrit: true));
                yield return new WaitForSeconds(0.15f);
                Check(hud.bossHpFill.fillAmount < 0.95f, $"Boss HP bar drains on damage ({hud.bossHpFill.fillAmount:0.00})");
                yield return Capture("11-lich-boss");
                boss.TakeDamage(new DamageInfo(boss.CurrentHealth + 100f, DamageType.Pure, hero, "BossFinisher"));
                yield return null;
                Check(!boss.IsAlive && boss.GetComponent<CorpseLootContainer>() != null, "Defeating Lich Boss creates boss corpse loot");
                Check(!session.stageLandscape.IsBossFortressGateClosed, "Boss Fortress gate reopens after Lich defeat");
            }

            // Continue from the gate's shop screen using its serialized button.
            int stage = session.CurrentStage;
            hero.transform.position = session.stageLandscape.BossGatePosition;
            yield return null;
            yield return null;
            Check(session.IsShopOpen && hud.shopNextStageButton.gameObject.activeInHierarchy, "Gate opens the shop with a continue button");
            hud.shopNextStageButton.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1f);
            Check(session.CurrentStage == stage + 1, "Next transition generated");
            Check(!session.IsShopOpen && Time.timeScale == 1f && session.CurrentMerchant.offers.All(offer => !offer.purchased),
                "Next stage closes the shop and restocks offers");
            Check(loadout.VitalityUpgradeLevel == 1 && loadout.WeaponUpgradeLevel == 1, "Upgrades carry into the next stage");
            session.CloseShop();
            var trees = GameObject.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.name.Contains("tree") || r.name.Contains("LOD0"));
            checks.Add("INFO tree renderers: " + trees);
            yield return Capture("05-next-stage");

            // Night street lighting check
            session.stageLandscape.GenerateTransition(session.stageLandscape.Biome, 99911, session.CurrentStage, Menu.MenuTimeOfDay.Night);
            hero.transform.position = session.stageLandscape.StartSpawnPosition;
            session.thirdPersonCamera.SnapToTarget();
            yield return null;
            Check(session.stageLandscape.StreetLightCount >= 10, $"Night stage spawns outdoor streetlights ({session.stageLandscape.StreetLightCount})");
            yield return Capture("10-night-lights");

            Finish(null);
        }

        IEnumerator VerifyShop(GameplaySessionController session, HeroLoadout loadout)
        {
            var hero = session.PlayerHero;
            var hud = session.hud;
            bool authored = hud.shopPanel && hud.shopButton && hud.shopOffers != null && hud.shopOffers.Length == 6;
            Check(authored, "Shop, HUD entry, and six offers are authored in the gameplay scene");
            if (!authored) yield break;

            var stage = session.stageLandscape;
            Check(stage.GetComponentsInChildren<MeshRenderer>().Count(r => r.sharedMaterial && r.sharedMaterial.name == "Weathered Stall") == 2,
                "Both merchant stalls render the imported model");
            hero.transform.position = stage.StartSpawnPosition;
            session.ToggleShop();
            Check(!session.IsShopOpen, "Shop rejects opening far from a stall");

            var stall = stage.GetMerchantPosition(false);
            Check(Mathf.Approximately(stage.Height(stall.x - 1.6f, stall.z - 3.2f), stall.y) &&
                Mathf.Approximately(stage.Height(stall.x + 1.6f, stall.z + 3.2f), stall.y), "Stall footprint sits on level ground");
            hero.transform.position = new Vector3(stage.PathX(stall.z), stage.Height(stage.PathX(stall.z), stall.z), stall.z);
            session.thirdPersonCamera.yaw = -75f;
            session.thirdPersonCamera.distance = 16f;
            session.thirdPersonCamera.pitch = 19f;
            session.thirdPersonCamera.SnapToTarget();
            yield return Capture("05-stall");
            var keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(GameplayKeybinds.ShopKey));
            yield return null;
            yield return null;
            Check(session.IsShopOpen && Time.timeScale == 0f && session.commandController.InputBlockedByModal,
                "G near the stall opens the shop and pauses gameplay");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Check(!hud.shopNextStageButton.gameObject.activeSelf && !hud.nextTransitionButton.IsInteractable(),
                "Regular trading leaves the stage transition and background buttons unavailable");

            loadout.SetGold(0);
            Check(!session.BuyShopOffer(0) && loadout.Gold == 0, "Insufficient gold prevents a purchase");
            loadout.SetGold(1050);
            loadout.AddJunk("fang");
            session.CurrentMerchant.acceptsJunk = true;
            session.CurrentMerchant.acceptsAllJunk = true;
            hud.shopCloseButton.onClick.Invoke();
            hud.shopButton.onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            Check(hud.shopOffers.All(slot => ((RectTransform)slot.root.transform).rect.size.x > 0f &&
                ((RectTransform)slot.root.transform).rect.size.y > 0f), "Every offer has a laid-out card");
            var potionButton = hud.shopOffers[0].buyButton;
            var potionRect = (RectTransform)potionButton.transform;
            var eventSystem = EventSystem.current;
            var pointer = new PointerEventData(eventSystem)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, potionRect.TransformPoint(potionRect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            eventSystem.RaycastAll(pointer, hits);
            Check(hits.Count > 0 && hits[0].gameObject == potionButton.gameObject, "Potion buy button receives pointer input");
            yield return Capture("06-shop");

            int goldBefore = loadout.Gold;
            hud.sellJunkButton.onClick.Invoke();
            Check(loadout.Gold > goldBefore && loadout.TotalJunkCount() == 0, "Shop sells accepted trophies");
            goldBefore = loadout.Gold;
            var offer = session.CurrentMerchant.offers[0];
            ExecuteEvents.Execute(potionButton.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            potionButton.onClick.Invoke();
            int potionSlot = loadout.FindItemDestination(offer.itemId, true);
            Check(loadout.Gold == goldBefore - 2 * offer.price && potionSlot >= 0 &&
                loadout.items[potionSlot].charges == 4 && !offer.purchased, "Potions can be bought repeatedly and stack");

            var passive = session.CurrentMerchant.offers[1];
            hud.shopOffers[1].buyButton.onClick.Invoke();
            Check(passive.purchased && loadout.items.Any(item => item.hasItem && item.id == passive.itemId) &&
                !session.BuyShopOffer(1), "Passive item enters inventory and has one purchase per stage");
            // Fill remaining empty quickbar slots, then verify non-armor offer 3 fails on full 7-slot inventory
            while (loadout.FindItemDestination("ogre_axe", false) >= 0)
                loadout.TryAddItem(LootAndShopCatalog.CreateItemById("ogre_axe"), out _);
            goldBefore = loadout.Gold;
            Check(!session.BuyShopOffer(3) && loadout.Gold == goldBefore, "Full 7-slot inventory prevents paying for another non-armor item");
            // Armor offer 2 equips into its dedicated equipment slot even when quickbar is full
            Check(session.BuyShopOffer(2), "Armor offer equips into dedicated slot even when 7-slot quickbar is full");

            float hpBefore = hero.MaxHealth;
            float attackBefore = hero.BasicAttackDamage;
            hud.shopOffers[4].buyButton.onClick.Invoke();
            hud.shopOffers[5].buyButton.onClick.Invoke();
            Check(hero.MaxHealth == hpBefore + 120f && hero.BasicAttackDamage == attackBefore + 12f,
                "Upgrades apply their stats with a full inventory");
            Check(!session.BuyShopOffer(4), "Upgrade is limited to one purchase per stage");
            var snapshot = JsonUtility.FromJson<GameSaveData>(JsonUtility.ToJson(GameplaySaveSystem.Capture(session)));
            Check(snapshot.vitalityUpgradeLevel == 1 && snapshot.weaponUpgradeLevel == 1 &&
                snapshot.purchasedShopOffers.Contains(passive.itemId) && !snapshot.purchasedShopOffers.Contains(offer.itemId),
                "Save records upgrades and purchased stock");
            var legacy = JsonUtility.FromJson<GameSaveData>("{\"version\":1,\"currentStage\":1}");
            Check(legacy.vitalityUpgradeLevel == 0 && legacy.weaponUpgradeLevel == 0, "Legacy saves start with zero upgrade levels");
            loadout.RestoreFromSave(snapshot);
            Check(hero.MaxHealth == hpBefore + 120f && hero.BasicAttackDamage == attackBefore + 12f,
                "Restoring the loadout applies each upgrade once");
            yield return Capture("07-shop-after-trade");

            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return null;
            yield return null;
            InputSystem.RemoveDevice(keyboard);
            Check(!session.IsShopOpen && Time.timeScale == 1f && !session.commandController.InputBlockedByModal &&
                hud.nextTransitionButton.IsInteractable(), "Escape closes the shop and resumes gameplay");
            if (session.IsShopOpen) hud.shopCloseButton.onClick.Invoke();
            hero.RestoreVitals(hero.MaxHealth - 400f, hero.CurrentMana);
            float woundedHealth = hero.CurrentHealth;
            Check(potionSlot >= 0 && loadout.TriggerInstantItem(potionSlot) && hero.CurrentHealth == woundedHealth + 260f &&
                loadout.items[potionSlot].charges == 3, "Using a purchased potion heals and consumes one charge");
        }

        IEnumerator Capture(string name)
        {
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return new WaitForSecondsRealtime(0.1f);
        }

        void Finish(string err)
        {
            GameplaySaveSystem.SuppressPersistence = false;
            if (err != null) errors.Add(err);
            File.WriteAllText(Path.Combine(output, "results.txt"), string.Join("\n", checks) + "\n\nERRORS:\n" + string.Join("\n", errors));
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(errors.Count == 0 ? 0 : 1);
#else
            Application.Quit(errors.Count == 0 ? 0 : 1);
#endif
        }
    }
}
#endif
