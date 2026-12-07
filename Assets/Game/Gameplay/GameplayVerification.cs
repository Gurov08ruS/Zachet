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
            foreach (var s in new[] { HeroAnimation.Idle, HeroAnimation.Walk, HeroAnimation.Run, HeroAnimation.HookStart, HeroAnimation.AttackSwing, HeroAnimation.Spawn, HeroAnimation.Taunt, HeroAnimation.Death })
                Check(anim.HasState(s), "Animator state exists: " + s);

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

            // Damage types
            var probe = new GameObject("probe").AddComponent<GameplayUnit>();
            probe.team = UnitTeam.Enemy; probe.baseArmor = 10f; probe.baseMagicResistancePercent = 50f; probe.baseHealth = 5000f;
            probe.baseStrength = 0; probe.baseAgility = 0; probe.baseIntelligence = 0; probe.baseHealthRegen = 0; probe.InitializeVitals();
            float phys = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Physical, null), probe.Armor, probe.MagicResistancePercent);
            float mag = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Magical, null), probe.Armor, probe.MagicResistancePercent);
            float pure = CombatRules.ComputeFinalDamage(new DamageInfo(100, DamageType.Pure, null), probe.Armor, probe.MagicResistancePercent);
            Check(phys < 70f && phys > 55f, "Physical damage reduced by armor (" + phys + ")");
            Check(Mathf.Abs(mag - 50f) < 0.1f, "Magical damage reduced by magic resist (" + mag + ")");
            Check(Mathf.Abs(pure - 100f) < 0.01f, "Pure damage ignores defenses");
            Destroy(probe.gameObject);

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
