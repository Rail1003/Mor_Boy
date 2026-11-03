using System;
using System.Collections;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Корабль флота: прочность, попадания, гибель. Корабли флота — «жизни» игрока (раздел 1 GDD):
    /// у каждого своя прочность, и к моменту пересадки она сохраняется (раздел 5).
    /// </summary>
    public class Ship : MonoBehaviour, IDamageable
    {
        public string displayName = "Линкор";
        public float maxHp = 1000f;
        public float hp = 1000f;
        public bool isPlayer;
        public bool heavyDamage;

        public ShipMotor motor;
        public MainBattery battery;
        public AllyAI ai;
        public Transform bridgeAnchor;
        public Transform aimPoint;
        public GameObject bridgeShell;

        public event Action<Ship> Destroyed;

        public Team Team { get { return Team.Fleet; } }
        public bool IsAlive { get; private set; }
        public Vector3 AimPosition { get { return aimPoint.position; } }
        public float Hp01 { get { return Mathf.Clamp01(hp / maxHp); } }

        float listSide;
        float smokeTimer;
        float deathTime;

        public void Setup(string shipName, ShipMotor m, MainBattery b, AllyAI a, Transform anchor, Transform aim, GameObject shell)
        {
            displayName = shipName;
            motor = m; battery = b; ai = a;
            bridgeAnchor = anchor; aimPoint = aim; bridgeShell = shell;
        }

        void Awake()
        {
            maxHp = Balance.ShipHp;
            hp = maxHp;
            IsAlive = true;
            SetPlayer(isPlayer);
        }

        /// <summary>Передать корабль игроку или вернуть ИИ.</summary>
        public void SetPlayer(bool player)
        {
            isPlayer = player;
            if (ai != null) ai.enabled = !player;
            if (bridgeShell != null) bridgeShell.SetActive(!player);
            battery.reload = player ? Balance.PlayerReload : Balance.AllyReload;
            battery.damagePerShell = player ? Balance.PlayerShellDamage : Balance.AllyShellDamage;
            // Слой 2 (Ignore Raycast): луч прицела из рубки не упирается в собственный корабль.
            Vfx.SetLayerRecursive(transform, player ? 2 : 0);
        }

        public void ApplyDamage(float amount, Vector3 worldPoint, Vector3 fromDirection, bool silent)
        {
            if (!IsAlive || amount <= 0f || World.FleetInvulnerable) return;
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
                // Дым пожара: чем меньше прочность, тем гуще.
                if (Hp01 < 0.6f)
                {
                    smokeTimer -= dt;
                    if (smokeTimer <= 0f)
                    {
                        smokeTimer = Mathf.Lerp(0.3f, 1.3f, Hp01 / 0.6f);
                        Vector3 p = new Vector3(UnityEngine.Random.Range(-6f, 6f), 12f, UnityEngine.Random.Range(-40f, 30f));
                        Vfx.Smoke(transform.TransformPoint(p), 9f);
                    }
                }
            }
            else if (Time.time - deathTime < 4f)
            {
                // Вторичные взрывы на тонущем корабле.
                smokeTimer -= dt;
                if (smokeTimer <= 0f)
                {
                    smokeTimer = 0.45f;
                    Vector3 p = new Vector3(UnityEngine.Random.Range(-8f, 8f), 9f, UnityEngine.Random.Range(-60f, 60f));
                    Vfx.Explosion(transform.TransformPoint(p), 25f);
                }
            }
        }
    }
}
