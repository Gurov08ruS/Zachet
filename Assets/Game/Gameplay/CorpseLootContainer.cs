using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zachet.Gameplay
{
    public enum LootEntryKind
    {
        Copper = 0,
        Silver = 1,
        Gold = 2,
        Junk = 3
    }

    [Serializable]
    public sealed class LootEntry
    {
        public LootEntryKind kind;
        public string itemId;
        public string title;
        public int amount;
        public Sprite icon;
        public Color borderColor;
    }

    /// <summary>
    /// Attached to slain enemies so the player sees bright white Warcraft-style sparkles
    /// and can click the corpse to open the Loot Window and take coins or trophies.
    /// </summary>
    public sealed class CorpseLootContainer : MonoBehaviour
    {
        static readonly List<CorpseLootContainer> allContainers = new List<CorpseLootContainer>();
        public static IReadOnlyList<CorpseLootContainer> All => allContainers;

        public string corpseName = "Поверженный враг";
        public float interactRadius = 3.2f;
        public readonly List<LootEntry> entries = new List<LootEntry>();

        public bool IsEmpty => entries.Count == 0;
        public ParticleSystem SparkleParticles { get; private set; }
        public event Action<CorpseLootContainer> Changed;

        ParticleSystem glintParticles;
        Material sparkleMat;
        Texture2D sparkleTex;
        bool emptied;

        void OnEnable()
        {
            if (!allContainers.Contains(this)) allContainers.Add(this);
        }

        void OnDisable()
        {
            allContainers.Remove(this);
        }

        void OnDestroy()
        {
            if (sparkleMat) Destroy(sparkleMat);
            if (sparkleTex) Destroy(sparkleTex);
        }

        public static void ClearAll()
        {
            for (int i = allContainers.Count - 1; i >= 0; i--)
            {
                if (allContainers[i]) Destroy(allContainers[i].gameObject);
            }
            allContainers.Clear();
        }

        public static CorpseLootContainer AttachToCorpse(GameplayUnit corpse, System.Random rng)
        {
            if (!corpse) return null;
            if (rng == null) rng = new System.Random();

            var existing = corpse.GetComponent<CorpseLootContainer>();
            if (existing) return existing;

            var container = corpse.gameObject.AddComponent<CorpseLootContainer>();
            container.corpseName = string.IsNullOrWhiteSpace(corpse.unitName) ? "Поверженный враг" : corpse.unitName;

            if (corpse.isCreep)
            {
                int copper = rng.Next(18, 93);
                int silver = rng.Next(100) < 60 ? rng.Next(1, 4) : 0;
                int gold = rng.Next(100) < 20 ? 1 : 0;

                if (gold > 0) container.AddCurrencyEntry(LootEntryKind.Gold, "Золотая монета", gold);
                if (silver > 0) container.AddCurrencyEntry(LootEntryKind.Silver, "Серебряная монета", silver);
                if (copper > 0) container.AddCurrencyEntry(LootEntryKind.Copper, "Медная монета", copper);

                int junkRolls = rng.Next(100) < 42 ? 2 : 1;
                for (int i = 0; i < junkRolls; i++)
                {
                    var j = LootAndShopCatalog.PickRandomJunk(rng, isCreep: true);
                    if (j != null) container.AddJunkEntry(j, 1);
                }
            }
            else
            {
                int minG = Mathf.Max(8, corpse.goldRewardMin);
                int maxG = Mathf.Max(minG, corpse.goldRewardMax);
                int gold = rng.Next(minG, maxG + 1);
                int silver = rng.Next(15, 89);
                int copper = rng.Next(20, 96);

                container.AddCurrencyEntry(LootEntryKind.Gold, "Золотая монета", gold);
                container.AddCurrencyEntry(LootEntryKind.Silver, "Серебряная монета", silver);
                container.AddCurrencyEntry(LootEntryKind.Copper, "Медная монета", copper);

                int junkRolls = rng.Next(1, 4);
                for (int i = 0; i < junkRolls; i++)
                {
                    var j = LootAndShopCatalog.PickRandomJunk(rng, isCreep: false);
                    if (j != null) container.AddJunkEntry(j, 1);
                }
            }

            container.CreateWhiteSparkles();
            Destroy(corpse.gameObject, 60f);
            return container;
        }

        void AddCurrencyEntry(LootEntryKind kind, string title, int amount)
        {
            if (amount <= 0) return;
            string res = kind switch
            {
                LootEntryKind.Gold => "PudgeWars/Icons/coin_gold",
                LootEntryKind.Silver => "PudgeWars/Icons/coin_silver",
                _ => "PudgeWars/Icons/coin_copper"
            };
            entries.Add(new LootEntry
            {
                kind = kind,
                itemId = kind.ToString().ToLowerInvariant(),
                title = title,
                amount = amount,
                icon = Resources.Load<Sprite>(res),
                borderColor = ItemBorderPalette.GetCurrencyBorderColor(kind)
            });
        }

        void AddJunkEntry(JunkItemDef def, int amount)
        {
            if (def == null || amount <= 0) return;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].kind == LootEntryKind.Junk && entries[i].itemId == def.id)
                {
                    entries[i].amount += amount;
                    return;
                }
            }
            entries.Add(new LootEntry
            {
                kind = LootEntryKind.Junk,
                itemId = def.id,
                title = def.title,
                amount = amount,
                icon = def.Icon,
                borderColor = ItemBorderPalette.GetJunkBorderColor(def)
            });
        }

        public LootEntry TakeEntry(int index, HeroLoadout loadout)
        {
            if (emptied || !loadout || index < 0 || index >= entries.Count) return null;
            var entry = entries[index];
            GrantToLoadout(entry, loadout);
            entries.RemoveAt(index);
            Changed?.Invoke(this);
            if (IsEmpty) OnEmptied();
            return entry;
        }

        public int TakeAll(HeroLoadout loadout)
        {
            if (emptied || !loadout || entries.Count == 0) return 0;
            int taken = entries.Count;
            for (int i = 0; i < entries.Count; i++)
                GrantToLoadout(entries[i], loadout);
            entries.Clear();
            Changed?.Invoke(this);
            OnEmptied();
            return taken;
        }

        static void GrantToLoadout(LootEntry entry, HeroLoadout loadout)
        {
            if (entry == null || !loadout) return;
            switch (entry.kind)
            {
                case LootEntryKind.Gold:
                    loadout.AddCurrency(entry.amount, 0, 0);
                    break;
                case LootEntryKind.Silver:
                    loadout.AddCurrency(0, entry.amount, 0);
                    break;
                case LootEntryKind.Copper:
                    loadout.AddCurrency(0, 0, entry.amount);
                    break;
                case LootEntryKind.Junk:
                    loadout.AddJunk(entry.itemId, entry.amount);
                    break;
            }
        }

        void OnEmptied()
        {
            if (emptied) return;
            emptied = true;
            if (SparkleParticles) SparkleParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (glintParticles) glintParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(gameObject, 2.0f);
        }

        void CreateWhiteSparkles()
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!sh) sh = Shader.Find("Sprites/Default");
            sparkleMat = new Material(sh) { name = "WarcraftLootSparkles (Runtime)" };
            sparkleTex = CreateWhiteSparkleTexture();
            sparkleMat.SetTexture("_BaseMap", sparkleTex);
            sparkleMat.SetTexture("_MainTex", sparkleTex);
            sparkleMat.SetColor("_BaseColor", Color.white);
            sparkleMat.SetFloat("_Surface", 1f);
            sparkleMat.SetFloat("_Blend", 1f);
            sparkleMat.SetOverrideTag("RenderType", "Transparent");
            sparkleMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            sparkleMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            sparkleMat.SetInt("_ZWrite", 0);
            sparkleMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            sparkleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

            SparkleParticles = BuildEmitter("LootSparklesMain", Vector3.up * 0.45f, 0.55f, 24f,
                new ParticleSystem.MinMaxCurve(0.55f, 1.15f),
                new ParticleSystem.MinMaxCurve(0.8f, 1.4f),
                new ParticleSystem.MinMaxCurve(0.14f, 0.28f));

            glintParticles = BuildEmitter("LootSparklesGlints", Vector3.up * 0.75f, 0.42f, 10f,
                new ParticleSystem.MinMaxCurve(0.95f, 1.65f),
                new ParticleSystem.MinMaxCurve(0.65f, 1.15f),
                new ParticleSystem.MinMaxCurve(0.08f, 0.16f));
        }

        ParticleSystem BuildEmitter(string objName, Vector3 localPos, float radius, float rate,
            ParticleSystem.MinMaxCurve speed, ParticleSystem.MinMaxCurve lifetime, ParticleSystem.MinMaxCurve size)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.startSize = size;
            main.startColor = new Color(1f, 1f, 1f, 1f);
            main.gravityModifier = -0.18f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.22f),
                    new GradientAlphaKey(0.95f, 0.65f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = grad;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkleMat;
            r.renderMode = ParticleSystemRenderMode.Billboard;

            ps.Play();
            return ps;
        }

        static Texture2D CreateWhiteSparkleTexture()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            float half = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Clamp01(1f - r);
                    float star = Mathf.Max(0f, 1f - Mathf.Abs(dx) * 3.8f) * Mathf.Max(0f, 1f - Mathf.Abs(dy) * 1.15f)
                               + Mathf.Max(0f, 1f - Mathf.Abs(dy) * 3.8f) * Mathf.Max(0f, 1f - Mathf.Abs(dx) * 1.15f);
                    float a = Mathf.Clamp01(core * core * 0.85f + star * 0.75f * core);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply(false, true);
            return tex;
        }

        public static CorpseLootContainer PickAtScreen(Camera cam, Vector2 screenPos)
        {
            if (!cam) return null;
            Ray ray = cam.ScreenPointToRay(screenPos);
            CorpseLootContainer best = null;
            float bestProj = float.MaxValue;
            for (int i = 0; i < allContainers.Count; i++)
            {
                var c = allContainers[i];
                if (!c || c.IsEmpty) continue;
                Vector3 center = c.transform.position + Vector3.up * 0.55f;
                Vector3 toCenter = center - ray.origin;
                float proj = Vector3.Dot(toCenter, ray.direction);
                if (proj < 0f) continue;
                Vector3 closest = ray.origin + ray.direction * proj;
                if ((closest - center).sqrMagnitude <= 1.25f * 1.25f && proj < bestProj)
                {
                    bestProj = proj;
                    best = c;
                }
            }
            return best;
        }
    }
}
