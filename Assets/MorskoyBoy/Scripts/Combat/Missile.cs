using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Противокорабельная ракета (пусковые установки «Котора»). Стартует по оси установки, разгоняется,
    /// идёт к точке прицеливания чуть выше неё и в конце пикирует. Прямое попадание — полный урон,
    /// разрыв рядом — половина с затуханием по расстоянию. Цели — противоположная сторона.
    /// </summary>
    public class Missile : MonoBehaviour
    {
        const float Speed = 210f;        // м/с маршевая
        const float Boost = 0.8f;        // с разгона по оси установки
        const float TurnRate = 70f;      // град/с
        const float BlastRadius = 40f;
        const float MaxLife = 25f;

        Team team;
        bool fromPlayer;
        float damage, life;
        Vector3 target, dir;

        public static Missile Spawn(Team team, Vector3 from, Vector3 direction, Vector3 target, float damage, bool fromPlayer)
        {
            var go = new GameObject("Missile");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(direction));
            var body = Vfx.Prim(PrimitiveType.Cylinder, "Body", go.transform, Vector3.zero, new Vector3(0.8f, 3f, 0.8f), Vfx.Unlit(new Color(0.72f, 0.74f, 0.78f, 1f)));
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Vfx.Prim(PrimitiveType.Sphere, "Flame", go.transform, new Vector3(0f, 0f, -3.3f), Vector3.one * 1.6f, Vfx.Unlit(new Color(1f, 0.7f, 0.3f, 1f)));

            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 2.5f;
            trail.startWidth = 1.2f;
            trail.endWidth = 5f;
            trail.sharedMaterial = Vfx.Unlit(Color.white);
            trail.startColor = new Color(0.9f, 0.9f, 0.9f, 0.7f);
            trail.endColor = new Color(0.8f, 0.8f, 0.8f, 0f);

            var m = go.AddComponent<Missile>();
            m.team = team;
            m.fromPlayer = fromPlayer;
            m.damage = damage;
            m.target = target;
            m.dir = direction.normalized;
            return m;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            life += dt;

            Vector3 pos = transform.position;
            float speed = Mathf.Lerp(Speed * 0.4f, Speed, Mathf.Clamp01(life / Boost));
            if (life > Boost * 0.5f)
            {
                // Издалека — чуть выше цели, у цели — прямо в неё.
                float dist = Vector3.Distance(pos, target);
                Vector3 aim = target + Vector3.up * Mathf.Clamp(dist * 0.04f, 0f, 25f);
                dir = Vector3.RotateTowards(dir, (aim - pos).normalized, TurnRate * Mathf.Deg2Rad * dt, 0f);
            }
            Vector3 next = pos + dir * speed * dt;

            // Первые мгновения полёта не проверяем: ракета ещё рядом со своим кораблём.
            if (life > 0.3f)
            {
                RaycastHit hit;
                if (Physics.Linecast(pos, next, out hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    var victim = hit.collider.GetComponentInParent<IDamageable>();
                    if (victim != null && victim.IsAlive && World.CanHit(team, fromPlayer, victim))
                    {
                        Explode(hit.point, victim);
                        return;
                    }
                }
            }

            transform.SetPositionAndRotation(next, Quaternion.LookRotation(dir));
            if (next.y <= Sea.Height(next.x, next.z, Time.time) || Vector3.Distance(next, target) < 6f) Explode(next, null);
            else if (life > MaxLife) Destroy(gameObject);
        }

        void Explode(Vector3 p, IDamageable direct)
        {
            Vfx.Explosion(p, 30f);
            if (p.y < 3f) Vfx.Splash(p, 25f);
            Sfx.PlayAt(Sfx.BigExplosion, p, 0.9f);
            if (direct != null)
            {
                direct.ApplyDamage(damage, p, dir, false);
                World.ReportHit(fromPlayer, direct, damage);
            }

            // Разрыв рядом: половина урона, слабее к краю — всем, кого эта ракета вправе задеть.
            for (int i = 0; i < World.Enemies.Count; i++) Blast(World.Enemies[i], direct, p);
            for (int i = 0; i < World.Fleet.Count; i++) Blast(World.Fleet[i], direct, p);
            Destroy(gameObject);
        }

        void Blast(IDamageable e, IDamageable direct, Vector3 p)
        {
            if (e == null || e == direct || !e.IsAlive || !World.CanHit(team, fromPlayer, e)) return;
            float d = Vector3.Distance(e.AimPosition, p);
            if (d > BlastRadius) return;
            float amount = damage * 0.5f * (1f - d / BlastRadius);
            e.ApplyDamage(amount, p, dir, true);
            World.ReportHit(fromPlayer, e, amount);
        }
    }
}
