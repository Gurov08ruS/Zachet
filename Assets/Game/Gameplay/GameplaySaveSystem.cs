using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Zachet.Menu;

namespace Zachet.Gameplay
{
    [Serializable]
    public sealed class SavedItemEntry
    {
        public int slotIndex;
        public string itemId;
        public int charges;
    }

    [Serializable]
    public sealed class GameSaveData
    {
        public const int CurrentSaveVersion = 3;
        public int version = CurrentSaveVersion;
        public string savedAtUtc;
        public string heroId;
        public int currentStage = 1;
        public int stageSeed;
        public string biomeName;
        public float currentHealth;
        public float currentMana;
        public int gold;
        public int silver;
        public int copper;
        public int fleshHeapKills;
        public int vitalityUpgradeLevel;
        public int weaponUpgradeLevel;
        public float posX;
        public float posY;
        public float posZ;
        public float rotY;
        public List<SavedItemEntry> items = new List<SavedItemEntry>();
        public List<SavedItemEntry> equipment = new List<SavedItemEntry>();
        public List<JunkStack> junk = new List<JunkStack>();
        public List<string> purchasedShopOffers = new List<string>();
    }

    public static class GameplaySaveSystem
    {
        public const string SaveFileName = "zachet_save.json";

        // Automated verification runs set this to true so tests do not touch user save files.
        public static bool SuppressPersistence;

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, SaveFileName);

        public static bool HasSave(string path = null)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
            return File.Exists(target);
        }

        public static bool TryLoad(out GameSaveData data, string path = null)
        {
            data = null;
            string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
            if (!File.Exists(target)) return false;

            try
            {
                string json = File.ReadAllText(target);
                if (string.IsNullOrWhiteSpace(json)) return false;
                data = JsonUtility.FromJson<GameSaveData>(json);
                return data != null && data.version >= GameSaveData.CurrentSaveVersion && data.currentStage >= 1;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Failed to read save file: " + ex.Message);
                data = null;
                return false;
            }
        }

        public static bool Save(GameSaveData data, string path = null)
        {
            if (data == null) return false;
            string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
            try
            {
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                data.savedAtUtc = DateTime.UtcNow.ToString("o");
                File.WriteAllText(target, JsonUtility.ToJson(data, true));
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Failed to write save file: " + ex.Message);
                return false;
            }
        }

        public static void DeleteSave(string path = null)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
            try
            {
                if (File.Exists(target)) File.Delete(target);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Failed to delete save file: " + ex.Message);
            }
        }

        public static GameSaveData Capture(GameplaySessionController session)
        {
            if (!session || !session.PlayerHero) return null;
            var hero = session.PlayerHero;
            var loadout = hero.GetComponent<HeroLoadout>();
            var stage = session.stageLandscape;

            var data = new GameSaveData
            {
                heroId = RunSelection.Hero ? RunSelection.Hero.id : "warden",
                currentStage = Mathf.Max(1, session.CurrentStage),
                stageSeed = stage ? stage.Seed : 0,
                biomeName = stage && stage.Biome ? stage.Biome.displayName : "",
                currentHealth = hero.IsAlive ? hero.CurrentHealth : hero.MaxHealth,
                currentMana = hero.IsAlive ? hero.CurrentMana : hero.MaxMana,
                gold = loadout ? loadout.Gold : 0,
                silver = loadout ? loadout.Silver : 0,
                copper = loadout ? loadout.Copper : 0,
                fleshHeapKills = loadout ? loadout.FleshHeapKills : 0,
                vitalityUpgradeLevel = loadout ? loadout.VitalityUpgradeLevel : 0,
                weaponUpgradeLevel = loadout ? loadout.WeaponUpgradeLevel : 0,
                posX = hero.transform.position.x,
                posY = hero.transform.position.y,
                posZ = hero.transform.position.z,
                rotY = hero.transform.eulerAngles.y
            };

            if (session.CurrentMerchant != null)
                foreach (var offer in session.CurrentMerchant.offers)
                    if (offer.purchased)
                        data.purchasedShopOffers.Add(offer.itemId);

            if (loadout != null && loadout.items != null)
            {
                for (int i = 0; i < loadout.items.Length; i++)
                {
                    var it = loadout.items[i];
                    if (it == null || !it.hasItem || string.IsNullOrEmpty(it.id)) continue;
                    data.items.Add(new SavedItemEntry
                    {
                        slotIndex = i,
                        itemId = it.id,
                        charges = it.charges
                    });
                }

                for (int i = 0; i < loadout.junkBag.Count; i++)
                {
                    var stack = loadout.junkBag[i];
                    if (stack == null || stack.count <= 0 || string.IsNullOrEmpty(stack.id)) continue;
                    data.junk.Add(new JunkStack { id = stack.id, count = stack.count });
                }

                if (loadout.equipment != null)
                {
                    for (int i = 0; i < loadout.equipment.Length; i++)
                    {
                        var eq = loadout.equipment[i];
                        if (eq == null || !eq.hasItem || string.IsNullOrEmpty(eq.id)) continue;
                        data.equipment.Add(new SavedItemEntry
                        {
                            slotIndex = i,
                            itemId = eq.id,
                            charges = eq.charges
                        });
                    }
                }
            }

            return data;
        }
    }
}
