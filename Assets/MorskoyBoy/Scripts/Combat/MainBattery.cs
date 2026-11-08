using System.Collections;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Главный калибр: несколько башен наводятся в одну точку; залп — когда башни навелись;
    /// затем перезарядка, которая задаёт ритм боя (раздел 3 GDD).
    /// Если у корабля есть ракетные установки, с каждым missileEvery-м залпом в ту же точку уходят и ракеты.
    /// </summary>
    public class MainBattery : MonoBehaviour
    {
        public float reload = 5f;
        public float damagePerShell = 14f;
        public int shellsPerTurret = 3;
        public float spread = 14f;        // м, рассеивание у цели
        public float shellSpeed = 230f;   // м/с по горизонтали
        public float shellGravity = 20f;

        [Tooltip("Башни главного калибра этого корабля.")]
        public Turret[] turrets = new Turret[0];

        [Header("Ракеты")]
        [Tooltip("Точки пуска (Missile*): ракета уходит по оси Z точки.")]
        public Transform[] launchers = new Transform[0];
        [Tooltip("Ракетный залп — вместе с каждым N-м артиллерийским.")]
        public int missileEvery = 3;
        public float missileDamage = 160f;

        public Vector3 AimPoint;
        public bool HasAim;

        public float ReloadLeft { get; private set; }
        public int AlignedCount { get; private set; }
        public int TurretCount { get { return turrets != null ? turrets.Length : 0; } }
        public bool Ready { get { return ReloadLeft <= 0f; } }
        public bool HasMissiles { get { return launchers != null && launchers.Length > 0; } }
        /// <summary>Сколько обычных залпов осталось до ракетного: 0 — ракеты уйдут со следующим.</summary>
        public int SalvosToMissiles { get { return HasMissiles ? missileEvery - 1 - salvos % missileEvery : -1; } }

        /// <summary>
        /// Множитель урона снаряда, чтобы залп весил примерно как у корабля с 9 стволами:
        /// у линкора с 16 башнями снаряды слабее, у эсминца с одной пушкой — сильнее.
        /// </summary>
        public float FirepowerScale
        {
            get
            {
                int barrels = TurretCount * shellsPerTurret;
                return barrels > 0 ? Mathf.Clamp(9f / barrels, 0.25f, 2f) : 1f;
            }
        }

        static readonly Color ShellColor = new Color(1f, 0.75f, 0.35f, 1f);

        Ship ship;
        int salvos;

        public void Setup(Turret[] guns)
        {
            turrets = guns;
            ship = GetComponent<Ship>();
        }

        public void SetupMissiles(Transform[] points) { launchers = points; }

        void Awake() { ship = GetComponent<Ship>(); }

        void Update()
        {
            float dt = Time.deltaTime;
            if (ReloadLeft > 0f) ReloadLeft -= dt;
            if (ship == null || !ship.IsAlive || turrets == null) { AlignedCount = 0; return; }

            int aligned = 0;
            if (HasAim)
            {
                for (int i = 0; i < turrets.Length; i++)
                {
                    turrets[i].Track(AimPoint, dt);
                    if (turrets[i].Aligned) aligned++;
                }
            }
            AlignedCount = aligned;
        }

        /// <summary>
        /// Залп из всех наведённых башен. false — не готовы или ни одна башня не навелась.
        /// descentDeg &gt; 0 — навесом, с таким углом падения (враги бьют так по отмеченной зоне).
        /// </summary>
        public bool Fire(float descentDeg = 0f)
        {
            if (!Ready || !HasAim || AlignedCount == 0 || ship == null || !ship.IsAlive) return false;

            Vector3 sumDir = Vector3.zero;
            int fired = 0;
            for (int i = 0; i < turrets.Length; i++)
            {
                Turret t = turrets[i];
                if (!t.Aligned) continue;
                Vector3 muzzlePos = t.muzzle.position;
                Vector3 dir = t.muzzle.forward;
                for (int k = 0; k < shellsPerTurret; k++)
                {
                    Vector2 r = Random.insideUnitCircle * spread;
                    Vector3 target = AimPoint + new Vector3(r.x, 0f, r.y);
                    Vector3 from = muzzlePos + t.muzzle.right * ((k - (shellsPerTurret - 1) * 0.5f) * 2.7f);
                    float g = descentDeg > 0f ? Projectile.LobGravity(from, target, shellSpeed, descentDeg, shellGravity) : shellGravity;
                    Projectile.Spawn(ship.Team, from, target, shellSpeed, g, damagePerShell, 1.4f, ShellColor, ship.isPlayer);
                }
                Vfx.MuzzleFlash(muzzlePos, dir);
                sumDir += dir;
                fired++;
            }

            Sfx.PlayAt(Sfx.Boom, ship.transform.position + Vector3.up * 10f, ship.isPlayer ? 1f : 0.8f);
            ReloadLeft = reload;

            // Событие «Залп главного калибра»: направление выстрела в осях корабля.
            if (ship.isPlayer)
                GameEvents.Raise(MotionEventType.Salvo, ship.transform.InverseTransformDirection(sumDir), fired / (float)turrets.Length);

            salvos++;
            if (HasMissiles && salvos % missileEvery == 0) StartCoroutine(LaunchMissiles(AimPoint));
            return true;
        }

        /// <summary>Ракетный залп: установки срабатывают по очереди, ракеты идут в точку прицеливания.</summary>
        IEnumerator LaunchMissiles(Vector3 target)
        {
            for (int i = 0; i < launchers.Length; i++)
            {
                if (ship == null || !ship.IsAlive) yield break;
                Transform l = launchers[i];
                if (l == null) continue;
                Vector2 r = Random.insideUnitCircle * 8f;
                Missile.Spawn(ship.Team, l.position, l.forward, target + new Vector3(r.x, 0f, r.y), missileDamage, ship.isPlayer);
                Vfx.MuzzleFlash(l.position, l.forward);
                Sfx.PlayAt(Sfx.Boom, l.position, ship.isPlayer ? 0.7f : 0.5f);
                if (ship.isPlayer)
                    GameEvents.Raise(MotionEventType.Salvo, ship.transform.InverseTransformDirection(l.forward), 0.3f);
                yield return new WaitForSeconds(0.35f);
            }
        }
    }
}
