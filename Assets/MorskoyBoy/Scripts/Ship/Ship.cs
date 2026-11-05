using System;
using System.Collections;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Надводный корабль: прочность, попадания, пожары, гибель. Корабли флота — «жизни» игрока (раздел 1 GDD):
    /// у каждого своя прочность, и к моменту пересадки она сохраняется (раздел 5).
    /// Тот же класс — вражеские корабли в «Битве людей» (team = Enemy).
    /// </summary>
    public class Ship : MonoBehaviour, IDamageable
    {
        public string displayName = "Линкор";
        public Team team = Team.Fleet;
        public float maxHp = 1000f;
        public float hp = 1000f;
        public bool isPlayer;
        public bool heavyDamage;
        [Tooltip("Длина корпуса, м — по ней раскладываются пожары и считаются столкновения.")]
        public float hullLength = 150f;
        [Tooltip("Ширина корпуса, м — для столкновений.")]
        public float hullBeam = 20f;

        public ShipMotor motor;
        public MainBattery battery;
        public ShipAI ai;
        public Transform bridgeAnchor;
        public Transform aimPoint;
        public GameObject bridgeShell;

        public event Action<Ship> Destroyed;

        public Team Team { get { return team; } }
        public bool IsAlive { get; private set; }
        public Vector3 AimPosition { get { return aimPoint.position; } }
        public float Hp01 { get { return Mathf.Clamp01(hp / maxHp); } }
        public float MaxHp { get { return maxHp; } }
        public string DisplayName { get { return displayName; } }

        float listSide;
        float smokeTimer;
        float deathTime;
        int fires;

        /// <summary>Вызывается строителем, пока корабль стоит в начале координат без поворота.</summary>
        public void Setup(string shipName, ShipMotor m, MainBattery b, ShipAI a, Transform anchor, Transform aim, GameObject shell)
        {
            displayName = shipName;
            motor = m; battery = b; ai = a;
            bridgeAnchor = anchor; aimPoint = aim; bridgeShell = shell;

            var rs = GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Bounds bounds = rs[0].bounds;
                foreach (var r in rs) bounds.Encapsulate(r.bounds);
                hullLength = bounds.size.z;
                // По габариту ширина завышена стволами бортовых башен — у кораблей она не больше 16% длины.
                hullBeam = Mathf.Min(bounds.size.x, hullLength * 0.16f);
            }
            Init();
        }

        // При создании во время игры Awake срабатывает раньше Setup — тогда всё решает Setup.
        void Awake() { Init(); }

        void Init()
        {
            maxHp = Balance.ShipHp;
            hp = maxHp;
            IsAlive = true;
            if (battery != null) SetPlayer(isPlayer);
        }

        /// <summary>Передать корабль игроку или вернуть ИИ.</summary>
        public void SetPlayer(bool player)
        {
            isPlayer = player;
            if (ai != null) ai.enabled = !player;
            if (bridgeShell != null) bridgeShell.SetActive(!player);
            float shell;
            if (player)
            {
                battery.reload = Balance.PlayerReload;
                shell = Balance.PlayerShellDamage;
            }
            else if (team == Team.Fleet)
            {
                battery.reload = Balance.AllyReload;
                shell = Balance.AllyShellDamage;
            }
            else
            {
                battery.reload = Balance.EnemyReload;
                shell = Balance.EnemyShellDamage;
            }
            battery.damagePerShell = shell * battery.FirepowerScale;
            battery.missileEvery = Balance.MissileEvery;
            battery.missileDamage = Balance.MissileDamage * (player ? 1f : Balance.MissileAllyScale);
            // Слой 2 (Ignore Raycast): луч прицела из рубки не упирается в собственный корабль.
            Vfx.SetLayerRecursive(transform, player ? 2 : 0);
        }

        public void ApplyDamage(float amount, Vector3 worldPoint, Vector3 fromDirection, bool silent)
        {
            if (!IsAlive || amount <= 0f) return;
            if (team == Team.Fleet && World.FleetInvulnerable) return;
            hp -= amount;

            Vector3 local = transform.InverseTransformPoint(worldPoint);
            listSide = Mathf.Clamp(listSide + Mathf.Sign(local.x) * amount / maxHp * 3f, -1f, 1f);

            if (!silent)
            {
                Vfx.Explosion(worldPoint, 12f);
                Sfx.PlayAt(Sfx.Hit, worldPoint, 1f);
                if (isPlayer)
                {
                    // Событие «Попадание в корабль игрока»: откуда пришёл удар, в осях корабля.
                    Vector3 from = transform.InverseTransformDirection(-fromDirection);
                    GameEvents.Raise(MotionEventType.Hit, from, amount / 60f);
                }
            }

            if (!heavyDamage && Hp01 < 0.35f && hp > 0f)
            {
                heavyDamage = true;
                float side = listSide >= 0f ? 1f : -1f;
                motor.listTarget = side;
                if (isPlayer)
                {
                    GameEvents.Raise(MotionEventType.HeavyDamage, new Vector3(side, 0f, 0f), 1f);
                    Sfx.Play2D(Sfx.Alarm, 0.8f);
                }
            }

            if (hp <= 0f) Die();
        }

        /// <summary>Столкновение с другим кораблём: гибнут оба, сразу (решает GameManager).</summary>
        public void Collide(Vector3 point)
        {
            if (!IsAlive) return;
            Vfx.Explosion(point, 45f);
            Die();
        }

        void Die()
        {
            hp = 0f;
            IsAlive = false;
            deathTime = Time.time;
            float side = listSide >= 0f ? 1f : -1f;
            motor.StartSinking(side);

            Vector3 center = transform.TransformPoint(new Vector3(0f, 10f, 0f));
            Vfx.Explosion(center, 60f);
            Sfx.PlayAt(Sfx.BigExplosion, center, 1f);

            if (isPlayer)
            {
                GameEvents.Raise(MotionEventType.ShipLost, new Vector3(side, 0f, 0f), 1f);
            }
            else
            {
                var player = World.PlayerShip;
                if (player != null && player.IsAlive)
                {
                    Vector3 to = transform.position - player.transform.position;
                    if (to.magnitude < 700f)
                        GameEvents.Raise(MotionEventType.Explosion, player.transform.InverseTransformDirection(to), 1f - to.magnitude / 900f);
                }
            }

            var handler = Destroyed;
            if (handler != null) handler(this);
            StartCoroutine(SinkAndRemove());
        }

        IEnumerator SinkAndRemove()
        {
            yield return new WaitForSeconds(16f);
            // Мостик игрока мог ещё не переехать на другой корабль — ждём.
            while (GetComponentInChildren<Bridge>() != null) yield return null;
            Destroy(gameObject);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (IsAlive)
            {
                // Пожары: чем меньше прочность, тем их больше; горят до гибели корабля.
                int want = Hp01 < 0.15f ? 3 : (Hp01 < 0.35f ? 2 : (Hp01 < 0.6f ? 1 : 0));
                while (fires < want)
                {
                    fires++;
                    float y = aimPoint != null ? aimPoint.localPosition.y + 4f : 10f;
                    var spot = new Vector3(UnityEngine.Random.Range(-3f, 3f), y, UnityEngine.Random.Range(-0.35f, 0.3f) * hullLength);
                    Vfx.AttachFire(transform, spot, 1f + 0.3f * fires);
                }
            }
            else if (Time.time - deathTime < 4f)
            {
                // Вторичные взрывы на тонущем корабле.
                smokeTimer -= dt;
                if (smokeTimer <= 0f)
                {
                    smokeTimer = 0.45f;
                    Vector3 p = new Vector3(UnityEngine.Random.Range(-8f, 8f), 9f, UnityEngine.Random.Range(-0.4f, 0.4f) * hullLength);
                    Vfx.Explosion(transform.TransformPoint(p), 25f);
                }
            }
        }
    }
}
