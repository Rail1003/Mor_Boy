using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Главный калибр: несколько башен наводятся в одну точку; залп — когда башни навелись;
    /// затем перезарядка, которая задаёт ритм боя (раздел 3 GDD).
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

        public Vector3 AimPoint;
        public bool HasAim;

        public float ReloadLeft { get; private set; }
        public int AlignedCount { get; private set; }
        public int TurretCount { get { return turrets != null ? turrets.Length : 0; } }
        public bool Ready { get { return ReloadLeft <= 0f; } }

        static readonly Color ShellColor = new Color(1f, 0.75f, 0.35f, 1f);

        Ship ship;

        public void Setup(Turret[] guns)
        {
            turrets = guns;
            ship = GetComponent<Ship>();
        }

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

        /// <summary>Залп из всех наведённых башен. false — не готовы или ни одна башня не навелась.</summary>
        public bool Fire()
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
                    Projectile.Spawn(ship.Team, from, target, shellSpeed, shellGravity, damagePerShell, 1.4f, ShellColor);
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
            return true;
        }
    }
}
