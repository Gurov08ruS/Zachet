using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zachet.Gameplay
{
    public sealed class MeatHookAbility : MonoBehaviour
    {
        enum HookState { Ready, Turning, Windup, Flying, Returning }

        [Header("Meat Hook Stats")]
        public float range = 16.5f;
        public float flySpeed = 21f;
        public float pullSpeed = 17f;
        public float returnSpeed = 22f;
        public float castDelay = 0.22f;
        public float cooldown = 5.5f;
        public float manaCost = 110f;
        public float baseDamage = 130f;
        public DamageType damageType = DamageType.Pure;
        public float hitRadius = 0.85f;
        public float headScale = 1.85f;
        public float spinSpeed = 900f;
        public float flightHeight = 1.15f;

        [Header("Visuals & Audio")]
        public Transform hookHead;
        public LineRenderer chain;
        public Transform chainOrigin;
        public Vector3 fallbackOriginOffset = new Vector3(0.4f, 1.15f, 0.5f);
        public AudioSource audioSource;

        AudioClip castClip;
        AudioClip impactClip;
        AudioClip retractStopClip;
        AudioSource chainLoopSource;
        Material runtimeChainMaterial;

        HookState state = HookState.Ready;
        Vector3 direction;
        float timer;
        float traveled;
        float readyAt;
        float spin;
        GameplayUnit self;
        GameplayUnit caughtTarget;
        HeroAnimation anim;
        HeroMotor motor;

        public event Action<GameplayUnit> TargetCaught;

        public bool IsBusy => state != HookState.Ready;
        public bool IsReady => !IsBusy && Time.time >= readyAt;
        public bool HasMana => !self || self.CurrentMana + 0.001f >= manaCost;
        public float CooldownRemaining => IsBusy ? cooldown : Mathf.Max(0f, readyAt - Time.time);

        // Rule: if primary attribute is Strength, +1 damage per Strength to all abilities & items
        public float TotalDamage => baseDamage + (self ? self.AbilityAndItemDamageBonus : 0f);
        public Vector3 AimStart => transform.position + Vector3.up * flightHeight;

        Vector3 HandOrigin => chainOrigin ? chainOrigin.position : transform.TransformPoint(fallbackOriginOffset);

        void Awake()
        {
            self = GetComponent<GameplayUnit>();
            anim = GetComponent<HeroAnimation>();
            motor = GetComponent<HeroMotor>();
            SetupVisualsAndAudio();
        }

        public void SetupVisualsAndAudio()
        {
            if (!chainOrigin)
                chainOrigin = GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "weapon_rt_1");

            if (!hookHead)
            {
                var hookPrefab = Resources.Load<GameObject>("PudgeWars/Hooks/Standart/Hook_Standart");
                if (hookPrefab)
                {
                    var headInstance = Instantiate(hookPrefab);
                    headInstance.name = "MeatHookHead";
                    hookHead = headInstance.transform;
                }
                else
                {
                    var fallback = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(fallback.GetComponent<Collider>());
                    fallback.name = "MeatHookHead";
                    fallback.transform.localScale = Vector3.one * 0.45f;
                    hookHead = fallback.transform;
                }
                hookHead.localScale *= headScale;
            }
            else
            {
                hookHead.SetParent(null, true);
            }

            if (!chain)
            {
                var chainObj = new GameObject("MeatHookChain");
                chain = chainObj.AddComponent<LineRenderer>();
                var chainTex = Resources.Load<Texture2D>("PudgeWars/FX/chain_standart");
                var unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (!unlitShader) unlitShader = Shader.Find("Sprites/Default");
                runtimeChainMaterial = new Material(unlitShader) { name = "HookChain (Runtime)" };
                if (chainTex)
                {
                    chainTex.wrapMode = TextureWrapMode.Repeat;
                    runtimeChainMaterial.SetTexture("_BaseMap", chainTex);
                    runtimeChainMaterial.SetTexture("_MainTex", chainTex);
                    runtimeChainMaterial.SetColor("_BaseColor", Color.white);
                    runtimeChainMaterial.SetFloat("_AlphaClip", 1f);
                    runtimeChainMaterial.SetFloat("_Cutoff", 0.45f);
                    runtimeChainMaterial.EnableKeyword("_ALPHATEST_ON");
                    runtimeChainMaterial.SetFloat("_Cull", 0f);
                    runtimeChainMaterial.renderQueue = (int)RenderQueue.AlphaTest;
                }
                chain.sharedMaterial = runtimeChainMaterial;
                chain.useWorldSpace = true;
                chain.positionCount = 2;
                chain.widthMultiplier = 0.24f;
                chain.textureMode = LineTextureMode.Tile;
                chain.textureScale = new Vector2(1f / 0.48f, 1f);
                chain.alignment = LineAlignment.View;
                chain.shadowCastingMode = ShadowCastingMode.Off;
            }
            else
            {
                chain.transform.SetParent(null, true);
            }

            if (!audioSource)
            {
                audioSource = gameObject.GetComponent<AudioSource>();
                if (!audioSource) audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;
            }
            if (!chainLoopSource)
            {
                chainLoopSource = gameObject.AddComponent<AudioSource>();
                chainLoopSource.playOnAwake = false;
                chainLoopSource.spatialBlend = 0f;
            }

            castClip = Resources.Load<AudioClip>("Audio/Hook/hook_throw");
            impactClip = Resources.Load<AudioClip>("Audio/Hook/hook_impact");
            retractStopClip = Resources.Load<AudioClip>("Audio/Hook/hook_retract_stop");

            SetHookVisible(false);
        }

        void OnDestroy()
        {
            if (caughtTarget) caughtTarget.ReleaseFromHook();
            if (hookHead) Destroy(hookHead.gameObject);
            if (chain) Destroy(chain.gameObject);
            if (runtimeChainMaterial) Destroy(runtimeChainMaterial);
        }

        public Vector3 AimDirection(Vector3 worldPoint)
        {
            Vector3 d = worldPoint - transform.position;
            d.y = 0f;
            return d.sqrMagnitude < 1e-4f ? transform.forward : d.normalized;
        }

        public bool TryCast(Vector3 worldPoint)
        {
            if (!IsReady || !HasMana || (self && !self.IsControllable)) return false;
            direction = AimDirection(worldPoint);
            state = HookState.Turning;
            caughtTarget = null;
            if (motor) motor.SetMoveInput(Vector3.zero);
            return true;
        }

        void Update()
        {
            if (self && !self.IsAlive && state != HookState.Ready)
            {
                CancelHook();
                return;
            }

            switch (state)
            {
                case HookState.Turning:
                    float angleLeft = motor ? motor.TurnToward(direction, Time.deltaTime * 1.35f) : 0f;
                    if (angleLeft <= HeroMotor.FacingTolerance)
                    {
                        anim?.PlayAction(HeroAnimation.HookStart, 4f, 0.05f);
                        state = HookState.Windup;
                        timer = castDelay;
                    }
                    break;

                case HookState.Windup:
                    timer -= Time.deltaTime;
                    if (timer <= 0f) Launch();
                    break;

                case HookState.Flying:
                    FlyStep();
                    break;

                case HookState.Returning:
                    ReturnStep();
                    break;
            }

            if (state == HookState.Flying || state == HookState.Returning)
                UpdateChainPositions();
        }

        void Launch()
        {
            if (self && !self.SpendMana(manaCost))
            {
                state = HookState.Ready;
                anim?.PlayAction(HeroAnimation.HookEnd, 0.4f, 0.08f);
                return;
            }

            Vector3 handRel = HandOrigin - transform.position;
            traveled = Mathf.Clamp(Vector3.Dot(new Vector3(handRel.x, 0f, handRel.z), direction), 0f, range);
            spin = 0f;
            Vector3 launchPos = GroundAdjustedFlightPos(transform.position + direction * traveled);
            hookHead.SetPositionAndRotation(launchPos, Quaternion.LookRotation(direction));
            state = HookState.Flying;
            SetHookVisible(true);
            if (castClip && chainLoopSource)
            {
                chainLoopSource.clip = castClip;
                chainLoopSource.Play();
            }
        }

        void FlyStep()
        {
            float step = Mathf.Min(flySpeed * Time.deltaTime, range - traveled);
            Vector3 prev = hookHead.position;
            traveled += step;
            Vector3 nextPlanar = transform.position + direction * traveled;
            Vector3 nextPos = GroundAdjustedFlightPos(nextPlanar);
            hookHead.position = nextPos;

            spin = Mathf.Repeat(spin + spinSpeed * Time.deltaTime, 360f);
            hookHead.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, spin);

            var hit = SweepUnitHit(prev, nextPos, out Vector3 contact);
            if (hit)
            {
                hookHead.position = GroundAdjustedFlightPos(contact);
                caughtTarget = hit;
                caughtTarget.AttachToHook(this);
                if (impactClip && audioSource) audioSource.PlayOneShot(impactClip);
                TargetCaught?.Invoke(caughtTarget);

                if (self && hit.team != self.team)
                {
                    var dmg = new DamageInfo(TotalDamage, damageType, self, "Мясной хук");
                    hit.TakeDamage(dmg);
                }
                if (!hit.IsAlive)
                    caughtTarget = null;

                state = HookState.Returning;
                return;
            }

            if (traveled >= range)
                state = HookState.Returning;
        }

        void ReturnStep()
        {
            if (caughtTarget && !caughtTarget.IsAlive)
                caughtTarget = null;

            Vector3 origin = HandOrigin;
            Vector3 toOrigin = origin - hookHead.position;
            float dist = toOrigin.magnitude;
            float spd = caughtTarget ? pullSpeed : returnSpeed;
            float step = spd * Time.deltaTime;
            float stopDistance = caughtTarget ? 1.55f : (step + 0.1f);

            if (dist <= stopDistance)
            {
                FinishHook();
                return;
            }

            Vector3 moveDir = toOrigin / Mathf.Max(dist, 0.001f);
            hookHead.position += moveDir * step;
            Vector3 flatDir = new Vector3(toOrigin.x, 0f, toOrigin.z);
            if (flatDir.sqrMagnitude > 0.0001f)
                hookHead.rotation = Quaternion.LookRotation(-flatDir.normalized);

            if (caughtTarget)
                caughtTarget.DragTo(hookHead.position, flatDir.normalized);
        }

        void FinishHook()
        {
            if (caughtTarget)
            {
                Vector3 dropSpot = transform.position + transform.forward * (self ? self.collisionRadius + caughtTarget.collisionRadius + 0.25f : 1.5f);
                caughtTarget.DragTo(dropSpot, -transform.forward);
                caughtTarget.ReleaseFromHook();
                caughtTarget = null;
            }

            SetHookVisible(false);
            if (retractStopClip && audioSource) audioSource.PlayOneShot(retractStopClip);
            state = HookState.Ready;
            readyAt = Time.time + cooldown;
            anim?.PlayAction(HeroAnimation.HookEnd, 0.42f, 0.08f, canCancelByMove: true);
        }

        public void CancelHook()
        {
            if (caughtTarget)
            {
                caughtTarget.ReleaseFromHook();
                caughtTarget = null;
            }
            SetHookVisible(false);
            state = HookState.Ready;
            readyAt = Time.time + cooldown;
        }

        GameplayUnit SweepUnitHit(Vector3 from, Vector3 to, out Vector3 contact)
        {
            GameplayUnit best = null;
            float bestT = float.MaxValue;
            contact = to;
            Vector3 seg = to - from;
            seg.y = 0f;
            float lenSq = seg.sqrMagnitude;

            var units = GameplayUnit.All;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (!u || u == self || !u.IsAlive || u.IsHooked) continue;
                Vector3 rel = u.transform.position - from;
                rel.y = 0f;
                float t = lenSq > 1e-6f ? Mathf.Clamp01(Vector3.Dot(rel, seg) / lenSq) : 0f;
                float r = hitRadius + u.collisionRadius;
                if ((rel - seg * t).sqrMagnitude <= r * r && t < bestT)
                {
                    bestT = t;
                    best = u;
                }
            }

            if (best)
                contact = Vector3.Lerp(from, to, bestT);
            return best;
        }

        Vector3 GroundAdjustedFlightPos(Vector3 planarPos)
        {
            float groundY = GameplayStageLandscape.Instance
                ? GameplayStageLandscape.Instance.Height(planarPos.x, planarPos.z)
                : transform.position.y;
            return new Vector3(planarPos.x, groundY + flightHeight, planarPos.z);
        }

        void UpdateChainPositions()
        {
            if (!chain || !hookHead) return;
            chain.SetPosition(0, HandOrigin);
            chain.SetPosition(1, hookHead.position);
        }

        void SetHookVisible(bool visible)
        {
            if (!visible && chainLoopSource) chainLoopSource.Stop();
            if (hookHead) hookHead.gameObject.SetActive(visible);
            if (chain)
            {
                chain.enabled = visible;
                chain.positionCount = 2;
            }
        }
    }
}
