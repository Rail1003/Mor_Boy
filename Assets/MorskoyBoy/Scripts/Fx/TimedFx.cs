using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>Простой эффект-заглушка: примитив, который растёт, гаснет и удаляется.</summary>
    public class TimedFx : MonoBehaviour
    {
        float life;
        Vector3 startScale, endScale, velocity;
        Color startColor, endColor;
        Material mat;
        float t;

        public void Init(Vector3 s0, Vector3 s1, Color c0, Color c1, float lifeSeconds, Vector3 vel)
        {
            startScale = s0; endScale = s1; startColor = c0; endColor = c1; life = lifeSeconds; velocity = vel;
            var r = GetComponent<Renderer>();
            if (r != null) { mat = r.material; mat.color = c0; }
            transform.localScale = s0;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            float k = Mathf.Clamp01(t / Mathf.Max(0.01f, life));
            float ease = 1f - (1f - k) * (1f - k);
            transform.localScale = Vector3.LerpUnclamped(startScale, endScale, ease);
            transform.position += velocity * dt;
            if (mat != null) mat.color = Color.Lerp(startColor, endColor, k);
            if (t >= life) Destroy(gameObject);
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }
    }

    /// <summary>Заглушка пожара, пока не собраны эффекты: клубы дыма из примитивов.</summary>
    public class SmokeTrail : MonoBehaviour
    {
        float timer;

        void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f) return;
            timer = 0.6f;
            Vfx.Smoke(transform.position, 9f * transform.lossyScale.x);
        }
    }
}
