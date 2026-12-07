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
        public static event Action<GameplayUnit, DamageInfo> AnyAttackEvaded;
        public static event Action<GameplayUnit, GameplayUnit, float> AnyBasicAttackImpact;

        [Header("Identity")]
        public string unitName = "Мясник";
        public UnitTeam team = UnitTeam.Player;
        public Sprite portrait;
        public float collisionRadius = 0.65f;
        public HeroPrimaryAttribute primaryAttribute = HeroPrimaryAttribute.Strength;
        public bool isCreep;
        public bool isBoss;

        [Header("Loot Rewards")]
        public int goldRewardMin = 15;
        public int goldRewardMax = 30;
        [Range(0f, 1f)] public float junkDropChance = 0.55f;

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
        [Range(0f, 75f)] public float baseEvasionPercent = 0f;
        public float baseAttackDamage = 32f;
        public float baseAttackSpeed = 100f;
        public float baseAttackTime = 1.6f;
        public float attackRange = 2.4f;
        [Range(0f, 100f)] public float baseCritChancePercent = CombatRules.DefaultCritChancePercent;
        public float critMultiplier = CombatRules.DefaultCritMultiplier;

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
        [NonSerialized] public float bonusEvasionPercent;
        [NonSerialized] public float bonusAttackDamage;
        [NonSerialized] public float bonusAttackSpeed;
        [NonSerialized] public float bonusMoveSpeedFraction;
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
        public float Armor => baseArmor + bonusArmor + TotalAgility * CombatRules.ArmorPerAgility + (Time.time < tempArmorUntil ? tempArmorDelta : 0f);
        public float PhysicalDamageReductionPercent => CombatRules.ComputeArmorReductionPercent(Armor);
        public float EvasionPercent => CombatRules.CombineEvasionPercent(baseEvasionPercent, bonusEvasionPercent);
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
        public bool IsStunned => Time.time < stunUntil;
        public bool IsControllable => IsAlive && !IsHooked && !IsStunned;
        public bool IsAttackWindingUp => attackPhase == AttackPhase.Windup;

        enum AttackPhase { None, Windup, Backswing }
        AttackPhase attackPhase;
        GameplayUnit swingTarget;
        float attackStartTime;
        float attackImpactTime;
        float attackBackswingEndTime;
        int attackComboIndex;
        AudioSource combatAudio;
        AudioClip meleeImpactClip;

        float lastMaxHealth;
        float lastMaxMana;
        float nextAttackTime;
        float hitFlashTimer;
        float nextHitAnimTime;
        float slowUntil;
        float slowFactor = 1f;
        float stunUntil;
        float tempArmorUntil;
        float tempArmorDelta;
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
            meleeImpactClip = Resources.Load<AudioClip>("Audio/Hook/hook_impact");
            combatAudio = GetComponent<AudioSource>();
            if (!combatAudio)
            {
                combatAudio = gameObject.AddComponent<AudioSource>();
                combatAudio.playOnAwake = false;
                combatAudio.spatialBlend = 0f;
            }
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
            baseEvasionPercent = def.baseEvasionPercent;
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
            HookedBy = null;
            stunUntil = 0f;
            tempArmorUntil = 0f;
            tempArmorDelta = 0f;
            lastMaxHealth = MaxHealth;
            lastMaxMana = MaxMana;
            CurrentHealth = lastMaxHealth;
            CurrentMana = lastMaxMana;
            anim?.ResetDeath();
        }

        public void RestoreVitals(float hp, float mp)
        {
            IsAlive = true;
            HookedBy = null;
            stunUntil = 0f;
            lastMaxHealth = MaxHealth;
            lastMaxMana = MaxMana;
            CurrentHealth = Mathf.Clamp(hp, 1f, lastMaxHealth);
            CurrentMana = MaxMana > 0f ? Mathf.Clamp(mp, 0f, lastMaxMana) : 0f;
            anim?.ResetDeath();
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

            UpdateBasicAttackState();
        }

        void UpdateBasicAttackState()
        {
            if (attackPhase == AttackPhase.None) return;

            if (!IsControllable)
            {
                CancelBasicAttack();
                return;
            }

            if (attackPhase == AttackPhase.Windup)
            {
                if (!swingTarget || !swingTarget.IsAlive)
                {
                    CancelBasicAttack();
                    return;
                }

                Vector3 diff = swingTarget.transform.position - transform.position;
                diff.y = 0f;
                if (motor) motor.TurnToward(diff, Time.deltaTime * 2.8f);

                if (Time.time < attackImpactTime) return;

                float maxReach = attackRange + collisionRadius + swingTarget.collisionRadius + 0.85f;
                if (diff.magnitude <= maxReach)
                {
                    bool isCrit = team == UnitTeam.Player && CombatRules.RollCrit(baseCritChancePercent, UnityEngine.Random.value);
                    float rawDmg = isCrit ? BasicAttackDamage * critMultiplier : BasicAttackDamage;
                    var dmg = new DamageInfo(rawDmg, DamageType.Physical, this, isCrit ? "Крит" : "Атака", canBeEvaded: true, isCrit: isCrit);
                    float dealt = swingTarget.TakeDamage(dmg);
                    nextAttackTime = attackStartTime + AttackInterval;
                    CombatHitFx.SpawnMeleeImpact(transform.position, swingTarget.transform.position, team == UnitTeam.Player, dealt <= 0.001f, isCrit && dealt > 0.001f);
                    if (meleeImpactClip && combatAudio && dealt > 0.001f)
                    {
                        combatAudio.pitch = team == UnitTeam.Player ? UnityEngine.Random.Range(1.08f, 1.24f) : UnityEngine.Random.Range(0.85f, 1.0f);
                        combatAudio.PlayOneShot(meleeImpactClip, team == UnitTeam.Player ? 0.34f : 0.18f);
                    }
                    AnyBasicAttackImpact?.Invoke(this, swingTarget, dealt);
                    attackPhase = AttackPhase.Backswing;
                }
                else
                {
                    CancelBasicAttack();
                }
            }
            else if (attackPhase == AttackPhase.Backswing && Time.time >= attackBackswingEndTime)
            {
                attackPhase = AttackPhase.None;
                swingTarget = null;
            }
        }

        public void ApplySlow(float multiplier, float duration)
        {
            slowFactor = Mathf.Clamp(multiplier, 0.2f, 1f);
            slowUntil = Mathf.Max(slowUntil, Time.time + duration);
        }

        public void ApplyStun(float duration)
        {
            if (!IsAlive || duration <= 0f) return;
            CancelBasicAttack();
            stunUntil = Mathf.Max(stunUntil, Time.time + duration);
            anim?.PlayAction(HeroAnimation.Stun, duration, 0.06f, canCancelByMove: false);
        }

        public void ApplyArmorModifier(float delta, float duration)
        {
            if (!IsAlive || duration <= 0f) return;
            tempArmorDelta = delta;
            tempArmorUntil = Mathf.Max(tempArmorUntil, Time.time + duration);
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

            if (info.canBeEvaded && EvasionPercent > 0.001f && CombatRules.RollEvaded(EvasionPercent, UnityEngine.Random.value))
            {
                AnyAttackEvaded?.Invoke(this, info);
                return 0f;
            }

            float finalDamage = CombatRules.ComputeFinalDamage(info, Armor, MagicResistancePercent);
            if (finalDamage <= 0f) return 0f;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - finalDamage);
            hitFlashTimer = 0.14f;
            ApplyHitFlash(1f);
            if (CurrentHealth > 0f && finalDamage >= MaxHealth * 0.04f && Time.time >= nextHitAnimTime &&
                !(team == UnitTeam.Player && attackPhase == AttackPhase.Windup))
            {
                nextHitAnimTime = Time.time + 0.45f;
                anim?.PlayHitReaction();
            }
            AnyDamageDealt?.Invoke(this, info, finalDamage);

            if (CurrentHealth <= 0f)
                Die(info.attacker);

            return finalDamage;
        }

        public void CancelBasicAttack()
        {
            if (attackPhase == AttackPhase.None) return;
            attackPhase = AttackPhase.None;
            swingTarget = null;
            anim?.CancelAction();
        }

        public bool TryBasicAttack(GameplayUnit target)
        {
            if (!IsControllable || !target || !target.IsAlive || target == this) return false;
            Vector3 diff = target.transform.position - transform.position;
            diff.y = 0f;
            float reach = attackRange + collisionRadius + target.collisionRadius;
            if (diff.magnitude > reach + 0.25f) return false;

            float angleLeft = motor ? motor.TurnToward(diff, Time.deltaTime * 2.8f) : 0f;
            if (attackPhase == AttackPhase.Windup)
            {
                swingTarget = target;
                return true;
            }
            if (Time.time < nextAttackTime || angleLeft > 40f) return true;

            float interval = AttackInterval;
            float attackPoint = Mathf.Clamp(interval * 0.30f, 0.16f, 0.32f);
            float backswing = Mathf.Clamp(interval * 0.28f, 0.14f, 0.28f);
            float totalSwing = attackPoint + backswing;
            float playbackSpeed = Mathf.Clamp(0.65f / totalSwing, 0.9f, 2.2f);

            attackPhase = AttackPhase.Windup;
            swingTarget = target;
            attackStartTime = Time.time;
            attackImpactTime = Time.time + attackPoint;
            attackBackswingEndTime = Time.time + totalSwing;

            string swingState = (attackComboIndex++ % 2 == 0)
                ? HeroAnimation.AttackSwing
                : HeroAnimation.AttackSwingAlt;
            anim?.PlayAction(swingState, totalSwing, 0.05f, canCancelByMove: true, playbackSpeed: playbackSpeed);
            return true;
        }

        public void AttachToHook(MeatHookAbility hook)
        {
            CancelBasicAttack();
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
                ApplyStun(0.45f);
        }

        void Die(GameplayUnit killer)
        {
            if (!IsAlive) return;
            CancelBasicAttack();
            IsAlive = false;
            CurrentHealth = 0f;
            HookedBy = null;
            ApplyHitFlash(0f);
            anim?.PlayDeath(defeatPose: team == UnitTeam.Player);
            AnyUnitKilled?.Invoke(this, killer);

            if (team != UnitTeam.Player && !GetComponent<CorpseLootContainer>())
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
