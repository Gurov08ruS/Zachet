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
        public readonly bool canBeEvaded;
        public readonly bool isCrit;

        public DamageInfo(float rawAmount, DamageType type, GameplayUnit attacker, string sourceName = null, bool canBeEvaded = false, bool isCrit = false)
        {
            this.rawAmount = Mathf.Max(0f, rawAmount);
            this.type = type;
            this.attacker = attacker;
            this.sourceName = sourceName;
            this.canBeEvaded = canBeEvaded;
            this.isCrit = isCrit;
        }
    }

    public static class CombatRules
    {
        // Rules specified by user:
        // +22 HP and +0.1 HP regen per 1 Strength
        // +22 Mana, +0.1 Mana regen, +0.125% Magic Resistance per 1 Intelligence
        // +0.2 Armor and +1 Attack Speed per 1 Agility
        // If primary attribute == Strength: +1 damage to ALL abilities and items per 1 Strength
        // Evasion defaults to 0% on all units until granted by items/abilities.
        public const float HpPerStrength = 22f;
        public const float HpRegenPerStrength = 0.1f;

        public const float ManaPerIntelligence = 22f;
        public const float ManaRegenPerIntelligence = 0.1f;
        public const float MagicResistPercentPerIntelligence = 0.125f;

        public const float ArmorPerAgility = 0.2f;
        public const float AttackSpeedPerAgility = 1f;

        public const float AbilityAndItemDamagePerStrength = 1f;
        public const float DefaultEvasionPercent = 0f;
        public const float MaxEvasionPercent = 75f;
        public const float DefaultCritChancePercent = 18f;
        public const float DefaultCritMultiplier = 1.85f;

        public static bool RollCrit(float critChancePercent, float roll01)
        {
            float clamped = Mathf.Clamp(critChancePercent, 0f, 100f);
            if (clamped <= 0.001f) return false;
            return roll01 * 100f < clamped;
        }

        public static float ComputeArmorReductionPercent(float targetArmor)
        {
            if (Mathf.Abs(targetArmor) < 0.0001f) return 0f;
            // Warcraft / Dota armor formula: positive armor reduces damage, negative armor amplifies it.
            return (0.06f * targetArmor) / (1f + 0.06f * Mathf.Abs(targetArmor)) * 100f;
        }

        public static float ComputeArmorDamageMultiplier(float targetArmor)
        {
            float reductionFraction = ComputeArmorReductionPercent(targetArmor) * 0.01f;
            return Mathf.Max(0f, 1f - reductionFraction);
        }

        public static float CombineEvasionPercent(float currentPercent, float addedPercent)
        {
            float a = Mathf.Clamp(currentPercent * 0.01f, 0f, 0.99f);
            float b = Mathf.Clamp(addedPercent * 0.01f, 0f, 0.99f);
            float combined = (1f - (1f - a) * (1f - b)) * 100f;
            return Mathf.Clamp(combined, 0f, MaxEvasionPercent);
        }

        public static bool RollEvaded(float evasionPercent, float roll01)
        {
            float clamped = Mathf.Clamp(evasionPercent, 0f, 100f);
            if (clamped <= 0.001f) return false;
            return roll01 * 100f < clamped;
        }

        public static float ComputeFinalDamage(in DamageInfo info, float targetArmor, float targetMagicResistPercent)
        {
            if (info.rawAmount <= 0f) return 0f;

            switch (info.type)
            {
                case DamageType.Physical:
                    return Mathf.Max(0f, info.rawAmount * ComputeArmorDamageMultiplier(targetArmor));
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
