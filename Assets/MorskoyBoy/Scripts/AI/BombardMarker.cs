using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Бомбардировка босса: на воде загорается кольцо-метка, через несколько секунд в него бьёт удар сверху.
    /// Метка ставится туда, где корабль окажется, если не сменит курс, — уйти можно манёвром.
    /// </summary>
    public class BombardMarker : MonoBehaviour
    {
        const int Segments = 48;

        LineRenderer ring;
        Vector3 center;
        Color color;
        float radius, damage, delay, t;

        public static void Spawn(Vector3 flatCenter, float radius, float delay, float damage, Color color)
        {
            var go = new GameObject("BombardMarker");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            var m = go.AddComponent<BombardMarker>();
            m.center = new Vector3(flatCenter.x, 0f, flatCenter.z);
            m.radius = radius;
            m.delay = delay;
            m.damage = damage;
            m.color = color;
            m.ring = go.AddComponent<LineRenderer>();
            m.ring.useWorldSpace = true;
            m.ring.loop = true;
            m.ring.positionCount = Segments;
            m.ring.sharedMaterial = Vfx.Unlit(Color.white);
            for (int i = 0; i < Segments; i++)
            {
                float a = i * 2f * Mathf.PI / Segments;
                m.ring.SetPosition(i, m.center + new Vector3(Mathf.Cos(a) * radius, 1.5f, Mathf.Sin(a) * radius));
            }
        }

        void Update()
        {
            t += Time.deltaTime;
            // Пульс всё чаще к моменту удара.
            float k = Mathf.Clamp01(t / delay);
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * Mathf.Lerp(6f, 30f, k));
            Color c = Color.Lerp(color, Color.white, pulse * k);
            ring.startColor = c;
            ring.endColor = c;
            ring.startWidth = ring.endWidth = Mathf.Lerp(3f, 8f, k);
            if (t < delay) return;

            Vfx.Explosion(center + Vector3.up * 6f, radius * 1.2f);
            Vfx.Splash(center, radius);
            Sfx.PlayAt(Sfx.BigExplosion, center, 0.9f);
            for (int i = 0; i < World.Fleet.Count; i++)
            {
                Ship s = World.Fleet[i];
                if (s == null || !s.IsAlive || World.SparedByEnemy(s)) continue;
                Vector3 d = s.transform.position - center; d.y = 0f;
                if (d.magnitude > radius) continue;
                s.ApplyDamage(damage, s.AimPosition, Vector3.down, false);
            }
            var player = World.PlayerShip;
            if (player != null && player.IsAlive)
            {
                Vector3 to = center - player.transform.position; to.y = 0f;
                if (to.magnitude < radius * 4f)
                    GameEvents.Raise(MotionEventType.Explosion, player.transform.InverseTransformDirection(to), 1f - to.magnitude / (radius * 4f));
            }
            Destroy(gameObject);
        }
    }
}
