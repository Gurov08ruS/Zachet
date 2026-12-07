using UnityEngine;

namespace Zachet.Gameplay
{
    public sealed class HeroAnimation : MonoBehaviour
    {
        public const string Idle = "Idle";
        public const string Walk = "Walk";
        public const string Run = "Pudge_Run";
        public const string HookStart = "StartHookPudge";
        public const string HookEnd = "EndHookPudge";
        public const string Hooked = "PopadaniePudge";
        public const string AttackSwing = "HookStartPudgeDendy";
        public const string Stun = "Pudge_Stun";
        public const string Death = "Death_HookPudge_pudge1_End_HookPudge";
        public const string Spawn = "Spawn_1";
        public const string Taunt = "Nasmechka";

        public float runThreshold = 2.5f;

        Animator animator;
        string current;
        float lockedUntil;

        void Awake()
        {
            RefreshAnimator();
        }

        public void RefreshAnimator()
        {
            animator = GetComponentInChildren<Animator>();
        }

        public bool HasState(string state) => animator && animator.HasState(0, Animator.StringToHash(state));

        public void Play(string state, float fade = 0.12f)
        {
            if (!animator) RefreshAnimator();
            if (!animator || state == current) return;
            animator.CrossFadeInFixedTime(state, fade);
            current = state;
            lockedUntil = 0f;
        }

        public void PlayAction(string state, float lockSeconds, float fade = 0.08f)
        {
            if (!animator) RefreshAnimator();
            if (!animator) return;
            animator.CrossFadeInFixedTime(state, fade, 0, 0f);
            current = state;
            lockedUntil = Time.time + lockSeconds;
        }

        public void Locomotion(float planarSpeed)
        {
            bool moving = planarSpeed > 0.08f;
            if (!animator) RefreshAnimator();
            if (animator) animator.speed = moving && Time.time >= lockedUntil ? Mathf.Clamp(planarSpeed / 4.6f, 0.75f, 1.45f) : 1f;
            if (!moving && Time.time < lockedUntil) return;
            Play(!moving ? Idle : planarSpeed > runThreshold ? Run : Walk);
        }
    }
}
