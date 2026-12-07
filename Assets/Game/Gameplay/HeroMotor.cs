using UnityEngine;

namespace Zachet.Gameplay
{
    public sealed class HeroMotor : MonoBehaviour
    {
        public const float FacingTolerance = 14f;

        public float baseMoveSpeed = 5.4f;
        public float turnSpeedDegrees = 720f;
        public float maxClimbSlope = 1.45f;
        public float jumpVelocity = 9.2f;
        public float gravity = 24f;

        Vector3 moveDirection;
        float verticalOffset;
        float verticalVelocity;
        GameplayUnit unit;
        HeroAnimation anim;
        MeatHookAbility hook;

        public float EffectiveMoveSpeed => baseMoveSpeed * (unit ? unit.moveSpeedMultiplier * (1f + unit.bonusMoveSpeedFraction) : 1f);
        public bool CanMove => (!unit || unit.IsControllable) && (!hook || !hook.IsBusy);
        public bool IsGrounded => verticalOffset <= 0.001f;

        void Awake()
        {
            unit = GetComponent<GameplayUnit>();
            anim = GetComponent<HeroAnimation>();
            hook = GetComponent<MeatHookAbility>();
        }

        public void SetMoveInput(Vector3 worldDir)
        {
            worldDir.y = 0f;
            moveDirection = Vector3.ClampMagnitude(worldDir, 1f);
        }

        public float TurnToward(Vector3 direction, float deltaTime)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) return 0f;
            Quaternion targetRot = Quaternion.LookRotation(direction.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeedDegrees * deltaTime);
            return Quaternion.Angle(transform.rotation, targetRot);
        }

        public bool TryJump()
        {
            if (!IsGrounded || !CanMove || (unit && !unit.IsAlive)) return false;
            verticalVelocity = jumpVelocity;
            verticalOffset = 0.02f;
            anim?.PlayAction(HeroAnimation.HookEndAlt, 0.36f, 0.06f, canCancelByMove: true, playbackSpeed: 1.35f);
            return true;
        }

        void Update()
        {
            if (unit && !unit.IsAlive) return;

            if (!IsGrounded || verticalVelocity > 0f)
            {
                verticalOffset += verticalVelocity * Time.deltaTime;
                verticalVelocity -= gravity * Time.deltaTime;
                if (verticalOffset <= 0f)
                {
                    verticalOffset = 0f;
                    verticalVelocity = 0f;
                }
            }

            SnapToGround();

            if (!CanMove)
            {
                anim?.Locomotion(0f);
                return;
            }

            float movedSpeed = 0f;
            if (moveDirection.sqrMagnitude > 1e-4f)
            {
                float angleLeft = TurnToward(moveDirection, Time.deltaTime);
                if (angleLeft <= 65f)
                {
                    float speedFactor = angleLeft <= FacingTolerance ? 1f : Mathf.Lerp(1f, 0.45f, angleLeft / 65f);
                    movedSpeed = Step(moveDirection * speedFactor);
                }
            }

            SeparateUnits(Time.deltaTime);
            SnapToGround();
            if (IsGrounded)
                anim?.Locomotion(movedSpeed);
        }

        float Step(Vector3 dir)
        {
            Vector3 start = transform.position;
            float dist = EffectiveMoveSpeed * dir.magnitude * Time.deltaTime;
            if (dist <= 1e-6f) return 0f;

            Vector3 candidate = start + dir.normalized * dist;
            var stage = GameplayStageLandscape.Instance;
            if (stage)
            {
                candidate = stage.ClampToPlayableBounds(candidate, unit ? unit.collisionRadius : 0.65f);
                candidate = stage.ResolveTreeAndRockCollisions(candidate, start, unit ? unit.collisionRadius : 0.65f);

                float currentH = stage.Height(start.x, start.z);
                float nextH = stage.Height(candidate.x, candidate.z);
                float horizontal = Vector2.Distance(new Vector2(start.x, start.z), new Vector2(candidate.x, candidate.z));
                if (horizontal > 0.001f && (nextH - currentH) / horizontal > maxClimbSlope)
                    return 0f;

                candidate.y = nextH;
            }

            transform.position = candidate;
            Vector3 actual = candidate - start;
            actual.y = 0f;
            return Time.deltaTime > 1e-5f ? actual.magnitude / Time.deltaTime : 0f;
        }

        void SeparateUnits(float dt)
        {
            if (!unit) return;
            Vector3 pos = transform.position;
            Vector3 push = Vector3.zero;
            var list = GameplayUnit.All;
            for (int i = 0; i < list.Count; i++)
            {
                var other = list[i];
                if (!other || other == unit || !other.IsAlive) continue;
                Vector3 d = pos - other.transform.position;
                d.y = 0f;
                float minDist = unit.collisionRadius + other.collisionRadius;
                float len = d.magnitude;
                if (len < minDist && len > 1e-5f)
                    push += (d / len) * ((minDist - len) * 0.5f);
            }
            if (push.sqrMagnitude > 1e-6f)
            {
                pos += Vector3.ClampMagnitude(push, 2.5f * dt);
                transform.position = pos;
            }
        }

        public void SnapToGround()
        {
            var stage = GameplayStageLandscape.Instance;
            if (!stage) return;
            Vector3 p = transform.position;
            p.y = stage.Height(p.x, p.z) + verticalOffset;
            transform.position = p;
        }
    }
}
