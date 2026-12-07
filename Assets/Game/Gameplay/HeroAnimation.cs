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
        public const string AttackSwingAlt = "StartHookPudge";
        public const string AttackFollowThrough = "EndHookPudgeDendy";
        public const string Stun = "Pudge_Stun";
        public const string Death = "Death_HookPudge_pudge1_End_HookPudge";
        public const string Defeat = "PorojeniePudge";
        public const string Spawn = "Spawn_1";
        public const string Taunt = "Nasmechka";
        public const string DefaultControllerResource = "PudgeWars/Characters/Pudge/Pudge";

        public float runThreshold = 2.5f;

        static RuntimeAnimatorController cachedPudgeController;
        static Avatar cachedPudgeAvatar;

        Animator animator;
        string current;
        float lockedUntil;
        bool actionUninterruptible;
        float actionPlaybackSpeed = 1f;
        bool isDead;
        int runVariant;

        public RuntimeAnimatorController ActiveController => animator ? animator.runtimeAnimatorController : null;
        public bool IsActionLocked => Time.time < lockedUntil && actionUninterruptible;

        void Awake()
        {
            RefreshAnimator();
        }

        public void RefreshAnimator()
        {
            animator = GetComponentInChildren<Animator>(true);
            if (!animator) return;

            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            bool rebound = false;
            if (!animator.runtimeAnimatorController)
            {
                if (!cachedPudgeController)
                    cachedPudgeController = Resources.Load<RuntimeAnimatorController>(DefaultControllerResource);
                if (cachedPudgeController)
                {
                    animator.runtimeAnimatorController = cachedPudgeController;
                    rebound = true;
                }
            }

            if (!animator.avatar)
            {
                if (!cachedPudgeAvatar)
                    cachedPudgeAvatar = Resources.Load<Avatar>(DefaultControllerResource);
                if (cachedPudgeAvatar)
                {
                    animator.avatar = cachedPudgeAvatar;
                    rebound = true;
                }
            }

            if (rebound)
            {
                animator.Rebind();
                animator.Update(0f);
            }
        }

        public void SetRunVariant(int variant)
        {
            runVariant = Mathf.Clamp(variant, 0, 2);
        }

        public bool HasState(string state) =>
            animator && animator.runtimeAnimatorController && !string.IsNullOrEmpty(state) &&
            animator.HasState(0, Animator.StringToHash(state));

        string ResolveAvailableState(string state)
        {
            if (HasState(state)) return state;
            if ((state == RunAlt1 || state == RunAlt2) && HasState(Run)) return Run;
            if (state == Defeat && HasState(Death)) return Death;
            return null;
        }

        public void Play(string state, float fade = 0.12f)
        {
            if (isDead && state != Death && state != Defeat) return;
            if (!animator || !animator.runtimeAnimatorController) RefreshAnimator();
            string target = ResolveAvailableState(state);
            if (!animator || string.IsNullOrEmpty(target) || target == current) return;
            animator.CrossFadeInFixedTime(target, fade);
            current = target;
            lockedUntil = 0f;
            actionUninterruptible = false;
            actionPlaybackSpeed = 1f;
        }

        public void PlayAction(string state, float lockSeconds, float fade = 0.08f, bool canCancelByMove = false, float playbackSpeed = 1f)
        {
            if (isDead && state != Death && state != Defeat) return;
            if (!animator || !animator.runtimeAnimatorController) RefreshAnimator();
            string target = ResolveAvailableState(state);
            if (!animator || string.IsNullOrEmpty(target)) return;
            actionPlaybackSpeed = Mathf.Clamp(playbackSpeed, 0.4f, 3f);
            animator.speed = actionPlaybackSpeed;
            animator.CrossFadeInFixedTime(target, fade, 0, 0f);
            current = target;
            lockedUntil = Time.time + Mathf.Max(0f, lockSeconds);
            actionUninterruptible = !canCancelByMove;
        }

        public void CancelAction()
        {
            if (isDead || actionUninterruptible) return;
            lockedUntil = 0f;
            actionPlaybackSpeed = 1f;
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
            if (!animator || !animator.runtimeAnimatorController) RefreshAnimator();
            string state = ResolveAvailableState(defeatPose ? Defeat : Death);
            if (!animator || string.IsNullOrEmpty(state)) return;
            animator.speed = 1f;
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
                if (animator) animator.speed = actionPlaybackSpeed;
                return;
            }

            if (animator)
                animator.speed = moving ? Mathf.Clamp(planarSpeed / 4.6f, 0.75f, 1.45f) : 1f;

            string runState = runVariant == 1 ? RunAlt1 : (runVariant == 2 ? RunAlt2 : Run);
            Play(!moving ? Idle : planarSpeed > runThreshold ? runState : Walk);
        }
    }
}
