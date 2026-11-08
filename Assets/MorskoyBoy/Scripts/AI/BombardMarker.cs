using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Бомбардировка босса: на воде загорается зона поражения (она же видна на РЛС), через несколько секунд
    /// в неё бьёт удар сверху. Зона ставится туда, где корабль окажется, если не сменит курс и ход, —
    /// уйти можно манёвром: под удар попадает корабль, центр которого к удару в круге.
    /// </summary>
    public class BombardMarker : MonoBehaviour
    {
        Vector3 center;
        float radius, damage, delay, t;

        public static void Spawn(Vector3 flatCenter, float radius, float delay, float damage, Ship target)
        {
            var go = new GameObject("BombardMarker");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            var m = go.AddComponent<BombardMarker>();
            m.center = new Vector3(flatCenter.x, 0f, flatCenter.z);
            m.radius = radius;
            m.delay = delay;
            m.damage = damage;
            DangerZone.Circle(m.center, radius, delay, 0.3f, target, true);
        }

        void Update()
        {
            t += Time.deltaTime;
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
