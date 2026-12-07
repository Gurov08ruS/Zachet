using System;
using System.Collections.Generic;
using UnityEngine;
using Zachet.Menu;

namespace Zachet.Gameplay
{
    public sealed class GameplayUnit : MonoBehaviour
    {
        static readonly List<GameplayUnit> allUnits = new List<GameplayUnit>();
        public static IReadOnlyList<GameplayUnit> All => allUnits;

        public static event Action<GameplayUnit, GameplayUnit> AnyUnitKilled;
        public static event Action<GameplayUnit, DamageInfo, float> AnyDamageDealt;

        [Header("Identity")]
        public string unitName = "Мясник";
        public UnitTeam team = UnitTeam.Player;
        public Sprite portrait;
        public float collisionRadius = 0.65f;
        public HeroPrimaryAttribute primaryAttribute = HeroPrimaryAttribute.Strength;

        [Header("Base Attributes")]
        public float baseStrength = 25f;
        public float baseAgility = 14f;
        public float baseIntelligence = 16f;

        [Header("Base Vitals & Combat")]
        public float baseHealth = 150f;
        public float baseMana = 50f;
        public float baseHealthRegen = 1.0f;
        public float baseManaRegen = 0.5f;
        public float baseArmor = 1.0f;
        public float baseMagicResistancePercent = 0f;
        public float baseAttackDamage = 32f;
        public float baseAttackSpeed = 100f;
        public float baseAttackTime = 1.6f;
        public float attackRange = 2.4f;

        // Dynamic bonuses from passives / items
        [NonSerialized] public float bonusStrength;
        [NonSerialized] public float bonusAgility;
        [NonSerialized] public float bonusIntelligence;
        [NonSerialized] public float bonusFlatHealth;
        [NonSerialized] public float bonusFlatMana;
        [NonSerialized] public float bonusFlatHealthRegen;
        [NonSerialized] public float bonusFlatManaRegen;
        [NonSerialized] public float bonusArmor;
        [NonSerialized] public float bonusMagicResistancePercent;
        [NonSerialized] public float bonusAttackDamage;
        [NonSerialized] public float bonusAttackSpeed;
        [NonSerialized] public float moveSpeedMultiplier = 1f;

        public float TotalStrength => Mathf.Max(0f, baseStrength + bonusStrength);
        public float TotalAgility => Mathf.Max(0f, baseAgility + bonusAgility);
        public float TotalIntelligence => Mathf.Max(0f, baseIntelligence + bonusIntelligence);

        public float PrimaryAttributeTotal => primaryAttribute switch
        {
            HeroPrimaryAttribute.Strength => TotalStrength,
            HeroPrimaryAttribute.Agility => TotalAgility,
            HeroPrimaryAttribute.Intelligence => TotalIntelligence,
            _ => TotalStrength
        };

        // +22 HP and +0.1 HP regen per Strength
        public float MaxHealth => Mathf.Max(1f, baseHealth + bonusFlatHealth + TotalStrength * CombatRules.HpPerStrength);
        public float HealthRegen => Mathf.Max(0f, baseHealthRegen + bonusFlatHealthRegen + TotalStrength * CombatRules.HpRegenPerStrength);

        // +22 Mana, +0.1 Mana regen, +0.125% Magic Resist per Intelligence
        public float MaxMana => Mathf.Max(0f, baseMana + bonusFlatMana + TotalIntelligence * CombatRules.ManaPerIntelligence);
        public float ManaRegen => Mathf.Max(0f, baseManaRegen + bonusFlatManaRegen + TotalIntelligence * CombatRules.ManaRegenPerIntelligence);
        public float MagicResistancePercent => Mathf.Clamp(
            baseMagicResistancePercent + bonusMagicResistancePercent + TotalIntelligence * CombatRules.MagicResistPercentPerIntelligence,
            -100f, 95f);

        // +0.2 Armor and +1 Attack Speed per Agility
        public float Armor => baseArmor + bonusArmor + TotalAgility * CombatRules.ArmorPerAgility;
        public float AttackSpeed => Mathf.Max(10f, baseAttackSpeed + bonusAttackSpeed + TotalAgility * CombatRules.AttackSpeedPerAgility);
        public float AttacksPerSecond => AttackSpeed / (100f * Mathf.Max(0.25f, baseAttackTime));
        public float AttackInterval => 1f / Mathf.Max(0.1f, AttacksPerSecond);

        // Basic physical attack damage
        public float BasicAttackDamage => Mathf.Max(1f, baseAttackDamage + bonusAttackDamage + PrimaryAttributeTotal);

        // Rule: if hero's primary attribute is Strength, each 1 Strength adds +1 damage to ALL abilities and items
        public float AbilityAndItemDamageBonus => primaryAttribute == HeroPrimaryAttribute.Strength
            ? TotalStrength * CombatRules.AbilityAndItemDamagePerStrength
            : 0f;

        public float CurrentHealth { get; private set; }
        public float CurrentMana { get; private set; }
        public bool IsAlive { get; private set; } = true;
        public MeatHookAbility HookedBy { get; private set; }
        public bool IsHooked => HookedBy != null;
        public bool IsControllable => IsAlive && !IsHooked;

        float lastMaxHealth;
        float lastMaxMana;
        float nextAttackTime;
        float hitFlashTimer;
        float slowUntil;
        float slowFactor = 1f;
        Renderer[] renderers;
        MaterialPropertyBlock flashBlock;

        HeroAnimation anim;
        HeroMotor motor;

        void OnEnable()
        {
            if (!allUnits.Contains(this)) allUnits.Add(this);
        }

        void OnDisable()
        {
            allUnits.Remove(this);
        }

        void Awake()
        {
            anim = GetComponent<HeroAnimation>();
            motor = GetComponent<HeroMotor>();
            renderers = GetComponentsInChildren<Renderer>(true);
            flashBlock = new MaterialPropertyBlock();
            InitializeVitals();
        }

        public void ConfigureFromHero(HeroDefinition def)
        {
            if (!def) return;
            unitName = string.IsNullOrWhiteSpace(def.displayName) ? "Мясник" : def.displayName;
            if (def.portrait) portrait = def.portrait;
            primaryAttribute = def.primaryAttribute;
            baseStrength = def.baseStrength;
            baseAgility = def.baseAgility;
            baseIntelligence = def.baseIntelligence;
            baseHealth = def.baseHealth;
            baseMana = def.baseMana;
            baseHealthRegen = def.baseHealthRegen;
            baseManaRegen = def.baseManaRegen;
            baseArmor = def.baseArmor;
            baseMagicResistancePercent = def.baseMagicResistancePercent;
            baseAttackDamage = def.baseAttackDamage;
            baseAttackSpeed = def.baseAttackSpeed;
            baseAttackTime = def.baseAttackTime;
            attackRange = def.attackRange;
            if (motor) motor.baseMoveSpeed = def.moveSpeed;
            InitializeVitals();
        }

        public void InitializeVitals()
        {
            IsAlive = true;
            lastMaxHealth = MaxHealth;
            lastMaxMana = MaxMana;
            CurrentHealth = lastMaxHealth;
            CurrentMana = lastMaxMana;
        }

        public void RecalculateVitalRatios()
        {
            if (!IsAlive) return;
            float newMaxHp = MaxHealth;
            if (lastMaxHealth > 0.01f && !Mathf.Approximately(newMaxHp, lastMaxHealth))
            {
                float ratio = Mathf.Clamp01(CurrentHealth / lastMaxHealth);
                CurrentHealth = Mathf.Clamp(ratio * newMaxHp, 1f, newMaxHp);
                lastMaxHealth = newMaxHp;
            }
            float newMaxMp = MaxMana;
            if (!Mathf.Approximately(newMaxMp, lastMaxMana))
            {
                float ratio = lastMaxMana > 0.01f ? Mathf.Clamp01(CurrentMana / lastMaxMana) : 1f;
                CurrentMana = Mathf.Clamp(ratio * newMaxMp, 0f, newMaxMp);
                lastMaxMana = newMaxMp;
            }
        }

        void Update()
        {
            if (!IsAlive) return;

            RecalculateVitalRatios();

            if (CurrentHealth < MaxHealth)
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + HealthRegen * Time.deltaTime);

            if (MaxMana > 0f && CurrentMana < MaxMana)
                CurrentMana = Mathf.Min(MaxMana, CurrentMana + ManaRegen * Time.deltaTime);

            moveSpeedMultiplier = Time.time < slowUntil ? slowFactor : 1f;

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer -= Time.deltaTime;
                ApplyHitFlash(hitFlashTimer > 0f ? Mathf.Clamp01(hitFlashTimer / 0.14f) : 0f);
            }
        }

        public void ApplySlow(float multiplier, float duration)
        {
            slowFactor = Mathf.Clamp(multiplier, 0.2f, 1f);
            slowUntil = Mathf.Max(slowUntil, Time.time + duration);
        }

        public bool SpendMana(float cost)
        {
            if (cost <= 0f) return true;
            if (CurrentMana + 0.001f < cost) return false;
            CurrentMana = Mathf.Max(0f, CurrentMana - cost);
            return true;
        }

        public void RestoreMana(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            CurrentMana = Mathf.Min(MaxMana, CurrentMana + amount);
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
        }

        public float TakeDamage(in DamageInfo info)
        {
            if (!IsAlive || info.rawAmount <= 0f) return 0f;

            float finalDamage = CombatRules.ComputeFinalDamage(info, Armor, MagicResistancePercent);
            if (finalDamage <= 0f) return 0f;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - finalDamage);
            hitFlashTimer = 0.14f;
            ApplyHitFlash(1f);
            AnyDamageDealt?.Invoke(this, info, finalDamage);

            if (CurrentHealth <= 0f)
                Die(info.attacker);

            return finalDamage;
        }

        public bool TryBasicAttack(GameplayUnit target)
        {
            if (!IsControllable || !target || !target.IsAlive || target == this) return false;
            Vector3 diff = target.transform.position - transform.position;
            diff.y = 0f;
            float reach = attackRange + collisionRadius + target.collisionRadius;
            if (diff.magnitude > reach + 0.15f) return false;

            if (motor) motor.TurnToward(diff, Time.deltaTime * 2f);
            if (Time.time < nextAttackTime) return true;

            nextAttackTime = Time.time + AttackInterval;
            anim?.PlayAction(HeroAnimation.AttackSwing, Mathf.Min(0.45f, AttackInterval * 0.7f), 0.06f);
            var dmg = new DamageInfo(BasicAttackDamage, DamageType.Physical, this, "Атака");
            target.TakeDamage(dmg);
            return true;
        }

        public void AttachToHook(MeatHookAbility hook)
        {
            HookedBy = hook;
            anim?.PlayAction(HeroAnimation.Hooked, 4f, 0.06f);
        }

        public void DragTo(Vector3 worldPos, Vector3 pullDir)
        {
            if (GameplayStageLandscape.Instance)
                worldPos.y = GameplayStageLandscape.Instance.Height(worldPos.x, worldPos.z);
            transform.position = worldPos;
            if (pullDir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(pullDir);
        }

        public void ReleaseFromHook()
        {
            HookedBy = null;
            if (IsAlive)
                anim?.Play(HeroAnimation.Idle, 0.1f);
        }

        void Die(GameplayUnit killer)
        {
            if (!IsAlive) return;
            IsAlive = false;
            CurrentHealth = 0f;
            HookedBy = null;
            ApplyHitFlash(0f);
            anim?.PlayAction(HeroAnimation.Death, 10f, 0.08f);
            AnyUnitKilled?.Invoke(this, killer);

            if (team != UnitTeam.Player)
                Destroy(gameObject, 2.4f);
        }

        void ApplyHitFlash(float intensity)
        {
            if (renderers == null || flashBlock == null) return;
            Color emission = intensity > 0.001f ? new Color(0.55f, 0.10f, 0.06f, 1f) * intensity : Color.black;
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r || r is LineRenderer) continue;
                r.GetPropertyBlock(flashBlock);
                flashBlock.SetColor("_EmissionColor", emission);
                r.SetPropertyBlock(flashBlock);
            }
        }
    }
}
