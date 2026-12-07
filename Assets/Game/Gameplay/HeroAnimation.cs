using UnityEngine;

namespace Zachet.Gameplay
{
    public sealed class HeroAnimation : MonoBehaviour
    {
        public const string Idle = "Idle";
        public const string Walk = "Walk";
        public const string Run = "Pudge_Run";
        public const string RunAlt1 = "Pudge_Run1";
        public const string RunAlt2 = "Pudge_Run2";
        public const string HookStart = "StartHookPudge";
        public const string HookEnd = "EndHookPudge";
        public const string HookEndAlt = "EndHookPudgeDendy";
        public const string Hooked = "PopadaniePudge";
        public const string AttackSwing = "HookStartPudgeDendy";
        public const string Stun = "Pudge_Stun";
        public const string Death = "Death_HookPudge_pudge1_End_HookPudge";
        public const string Defeat = "PorojeniePudge";
        public const string Spawn = "Spawn_1";
        public const string Taunt = "Nasmechka";

        public float runThreshold = 2.5f;

        Animator animator;
        string current;
        float lockedUntil;
        bool actionUninterruptible;
        bool isDead;
        int runVariant;

        void Awake()
        {
            RefreshAnimator();
        }

        public void RefreshAnimator()
        {
            animator = GetComponentInChildren<Animator>();
        }

        public void SetRunVariant(int variant)
        {
            runVariant = Mathf.Clamp(variant, 0, 2);
        }

        public bool HasState(string state) => animator && animator.HasState(0, Animator.StringToHash(state));

        public void Play(string state, float fade = 0.12f)
        {
            if (isDead && state != Death && state != Defeat) return;
            if (!animator) RefreshAnimator();
            if (!animator || state == current) return;
            animator.CrossFadeInFixedTime(state, fade);
            current = state;
            lockedUntil = 0f;
            actionUninterruptible = false;
        }

        public void PlayAction(string state, float lockSeconds, float fade = 0.08f, bool canCancelByMove = false)
        {
            if (isDead && state != Death && state != Defeat) return;
            if (!animator) RefreshAnimator();
            if (!animator) return;
            animator.speed = 1f;
            animator.CrossFadeInFixedTime(state, fade, 0, 0f);
            current = state;
            lockedUntil = Time.time + Mathf.Max(0f, lockSeconds);
            actionUninterruptible = !canCancelByMove;
        }

        public void PlayHitReaction()
        {
            if (isDead || (actionUninterruptible && Time.time < lockedUntil)) return;
            PlayAction(Hooked, 0.24f, 0.05f, canCancelByMove: true);
        }

        public void PlayDeath(bool defeatPose = false)
        {
            isDead = true;
            actionUninterruptible = true;
            lockedUntil = float.MaxValue;
            if (!animator) RefreshAnimator();
            if (!animator) return;
            animator.speed = 1f;
            string state = defeatPose && HasState(Defeat) ? Defeat : Death;
            animator.CrossFadeInFixedTime(state, 0.08f, 0, 0f);
            current = state;
        }

        public void ResetDeath()
        {
            isDead = false;
            actionUninterruptible = false;
            lockedUntil = 0f;
            current = null;
            Play(Idle, 0.05f);
        }

        public void Locomotion(float planarSpeed)
        {
            if (isDead) return;
            if (!animator) RefreshAnimator();
            bool moving = planarSpeed > 0.08f;
            if (Time.time < lockedUntil && (actionUninterruptible || !moving))
            {
                if (animator) animator.speed = 1f;
                return;
            }

            if (animator)
                animator.speed = moving ? Mathf.Clamp(planarSpeed / 4.6f, 0.75f, 1.45f) : 1f;

            string runState = runVariant == 1 ? RunAlt1 : (runVariant == 2 ? RunAlt2 : Run);
            Play(!moving ? Idle : planarSpeed > runThreshold ? runState : Walk);
        }
    }
}
