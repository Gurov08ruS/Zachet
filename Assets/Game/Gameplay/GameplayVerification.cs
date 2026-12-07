#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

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
            GameplaySaveSystem.SuppressPersistence = true;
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

            // HUD: portrait panel only with selection, buttons route to hero
            var hud = session.hud;
            Check(hud.selectedUnitPanel.activeSelf, "Selected hero panel visible when hero selected");
            yield return Capture("01-start");

            // Movement
            var motor = hero.GetComponent<HeroMotor>();
            Vector3 p0 = hero.transform.position;
            motor.SetMoveInput(hero.transform.forward);
            yield return new WaitForSeconds(1.5f);
            motor.SetMoveInput(Vector3.zero);
            Check(Vector3.Distance(p0, hero.transform.position) > 2f, "Hero moves");
            Check(Mathf.Abs(hero.transform.position.y - GameplayStageLandscape.Instance.Height(hero.transform.position.x, hero.transform.position.z)) < 0.05f, "Hero stays on terrain");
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

            // Next transition
            int stage = session.CurrentStage;
            session.AdvanceToNextTransition();
            yield return new WaitForSeconds(1f);
            Check(session.CurrentStage == stage + 1, "Next transition generated");
            var trees = GameObject.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.name.Contains("tree") || r.name.Contains("LOD0"));
            checks.Add("INFO tree renderers: " + trees);
            yield return Capture("05-next-stage");

            Finish(null);
        }

        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null;
            yield return null;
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
