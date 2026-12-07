using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zachet.Gameplay
{
    /// <summary>
    /// Physical 3D loot drop on the ground: gold coins or sellable monster junk (fang, pelt, bone, etc.).
    /// Pops out of slain enemies and is collected automatically when the player walks near or clicks it.
    /// </summary>
    public sealed class WorldLootDrop : MonoBehaviour
    {
        static readonly List<WorldLootDrop> allDrops = new List<WorldLootDrop>();
        public static IReadOnlyList<WorldLootDrop> All => allDrops;
        public static event Action<WorldLootDrop, GameplayUnit> AnyLootPickedUp;

        public bool isGold;
        public int goldAmount;
        public string junkId;
        public string displayTitle;
        public float pickupRadius = 2.25f;

        Vector3 startPos;
        Vector3 landPos;
        float hopElapsed;
        const float HopDuration = 0.38f;
        float bobPhase;
        Transform visualTransform;
        Material runtimeMat;
        Material ringMat;
        LineRenderer glowRing;
        bool collected;

        void OnEnable()
        {
            if (!allDrops.Contains(this)) allDrops.Add(this);
        }

        void OnDisable()
        {
            allDrops.Remove(this);
        }

        void OnDestroy()
        {
            if (runtimeMat) Destroy(runtimeMat);
            if (ringMat) Destroy(ringMat);
        }

        public static void ClearAll()
        {
            for (int i = allDrops.Count - 1; i >= 0; i--)
            {
                if (allDrops[i]) Destroy(allDrops[i].gameObject);
            }
            allDrops.Clear();
        }

        public static WorldLootDrop SpawnGold(Vector3 origin, int amount, System.Random rng)
        {
            if (amount <= 0) return null;
            var go = new GameObject($"Loot_Gold_{amount}");
            var drop = go.AddComponent<WorldLootDrop>();
            drop.isGold = true;
            drop.goldAmount = amount;
            drop.displayTitle = $"{amount} золота";
            drop.SetupVisual(PrimitiveType.Cylinder, new Vector3(0.42f, 0.08f, 0.42f), new Color(0.98f, 0.80f, 0.18f, 1f), origin, rng);
            return drop;
        }

        public static WorldLootDrop SpawnJunk(Vector3 origin, JunkItemDef def, System.Random rng)
        {
            if (def == null) return null;
            var go = new GameObject($"Loot_Junk_{def.id}");
            var drop = go.AddComponent<WorldLootDrop>();
            drop.isGold = false;
            drop.junkId = def.id;
            drop.displayTitle = def.title;

            PrimitiveType shape = def.category switch
            {
                JunkCategory.Beast => PrimitiveType.Capsule,
                JunkCategory.Relic => PrimitiveType.Sphere,
                _ => PrimitiveType.Cube
            };
            Vector3 scale = def.category switch
            {
                JunkCategory.Beast => new Vector3(0.24f, 0.28f, 0.24f),
                JunkCategory.Relic => new Vector3(0.32f, 0.32f, 0.32f),
                _ => new Vector3(0.34f, 0.22f, 0.34f)
            };

            drop.SetupVisual(shape, scale, def.visualColor, origin, rng);
            return drop;
        }

        void SetupVisual(PrimitiveType primitive, Vector3 localScale, Color color, Vector3 origin, System.Random rng)
        {
            if (rng == null) rng = new System.Random();
            float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dist = 1.0f + (float)rng.NextDouble() * 1.25f;
            Vector3 target = origin + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
            if (GameplayStageLandscape.Instance)
            {
                target = GameplayStageLandscape.Instance.ClampToPlayableBounds(target, 0.5f);
                target.y = GameplayStageLandscape.Instance.Height(target.x, target.z);
                origin.y = GameplayStageLandscape.Instance.Height(origin.x, origin.z);
            }

            startPos = origin + Vector3.up * 0.4f;
            landPos = target;
            transform.position = startPos;
            bobPhase = (float)(rng.NextDouble() * Mathf.PI * 2.0);

            var meshObj = GameObject.CreatePrimitive(primitive);
            Destroy(meshObj.GetComponent<Collider>());
            meshObj.name = "LootVisual";
            meshObj.transform.SetParent(transform, false);
            meshObj.transform.localPosition = Vector3.up * 0.35f;
            meshObj.transform.localScale = localScale;
            if (isGold) meshObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            visualTransform = meshObj.transform;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) shader = Shader.Find("Standard");
            runtimeMat = new Material(shader) { name = "LootDrop (Runtime)" };
            runtimeMat.SetColor("_BaseColor", color);
            runtimeMat.SetColor("_Color", color);
            runtimeMat.SetColor("_EmissionColor", color * 0.35f);
            runtimeMat.EnableKeyword("_EMISSION");
            var mr = meshObj.GetComponent<MeshRenderer>();
            if (mr) mr.sharedMaterial = runtimeMat;

            var ringObj = new GameObject("LootRing");
            ringObj.transform.SetParent(transform, false);
            ringObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            glowRing = ringObj.AddComponent<LineRenderer>();
            var ringSh = Resources.Load<Shader>("Effects/SelectionRing");
            if (!ringSh) ringSh = Shader.Find("Sprites/Default");
            ringMat = new Material(ringSh);
            glowRing.sharedMaterial = ringMat;
            glowRing.useWorldSpace = false;
            glowRing.loop = true;
            glowRing.positionCount = 24;
            glowRing.widthMultiplier = 0.06f;
            glowRing.alignment = LineAlignment.TransformZ;
            glowRing.shadowCastingMode = ShadowCastingMode.Off;
            glowRing.receiveShadows = false;
            Color ringCol = isGold ? new Color(1f, 0.86f, 0.24f, 0.78f) : new Color(0.75f, 0.65f, 1f, 0.72f);
            glowRing.startColor = glowRing.endColor = ringCol;
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                glowRing.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.48f, Mathf.Sin(a) * 0.48f, -0.08f));
            }
        }

        void Update()
        {
            if (collected || Time.timeScale == 0f) return;

            if (hopElapsed < HopDuration)
            {
                hopElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(hopElapsed / HopDuration);
                Vector3 pos = Vector3.Lerp(startPos, landPos, t);
                pos.y += Mathf.Sin(t * Mathf.PI) * 1.15f;
                transform.position = pos;
            }
            else
            {
                transform.position = landPos;
            }

            if (visualTransform)
            {
                visualTransform.Rotate(Vector3.up, 110f * Time.deltaTime, Space.World);
                float bob = Mathf.Sin(Time.time * 3.2f + bobPhase) * 0.08f;
                visualTransform.localPosition = new Vector3(0f, 0.36f + bob, 0f);
            }

            if (hopElapsed < 0.2f) return;

            var units = GameplayUnit.All;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (!u || !u.IsAlive || u.team != UnitTeam.Player) continue;
                float dist = Vector2.Distance(
                    new Vector2(u.transform.position.x, u.transform.position.z),
                    new Vector2(transform.position.x, transform.position.z));
                if (dist <= pickupRadius)
                {
                    CollectBy(u);
                    break;
                }
            }
        }

        public bool CollectBy(GameplayUnit collector)
        {
            if (collected || !collector || !collector.IsAlive || collector.team != UnitTeam.Player) return false;
            collected = true;

            if (collector.TryGetComponent<HeroLoadout>(out var loadout))
            {
                if (isGold) loadout.AddGold(goldAmount);
                else loadout.AddJunk(junkId, 1);
            }

            AnyLootPickedUp?.Invoke(this, collector);
            Destroy(gameObject);
            return true;
        }

        public static WorldLootDrop PickAtScreen(Camera cam, Vector2 screenPos)
        {
            if (!cam) return null;
            Ray ray = cam.ScreenPointToRay(screenPos);
            WorldLootDrop best = null;
            float bestProj = float.MaxValue;
            for (int i = 0; i < allDrops.Count; i++)
            {
                var d = allDrops[i];
                if (!d || d.collected) continue;
                Vector3 center = d.transform.position + Vector3.up * 0.35f;
                Vector3 toCenter = center - ray.origin;
                float proj = Vector3.Dot(toCenter, ray.direction);
                if (proj < 0f) continue;
                Vector3 closest = ray.origin + ray.direction * proj;
                if ((closest - center).sqrMagnitude <= 0.85f * 0.85f && proj < bestProj)
                {
                    bestProj = proj;
                    best = d;
                }
            }
            return best;
        }
    }
}
