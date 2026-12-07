using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zachet.Gameplay
{
    public enum JunkCategory
    {
        Beast = 0,
        Undead = 1,
        Metal = 2,
        Relic = 3,
        Cloth = 4
    }

    [Serializable]
    public sealed class JunkItemDef
    {
        public string id;
        public string title;
        public JunkCategory category;
        public int baseSellPrice;
        public Color visualColor;
        public string iconResource;
        public Color borderColor;

        Sprite cachedIcon;
        public Sprite Icon => cachedIcon ? cachedIcon : (cachedIcon = string.IsNullOrEmpty(iconResource) ? null : Resources.Load<Sprite>(iconResource));
    }

    [Serializable]
    public sealed class JunkStack
    {
        public string id;
        public int count;
    }

    public enum ShopUpgrade
    {
        None,
        Vitality,
        Weapon
    }

    [Serializable]
    public sealed class ShopOffer
    {
        public string itemId;
        public string title;
        public string description;
        public int price;
        public string iconResource;
        public bool repeatable;
        public ShopUpgrade upgrade;
        public bool purchased;

        Sprite icon;
        public Sprite Icon => icon ? icon : (icon = Resources.Load<Sprite>(iconResource));

        public string UnavailableReason(HeroLoadout loadout, out int currentPrice)
        {
            int level = loadout.GetShopUpgradeLevel(upgrade);
            currentPrice = price + level * 50;
            if (level >= HeroLoadout.MaxShopUpgradeLevel) return "Макс. уровень";
            if (purchased) return "Куплено";
            if (upgrade == ShopUpgrade.None && loadout.FindItemDestination(itemId, repeatable) < 0)
                return "Сумка полна";
            if (loadout.Gold < currentPrice) return "Мало золота";
            return null;
        }
    }

    public sealed class ShopMerchantState
    {
        public string merchantName;
        public bool acceptsJunk;
        public bool acceptsAllJunk;
        public JunkCategory acceptedCategory;
        public float sellMultiplier = 1f;
        public readonly List<ShopOffer> offers = new List<ShopOffer>();

        public bool CanSellJunk(JunkItemDef def)
        {
            if (def == null || !acceptsJunk) return false;
            return acceptsAllJunk || def.category == acceptedCategory;
        }

        public int GetSellPrice(JunkItemDef def)
        {
            if (!CanSellJunk(def)) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(def.baseSellPrice * sellMultiplier));
        }

        public string DescribeJunkPolicy()
        {
            if (!acceptsJunk)
                return "На этом этапе торговец не скупает трофеи.";
            if (acceptsAllJunk)
                return $"Скупает любые трофеи ({Mathf.RoundToInt(sellMultiplier * 100f)}% цены).";

            string catName = acceptedCategory switch
            {
                JunkCategory.Beast => "клыки, мясо и шкуры зверей",
                JunkCategory.Undead => "кости и останки",
                JunkCategory.Metal => "лом и обломки оружия",
                JunkCategory.Relic => "магические кристаллы и осколки",
                JunkCategory.Cloth => "ткань и лоскуты",
                _ => "трофеи"
            };
            return $"Скупает только {catName} ({Mathf.RoundToInt(sellMultiplier * 100f)}% цены).";
        }
    }

    public static class LootAndShopCatalog
    {
        static readonly JunkItemDef[] JunkDefs =
        {
            new JunkItemDef
            {
                id = "fang",
                title = "Острый клык",
                category = JunkCategory.Beast,
                baseSellPrice = 18,
                visualColor = new Color(0.92f, 0.88f, 0.72f, 1f),
                iconResource = "PudgeWars/Icons/junk_fang",
                borderColor = new Color(0.86f, 0.76f, 0.48f, 1f)
            },
            new JunkItemDef
            {
                id = "pelt",
                title = "Потрёпанная шкура",
                category = JunkCategory.Beast,
                baseSellPrice = 26,
                visualColor = new Color(0.56f, 0.36f, 0.22f, 1f),
                iconResource = "PudgeWars/Icons/junk_pelt",
                borderColor = new Color(0.74f, 0.48f, 0.26f, 1f)
            },
            new JunkItemDef
            {
                id = "cloth",
                title = "Грубая ткань",
                category = JunkCategory.Cloth,
                baseSellPrice = 20,
                visualColor = new Color(0.82f, 0.78f, 0.70f, 1f),
                iconResource = "PudgeWars/Icons/junk_cloth",
                borderColor = new Color(0.72f, 0.75f, 0.82f, 1f)
            },
            new JunkItemDef
            {
                id = "meat",
                title = "Сырое мясо",
                category = JunkCategory.Beast,
                baseSellPrice = 24,
                visualColor = new Color(0.80f, 0.26f, 0.22f, 1f),
                iconResource = "PudgeWars/Icons/junk_meat",
                borderColor = new Color(0.86f, 0.30f, 0.26f, 1f)
            },
            new JunkItemDef
            {
                id = "crystals",
                title = "Магические кристаллы",
                category = JunkCategory.Relic,
                baseSellPrice = 44,
                visualColor = new Color(0.42f, 0.84f, 0.92f, 1f),
                iconResource = "PudgeWars/Icons/junk_crystals",
                borderColor = new Color(0.32f, 0.86f, 0.72f, 1f)
            },
            new JunkItemDef
            {
                id = "bone",
                title = "Треснувшая кость",
                category = JunkCategory.Undead,
                baseSellPrice = 22,
                visualColor = new Color(0.84f, 0.82f, 0.76f, 1f),
                iconResource = "PudgeWars/Icons/junk_bone",
                borderColor = new Color(0.76f, 0.74f, 0.68f, 1f)
            },
            new JunkItemDef
            {
                id = "scrap_blade",
                title = "Обломок клинка",
                category = JunkCategory.Metal,
                baseSellPrice = 32,
                visualColor = new Color(0.58f, 0.64f, 0.70f, 1f),
                iconResource = "PudgeWars/Icons/junk_scrap",
                borderColor = new Color(0.58f, 0.72f, 0.86f, 1f)
            },
            new JunkItemDef
            {
                id = "corruption_shard",
                title = "Осколок искажения",
                category = JunkCategory.Relic,
                baseSellPrice = 44,
                visualColor = new Color(0.54f, 0.32f, 0.84f, 1f),
                iconResource = "PudgeWars/Icons/junk_crystals",
                borderColor = new Color(0.68f, 0.42f, 0.96f, 1f)
            }
        };

        static readonly string[] MerchantNames =
        {
            "Бродячий скупщик",
            "Лавочник тракта",
            "Странствующий оружейник",
            "Костлявый меняла",
            "Алхимик привала"
        };

        static readonly string[] ShopPoolIds =
        {
            "healing_salve",
            "buckler",
            "evasion_talisman",
            "ghost_cloak",
            "armlet_shard",
            "mantle_int",
            "power_treads",
            "skadi_orb"
        };

        public static IReadOnlyList<JunkItemDef> AllJunk => JunkDefs;

        public static JunkItemDef GetJunk(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < JunkDefs.Length; i++)
            {
                if (JunkDefs[i].id == id) return JunkDefs[i];
            }
            return null;
        }

        public static JunkItemDef PickRandomJunk(System.Random rng, bool isCreep)
        {
            if (rng == null) rng = new System.Random();
            if (isCreep)
            {
                int roll = rng.Next(100);
                if (roll < 24) return JunkDefs[0]; // fang
                if (roll < 46) return JunkDefs[1]; // pelt
                if (roll < 68) return JunkDefs[2]; // cloth
                if (roll < 86) return JunkDefs[3]; // meat
                return JunkDefs[5];                // bone
            }
            // Stronger enemies can drop crystals & scrap blades too
            return JunkDefs[rng.Next(JunkDefs.Length - 1)];
        }

        public static ItemSlotData CreateItemById(string id, string hotkey = "")
        {
            switch (id)
            {
                case "ogre_axe":
                    return new ItemSlotData
                    {
                        id = "ogre_axe",
                        title = "Топор огра (+10 Силы)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusStrength = 10f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/ogre_axe")
                    };

                case "overwhelming_blink":
                    return new ItemSlotData
                    {
                        id = "overwhelming_blink",
                        title = "Кровавый скачок",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.PointTarget,
                        damageType = DamageType.Physical,
                        baseDamage = 95f,
                        manaCost = 45f,
                        cooldown = 10f,
                        castRange = 11f,
                        bonusStrength = 6f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/overwhelming_blink")
                    };

                case "arcane_boots":
                    return new ItemSlotData
                    {
                        id = "arcane_boots",
                        title = "Сапоги чародея",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.InstantOrToggle,
                        manaRestore = 175f,
                        cooldown = 16f,
                        bonusFlatMana = 150f,
                        bonusIntelligence = 4f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/arcane_boots")
                    };

                case "sange":
                    return new ItemSlotData
                    {
                        id = "sange",
                        title = "Сандж (+8 Силы, +6 Ловк.)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusStrength = 8f,
                        bonusAgility = 6f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/sange")
                    };

                case "healing_salve":
                    return new ItemSlotData
                    {
                        id = "healing_salve",
                        title = "Зелье лечения (+260 ОЗ)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.InstantOrToggle,
                        healAmount = 260f,
                        cooldown = 4f,
                        isConsumable = true,
                        charges = 2,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/rot_ability")
                    };

                case "buckler":
                    return new ItemSlotData
                    {
                        id = "buckler",
                        title = "Баклер (+4 Брони)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusArmor = 4f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/butcher_hide")
                    };

                case "evasion_talisman":
                    return new ItemSlotData
                    {
                        id = "evasion_talisman",
                        title = "Талисман уклонения (+15% Укл.)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusEvasionPercent = 15f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/quelling_blade")
                    };

                case "ghost_cloak":
                    return new ItemSlotData
                    {
                        id = "ghost_cloak",
                        title = "Призрачный плащ (+22% Укл., +6 Ловк.)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusEvasionPercent = 22f,
                        bonusAgility = 6f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/flesh_heap")
                    };

                case "armlet_shard":
                    return new ItemSlotData
                    {
                        id = "armlet_shard",
                        title = "Осколок Армлета (+12 Силы, +3 Брони)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusStrength = 12f,
                        bonusArmor = 3f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/ogre_axe")
                    };

                case "mantle_int":
                    return new ItemSlotData
                    {
                        id = "mantle_int",
                        title = "Мантия разума (+10 Инт., +100 MP)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusIntelligence = 10f,
                        bonusFlatMana = 100f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/arcane_boots")
                    };

                case "power_treads":
                    return new ItemSlotData
                    {
                        id = "power_treads",
                        title = "Сапоги силы (+8 Силы, +12% Скор.)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusStrength = 8f,
                        bonusMoveSpeedFraction = 0.12f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/arcane_boots")
                    };

                case "skadi_orb":
                    return new ItemSlotData
                    {
                        id = "skadi_orb",
                        title = "Око Скади (+10 ко всем статам)",
                        hotkey = hotkey,
                        hasItem = true,
                        targeting = SlotTargetingMode.Passive,
                        bonusStrength = 10f,
                        bonusAgility = 10f,
                        bonusIntelligence = 10f,
                        icon = Resources.Load<Sprite>("PudgeWars/Icons/sange")
                    };

                default:
                    return null;
            }
        }

        public static ShopOffer CreateOfferDefinition(string itemId) => itemId switch
        {
            "healing_salve" => new ShopOffer
            {
                itemId = "healing_salve",
                title = "Зелье лечения",
                description = "Два заряда. Каждый восстанавливает 260 здоровья.",
                price = 65,
                repeatable = true,
                iconResource = "PudgeWars/Icons/rot_ability"
            },
            "buckler" => new ShopOffer
            {
                itemId = "buckler",
                title = "Баклер",
                description = "+4 к броне (снижает физический урон).",
                price = 110,
                iconResource = "PudgeWars/Icons/butcher_hide"
            },
            "evasion_talisman" => new ShopOffer
            {
                itemId = "evasion_talisman",
                title = "Талисман уклонения",
                description = "+15% шанс уклониться от обычной атаки.",
                price = 145,
                iconResource = "PudgeWars/Icons/quelling_blade"
            },
            "ghost_cloak" => new ShopOffer
            {
                itemId = "ghost_cloak",
                title = "Призрачный плащ",
                description = "+22% к уклонению и +6 к ловкости.",
                price = 240,
                iconResource = "PudgeWars/Icons/flesh_heap"
            },
            "armlet_shard" => new ShopOffer
            {
                itemId = "armlet_shard",
                title = "Осколок Армлета",
                description = "+12 к силе и +3 к броне.",
                price = 210,
                iconResource = "PudgeWars/Icons/ogre_axe"
            },
            "mantle_int" => new ShopOffer
            {
                itemId = "mantle_int",
                title = "Мантия разума",
                description = "+10 к интеллекту и +100 к макс. мане.",
                price = 130,
                iconResource = "PudgeWars/Icons/arcane_boots"
            },
            "power_treads" => new ShopOffer
            {
                itemId = "power_treads",
                title = "Сапоги силы",
                description = "+8 к силе и +12% к скорости бега.",
                price = 150,
                iconResource = "PudgeWars/Icons/arcane_boots"
            },
            "skadi_orb" => new ShopOffer
            {
                itemId = "skadi_orb",
                title = "Око Скади",
                description = "+10 ко всем характеристикам.",
                price = 320,
                iconResource = "PudgeWars/Icons/sange"
            },
            "vitality_upgrade" => new ShopOffer
            {
                itemId = "vitality_upgrade",
                title = "Закалка тела",
                description = "+120 к максимуму здоровья за уровень.",
                price = 100,
                upgrade = ShopUpgrade.Vitality,
                iconResource = "PudgeWars/Icons/pudge_portrait"
            },
            "weapon_upgrade" => new ShopOffer
            {
                itemId = "weapon_upgrade",
                title = "Заточка оружия",
                description = "+12 к урону обычной атаки за уровень.",
                price = 115,
                upgrade = ShopUpgrade.Weapon,
                iconResource = "PudgeWars/Icons/attack_cmd"
            },
            _ => null
        };

        public static ShopMerchantState GenerateMerchant(int stageNumber, int seed)
        {
            var rng = new System.Random(seed ^ (stageNumber * 7919) ^ 0x3A51C);
            var merchant = new ShopMerchantState
            {
                merchantName = MerchantNames[rng.Next(MerchantNames.Length)],
                acceptsJunk = rng.Next(100) < 65,
                acceptsAllJunk = rng.Next(100) < 50,
                acceptedCategory = (JunkCategory)rng.Next(5),
                sellMultiplier = 0.85f + (float)rng.NextDouble() * 0.45f
            };

            var chosen = new List<string> { "healing_salve" };
            string defenseId = rng.Next(2) == 0 ? "evasion_talisman" : "buckler";
            chosen.Add(defenseId);

            var pool = new List<string>(ShopPoolIds);
            pool.Remove("healing_salve");
            pool.Remove(defenseId);
            while (chosen.Count < 4 && pool.Count > 0)
            {
                int idx = rng.Next(pool.Count);
                chosen.Add(pool[idx]);
                pool.RemoveAt(idx);
            }

            chosen.Add("vitality_upgrade");
            chosen.Add("weapon_upgrade");

            for (int i = 0; i < chosen.Count; i++)
            {
                var offer = CreateOfferDefinition(chosen[i]);
                if (offer != null)
                    merchant.offers.Add(offer);
            }

            return merchant;
        }
    }

    public static class ItemBorderPalette
    {
        public static readonly Color Empty = new Color(0.30f, 0.27f, 0.24f, 0.88f);
        public static readonly Color Strength = new Color(0.92f, 0.28f, 0.22f, 1f);
        public static readonly Color Agility = new Color(0.22f, 0.84f, 0.42f, 1f);
        public static readonly Color Intelligence = new Color(0.24f, 0.58f, 1.00f, 1f);
        public static readonly Color AllAttributes = new Color(0.98f, 0.78f, 0.26f, 1f);
        public static readonly Color Consumable = new Color(0.18f, 0.84f, 0.66f, 1f);
        public static readonly Color ArmorDefense = new Color(0.62f, 0.72f, 0.84f, 1f);
        public static readonly Color Copper = new Color(0.82f, 0.48f, 0.24f, 1f);
        public static readonly Color Silver = new Color(0.76f, 0.82f, 0.90f, 1f);
        public static readonly Color Gold = new Color(1.00f, 0.82f, 0.24f, 1f);
        public static readonly Color ActiveSkill = new Color(0.86f, 0.68f, 0.34f, 1f);
        public static readonly Color PassiveSkill = new Color(0.52f, 0.48f, 0.40f, 1f);
        public static readonly Color SelectedHighlight = new Color(0.45f, 1.00f, 0.54f, 1f);

        public static Color GetItemBorderColor(ItemSlotData item)
        {
            if (item == null || !item.hasItem) return Empty;
            if (item.isConsumable) return Consumable;
            if (item.bonusStrength > 0f && item.bonusAgility > 0f && item.bonusIntelligence > 0f)
                return AllAttributes;
            if (item.bonusStrength >= item.bonusAgility && item.bonusStrength >= item.bonusIntelligence && item.bonusStrength > 0f)
                return Strength;
            if (item.bonusAgility > 0f || item.bonusEvasionPercent > 0f)
                return Agility;
            if (item.bonusIntelligence > 0f || item.bonusFlatMana > 0f)
                return Intelligence;
            if (item.bonusArmor > 0f)
                return ArmorDefense;
            return ActiveSkill;
        }

        public static Color GetAbilityBorderColor(AbilitySlotData ability)
        {
            if (ability == null) return Empty;
            return ability.isPassive ? PassiveSkill : ActiveSkill;
        }

        public static Color GetJunkBorderColor(JunkItemDef def)
        {
            if (def == null) return Empty;
            return def.borderColor.a > 0.01f ? def.borderColor : new Color(0.68f, 0.64f, 0.56f, 1f);
        }

        public static Color GetCurrencyBorderColor(LootEntryKind kind) => kind switch
        {
            LootEntryKind.Gold => Gold,
            LootEntryKind.Silver => Silver,
            LootEntryKind.Copper => Copper,
            _ => Empty
        };
    }
}
