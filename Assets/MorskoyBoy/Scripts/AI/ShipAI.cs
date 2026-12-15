using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    public class ShipAI : MonoBehaviour
    {
        public float preferredRange = 850f;

        Ship ship;
        float orbitDir = 1f;
        float flipTimer;
        float aimTimer;
        float fireDelay;
        Vector3 aimError;

        const float LayTime = 3.5f;      // Предупреждение, с
        const float LobDescent = 30f;    // Угол падения, °
        DangerZone laying;               // Зона залпа
        Vector3 layPoint;
        float layTimer;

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
            if (ship == null || !ship.IsAlive) { CancelLay(); return; }
            float dt = Time.deltaTime;
            ShipMotor motor = ship.motor;
            MainBattery battery = ship.battery;
            bool fleet = ship.Team == Team.Fleet;
            Vector3 me = ship.transform.position; me.y = 0f;
            // Смена цели
            Ship player = World.PlayerShip;
            bool hunt = fleet && World.PlayerTraitor && player != null && player.IsAlive && player != ship;
            IDamageable target = hunt ? player
                : fleet ? World.NearestEnemy(me)
                : World.NearestAlive(me, World.PlayerTraitor ? player : null);

            if (target == null)
            {
                CancelLay();
                Drive(0f, World.BattleActive ? 0 : 1, dt);
                battery.HasAim = false;
                return;
            }

            aimTimer -= dt;
            if (aimTimer <= 0f)
            {
                aimTimer = 2f;
                Vector2 e = Random.insideUnitCircle * (fleet ? Balance.AllyInaccuracy : Balance.EnemyInaccuracy);
                aimError = new Vector3(e.x, Random.Range(-15f, 15f), e.y);
            }
            battery.AimPoint = laying != null ? layPoint : target.AimPosition + aimError;
            battery.HasAim = true;

            if (!World.BattleActive)
            {
                CancelLay();
                Drive(0f, 1, dt);
                return;
            }

            // Точка обхода
            Vector3 targetPos = target.AimPosition; targetPos.y = 0f;
            Vector3 fromTarget = me - targetPos;
            float bearing = Mathf.Atan2(fromTarget.x, fromTarget.z) * Mathf.Rad2Deg;
            float next = (bearing + orbitDir * 25f) * Mathf.Deg2Rad;
            Vector3 waypoint = targetPos + new Vector3(Mathf.Sin(next), 0f, Mathf.Cos(next)) * preferredRange;
            Vector3 toWp = waypoint - me;
            float want = Mathf.Atan2(toWp.x, toWp.z) * Mathf.Rad2Deg;
            float steer = Mathf.Clamp(Mathf.DeltaAngle(motor.heading, want) / 30f, -1f, 1f);

            // Курс обхода
            Drive(steer, 1, dt);

            flipTimer -= dt;
            if (flipTimer <= 0f)
            {
                orbitDir = -orbitDir;
                flipTimer = Random.Range(35f, 70f);
            }

            bool warns = !fleet || hunt;
            if (laying != null)
            {
                layTimer -= dt;
                if (layTimer <= 0f)
                {
                    if (battery.Ready && battery.AlignedCount > 0)
                    {
                        float flight = Projectile.FlightTime(ship.transform.position, layPoint, battery.shellSpeed);
                        float tail = battery.SalvosToMissiles == 0 ? 2.5f + 0.35f * battery.launchers.Length : 0.6f;
                        if (battery.Fire(LobDescent)) laying.SetImpact(flight, tail);
                        else laying.Cancel();
                        laying = null;
                        fireDelay = Random.Range(0.3f, 2.5f);
                    }
                    else if (layTimer < -2.5f) CancelLay();   // башни так и не навелись
                }
            }
            else
            {
                fireDelay -= dt;
                if (fireDelay <= 0f && battery.Ready && battery.AlignedCount > 0)
                {
                    if (warns) StartLay(target, fleet);
                    else
                    {
                        battery.Fire();
                        fireDelay = Random.Range(0.3f, 2.5f);
                    }
                }
            }
        }

        void StartLay(IDamageable target, bool fleet)
        {
            MainBattery battery = ship.battery;
            Ship targetShip = target as Ship;
            Vector3 from = ship.transform.position;
            Vector3 p = target.AimPosition; p.y = 0f;
            if (targetShip != null)
            {
                float flight = Projectile.FlightTime(from, p, battery.shellSpeed);
                p = DangerZone.Predict(targetShip, LayTime + flight);
                flight = Projectile.FlightTime(from, p, battery.shellSpeed);
                p = DangerZone.Predict(targetShip, LayTime + flight);
            }
            // Ошибка наведения
            Vector2 e = Random.insideUnitCircle * (fleet ? Balance.AllyInaccuracy : Balance.EnemyInaccuracy) * 0.35f;
            layPoint = p + new Vector3(e.x, 0f, e.y);
            float radius = battery.spread + 8f;
            if (battery.SalvosToMissiles == 0) radius = Mathf.Max(radius, 45f);
            float impact = LayTime + Projectile.FlightTime(from, layPoint, battery.shellSpeed);
            laying = DangerZone.Circle(layPoint, radius, impact, 0.6f, targetShip);
            laying.OnlyTarget = fleet;
            layTimer = LayTime;
        }

        void CancelLay()
        {
            if (laying != null) laying.Cancel();
            laying = null;
        }

        void OnDisable() { CancelLay(); }

        // Расхождение
        const float AvoidEvery = 0.3f, AvoidHold = 1.2f;
        float avoidCheck = -1f, avoidLeft, avoidRudder;
        int avoidTelegraph;

        void Drive(float rudder, int telegraph, float dt)
        {
            if (avoidCheck < 0f) avoidCheck = Random.Range(0f, AvoidEvery);   // Разные кадры
            avoidCheck -= dt;
            avoidLeft -= dt;
            if (avoidCheck <= 0f)
            {
                avoidCheck = AvoidEvery * Random.Range(0.8f, 1.2f);
                float r, gap;
                int t, hits;
                if (CollisionAvoidance.Choose(ship, rudder, telegraph, out r, out t, out gap, out hits))
                {
                    avoidRudder = r;
                    avoidTelegraph = t;
                    avoidLeft = AvoidHold;
                }
            }
            if (avoidLeft > 0f)
            {
                rudder = avoidRudder;
                telegraph = avoidTelegraph;
            }
            ship.motor.rudderCmd = rudder;
            ship.motor.telegraph = telegraph;
        }
    }
}
