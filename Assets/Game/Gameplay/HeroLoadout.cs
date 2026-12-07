using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zachet.Gameplay
{
    public enum SlotTargetingMode
    {
        Passive = 0,
        InstantOrToggle = 1,
        PointTarget = 2,
        UnitOrPointTarget = 3
    }

    [Serializable]
    public sealed class AbilitySlotData
    {
        public string id;
        public string title;
        public string hotkey;
        public bool isPassive;
        public SlotTargetingMode targeting;
        public DamageType damageType;
        public float baseDamage;
        public float manaCost;
        public float cooldown;
        public float castRange;
        public Sprite icon;
        [NonSerialized] public bool isToggledOn;
        [NonSerialized] public float readyAt;
        [NonSerialized] public int stacks;
    }

    [Serializable]
    public sealed class ItemSlotData
    {
        public string id;
        public string title;
        public string hotkey;
        public bool hasItem;
        public SlotTargetingMode targeting;
        public DamageType damageType;
        public float baseDamage;
        public float manaRestore;
        public float manaCost;
        public float cooldown;
        public float castRange;
        public float bonusStrength;
        public float bonusAgility;
        public float bonusIntelligence;
        public float bonusFlatMana;
        public float bonusArmor;
        public Sprite icon;
        [NonSerialized] public float readyAt;
    }

    /// <summary>
    /// Holds the hero's ordered abilities (ACTIVES first, PASSIVES second) and 6 inventory items after abilities.
    /// Applies passive & item stat bonuses and executes active skills & items using Strength damage scaling.
    /// </summary>
    public sealed class HeroLoadout : MonoBehaviour
    {
        public const int AbilitySlotCount = 4; // 2 Actives (Q, W) followed by 2 Passives
        public const int ItemSlotCount = 6;    // Z, X, C, V, B, N

        public AbilitySlotData[] abilities = new AbilitySlotData[AbilitySlotCount];
        public ItemSlotData[] items = new ItemSlotData[ItemSlotCount];

        GameplayUnit unit;
        MeatHookAbility hook;
        float rotTickTimer;
        LineRenderer rotAuraRing;
        Material rotMaterial;

        int fleshHeapKills;

        void Awake()
        {
            unit = GetComponent<GameplayUnit>();
            hook = GetComponent<MeatHookAbility>();
            InitializeDefaultStrengthKit();
            CreateRotVisual();
        }

        void OnEnable()
        {
            GameplayUnit.AnyUnitKilled += OnAnyUnitKilled;
        }

        void OnDisable()
        {
            GameplayUnit.AnyUnitKilled -= OnAnyUnitKilled;
        }

        void OnDestroy()
        {
            if (rotMaterial) Destroy(rotMaterial);
        }

        public void InitializeDefaultStrengthKit()
        {
            // ACTIVES FIRST (slots 0, 1), PASSIVES NEXT (slots 2, 3)
            abilities = new[]
            {
                new AbilitySlotData
                {
                    id = "meat_hook",
                    title = "Мясной хук",
                    hotkey = "Q",
                    isPassive = false,
                    targeting = SlotTargetingMode.PointTarget,
                    damageType = DamageType.Pure,
                    baseDamage = hook ? hook.baseDamage : 130f,
                    manaCost = hook ? hook.manaCost : 110f,
                    cooldown = hook ? hook.cooldown : 5.5f,
                    castRange = hook ? hook.range : 16.5f,
                    icon = Resources.Load<Sprite>("PudgeWars/Icons/hook")
                },
                new AbilitySlotData
                {
                    id = "rot",
                    title = "Зловоние",
                    hotkey = "W",
                    isPassive = false,
                    targeting = SlotTargetingMode.InstantOrToggle,
                    damageType = DamageType.Magical,
                    baseDamage = 35f, // Magical DPS (+1 per Strength!)
                    manaCost = 0f,
                    cooldown = 0.4f,
                    castRange = 3.8f,
                    icon = Resources.Load<Sprite>("PudgeWars/Icons/rot_ability")
                },
                new AbilitySlotData
                {
                    id = "flesh_heap",
                    title = "Груда плоти",
                    hotkey = "",
                    isPassive = true,
                    targeting = SlotTargetingMode.Passive,
                    damageType = DamageType.Pure,
                    baseDamage = 0f,
                    stacks = 0,
                    icon = Resources.Load<Sprite>("PudgeWars/Icons/flesh_heap")
                },
                new AbilitySlotData
                {
                    id = "butcher_hide",
                    title = "Толстая шкура",
                    hotkey = "",
                    isPassive = true,
                    targeting = SlotTargetingMode.Passive,
                    damageType = DamageType.Physical,
                    baseDamage = 0f,
                    icon = Resources.Load<Sprite>("PudgeWars/Icons/butcher_hide")
                }
            };

            string[] itemKeys = { "Z", "X", "C", "V", "B", "N" };
            items = new ItemSlotData[ItemSlotCount];
            for (int i = 0; i < ItemSlotCount; i++)
                items[i] = new ItemSlotData { hotkey = itemKeys[i], hasItem = false };

            // Starter items demonstrating attribute bonuses & +1 item damage per Strength
            items[0] = new ItemSlotData
            {
                id = "ogre_axe",
                title = "Топор огра (+10 Силы)",
                hotkey = "Z",
                hasItem = true,
                targeting = SlotTargetingMode.Passive,
                bonusStrength = 10f,
                icon = Resources.Load<Sprite>("PudgeWars/Icons/ogre_axe")
            };
            items[1] = new ItemSlotData
            {
                id = "overwhelming_blink",
                title = "Кровавый скачок",
                hotkey = "X",
                hasItem = true,
                targeting = SlotTargetingMode.PointTarget,
                damageType = DamageType.Physical,
                baseDamage = 95f, // +1 per Strength!
                manaCost = 45f,
                cooldown = 10f,
                castRange = 11f,
                bonusStrength = 6f,
                icon = Resources.Load<Sprite>("PudgeWars/Icons/overwhelming_blink")
            };
            items[2] = new ItemSlotData
            {
                id = "arcane_boots",
                title = "Сапоги чародея",
                hotkey = "C",
                hasItem = true,
                targeting = SlotTargetingMode.InstantOrToggle,
                manaRestore = 175f,
                cooldown = 16f,
                bonusFlatMana = 150f,
                bonusIntelligence = 4f,
                icon = Resources.Load<Sprite>("PudgeWars/Icons/arcane_boots")
            };
            items[3] = new ItemSlotData
            {
                id = "sange",
                title = "Сандж (+8 Силы, +6 Ловк.)",
                hotkey = "V",
                hasItem = true,
                targeting = SlotTargetingMode.Passive,
                bonusStrength = 8f,
                bonusAgility = 6f,
                icon = Resources.Load<Sprite>("PudgeWars/Icons/sange")
            };

            RecomputeBonuses();
            if (unit) unit.InitializeVitals();
        }

        void OnAnyUnitKilled(GameplayUnit victim, GameplayUnit killer)
        {
            if (!unit || !unit.IsAlive || !victim) return;
            if (victim.team == unit.team) return;
            float dist = Vector3.Distance(victim.transform.position, unit.transform.position);
            if (killer == unit || dist <= 18f)
            {
                fleshHeapKills++;
                GetComponent<HeroAnimation>()?.PlayAction(HeroAnimation.Taunt, 1.4f, 0.1f);
                if (abilities != null && abilities.Length > 2)
                    abilities[2].stacks = fleshHeapKills;
                RecomputeBonuses();
            }
        }

        public void RecomputeBonuses()
        {
            if (!unit) return;

            // Passive 0 (Flesh Heap): +4 base Strength + 2 Strength per enemy kill
            float strBonus = 4f + fleshHeapKills * 2f;
            float agiBonus = 0f;
            float intBonus = 0f;
            float flatMana = 0f;
            // Passive 1 (Butcher's Hide): +3 Armor, +8% Magic Resistance
            float armorBonus = 3f;
            float magicResBonus = 8f;

            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var it = items[i];
                    if (it == null || !it.hasItem) continue;
                    strBonus += it.bonusStrength;
                    agiBonus += it.bonusAgility;
                    intBonus += it.bonusIntelligence;
                    flatMana += it.bonusFlatMana;
                    armorBonus += it.bonusArmor;
                }
            }

            unit.bonusStrength = strBonus;
            unit.bonusAgility = agiBonus;
            unit.bonusIntelligence = intBonus;
            unit.bonusFlatMana = flatMana;
            unit.bonusArmor = armorBonus;
            unit.bonusMagicResistancePercent = magicResBonus;
            unit.RecalculateVitalRatios();
        }

        public float EffectiveAbilityDamage(int index)
        {
            if (abilities == null || index < 0 || index >= abilities.Length) return 0f;
            var a = abilities[index];
            if (a.isPassive || a.baseDamage <= 0f) return 0f;
            return a.baseDamage + (unit ? unit.AbilityAndItemDamageBonus : 0f);
        }

        public float EffectiveItemDamage(int index)
        {
            if (items == null || index < 0 || index >= items.Length) return 0f;
            var it = items[index];
            if (!it.hasItem || it.baseDamage <= 0f) return 0f;
            return it.baseDamage + (unit ? unit.AbilityAndItemDamageBonus : 0f);
        }

        public float AbilityCooldownRemaining(int index)
        {
            if (abilities == null || index < 0 || index >= abilities.Length) return 0f;
            if (index == 0 && hook) return hook.CooldownRemaining;
            return Mathf.Max(0f, abilities[index].readyAt - Time.time);
        }

        public float ItemCooldownRemaining(int index)
        {
            if (items == null || index < 0 || index >= items.Length || !items[index].hasItem) return 0f;
            return Mathf.Max(0f, items[index].readyAt - Time.time);
        }

        public bool CanActivateAbility(int index)
        {
            if (!unit || !unit.IsControllable || abilities == null || index < 0 || index >= abilities.Length) return false;
            var a = abilities[index];
            if (a.isPassive) return false;
            if (index == 0 && hook) return hook.IsReady && hook.HasMana;
            return Time.time >= a.readyAt && unit.CurrentMana + 0.001f >= a.manaCost;
        }

        public bool CanActivateItem(int index)
        {
            if (!unit || !unit.IsControllable || items == null || index < 0 || index >= items.Length) return false;
            var it = items[index];
            if (!it.hasItem || it.targeting == SlotTargetingMode.Passive) return false;
            return Time.time >= it.readyAt && unit.CurrentMana + 0.001f >= it.manaCost;
        }

        public bool TriggerInstantOrToggleAbility(int index)
        {
            if (!CanActivateAbility(index)) return false;
            var a = abilities[index];
            if (a.id == "rot")
            {
                a.isToggledOn = !a.isToggledOn;
                a.readyAt = Time.time + a.cooldown;
                if (rotAuraRing) rotAuraRing.enabled = a.isToggledOn;
                return true;
            }
            return false;
        }

        public bool CastPointAbility(int index, Vector3 worldPoint)
        {
            if (!CanActivateAbility(index)) return false;
            if (index == 0 && hook)
                return hook.TryCast(worldPoint);
            return false;
        }

        public bool TriggerInstantItem(int index)
        {
            if (!CanActivateItem(index)) return false;
            var it = items[index];
            if (!unit.SpendMana(it.manaCost)) return false;

            if (it.manaRestore > 0f)
                unit.RestoreMana(it.manaRestore);

            it.readyAt = Time.time + it.cooldown;
            return true;
        }

        public bool CastPointItem(int index, Vector3 worldPoint)
        {
            if (!CanActivateItem(index)) return false;
            var it = items[index];
            if (!unit.SpendMana(it.manaCost)) return false;

            // Overwhelming Blink: leap up to castRange and slam nearby enemies for Physical damage (base + Strength!)
            Vector3 toTarget = worldPoint - transform.position;
            toTarget.y = 0f;
            if (toTarget.magnitude > it.castRange)
                toTarget = toTarget.normalized * it.castRange;

            Vector3 landing = transform.position + toTarget;
            if (GameplayStageLandscape.Instance)
            {
                landing = GameplayStageLandscape.Instance.ClampToPlayableBounds(landing, unit.collisionRadius);
                landing = GameplayStageLandscape.Instance.ResolveTreeAndRockCollisions(landing, transform.position, unit.collisionRadius);
                landing.y = GameplayStageLandscape.Instance.Height(landing.x, landing.z);
            }
            transform.position = landing;
            if (toTarget.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(toTarget.normalized);

            float shockDmg = EffectiveItemDamage(index);
            const float radius = 4.5f;
            var all = GameplayUnit.All;
            for (int i = 0; i < all.Count; i++)
            {
                var other = all[i];
                if (!other || other == unit || !other.IsAlive || other.team == unit.team) continue;
                Vector3 d = other.transform.position - landing;
                d.y = 0f;
                if (d.magnitude <= radius + other.collisionRadius)
                {
                    other.TakeDamage(new DamageInfo(shockDmg, it.damageType, unit, it.title));
                    other.ApplySlow(0.6f, 2.5f);
                }
            }

            it.readyAt = Time.time + it.cooldown;
            return true;
        }

        void Update()
        {
            if (!unit || !unit.IsAlive)
            {
                if (rotAuraRing) rotAuraRing.enabled = false;
                return;
            }

            var rot = abilities != null && abilities.Length > 1 ? abilities[1] : null;
            if (rot != null && rot.isToggledOn)
            {
                UpdateRotRing(rot.castRange);
                rotTickTimer -= Time.deltaTime;
                if (rotTickTimer <= 0f)
                {
                    const float tick = 0.25f;
                    rotTickTimer = tick;
                    float dps = EffectiveAbilityDamage(1);
                    float dmgPerTick = dps * tick;

                    var all = GameplayUnit.All;
                    for (int i = 0; i < all.Count; i++)
                    {
                        var other = all[i];
                        if (!other || other == unit || !other.IsAlive || other.team == unit.team) continue;
                        Vector3 d = other.transform.position - transform.position;
                        d.y = 0f;
                        if (d.magnitude <= rot.castRange + other.collisionRadius)
                        {
                            other.TakeDamage(new DamageInfo(dmgPerTick, DamageType.Magical, unit, rot.title));
                            other.ApplySlow(0.72f, 0.5f);
                        }
                    }
                }
            }
        }

        void CreateRotVisual()
        {
            var go = new GameObject("RotAura");
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            rotAuraRing = go.AddComponent<LineRenderer>();
            var sh = Resources.Load<Shader>("Effects/SelectionRing");
            if (!sh) sh = Shader.Find("Sprites/Default");
            rotMaterial = new Material(sh);
            rotAuraRing.sharedMaterial = rotMaterial;
            rotAuraRing.useWorldSpace = true;
            rotAuraRing.loop = true;
            rotAuraRing.positionCount = 48;
            rotAuraRing.widthMultiplier = 0.16f;
            rotAuraRing.alignment = LineAlignment.TransformZ;
            rotAuraRing.shadowCastingMode = ShadowCastingMode.Off;
            rotAuraRing.startColor = rotAuraRing.endColor = new Color(0.38f, 0.88f, 0.28f, 0.6f);
            rotAuraRing.enabled = false;
        }

        void UpdateRotRing(float radius)
        {
            if (!rotAuraRing) return;
            rotAuraRing.enabled = true;
            float pulse = 1f + Mathf.Sin(Time.time * 6f) * 0.04f;
            float r = radius * pulse;
            Vector3 c = transform.position;
            for (int i = 0; i < rotAuraRing.positionCount; i++)
            {
                float a = i * Mathf.PI * 2f / rotAuraRing.positionCount;
                float wx = c.x + Mathf.Cos(a) * r;
                float wz = c.z + Mathf.Sin(a) * r;
                float wy = GameplayStageLandscape.Instance ? GameplayStageLandscape.Instance.Height(wx, wz) + 0.12f : c.y + 0.12f;
                rotAuraRing.SetPosition(i, new Vector3(wx, wy, wz));
            }
        }
    }
}
