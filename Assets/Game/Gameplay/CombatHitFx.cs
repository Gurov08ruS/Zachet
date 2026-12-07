using UnityEngine;
using UnityEngine.Rendering;

namespace Zachet.Gameplay
{
    /// <summary>
    /// Lightweight procedural 3D melee slash arc and impact spark burst.
    /// </summary>
    public sealed class CombatHitFx : MonoBehaviour
    {
        LineRenderer arc;
        Material arcMat;
        Material sparkMat;
        Texture2D sparkTex;
        float elapsed;
        const float Duration = 0.18f;

        Vector3 center;
        Vector3 forward;
        Vector3 right;
        float radius;
        float dirSign;

        public static void SpawnMeleeImpact(Vector3 attackerPos, Vector3 targetPos, bool isPlayerAttack, bool evaded, bool isCrit = false)
        {
            Vector3 flatDir = targetPos - attackerPos;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 1e-4f) flatDir = Vector3.forward;
            flatDir.Normalize();

            Vector3 hitPos = Vector3.Lerp(attackerPos, targetPos, 0.65f) + Vector3.up * 1.05f;
            var go = new GameObject("MeleeHitFx");
            var fx = go.AddComponent<CombatHitFx>();
            fx.Init(hitPos, flatDir, isPlayerAttack, evaded, isCrit);
        }

        void Init(Vector3 hitPos, Vector3 flatDir, bool isPlayerAttack, bool evaded, bool isCrit)
        {
            center = hitPos;
            forward = flatDir;
            right = Vector3.Cross(Vector3.up, forward).normalized;
            radius = isCrit ? 1.45f : (isPlayerAttack ? 1.15f : 0.85f);
            dirSign = Random.value > 0.5f ? 1f : -1f;

            var sh = Resources.Load<Shader>("Effects/SelectionRing");
            if (!sh) sh = Shader.Find("Sprites/Default");
            arcMat = new Material(sh);

            arc = gameObject.AddComponent<LineRenderer>();
            arc.sharedMaterial = arcMat;
            arc.useWorldSpace = true;
            arc.loop = false;
            arc.positionCount = 14;
            arc.widthMultiplier = isCrit ? 0.34f : (isPlayerAttack ? 0.24f : 0.16f);
            arc.shadowCastingMode = ShadowCastingMode.Off;
            arc.receiveShadows = false;

            Color c = evaded
                ? new Color(0.75f, 0.90f, 1f, 0.7f)
                : (isCrit
                    ? new Color(1f, 0.26f, 0.20f, 0.98f)
                    : (isPlayerAttack ? new Color(1f, 0.84f, 0.48f, 0.95f) : new Color(0.95f, 0.36f, 0.24f, 0.85f)));
            arc.startColor = new Color(c.r, c.g, c.b, 0.1f);
            arc.endColor = c;

            if (!evaded)
                SpawnSparks(hitPos, isCrit ? new Color(1f, 0.32f, 0.18f, 1f) : (isPlayerAttack ? new Color(1f, 0.86f, 0.52f, 1f) : new Color(1f, 0.42f, 0.28f, 1f)), isCrit ? 18 : 10);

            UpdateArc(0f);
        }

        void SpawnSparks(Vector3 pos, Color col, int burstCount)
        {
            var psObj = new GameObject("Sparks");
            psObj.transform.SetParent(transform, false);
            psObj.transform.position = pos;

            var ps = psObj.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startColor = col;
            main.gravityModifier = 0.6f;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.22f;

            var r = psObj.GetComponent<ParticleSystemRenderer>();
            var pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!pSh) pSh = Shader.Find("Sprites/Default");
            sparkMat = new Material(pSh);
            sparkTex = CreateGlowTexture();
            sparkMat.SetTexture("_BaseMap", sparkTex);
            sparkMat.SetTexture("_MainTex", sparkTex);
            sparkMat.SetColor("_BaseColor", Color.white);
            sparkMat.SetFloat("_Surface", 1f);
            sparkMat.SetFloat("_Blend", 1f);
            sparkMat.SetOverrideTag("RenderType", "Transparent");
            sparkMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            sparkMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            sparkMat.SetInt("_ZWrite", 0);
            sparkMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            sparkMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            r.sharedMaterial = sparkMat;
            ps.Play();
        }

        static Texture2D CreateGlowTexture()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            float half = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    float a = d * d;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply(false, true);
            return tex;
        }

        void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Duration);
            UpdateArc(t);
            if (elapsed >= 0.42f)
                Destroy(gameObject);
        }

        void UpdateArc(float t)
        {
            if (!arc) return;
            if (t >= 1f)
            {
                arc.enabled = false;
                return;
            }
            float sweepStart = -65f * dirSign + t * 55f * dirSign;
            float sweepEnd = sweepStart + 88f * dirSign;
            float alpha = 1f - t * t;
            Color sc = arc.startColor; sc.a = alpha * 0.25f;
            Color ec = arc.endColor; ec.a = alpha;
            arc.startColor = sc;
            arc.endColor = ec;

            int count = arc.positionCount;
            for (int i = 0; i < count; i++)
            {
                float frac = i / (float)(count - 1);
                float deg = Mathf.Lerp(sweepStart, sweepEnd, frac) * Mathf.Deg2Rad;
                Vector3 dir = forward * Mathf.Cos(deg) + right * Mathf.Sin(deg);
                Vector3 pt = center + dir * radius + Vector3.up * ((frac - 0.5f) * 0.22f * dirSign);
                arc.SetPosition(i, pt);
            }
        }

        void OnDestroy()
        {
            if (arcMat) Destroy(arcMat);
            if (sparkMat) Destroy(sparkMat);
            if (sparkTex) Destroy(sparkTex);
        }
    }
}
