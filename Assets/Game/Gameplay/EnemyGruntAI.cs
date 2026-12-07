using UnityEngine;

namespace Zachet.Gameplay
{
    public sealed class EnemyGruntAI : MonoBehaviour
    {
        public Vector3 guardPost;
        public float aggroRadius = 10.5f;
        public float leashRadius = 26f;

        GameplayUnit self;
        HeroMotor motor;
        GameplayUnit target;

        void Awake()
        {
            self = GetComponent<GameplayUnit>();
            motor = GetComponent<HeroMotor>();
        }

        void Start()
        {
            if (guardPost.sqrMagnitude < 0.01f)
                guardPost = transform.position;
        }

        void OnEnable()
        {
            GameplayUnit.AnyDamageDealt += OnAnyDamageDealt;
        }

        void OnDisable()
        {
            GameplayUnit.AnyDamageDealt -= OnAnyDamageDealt;
        }

        void OnAnyDamageDealt(GameplayUnit victim, DamageInfo info, float finalDmg)
        {
            if (victim == self && info.attacker && info.attacker.IsAlive && info.attacker.team != self.team)
                target = info.attacker;
        }

        void Update()
        {
            if (Time.timeScale == 0f) return;
            if (!self || !self.IsControllable || !motor) return;

            if (!target || !target.IsAlive)
                target = FindPlayerTarget();

            if (target && target.IsAlive)
            {
                float distFromPost = Vector3.Distance(
                    new Vector3(transform.position.x, 0f, transform.position.z),
                    new Vector3(guardPost.x, 0f, guardPost.z));
                if (distFromPost > leashRadius && Vector3.Distance(transform.position, target.transform.position) > 6f)
                {
                    target = null;
                }
                else
                {
                    Vector3 diff = target.transform.position - transform.position;
                    diff.y = 0f;
                    float attackReach = self.attackRange + self.collisionRadius + target.collisionRadius - 0.1f;
                    if (diff.magnitude <= attackReach)
                    {
                        motor.SetMoveInput(Vector3.zero);
                        self.TryBasicAttack(target);
                    }
                    else
                    {
                        motor.SetMoveInput(diff.normalized);
                    }
                    return;
                }
            }

            Vector3 back = guardPost - transform.position;
            back.y = 0f;
            if (back.magnitude > 1.2f)
                motor.SetMoveInput(back.normalized * 0.7f);
            else
                motor.SetMoveInput(Vector3.zero);
        }

        GameplayUnit FindPlayerTarget()
        {
            var all = GameplayUnit.All;
            GameplayUnit best = null;
            float bestDist = aggroRadius;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || !u.IsAlive || u.team == self.team) continue;
                float d = Vector3.Distance(
                    new Vector3(transform.position.x, 0f, transform.position.z),
                    new Vector3(u.transform.position.x, 0f, u.transform.position.z));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = u;
                }
            }
            return best;
        }
    }
}
