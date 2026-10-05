using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Союзный корабль (раздел 6 GDD): на старте идёт строем, затем держится на дистанции боя от врага,
    /// медленно маневрирует по точкам вокруг цели и стреляет сам — реже и слабее игрока.
    /// Сложного ИИ нет намеренно. Когда на корабль пересаживается игрок, компонент выключается.
    /// </summary>
    public class AllyAI : MonoBehaviour
    {
        public float preferredRange = 850f;

        Ship ship;
        float orbitDir = 1f;
        float flipTimer;
        float aimTimer;
        float fireDelay;
        Vector3 aimError;

        public void Setup(Ship owner)
        {
            ship = owner;
            orbitDir = Random.value < 0.5f ? -1f : 1f;
            flipTimer = Random.Range(35f, 70f);
            fireDelay = Random.Range(1f, 6f);
            preferredRange = Random.Range(780f, 960f);
        }

        void Update()
        {
            if (ship == null || !ship.IsAlive) return;
            float dt = Time.deltaTime;
            ShipMotor motor = ship.motor;
            MainBattery battery = ship.battery;
            AlienShip alien = World.Alien;

            if (alien == null || !alien.IsAlive)
            {
                motor.telegraph = World.BattleActive ? 0 : 1;
                motor.rudderCmd = 0f;
                battery.HasAim = false;
                return;
            }

            // Орудия всё время смотрят на врага, с ошибкой наводки.
            aimTimer -= dt;
            if (aimTimer <= 0f)
            {
                aimTimer = 2f;
                Vector2 e = Random.insideUnitCircle * Balance.AllyInaccuracy;
                aimError = new Vector3(e.x, Random.Range(-15f, 15f), e.y);
            }
            battery.AimPoint = alien.AimPosition + aimError;
            battery.HasAim = true;

            // До начала боя — просто идём строем малым ходом.
            if (!World.BattleActive)
            {
                motor.telegraph = 1;
                motor.rudderCmd = 0f;
                return;
            }

            // Точка на окружности вокруг врага, чуть впереди по ходу обхода.
            Vector3 alienPos = alien.transform.position; alienPos.y = 0f;
            Vector3 me = ship.transform.position; me.y = 0f;
            Vector3 fromAlien = me - alienPos;
            float bearing = Mathf.Atan2(fromAlien.x, fromAlien.z) * Mathf.Rad2Deg;
            float next = (bearing + orbitDir * 25f) * Mathf.Deg2Rad;
            Vector3 waypoint = alienPos + new Vector3(Mathf.Sin(next), 0f, Mathf.Cos(next)) * preferredRange;
            Vector3 toWp = waypoint - me;
            float want = Mathf.Atan2(toWp.x, toWp.z) * Mathf.Rad2Deg;
            float steer = Mathf.Clamp(Mathf.DeltaAngle(motor.heading, want) / 30f, -1f, 1f);

            // Не сближаться с другими кораблями флота.
            for (int i = 0; i < World.Fleet.Count; i++)
            {
                Ship other = World.Fleet[i];
                if (other == null || other == ship || !other.IsAlive) continue;
                Vector3 away = me - other.transform.position;
                away.y = 0f;
                float d = away.magnitude;
                if (d < 240f && d > 1f)
                {
                    float side = Vector3.Dot(ship.transform.right, away) >= 0f ? 1f : -1f;
                    steer = Mathf.Clamp(steer + side * (1f - d / 240f) * 1.5f, -1f, 1f);
                }
            }

            motor.rudderCmd = steer;
            motor.telegraph = 1;

            flipTimer -= dt;
            if (flipTimer <= 0f)
            {
                orbitDir = -orbitDir;
                flipTimer = Random.Range(35f, 70f);
            }

            fireDelay -= dt;
            if (fireDelay <= 0f && battery.Ready && battery.AlignedCount > 0)
            {
                battery.Fire();
                fireDelay = Random.Range(0.3f, 2.5f);
            }
        }
    }
}
