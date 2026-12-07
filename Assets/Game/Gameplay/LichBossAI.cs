using UnityEngine;
using UnityEngine.Rendering;

namespace Zachet.Gameplay
{
    /// <summary>
    /// AI and frost abilities for the large Король-Лич Boss guarding the Boss Arena.
    /// </summary>
    public sealed class LichBossAI : MonoBehaviour
    {
        public float aggroRadius = 24f;
        public float novaCooldown = 6.5f;
        public float boltCooldown = 4.2f;
        public int stageLevel = 1;
        public Transform visualModel;

        GameplayUnit self;
        HeroMotor motor;
        GameplayUnit target;

        float nextNovaTime;
        float nextBoltTime;

        // Frost Nova telegraph state
        bool novaCharging;
        Vector3 novaCenter;
        float novaTriggerAt;
        const float NovaRadius = 4.2f;
        LineRenderer novaRing;
        LineRenderer auraRing;
        Material ringMat;

        // Frost Bolt projectile state
        bool boltFlying;
        Vector3 boltPos;
        Vector3 boltDir;
        float boltExpireAt;
        GameObject boltOrb;
        Material boltMat;

        void Awake()
        {
            self = GetComponent<GameplayUnit>();
            motor = GetComponent<HeroMotor>();
            CreateFrostVisuals();
        }

        void Start()
        {
            nextNovaTime = Time.time + 2.5f;
            nextBoltTime = Time.time + 1.6f;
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
            pt.range = 16f;
            pt.intensity = 14f;
            pt.shadows = LightShadows.None;
        }

        void Update()
        {
            if (Time.timeScale == 0f) return;

            UpdateFrostBolt();
            UpdateFrostNova();

            if (!self || !self.IsAlive)
            {
                if (auraRing) auraRing.enabled = false;
                if (novaRing) novaRing.enabled = false;
                return;
            }

            if (visualModel)
            {
                float hover = 0.35f + Mathf.Sin(Time.time * 2.4f) * 0.18f;
                visualModel.localPosition = new Vector3(0f, hover, 0f);
            }
            DrawTerrainRing(auraRing, transform.position, self.collisionRadius * 1.85f);

            if (!self.IsControllable) return;

            if (!target || !target.IsAlive)
                target = FindPlayer();

            if (!target)
            {
                if (motor) motor.SetMoveInput(Vector3.zero);
                return;
            }

            Vector3 diff = target.transform.position - transform.position;
            diff.y = 0f;
            float dist = diff.magnitude;

            if (dist > aggroRadius * 1.4f)
            {
                if (motor) motor.SetMoveInput(Vector3.zero);
                return;
            }

            if (motor) motor.TurnToward(diff, Time.deltaTime * 2.2f);

            if (!novaCharging && Time.time >= nextNovaTime && dist <= 18f)
            {
                novaCharging = true;
                novaCenter = target.transform.position;
                novaTriggerAt = Time.time + 1.1f;
                nextNovaTime = Time.time + novaCooldown;
            }

            if (!boltFlying && Time.time >= nextBoltTime && dist > 3.2f && dist <= 22f)
            {
                LaunchFrostBolt(target.transform.position);
                nextBoltTime = Time.time + boltCooldown;
            }

            float attackReach = self.attackRange + self.collisionRadius + target.collisionRadius - 0.1f;
            if (dist <= attackReach)
            {
                if (motor) motor.SetMoveInput(Vector3.zero);
                self.TryBasicAttack(target);
            }
            else if (motor)
            {
                motor.SetMoveInput(diff.normalized);
            }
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

        void LaunchFrostBolt(Vector3 dest)
        {
            Vector3 start = transform.position + Vector3.up * 2.1f;
            Vector3 d = dest - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) d = transform.forward;
            boltDir = d.normalized;
            boltPos = start + boltDir * 1.4f;
            boltFlying = true;
            boltExpireAt = Time.time + 1.8f;

            if (!boltOrb)
            {
                boltOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(boltOrb.GetComponent<Collider>());
                boltOrb.name = "LichFrostBolt";
                boltOrb.transform.localScale = Vector3.one * 0.65f;
                var sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (!sh) sh = Shader.Find("Standard");
                boltMat = new Material(sh);
                boltMat.SetColor("_BaseColor", new Color(0.42f, 0.92f, 1f, 1f));
                boltMat.SetColor("_Color", new Color(0.42f, 0.92f, 1f, 1f));
                boltOrb.GetComponent<MeshRenderer>().sharedMaterial = boltMat;
            }
            boltOrb.SetActive(true);
            boltOrb.transform.position = boltPos;
        }

        void UpdateFrostBolt()
        {
            if (!boltFlying) return;
            boltPos += boltDir * (14f * Time.deltaTime);
            if (GameplayStageLandscape.Instance)
                boltPos.y = GameplayStageLandscape.Instance.Height(boltPos.x, boltPos.z) + 1.35f;
            if (boltOrb) boltOrb.transform.position = boltPos;

            var all = GameplayUnit.All;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || !u.IsAlive || (self && u.team == self.team)) continue;
                float d = Vector2.Distance(new Vector2(u.transform.position.x, u.transform.position.z), new Vector2(boltPos.x, boltPos.z));
                if (d <= u.collisionRadius + 0.75f)
                {
                    u.TakeDamage(new DamageInfo(32f + stageLevel * 6f, DamageType.Magical, self, "Ледяной разряд"));
                    u.ApplySlow(0.72f, 1.5f);
                    EndBolt();
                    return;
                }
            }

            if (Time.time >= boltExpireAt)
                EndBolt();
        }

        void EndBolt()
        {
            boltFlying = false;
            if (boltOrb) boltOrb.SetActive(false);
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
            if (ringMat) Destroy(ringMat);
            if (boltMat) Destroy(boltMat);
            if (boltOrb) Destroy(boltOrb);
        }
    }
}
