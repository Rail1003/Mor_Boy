using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// ИИ надводного корабля (раздел 6 GDD): союзник или враг в «Битве людей». На старте идёт строем,
    /// затем держится на дистанции боя от ближайшей цели другой стороны, медленно маневрирует по точкам
    /// вокруг неё и стреляет сам — реже и слабее игрока. Если игрок объявлен изменником, союзники
    /// переключаются на него. Не сталкивается и уходит из зон поражения: перед каждым манёвром проверяет на 20 с вперёд,
    /// не сойдутся ли корпуса и не попадёт ли он под удар (CollisionAvoidance), и отворачивает или меняет ход.
    /// Сложного ИИ нет намеренно.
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

        const float LayTime = 3.5f;      // с: зона поражения на воде до залпа
        const float LobDescent = 30f;    // град: угол падения снарядов в зону
        DangerZone laying;               // зона, в которую готовится залп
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
            // Изменника флот топит в первую очередь, а противник его не трогает.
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

            // Орудия всё время смотрят на цель, с ошибкой наводки.
            aimTimer -= dt;
            if (aimTimer <= 0f)
            {
                aimTimer = 2f;
                Vector2 e = Random.insideUnitCircle * (fleet ? Balance.AllyInaccuracy : Balance.EnemyInaccuracy);
                aimError = new Vector3(e.x, Random.Range(-15f, 15f), e.y);
            }
            battery.AimPoint = laying != null ? layPoint : target.AimPosition + aimError;
            battery.HasAim = true;

            // До начала боя — просто идём строем малым ходом.
            if (!World.BattleActive)
            {
                CancelLay();
                Drive(0f, 1, dt);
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

            // Курс на точку обхода малым ходом — с поправкой на расхождение с другими кораблями.
            Drive(steer, 1, dt);

            flipTimer -= dt;
            if (flipTimer <= 0f)
            {
                orbitDir = -orbitDir;
                flipTimer = Random.Range(35f, 70f);
            }

            // Стрельба. По стороне игрока (противник, или флот против изменника) — с предупреждением:
            // сначала зона поражения там, где цель будет к приходу снарядов, через LayTime с — залп в неё навесом.
            bool warns = !fleet || hunt;
            if (laying != null)
            {
                layTimer -= dt;
                if (layTimer <= 0f)
                {
                    if (battery.Ready && battery.AlignedCount > 0)
                    {
                        float flight = Projectile.FlightTime(ship.transform.position, layPoint, battery.shellSpeed);
                        // Ракеты этого залпа (каждый N-й) приходят позже снарядов — зона держится и для них.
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

        /// <summary>Зона поражения на воде: туда, где цель окажется к приходу залпа, если не сменит курс и ход.</summary>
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
            // Ошибка наводки сдвигает зону; снаряды падают в неё.
            Vector2 e = Random.insideUnitCircle * (fleet ? Balance.AllyInaccuracy : Balance.EnemyInaccuracy) * 0.35f;
            layPoint = p + new Vector3(e.x, 0f, e.y);
            // Ракеты этого залпа рвутся шире снарядов.
            float radius = battery.spread + 8f;
            if (battery.SalvosToMissiles == 0) radius = Mathf.Max(radius, 45f);
            float impact = LayTime + Projectile.FlightTime(from, layPoint, battery.shellSpeed);
            laying = DangerZone.Circle(layPoint, radius, impact, 0.6f, targetShip);
            laying.OnlyTarget = fleet;   // флот бьёт только изменника — союзникам этот залп не опасен
            layTimer = LayTime;
        }

        void CancelLay()
        {
            if (laying != null) laying.Cancel();
            laying = null;
        }

        void OnDisable() { CancelLay(); }

        // Расхождение: манёвр пересчитывается несколько раз в секунду, выбранный держится не меньше AvoidHold.
        const float AvoidEvery = 0.3f, AvoidHold = 1.2f;
        float avoidCheck = -1f, avoidLeft, avoidRudder;
        int avoidTelegraph;

        /// <summary>Руль и телеграф по замыслу ИИ — если они не ведут к столкновению; иначе отворот (CollisionAvoidance).</summary>
        void Drive(float rudder, int telegraph, float dt)
        {
            if (avoidCheck < 0f) avoidCheck = Random.Range(0f, AvoidEvery);   // корабли считают в разные кадры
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
