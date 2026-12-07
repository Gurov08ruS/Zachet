using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zachet.Gameplay
{
    /// <summary>
    /// AI, animations, ranged flying frost basic attacks, Frost Nova, and 10-bounce Chain Frost ultimate
    /// for the large Король-Лич Boss guarding the Boss Fortress.
    /// </summary>
    public sealed class LichBossAI : MonoBehaviour
    {
        public float aggroRadius = 26f;
        public float novaCooldown = 6.8f;
        public float chainFrostCooldown = 12.0f;
        public int stageLevel = 1;
        public Transform visualModel;

        public bool IsChainFrostActive => chainActive;
        public int ChainFrostBouncesRemaining => chainBouncesRemaining;

        GameplayUnit self;
        HeroMotor motor;
        Animator animator;
        GameplayUnit target;

        string idleState;
        string runState;
        string attackState;
        string castState;
        string deathState;
        string currentAnimState;
        float animLockUntil;
        bool deathPlayed;

        float nextBasicAttackTime;
        float nextNovaTime;
        float nextChainFrostTime;

        // Ranged flying basic attack projectile ("Ледяная тычка")
        struct RangedFrostShot
        {
            public GameObject go;
            public Vector3 pos;
            public GameplayUnit target;
            public float speed;
            public float damage;
            public float expireAt;
        }
        readonly List<RangedFrostShot> frostShots = new List<RangedFrostShot>();
        Material frostShotMat;

        // Frost Nova telegraph
        bool novaCharging;
        Vector3 novaCenter;
        float novaTriggerAt;
        const float NovaRadius = 4.2f;
        LineRenderer novaRing;
        LineRenderer auraRing;
        Material ringMat;

        // Chain Frost ultimate (10 bounces!)
        bool chainActive;
        int chainBouncesRemaining;
        Vector3 chainPos;
        Transform chainTargetTransform;
        GameplayUnit chainTargetUnit;
        float chainExpireAt;
        GameObject chainOrb;
        Material chainMat;
        Material chainTrailMat;
        Texture2D trailTex;
        readonly List<GameObject> spawnedSpires = new List<GameObject>();

        void Awake()
        {
            self = GetComponent<GameplayUnit>();
            motor = GetComponent<HeroMotor>();
            CreateFrostVisuals();
        }

        void Start()
        {
            ResolveAnimatorStates();
            nextBasicAttackTime = Time.time + 0.8f;
            nextNovaTime = Time.time + 3.2f;
            nextChainFrostTime = Time.time + 5.5f;
        }

        void ResolveAnimatorStates()
        {
            animator = GetComponentInChildren<Animator>(true);
            if (!animator || !animator.runtimeAnimatorController) return;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var clips = animator.runtimeAnimatorController.animationClips;
            if (clips == null) return;

            for (int i = 0; i < clips.Length; i++)
            {
                string raw = clips[i].name;
                string n = raw.Contains("|") ? raw.Substring(raw.LastIndexOf('|') + 1) : raw;
                n = n.Replace("/", "_").Replace(".", "_");
                if (!animator.HasState(0, Animator.StringToHash(n))) continue;
                string lower = n.ToLowerInvariant();
                if (idleState == null && (lower.Contains("idle") || lower == "background_idle")) idleState = n;
                if (runState == null && lower.Contains("run")) runState = n;
                if (attackState == null && lower.Contains("attack")) attackState = n;
                if (castState == null && (lower.Contains("chain_frost") || lower.Contains("cast_ice"))) castState = n;
                if (deathState == null && lower.Contains("death")) deathState = n;
            }
            if (idleState == null && clips.Length > 0) idleState = clips[0].name;
            if (runState == null) runState = idleState;
            if (attackState == null) attackState = castState ?? idleState;
            if (castState == null) castState = attackState;
            PlayAnim(idleState, 0.05f);
        }

        void PlayAnim(string stateName, float fade = 0.1f, float lockDuration = 0f)
        {
            if (!animator || !animator.runtimeAnimatorController || string.IsNullOrEmpty(stateName)) return;
            if (!animator.HasState(0, Animator.StringToHash(stateName))) return;
            if (lockDuration <= 0f && stateName == currentAnimState) return;
            animator.CrossFadeInFixedTime(stateName, fade, 0, 0f);
            currentAnimState = stateName;
            if (lockDuration > 0f)
                animLockUntil = Time.time + lockDuration;
        }

        void CreateFrostVisuals()
        {
            var sh = Resources.Load<Shader>("Effects/SelectionRing");
            if (!sh) sh = Shader.Find("Sprites/Default");
            ringMat = new Material(sh);

            var auraObj = new GameObject("LichFrostAura");
            auraObj.transform.SetParent(transform, false);
            auraObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            auraRing = auraObj.AddComponent<LineRenderer>();
            auraRing.sharedMaterial = ringMat;
            auraRing.useWorldSpace = true;
            auraRing.loop = true;
            auraRing.positionCount = 48;
            auraRing.widthMultiplier = 0.22f;
            auraRing.alignment = LineAlignment.TransformZ;
            auraRing.shadowCastingMode = ShadowCastingMode.Off;
            auraRing.startColor = auraRing.endColor = new Color(0.32f, 0.82f, 1.0f, 0.72f);

            var novaObj = new GameObject("LichFrostNovaTelegraph");
            novaObj.transform.SetParent(transform, false);
            novaObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            novaRing = novaObj.AddComponent<LineRenderer>();
            novaRing.sharedMaterial = ringMat;
            novaRing.useWorldSpace = true;
            novaRing.loop = true;
            novaRing.positionCount = 48;
            novaRing.widthMultiplier = 0.26f;
            novaRing.alignment = LineAlignment.TransformZ;
            novaRing.shadowCastingMode = ShadowCastingMode.Off;
            novaRing.enabled = false;

            var ptObj = new GameObject("LichFrostLight", typeof(Light));
            ptObj.transform.SetParent(transform, false);
            ptObj.transform.localPosition = new Vector3(0f, 2.8f, 0f);
            var pt = ptObj.GetComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(0.36f, 0.80f, 1.0f);
            pt.range = 18f;
            pt.intensity = 15f;
            pt.shadows = LightShadows.None;
        }

        void Update()
        {
            if (Time.timeScale == 0f) return;

            UpdateRangedFrostShots();
            UpdateFrostNova();
            UpdateChainFrost();

            if (!self || !self.IsAlive)
            {
                if (auraRing) auraRing.enabled = false;
                if (novaRing) novaRing.enabled = false;
                if (!deathPlayed)
                {
                    deathPlayed = true;
                    PlayAnim(deathState, 0.08f, 10f);
                }
                return;
            }

            if (visualModel)
            {
                float hover = 0.25f + Mathf.Sin(Time.time * 2.4f) * 0.14f;
                visualModel.localPosition = new Vector3(0f, hover, 0f);
            }
            DrawTerrainRing(auraRing, transform.position, self.collisionRadius * 1.85f);

            if (!self.IsControllable) return;

            if (!target || !target.IsAlive)
                target = FindPlayer();

            if (!target)
            {
                if (motor) motor.SetMoveInput(Vector3.zero);
                if (Time.time >= animLockUntil) PlayAnim(idleState);
                return;
            }

            Vector3 diff = target.transform.position - transform.position;
            diff.y = 0f;
            float dist = diff.magnitude;

            if (dist > aggroRadius * 1.35f)
            {
                if (motor) motor.SetMoveInput(Vector3.zero);
                if (Time.time >= animLockUntil) PlayAnim(idleState);
                return;
            }

            if (motor) motor.TurnToward(diff, Time.deltaTime * 2.4f);

            // Ultimate: Chain Frost (10 bounces!)
            if (!chainActive && Time.time >= nextChainFrostTime && dist <= 22f)
            {
                CastChainFrostNow();
                nextChainFrostTime = Time.time + chainFrostCooldown;
            }

            // Frost Nova telegraph
            if (!novaCharging && Time.time >= nextNovaTime && dist <= 18f)
            {
                novaCharging = true;
                novaCenter = target.transform.position;
                novaTriggerAt = Time.time + 1.1f;
                nextNovaTime = Time.time + novaCooldown;
                PlayAnim(castState, 0.08f, 0.65f);
            }

            // Ranged flying basic attack ("Ледяная тычка")
            float desiredMin = 7.5f;
            float attackReach = self.attackRange + self.collisionRadius + target.collisionRadius;
            if (dist <= attackReach)
            {
                if (motor)
                {
                    if (dist < desiredMin)
                        motor.SetMoveInput(-diff.normalized * 0.6f);
                    else
                        motor.SetMoveInput(Vector3.zero);
                }

                if (Time.time >= nextBasicAttackTime)
                {
                    nextBasicAttackTime = Time.time + self.AttackInterval;
                    FireRangedFrostShot(target);
                    PlayAnim(attackState, 0.06f, 0.55f);
                }
                else if (Time.time >= animLockUntil)
                {
                    PlayAnim(dist < desiredMin ? runState : idleState);
                }
            }
            else
            {
                if (motor) motor.SetMoveInput(diff.normalized);
                if (Time.time >= animLockUntil) PlayAnim(runState);
            }
        }

        void FireRangedFrostShot(GameplayUnit tgt)
        {
            if (!tgt) return;
            if (!frostShotMat)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                frostShotMat = new Material(sh);
                frostShotMat.SetColor("_BaseColor", new Color(0.56f, 0.94f, 1f, 1f));
                frostShotMat.SetColor("_Color", new Color(0.56f, 0.94f, 1f, 1f));
            }

            Vector3 start = transform.position + Vector3.up * 2.4f + transform.forward * 1.1f;
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(orb.GetComponent<Collider>());
            orb.name = "LichFrostAutoShot";
            orb.transform.position = start;
            orb.transform.localScale = Vector3.one * 0.55f;
            orb.GetComponent<MeshRenderer>().sharedMaterial = frostShotMat;

            frostShots.Add(new RangedFrostShot
            {
                go = orb,
                pos = start,
                target = tgt,
                speed = 16.5f,
                damage = self ? self.BasicAttackDamage : 28f,
                expireAt = Time.time + 2.5f
            });
        }

        void UpdateRangedFrostShots()
        {
            for (int i = frostShots.Count - 1; i >= 0; i--)
            {
                var s = frostShots[i];
                if (!s.go || !s.target || !s.target.IsAlive || Time.time >= s.expireAt)
                {
                    if (s.go) Destroy(s.go);
                    frostShots.RemoveAt(i);
                    continue;
                }

                Vector3 aim = s.target.transform.position + Vector3.up * 1.1f;
                Vector3 to = aim - s.pos;
                float dist = to.magnitude;
                float step = s.speed * Time.deltaTime;
                if (dist <= step + s.target.collisionRadius * 0.8f)
                {
                    s.target.TakeDamage(new DamageInfo(s.damage, DamageType.Physical, self, "Ледяная тычка", canBeEvaded: true));
                    CombatHitFx.SpawnMeleeImpact(s.pos, s.target.transform.position, false, false, false);
                    Destroy(s.go);
                    frostShots.RemoveAt(i);
                }
                else
                {
                    s.pos += (to / Mathf.Max(dist, 1e-4f)) * step;
                    s.go.transform.position = s.pos;
                    frostShots[i] = s;
                }
            }
        }

        public void CastChainFrostNow()
        {
            if (!self || !self.IsAlive) return;
            if (!target || !target.IsAlive) target = FindPlayer();
            if (!target) return;

            EnsureIceSpiresForBounce(target.transform.position);
            PlayAnim(castState, 0.06f, 0.85f);

            chainActive = true;
            chainBouncesRemaining = 10;
            chainPos = transform.position + Vector3.up * 2.8f + transform.forward * 1.2f;
            chainTargetUnit = target;
            chainTargetTransform = target.transform;
            chainExpireAt = Time.time + 16f;

            if (!chainOrb)
            {
                chainOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(chainOrb.GetComponent<Collider>());
                chainOrb.name = "ChainFrostOrb";
                chainOrb.transform.localScale = Vector3.one * 0.95f;
                var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                chainMat = new Material(sh);
                chainMat.SetColor("_BaseColor", new Color(0.45f, 0.96f, 1f, 1f));
                chainMat.SetColor("_Color", new Color(0.45f, 0.96f, 1f, 1f));
                chainOrb.GetComponent<MeshRenderer>().sharedMaterial = chainMat;

                // Bright frost trail particles
                var trailGo = new GameObject("ChainFrostTrail");
                trailGo.transform.SetParent(chainOrb.transform, false);
                var ps = trailGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true;
                main.startLifetime = 0.45f;
                main.startSpeed = 1.2f;
                main.startSize = 0.42f;
                main.startColor = new Color(0.65f, 0.96f, 1f, 0.95f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = ps.emission;
                em.rateOverTime = 36f;
                var r = trailGo.GetComponent<ParticleSystemRenderer>();
                var pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                chainTrailMat = new Material(pSh);
                trailTex = CreateSoftTex();
                chainTrailMat.SetTexture("_BaseMap", trailTex);
                chainTrailMat.SetTexture("_MainTex", trailTex);
                chainTrailMat.SetColor("_BaseColor", Color.white);
                chainTrailMat.SetFloat("_Surface", 1f);
                chainTrailMat.SetFloat("_Blend", 1f);
                chainTrailMat.SetOverrideTag("RenderType", "Transparent");
                chainTrailMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                chainTrailMat.SetInt("_DstBlend", (int)BlendMode.One);
                chainTrailMat.SetInt("_ZWrite", 0);
                chainTrailMat.renderQueue = (int)RenderQueue.Transparent;
                r.sharedMaterial = chainTrailMat;
                ps.Play();
            }
            chainOrb.SetActive(true);
            chainOrb.transform.position = chainPos;
        }

        void EnsureIceSpiresForBounce(Vector3 nearPos)
        {
            for (int i = spawnedSpires.Count - 1; i >= 0; i--)
                if (!spawnedSpires[i]) spawnedSpires.RemoveAt(i);

            if (spawnedSpires.Count >= 2) return;

            var spirePrefab = Resources.Load<GameObject>("Bosses/Lich/IceSpire");
            for (int i = spawnedSpires.Count; i < 2; i++)
            {
                float angle = (i == 0 ? 1f : -1f) * 0.9f;
                Vector3 offset = new Vector3(Mathf.Sin(angle) * 6.5f, 0f, Mathf.Cos(angle) * 5.0f);
                Vector3 p = nearPos + offset;
                if (GameplayStageLandscape.Instance)
                {
                    p = GameplayStageLandscape.Instance.ClampToPlayableBounds(p, 1.2f);
                    p.y = GameplayStageLandscape.Instance.Height(p.x, p.z);
                }

                GameObject spire;
                if (spirePrefab)
                {
                    spire = Instantiate(spirePrefab, p, Quaternion.identity);
                    spire.transform.localScale = Vector3.one * 1.45f;
                }
                else
                {
                    spire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Destroy(spire.GetComponent<Collider>());
                    spire.transform.position = p + Vector3.up * 1.4f;
                    spire.transform.localScale = new Vector3(0.8f, 1.4f, 0.8f);
                }
                spire.name = "LichIceSpireAnchor";
                spawnedSpires.Add(spire);
            }
        }

        void UpdateChainFrost()
        {
            if (!chainActive) return;
            if (!self || !self.IsAlive || Time.time >= chainExpireAt || chainBouncesRemaining <= 0 || !chainTargetTransform)
            {
                EndChainFrost();
                return;
            }

            Vector3 aim = chainTargetTransform.position + Vector3.up * 1.35f;
            Vector3 to = aim - chainPos;
            float dist = to.magnitude;
            float step = 11.5f * Time.deltaTime;
            if (dist <= step + 0.85f)
            {
                // Hit current target!
                if (chainTargetUnit && chainTargetUnit.IsAlive)
                {
                    float dmg = 110f + stageLevel * 22f;
                    chainTargetUnit.TakeDamage(new DamageInfo(dmg, DamageType.Magical, self, "Цепной мороз"));
                    chainTargetUnit.ApplySlow(0.52f, 2.2f);
                }
                CombatHitFx.SpawnMeleeImpact(chainPos, aim, false, false, true);

                chainBouncesRemaining--;
                if (chainBouncesRemaining <= 0 || !FindNextChainTarget(chainTargetTransform, out chainTargetTransform, out chainTargetUnit))
                {
                    EndChainFrost();
                    return;
                }
            }
            else
            {
                chainPos += (to / Mathf.Max(dist, 1e-4f)) * step;
                if (chainOrb)
                {
                    chainOrb.transform.position = chainPos;
                    chainOrb.transform.Rotate(Vector3.up, 260f * Time.deltaTime, Space.World);
                }
            }
        }

        bool FindNextChainTarget(Transform lastTarget, out Transform nextTr, out GameplayUnit nextUnit)
        {
            nextTr = null;
            nextUnit = null;
            float bestDist = 18f;

            // If we just bounced off an Ice Spire, bounce back to the player!
            if (lastTarget && !lastTarget.GetComponent<GameplayUnit>())
            {
                var p = FindPlayer();
                if (p && p.IsAlive && Vector3.Distance(chainPos, p.transform.position) <= bestDist)
                {
                    nextTr = p.transform;
                    nextUnit = p;
                    return true;
                }
            }

            // Otherwise prefer nearest Ice Spire or player unit within 18m
            for (int i = 0; i < spawnedSpires.Count; i++)
            {
                var sp = spawnedSpires[i];
                if (!sp || sp.transform == lastTarget) continue;
                float d = Vector3.Distance(chainPos, sp.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    nextTr = sp.transform;
                    nextUnit = null;
                }
            }

            if (nextTr != null) return true;

            var player = FindPlayer();
            if (player && player.IsAlive && player.transform != lastTarget && Vector3.Distance(chainPos, player.transform.position) <= 18f)
            {
                nextTr = player.transform;
                nextUnit = player;
                return true;
            }
            return false;
        }

        void EndChainFrost()
        {
            chainActive = false;
            chainTargetTransform = null;
            chainTargetUnit = null;
            if (chainOrb) chainOrb.SetActive(false);
        }

        void UpdateFrostNova()
        {
            if (!novaCharging) return;
            if (!self || !self.IsAlive)
            {
                novaCharging = false;
                if (novaRing) novaRing.enabled = false;
                return;
            }

            if (novaRing)
            {
                novaRing.enabled = true;
                float pulse = 1f + Mathf.Sin(Time.time * 16f) * 0.05f;
                novaRing.startColor = novaRing.endColor = new Color(0.45f, 0.92f, 1.0f, 0.92f);
                DrawTerrainRing(novaRing, novaCenter, NovaRadius * pulse);
            }

            if (Time.time < novaTriggerAt) return;

            novaCharging = false;
            if (novaRing) novaRing.enabled = false;

            float dmg = 48f + stageLevel * 10f;
            var all = GameplayUnit.All;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || !u.IsAlive || u.team == self.team) continue;
                float d = Vector2.Distance(new Vector2(u.transform.position.x, u.transform.position.z), new Vector2(novaCenter.x, novaCenter.z));
                if (d <= NovaRadius + u.collisionRadius)
                {
                    u.TakeDamage(new DamageInfo(dmg, DamageType.Magical, self, "Ледяная звезда"));
                    u.ApplySlow(0.60f, 2.2f);
                }
            }
        }

        void DrawTerrainRing(LineRenderer lr, Vector3 center, float radius)
        {
            if (!lr) return;
            var stage = GameplayStageLandscape.Instance;
            int n = lr.positionCount;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                float wx = center.x + Mathf.Cos(a) * radius;
                float wz = center.z + Mathf.Sin(a) * radius;
                float wy = stage ? stage.Height(wx, wz) + 0.14f : center.y + 0.14f;
                lr.SetPosition(i, new Vector3(wx, wy, wz));
            }
        }

        static Texture2D CreateSoftTex()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            float half = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, d * d));
            }
            tex.Apply(false, true);
            return tex;
        }

        GameplayUnit FindPlayer()
        {
            var all = GameplayUnit.All;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (u && u.IsAlive && u.team == UnitTeam.Player) return u;
            }
            return null;
        }

        void OnDestroy()
        {
            for (int i = 0; i < frostShots.Count; i++)
                if (frostShots[i].go) Destroy(frostShots[i].go);
            for (int i = 0; i < spawnedSpires.Count; i++)
                if (spawnedSpires[i]) Destroy(spawnedSpires[i]);
            if (frostShotMat) Destroy(frostShotMat);
            if (ringMat) Destroy(ringMat);
            if (chainMat) Destroy(chainMat);
            if (chainTrailMat) Destroy(chainTrailMat);
            if (trailTex) Destroy(trailTex);
            if (chainOrb) Destroy(chainOrb);
        }
    }
}
