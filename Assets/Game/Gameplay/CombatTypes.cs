using System;
using UnityEngine;
using Zachet.Menu;

namespace Zachet.Gameplay
{
    public enum DamageType
    {
        Physical = 0,
        Magical = 1,
        Pure = 2
    }

    public enum UnitTeam
    {
        Player = 0,
        Enemy = 1,
        Neutral = 2
    }

    public readonly struct DamageInfo
    {
        public readonly float rawAmount;
        public readonly DamageType type;
        public readonly GameplayUnit attacker;
        public readonly string sourceName;

        public DamageInfo(float rawAmount, DamageType type, GameplayUnit attacker, string sourceName = null)
        {
            this.rawAmount = Mathf.Max(0f, rawAmount);
            this.type = type;
            this.attacker = attacker;
            this.sourceName = sourceName;
        }
    }

    public static class CombatRules
    {
        // Rules specified by user:
        // +22 HP and +0.1 HP regen per 1 Strength
        // +22 Mana, +0.1 Mana regen, +0.125% Magic Resistance per 1 Intelligence
        // +0.2 Armor and +1 Attack Speed per 1 Agility
        // If primary attribute == Strength: +1 damage to ALL abilities and items per 1 Strength
        public const float HpPerStrength = 22f;
        public const float HpRegenPerStrength = 0.1f;

        public const float ManaPerIntelligence = 22f;
        public const float ManaRegenPerIntelligence = 0.1f;
        public const float MagicResistPercentPerIntelligence = 0.125f;

        public const float ArmorPerAgility = 0.2f;
        public const float AttackSpeedPerAgility = 1f;

        public const float AbilityAndItemDamagePerStrength = 1f;

        public static float ComputeFinalDamage(in DamageInfo info, float targetArmor, float targetMagicResistPercent)
        {
            if (info.rawAmount <= 0f) return 0f;

            switch (info.type)
            {
                case DamageType.Physical:
                {
                    // Warcraft / Dota armor formula: each point of positive armor grants +6% EHP
                    float reduction = (0.06f * targetArmor) / (1f + 0.06f * Mathf.Abs(targetArmor));
                    return Mathf.Max(0f, info.rawAmount * (1f - reduction));
                }
                case DamageType.Magical:
                {
                    float mr = Mathf.Clamp(targetMagicResistPercent * 0.01f, -1f, 0.95f);
                    return Mathf.Max(0f, info.rawAmount * (1f - mr));
                }
                case DamageType.Pure:
                default:
                    return info.rawAmount;
            }
        }

        public static string FormatDamageType(DamageType type) => type switch
        {
            DamageType.Physical => "Физический",
            DamageType.Magical => "Магический",
            DamageType.Pure => "Чистый",
            _ => "Урон"
        };

        public static string FormatPrimaryAttribute(HeroPrimaryAttribute attr) => attr switch
        {
            HeroPrimaryAttribute.Strength => "Сила",
            HeroPrimaryAttribute.Agility => "Ловкость",
            HeroPrimaryAttribute.Intelligence => "Интеллект",
            _ => "Сила"
        };
    }
}
