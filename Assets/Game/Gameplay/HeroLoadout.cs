using System;
using System.Collections.Generic;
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
        public EquipmentSlotType equipSlot;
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
        [Range(0f, 75f)] public float bonusEvasionPercent;
        public float bonusMoveSpeedFraction;
        public float healAmount;
        public bool isConsumable;
        public int charges;
        public Sprite icon;
        [NonSerialized] public float readyAt;
    }

    /// <summary>
    /// Holds the hero's ordered abilities (ACTIVES first, PASSIVES second), 6 inventory items,
    /// gold currency, and sellable monster junk trophies.
    /// </summary>
    public sealed class HeroLoadout : MonoBehaviour
    {
        public const int AbilitySlotCount = 4; // 2 Actives (Q, E) followed by 2 Passives - never overlaps WASD!
        public const int ItemSlotCount = 7;    // 1..7
        public const int EquipmentSlotCount = 4; // 0:Helmet, 1:Cuirass, 2:Greaves, 3:Boots
        public const int MaxShopUpgradeLevel = 3;

        public AbilitySlotData[] abilities = new AbilitySlotData[AbilitySlotCount];
        public ItemSlotData[] items = new ItemSlotData[ItemSlotCount];
        public ItemSlotData[] equipment = new ItemSlotData[EquipmentSlotCount];
        public readonly List<JunkStack> junkBag = new List<JunkStack>();

        public int Gold { get; private set; } = 120;
        public int Silver { get; private set; }
        public int Copper { get; private set; }
        public int FleshHeapKills => fleshHeapKills;
        public int VitalityUpgradeLevel { get; private set; }
        public int WeaponUpgradeLevel { get; private set; }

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
            VitalityUpgradeLevel = 0;
            WeaponUpgradeLevel = 0;
            // ACTIVES FIRST (slots 0, 1), PASSIVES NEXT (slots 2, 3)
            abilities = new[]
            {
                new AbilitySlotData
                {
                    id = "meat_hook",
                    title = "Мясной хук",
                    hotkey = GameplayKeybinds.AbilityLabel(0),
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
                    hotkey = GameplayKeybinds.AbilityLabel(1),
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

            items = new ItemSlotData[ItemSlotCount];
            for (int i = 0; i < ItemSlotCount; i++)
                items[i] = new ItemSlotData { hotkey = GameplayKeybinds.ItemLabel(i), hasItem = false };

            equipment = new ItemSlotData[EquipmentSlotCount];
            for (int i = 0; i < EquipmentSlotCount; i++)
                equipment[i] = new ItemSlotData { equipSlot = (EquipmentSlotType)(i + 1), hasItem = false };

            RecomputeBonuses();
            if (unit) unit.InitializeVitals();
        }

        public void AddGold(int amount)
        {
            if (amount <= 0) return;
            Gold += amount;
        }

        public void AddCurrency(int gold, int silver, int copper)
        {
            if (copper > 0) Copper += copper;
            if (Copper >= 100)
            {
                Silver += Copper / 100;
                Copper %= 100;
            }
            if (silver > 0) Silver += silver;
            if (Silver >= 100)
            {
                Gold += Silver / 100;
                Silver %= 100;
            }
            if (gold > 0) Gold += gold;
        }

        public void SetCurrency(int gold, int silver, int copper)
        {
            Gold = Mathf.Max(0, gold);
            Silver = Mathf.Clamp(silver, 0, 99);
            Copper = Mathf.Clamp(copper, 0, 99);
        }

        public bool TrySpendGold(int amount)
        {
            if (amount <= 0) return true;
            if (Gold < amount) return false;
            Gold -= amount;
            return true;
        }

        public void SetGold(int amount)
        {
            Gold = Mathf.Max(0, amount);
        }

        public void AddJunk(string junkId, int count = 1)
        {
            if (string.IsNullOrEmpty(junkId) || count <= 0) return;
            for (int i = 0; i < junkBag.Count; i++)
            {
                if (junkBag[i].id == junkId)
                {
                    junkBag[i].count += count;
                    return;
                }
            }
            junkBag.Add(new JunkStack { id = junkId, count = count });
        }

        public int TotalJunkCount()
        {
            int total = 0;
            for (int i = 0; i < junkBag.Count; i++)
            {
                if (junkBag[i] != null && junkBag[i].count > 0) total += junkBag[i].count;
            }
            return total;
        }

        public int SellMatchingJunk(ShopMerchantState merchant, out int soldCount)
        {
            soldCount = 0;
            if (merchant == null || !merchant.acceptsJunk) return 0;
            int earned = 0;
            for (int i = junkBag.Count - 1; i >= 0; i--)
            {
                var stack = junkBag[i];
                if (stack == null || stack.count <= 0)
                {
                    junkBag.RemoveAt(i);
                    continue;
                }
                var def = LootAndShopCatalog.GetJunk(stack.id);
                int unitPrice = merchant.GetSellPrice(def);
                if (unitPrice <= 0) continue;
                earned += unitPrice * stack.count;
                soldCount += stack.count;
                junkBag.RemoveAt(i);
            }
            if (earned > 0) AddGold(earned);
            return earned;
        }

        public int FindItemDestination(string itemId, bool stackable)
        {
            if (items == null) return -1;
            int firstEmpty = -1;
            for (int i = 0; i < items.Length; i++)
            {
                var existing = items[i];
                if (existing == null || !existing.hasItem)
                {
                    if (firstEmpty < 0) firstEmpty = i;
                }
                else if (stackable && existing.isConsumable && existing.id == itemId)
                    return i;
            }
            return firstEmpty;
        }

        public static int EquipmentSlotIndex(EquipmentSlotType slot) => slot switch
        {
            EquipmentSlotType.Helmet => 0,
            EquipmentSlotType.Cuirass => 1,
            EquipmentSlotType.Greaves => 2,
            EquipmentSlotType.Boots => 3,
            _ => -1
        };

        public ItemSlotData GetEquipped(EquipmentSlotType slot)
        {
            int idx = EquipmentSlotIndex(slot);
            if (equipment == null || idx < 0 || idx >= equipment.Length) return null;
            return equipment[idx];
        }

        public bool TryEquipItem(ItemSlotData armor, out ItemSlotData replaced)
        {
            replaced = null;
            if (armor == null || !armor.hasItem) return false;
            int idx = EquipmentSlotIndex(armor.equipSlot);
            if (idx < 0) return false;
            if (equipment == null || equipment.Length != EquipmentSlotCount)
                equipment = new ItemSlotData[EquipmentSlotCount];

            var prev = equipment[idx];
            if (prev != null && prev.hasItem) replaced = prev;
            armor.hotkey = "";
            equipment[idx] = armor;
            RecomputeBonuses();
            return true;
        }

        public bool TryAddItem(ItemSlotData newItem, out int slotIndex)
        {
            slotIndex = -1;
            if (newItem != null && newItem.equipSlot != EquipmentSlotType.None)
                return TryEquipItem(newItem, out _);

            slotIndex = newItem == null ? -1 : FindItemDestination(newItem.id, newItem.isConsumable);
            if (slotIndex < 0) return false;

            var existing = items[slotIndex];
            if (existing != null && existing.hasItem)
                existing.charges += Mathf.Max(1, newItem.charges);
            else
            {
                newItem.hotkey = GameplayKeybinds.ItemLabel(slotIndex);
                items[slotIndex] = newItem;
                RecomputeBonuses();
            }
            return true;
        }

        public int GetShopUpgradeLevel(ShopUpgrade upgrade) => upgrade switch
        {
            ShopUpgrade.Vitality => VitalityUpgradeLevel,
            ShopUpgrade.Weapon => WeaponUpgradeLevel,
            _ => 0
        };

        public bool TryUpgrade(ShopUpgrade upgrade)
        {
            switch (upgrade)
            {
                case ShopUpgrade.Vitality when VitalityUpgradeLevel < MaxShopUpgradeLevel:
                    VitalityUpgradeLevel++;
                    break;
                case ShopUpgrade.Weapon when WeaponUpgradeLevel < MaxShopUpgradeLevel:
                    WeaponUpgradeLevel++;
                    break;
                default:
                    return false;
            }
            RecomputeBonuses();
            return true;
        }

        public void SetFleshHeapKills(int kills)
        {
            fleshHeapKills = Mathf.Max(0, kills);
            if (abilities != null && abilities.Length > 2 && abilities[2] != null)
                abilities[2].stacks = fleshHeapKills;
            RecomputeBonuses();
        }

        public void RestoreFromSave(GameSaveData save)
        {
            if (save == null) return;
            SetCurrency(save.gold, save.silver, save.copper);
            VitalityUpgradeLevel = Mathf.Clamp(save.vitalityUpgradeLevel, 0, MaxShopUpgradeLevel);
            WeaponUpgradeLevel = Mathf.Clamp(save.weaponUpgradeLevel, 0, MaxShopUpgradeLevel);
            SetFleshHeapKills(save.fleshHeapKills);

            for (int i = 0; i < ItemSlotCount; i++)
                items[i] = new ItemSlotData { hotkey = GameplayKeybinds.ItemLabel(i), hasItem = false };

            for (int i = 0; i < EquipmentSlotCount; i++)
                equipment[i] = new ItemSlotData { equipSlot = (EquipmentSlotType)(i + 1), hasItem = false };

            if (save.items != null)
            {
                for (int i = 0; i < save.items.Count; i++)
                {
                    var entry = save.items[i];
                    if (entry == null || entry.slotIndex < 0 || entry.slotIndex >= ItemSlotCount) continue;
                    var created = LootAndShopCatalog.CreateItemById(entry.itemId, GameplayKeybinds.ItemLabel(entry.slotIndex));
                    if (created == null) continue;
                    if (created.isConsumable && entry.charges > 0)
                        created.charges = entry.charges;
                    items[entry.slotIndex] = created;
                }
            }

            if (save.equipment != null)
            {
                for (int i = 0; i < save.equipment.Count; i++)
                {
                    var entry = save.equipment[i];
                    if (entry == null || entry.slotIndex < 0 || entry.slotIndex >= EquipmentSlotCount) continue;
                    var created = LootAndShopCatalog.CreateItemById(entry.itemId);
                    if (created != null && created.equipSlot != EquipmentSlotType.None)
                        equipment[entry.slotIndex] = created;
                }
            }

            junkBag.Clear();
            if (save.junk != null)
            {
                for (int i = 0; i < save.junk.Count; i++)
                {
                    var s = save.junk[i];
                    if (s != null && s.count > 0 && !string.IsNullOrEmpty(s.id))
                        junkBag.Add(new JunkStack { id = s.id, count = s.count });
                }
            }

            RecomputeBonuses();
        }

        void OnAnyUnitKilled(GameplayUnit victim, GameplayUnit killer)
        {
            if (!unit || !unit.IsAlive || !victim) return;
            if (victim.team == unit.team) return;
            float dist = Vector3.Distance(victim.transform.position, unit.transform.position);
            if (killer == unit || dist <= 18f)
            {
                fleshHeapKills++;
                GetComponent<HeroAnimation>()?.PlayAction(HeroAnimation.Taunt, 1.15f, 0.1f, canCancelByMove: true);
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
            // Passive 1 (Butcher's Hide): +3 Armor, +8% Magic Resistance (Evasion stays 0% by default)
            float armorBonus = 3f;
            float magicResBonus = 8f;
            float evasionBonus = 0f;
            float moveSpeedFrac = 0f;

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
                    if (it.bonusEvasionPercent > 0f)
                        evasionBonus = CombatRules.CombineEvasionPercent(evasionBonus, it.bonusEvasionPercent);
                    moveSpeedFrac += it.bonusMoveSpeedFraction;
                }
            }

            if (equipment != null)
            {
                for (int i = 0; i < equipment.Length; i++)
                {
                    var eq = equipment[i];
                    if (eq == null || !eq.hasItem) continue;
                    strBonus += eq.bonusStrength;
                    agiBonus += eq.bonusAgility;
                    intBonus += eq.bonusIntelligence;
                    flatMana += eq.bonusFlatMana;
                    armorBonus += eq.bonusArmor;
                    if (eq.bonusEvasionPercent > 0f)
                        evasionBonus = CombatRules.CombineEvasionPercent(evasionBonus, eq.bonusEvasionPercent);
                    moveSpeedFrac += eq.bonusMoveSpeedFraction;
                }
            }

            unit.bonusStrength = strBonus;
            unit.bonusAgility = agiBonus;
            unit.bonusIntelligence = intBonus;
            unit.bonusFlatHealth = VitalityUpgradeLevel * 120f;
            unit.bonusAttackDamage = WeaponUpgradeLevel * 12f;
            unit.bonusFlatMana = flatMana;
            unit.bonusArmor = armorBonus;
            unit.bonusMagicResistancePercent = magicResBonus;
            unit.bonusEvasionPercent = evasionBonus;
            unit.bonusMoveSpeedFraction = moveSpeedFrac;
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
                GetComponent<HeroAnimation>()?.SetRunVariant(a.isToggledOn ? 1 : 0);
                return true;
            }
            return false;
        }

        public bool CastPointAbility(int index, Vector3 worldPoint)
        {
            if (!CanActivateAbility(index)) return false;
            unit?.CancelBasicAttack();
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
            if (it.healAmount > 0f)
                unit.Heal(it.healAmount);

            it.readyAt = Time.time + it.cooldown;

            if (it.isConsumable)
            {
                it.charges = Mathf.Max(0, it.charges - 1);
                if (it.charges <= 0)
                {
                    items[index] = new ItemSlotData { hotkey = GameplayKeybinds.ItemLabel(index), hasItem = false };
                    RecomputeBonuses();
                }
            }
            return true;
        }

        public bool CastPointItem(int index, Vector3 worldPoint)
        {
            if (!CanActivateItem(index)) return false;
            var it = items[index];
            if (!unit.SpendMana(it.manaCost)) return false;
            unit.CancelBasicAttack();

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
            GetComponent<HeroAnimation>()?.PlayAction(HeroAnimation.HookEndAlt, 0.32f, 0.06f, canCancelByMove: true);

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
                    other.ApplyStun(0.35f);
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
