using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Zachet.Gameplay
{
    [DefaultExecutionOrder(-10)]
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public float distance = 11.5f;
        public Vector2 distanceLimits = new Vector2(5.5f, 24f);
        public float yaw = 0f;
        public float pitch = 25f;
        public Vector2 pitchLimits = new Vector2(10f, 62f);
        public Vector3 lookOffset = new Vector3(0f, 1.45f, 0f);
        public float positionSmoothTime = 0.08f;
        public float orbitSensitivity = 0.22f;
        public float zoomStep = 1.15f;

        Vector3 smoothedFocus;
        Vector3 focusVelocity;
        float trauma;
        float shakeClock;

        public Vector3 PlanarForward
        {
            get
            {
                Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                fwd.y = 0f;
                return fwd.sqrMagnitude > 1e-5f ? fwd.normalized : Vector3.forward;
            }
        }

        public Vector3 PlanarRight => Vector3.Cross(Vector3.up, PlanarForward).normalized;

        void Start()
        {
            EnsureUnlockedCursor();
            if (target) SnapToTarget();
        }

        void OnEnable() => EnsureUnlockedCursor();

        static void EnsureUnlockedCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void SnapToTarget()
        {
            if (!target) return;
            smoothedFocus = target.position + lookOffset;
            focusVelocity = Vector3.zero;
            ApplyTransform(smoothedFocus);
        }

        public void AddTrauma(float amount)
        {
            trauma = Mathf.Clamp01(trauma + amount);
        }

        void Update()
        {
            EnsureUnlockedCursor();

            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse == null) return;

            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            // Orbit camera while holding Middle Mouse Button or Left Alt + Left/Right drag, keeping cursor unlocked
            bool altHeld = kb != null && kb.leftAltKey.isPressed;
            bool orbiting = mouse.middleButton.isPressed || (altHeld && mouse.leftButton.isPressed);
            if (orbiting)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw = Mathf.Repeat(yaw + delta.x * orbitSensitivity, 360f);
                pitch = Mathf.Clamp(pitch - delta.y * orbitSensitivity, pitchLimits.x, pitchLimits.y);
            }

            if (!overUi)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    float dir = Mathf.Sign(scroll);
                    distance = Mathf.Clamp(distance - dir * zoomStep, distanceLimits.x, distanceLimits.y);
                }
            }
        }

        void LateUpdate()
        {
            if (!target) return;
            Vector3 desiredFocus = target.position + lookOffset;
            smoothedFocus = Vector3.SmoothDamp(smoothedFocus, desiredFocus, ref focusVelocity, positionSmoothTime);
            ApplyTransform(smoothedFocus);
        }

        void ApplyTransform(Vector3 focus)
        {
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 camPos = focus - rot * Vector3.forward * distance;

            if (GameplayStageLandscape.Instance)
            {
                float minGroundY = GameplayStageLandscape.Instance.Height(camPos.x, camPos.z) + 1.35f;
                if (camPos.y < minGroundY)
                    camPos.y = minGroundY;
            }

            Quaternion lookRot = Quaternion.LookRotation((focus - camPos).normalized, Vector3.up);

            if (trauma > 0f)
            {
                trauma = Mathf.Max(0f, trauma - Time.deltaTime * 1.8f);
                shakeClock += Time.deltaTime * 19f;
                float s = trauma * trauma;
                Vector3 jolt = new Vector3(
                    (Mathf.PerlinNoise(11.3f, shakeClock) * 2f - 1f) * 0.28f * s,
                    (Mathf.PerlinNoise(47.9f, shakeClock) * 2f - 1f) * 0.28f * s,
                    0f);
                camPos += lookRot * jolt;
            }

            transform.SetPositionAndRotation(camPos, lookRot);
        }
    }
}
