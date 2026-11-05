using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// ИИ надводного корабля (раздел 6 GDD): союзник или враг в «Битве людей». На старте идёт строем,
    /// затем держится на дистанции боя от ближайшей цели другой стороны, медленно маневрирует по точкам
    /// вокруг неё и стреляет сам — реже и слабее игрока. Если игрок объявлен изменником, союзники
    /// переключаются на него. Сложного ИИ нет намеренно.
    /// Когда на корабль пересаживается игрок, компонент выключается.
    /// </summary>
    public class ShipAI : MonoBehaviour
    {
        public float preferredRange = 850f;

        Ship ship;
        float orbitDir = 1f;
        float flipTimer;
        float aimTimer;
        float fireDelay;
        Vector3 aimError;

        void Awake()
        {
            ship = GetComponent<Ship>();
            orbitDir = Random.value < 0.5f ? -1f : 1f;
            flipTimer = Random.Range(35f, 70f);
            fireDelay = Random.Range(1f, 6f);
            preferredRange = Random.Range(780f, 960f);
        }

        void Update()
        {
            if (ship == null) ship = GetComponent<Ship>();
            if (ship == null || !ship.IsAlive) return;
            float dt = Time.deltaTime;
            ShipMotor motor = ship.motor;
            MainBattery battery = ship.battery;
            bool fleet = ship.Team == Team.Fleet;
            Vector3 me = ship.transform.position; me.y = 0f;
            // Изменника флот топит в первую очередь, а противник его не трогает.
            Ship player = World.PlayerShip;
            bool hunt = fleet && World.PlayerTraitor && player != null && player.IsAlive && player != ship;
            IDamageable target = hunt ? player
                : fleet ? World.NearestEnemy(me)
                : World.NearestAlive(me, World.PlayerTraitor ? player : null);

            if (target == null)
            {
                motor.telegraph = World.BattleActive ? 0 : 1;
                motor.rudderCmd = 0f;
                battery.HasAim = false;
                return;
            }

            // Орудия всё время смотрят на цель, с ошибкой наводки.
            aimTimer -= dt;
            if (aimTimer <= 0f)
            {
                aimTimer = 2f;
                Vector2 e = Random.insideUnitCircle * (fleet ? Balance.AllyInaccuracy : Balance.EnemyInaccuracy);
                aimError = new Vector3(e.x, Random.Range(-15f, 15f), e.y);
            }
            battery.AimPoint = target.AimPosition + aimError;
            battery.HasAim = true;

            // До начала боя — просто идём строем малым ходом.
            if (!World.BattleActive)
            {
                motor.telegraph = 1;
                motor.rudderCmd = 0f;
                return;
            }

            // Точка на окружности вокруг цели, чуть впереди по ходу обхода.
            Vector3 targetPos = target.AimPosition; targetPos.y = 0f;
            Vector3 fromTarget = me - targetPos;
            float bearing = Mathf.Atan2(fromTarget.x, fromTarget.z) * Mathf.Rad2Deg;
            float next = (bearing + orbitDir * 25f) * Mathf.Deg2Rad;
            Vector3 waypoint = targetPos + new Vector3(Mathf.Sin(next), 0f, Mathf.Cos(next)) * preferredRange;
            Vector3 toWp = waypoint - me;
            float want = Mathf.Atan2(toWp.x, toWp.z) * Mathf.Rad2Deg;
            float steer = Mathf.Clamp(Mathf.DeltaAngle(motor.heading, want) / 30f, -1f, 1f);

            // Не сближаться со своими.
            List<Ship> own = fleet ? World.Fleet : World.EnemyShips;
            for (int i = 0; i < own.Count; i++)
            {
                Ship other = own[i];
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
