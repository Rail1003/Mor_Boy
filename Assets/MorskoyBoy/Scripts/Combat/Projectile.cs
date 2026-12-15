using UnityEngine;

namespace MorskoyBoy
{
    public class Projectile : MonoBehaviour
    {
        Team team;
        bool fromPlayer;   // Снаряд игрока
        bool bolt;   // Сгусток
        float damage;
        float gravity;
        float life;
        Vector3 vel;

        public static Projectile Spawn(Team team, Vector3 from, Vector3 target, float speed, float gravity, float damage, float size, Color color, bool fromPlayer = false)
        {
            var go = Vfx.Prim(PrimitiveType.Sphere, "Projectile", World.Root, from, Vector3.one * size, Vfx.Unlit(color));
            var p = go.AddComponent<Projectile>();
            p.team = team;
            p.fromPlayer = fromPlayer;
            p.bolt = size > 3f;
            p.damage = damage;
            p.gravity = gravity;

            Vector3 flat = target - from;
            flat.y = 0f;
            float flightTime = Mathf.Max(0.8f, flat.magnitude / speed);
            p.vel = (target - from) / flightTime + Vector3.up * (0.5f * gravity * flightTime);

            var trail = go.AddComponent<TrailRenderer>();
            trail.time = p.bolt ? 1.2f : 0.5f;
            trail.startWidth = size;
            trail.endWidth = 0f;
            trail.sharedMaterial = Vfx.Unlit(Color.white);
            trail.startColor = color;
            trail.endColor = new Color(color.r, color.g, color.b, 0f);
            return p;
        }

        public static float LobGravity(Vector3 from, Vector3 target, float speed, float descentDeg, float minGravity)
        {
            Vector3 flat = target - from;
            flat.y = 0f;
            float t = Mathf.Max(0.8f, flat.magnitude / speed);
            float vh = flat.magnitude / t;
            float g = 2f * ((target.y - from.y) / t + Mathf.Tan(descentDeg * Mathf.Deg2Rad) * vh) / t;
            return Mathf.Max(minGravity, g);
        }

        public static float FlightTime(Vector3 from, Vector3 target, float speed)
        {
            Vector3 flat = target - from;
            flat.y = 0f;
            return Mathf.Max(0.8f, flat.magnitude / speed);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            life += dt;

            Vector3 prev = transform.position;
            vel.y -= gravity * dt;
            Vector3 pos = prev + vel * dt;

            if (life > 0.3f)
            {
                RaycastHit hit;
                if (Physics.Linecast(prev, pos, out hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    var target = hit.collider.GetComponentInParent<IDamageable>();
                    if (target != null && target.IsAlive && World.CanHit(team, fromPlayer, target))
                    {
                        target.ApplyDamage(damage, hit.point, vel.normalized, false);
                        World.ReportHit(fromPlayer, target, damage);
                        Destroy(gameObject);
                        return;
                    }
                }
            }

            transform.position = pos;

            if (pos.y <= Sea.Height(pos.x, pos.z, Time.time) - 0.5f)
            {
                OnSplash(pos);
                Destroy(gameObject);
            }
            else if (life > 45f)
            {
                Destroy(gameObject);
            }
        }

        void OnSplash(Vector3 pos)
        {
            Vfx.Splash(pos, bolt ? 22f : 10f);

            var player = World.PlayerShip;
            if (player == null || !player.IsAlive) return;
            Vector3 to = pos - player.transform.position;
            to.y = 0f;
            float d = to.magnitude;
            if (d < 500f) Sfx.PlaySplash(pos, 0.6f);

            if (team == Team.Enemy && d < 90f)
                GameEvents.Raise(MotionEventType.NearMiss, player.transform.InverseTransformDirection(to), 1f - d / 90f);
        }
    }
}
