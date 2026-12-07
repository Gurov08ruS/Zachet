using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Zachet.Gameplay
{
    /// <summary>
    /// Centralized gameplay hotkeys ensuring movement keys (WASD / Arrow keys)
    /// can never overlap with attack, abilities, items, or UI shortcuts.
    /// </summary>
    public static class GameplayKeybinds
    {
        public static readonly Key[] MovementKeys =
        {
            Key.W, Key.A, Key.S, Key.D,
            Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow
        };

        public static readonly Key AttackKey = Key.F;

        // Actives first (Q, E), optional extra active/utility slots (R, T) - never W!
        public static readonly Key[] AbilityKeys = { Key.Q, Key.E, Key.R, Key.T };

        // Inventory item slots (1..7) - cleanly separated from WASD and abilities
        public static readonly Key[] ItemKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7
        };

        public static readonly Key ShopKey = Key.G;
        public static readonly Key InventoryKey = Key.B;
        public static readonly Key SaveKey = Key.F5;
        public static readonly Key TauntKey = Key.Y;

        public static bool IsMovementKey(Key key)
        {
            for (int i = 0; i < MovementKeys.Length; i++)
            {
                if (MovementKeys[i] == key) return true;
            }
            return false;
        }

        public static Key ResolveSafeKey(Key desired, Key fallback)
        {
            if (desired != Key.None && !IsMovementKey(desired)) return desired;
            if (fallback != Key.None && !IsMovementKey(fallback)) return fallback;
            return Key.None;
        }

        public static Key GetAbilityKey(int index)
        {
            if (index < 0 || index >= AbilityKeys.Length) return Key.None;
            return ResolveSafeKey(AbilityKeys[index], Key.None);
        }

        public static Key GetItemKey(int index)
        {
            if (index < 0 || index >= ItemKeys.Length) return Key.None;
            return ResolveSafeKey(ItemKeys[index], Key.None);
        }

        public static string FormatKeyLabel(Key key) => key switch
        {
            Key.Digit1 => "1",
            Key.Digit2 => "2",
            Key.Digit3 => "3",
            Key.Digit4 => "4",
            Key.Digit5 => "5",
            Key.Digit6 => "6",
            Key.Digit7 => "7",
            Key.Q => "Q",
            Key.E => "E",
            Key.R => "R",
            Key.T => "T",
            Key.F => "F",
            Key.G => "G",
            Key.B => "B",
            Key.Y => "Y",
            Key.F5 => "F5",
            _ => key == Key.None ? "" : key.ToString()
        };

        public static string AbilityLabel(int index) => FormatKeyLabel(GetAbilityKey(index));

        public static string ItemLabel(int index) => FormatKeyLabel(GetItemKey(index));

        public static bool ValidateNoMovementOverlap(out string error)
        {
            var seen = new HashSet<Key>();

            void Check(Key key, string label, ref string err)
            {
                if (err != null) return;
                if (key == Key.None)
                {
                    err = "Missing keybind for " + label;
                    return;
                }
                if (IsMovementKey(key))
                {
                    err = $"Keybind {key} for {label} overlaps with movement keys";
                    return;
                }
                if (!seen.Add(key))
                {
                    err = $"Duplicate keybind {key} on {label}";
                }
            }

            string err = null;
            Check(AttackKey, "Attack", ref err);
            for (int i = 0; i < AbilityKeys.Length; i++)
                Check(GetAbilityKey(i), "Ability_" + i, ref err);
            for (int i = 0; i < ItemKeys.Length; i++)
                Check(GetItemKey(i), "Item_" + i, ref err);
            Check(ShopKey, "Shop", ref err);
            Check(InventoryKey, "Inventory", ref err);
            Check(SaveKey, "Save", ref err);
            Check(TauntKey, "Taunt", ref err);

            error = err;
            return err == null;
        }
    }
}
