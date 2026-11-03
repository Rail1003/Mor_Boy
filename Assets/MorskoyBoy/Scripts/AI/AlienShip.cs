using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Инопланетный корабль — единственный противник, по сути босс (раздел 7 GDD).
    /// Парит низко над водой, медленно смещается вдоль линии флота, перед каждой атакой подаёт
    /// читаемый сигнал (свечение + звук). Три атаки, три фазы по остатку прочности,
    /// уязвимость во время зарядки луча.
    /// </summary>
    public class AlienShip : MonoBehaviour, IDamageable
    {
        const float HoverHeight = 55f;
        const float KeepRange = 850f;
        const float IntroTime = 8f;
        /// <summary>Модель Poseidon, собранная в редакторе: «Морской бой → Настроить остальные модели».</summary>
        const string ModelResource = "Ships/Poseidon";

        static readonly Color[] PhaseColors =
        {
            new Color(0.2f, 0.9f, 1f, 1f),
            new Color(0.9f, 0.35f, 1f, 1f),
            new Color(1f, 0.4f, 0.2f, 1f)
        };

        public float maxHp = 7000f;
        public float hp = 7000f;

        public int Phase { get; private set; }
        public bool Vulnerable { get; private set; }
        public bool IntroDone { get; private set; }
        public bool IsAlive { get; private set; }
        public string Status { get; private set; }
        public Team Team { get { return Team.Alien; } }
        public Vector3 AimPosition { get { return transform.position; } }
        public float Hp01 { get { return Mathf.Clamp01(hp / maxHp); } }

        public event Action<AlienShip> Destroyed;

        [SerializeField] Transform emitter;
        [SerializeField] LineRenderer beam;
        [Tooltip("Материал огней. В игре везде заменяется своим экземпляром, который перекрашивается по фазам.")]
        [SerializeField] Material glowSource;
        [Tooltip("У модели есть нос — она разворачивается к флоту, а не вращается диском.")]
        [SerializeField] bool shaped;

        Material glowMat;
        AudioSource beamLoop;
        Vector3 flatPos;
        float height;
        float theta0;
        float age, introT, attackTimer;
        float glow, glowTarget, hitFlash;
        bool attacking, dying;
        float yaw;
        int lastAttack = -1;
        float deathT, deathFxTimer;

        /// <summary>
        /// Сборка корабля для сцены (вызывается сборщиком сцены в редакторе). В сцене корабль стоит
        /// на высоте парения носом к флоту — как после появления; в бою он поднимается из воды (Begin).
        /// </summary>
        public static AlienShip Create(Vector3 flatPosition)
        {
            var go = new GameObject("AlienShip");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            var alien = go.AddComponent<AlienShip>();
            alien.Build();
            go.transform.position = new Vector3(flatPosition.x, HoverHeight, flatPosition.z);
            go.transform.rotation = Quaternion.Euler(0f, alien.shaped ? ThetaFromFleet(flatPosition) + 180f : 0f, 0f);
            return alien;
        }

        static float ThetaFromFleet(Vector3 flatPos)
        {
            Vector3 fromFleet = flatPos - World.FleetCentroid();
            return Mathf.Atan2(fromFleet.x, fromFleet.z) * Mathf.Rad2Deg;
        }

        void Build()
        {
            var model = Resources.Load<GameObject>(ModelResource);
            if (model != null)
            {
                // Модель Poseidon: тёмный корпус, огни на материале Alien_Glow перекрашиваются по фазам.
                var inst = Vfx.InstantiateModel(model, transform);
                inst.name = "Model";
                foreach (var r in inst.GetComponentsInChildren<Renderer>())
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.name == "Alien_Glow") glowSource = m;
                if (glowSource == null) glowSource = Vfx.UnlitInstance(PhaseColors[0]);
                Transform point = inst.transform.Find("Emitter");
                var em = Vfx.Prim(PrimitiveType.Sphere, "EmitterGlow", point, Vector3.zero, new Vector3(22f, 22f, 22f), glowSource);
                emitter = em.transform;
                shaped = true;
            }
            else
            {
                // Гладкий тёмный корпус-диск со светящимся поясом — контраст со сталью и дымом земных кораблей.
                glowSource = Vfx.UnlitInstance(PhaseColors[0]);
                Material hullMat = Vfx.Lit(new Color(0.07f, 0.08f, 0.11f), 0.92f);
                Vfx.Ellipsoid("Hull", transform, Vector3.zero, new Vector3(110f, 20f, 110f), hullMat, true);
                Vfx.Ellipsoid("Dome", transform, new Vector3(0f, 12f, 0f), new Vector3(45f, 22.5f, 45f), hullMat, true);
                Vfx.Prim(PrimitiveType.Cylinder, "GlowRing", transform, Vector3.zero, new Vector3(236f, 1.5f, 236f), glowSource);
                var em = Vfx.Prim(PrimitiveType.Sphere, "Emitter", transform, new Vector3(0f, -18f, 0f), new Vector3(36f, 36f, 36f), glowSource);
                emitter = em.transform;
            }

            var beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(transform, false);
            beam = beamGo.AddComponent<LineRenderer>();
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            beam.startWidth = 8f;
            beam.endWidth = 16f;
            beam.sharedMaterial = Vfx.Unlit(Color.white);
            beam.enabled = false;
        }

        void Awake()
        {
            maxHp = Balance.AlienHp;
            hp = maxHp;
            IsAlive = true;
            Phase = 1;
            Status = "";

            glowMat = Vfx.UnlitInstance(PhaseColors[0]);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i] == glowSource) mats[i] = glowMat;
                r.sharedMaterials = mats;
            }
            if (beam != null) beam.enabled = false;
        }

        /// <summary>Начало боя: корабль поднимается из воды там, где стоит в сцене, носом к флоту.</summary>
        public void Begin()
        {
            flatPos = new Vector3(transform.position.x, 0f, transform.position.z);
            height = -45f;
            theta0 = ThetaFromFleet(flatPos);
            yaw = shaped ? theta0 + 180f : 0f;
            transform.position = new Vector3(flatPos.x, height, flatPos.z);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public void ApplyDamage(float amount, Vector3 worldPoint, Vector3 fromDirection, bool silent)
        {
            if (!IsAlive || amount <= 0f) return;
            // Уязвимое место (раздел 7 GDD): во время зарядки луча попадания наносят повышенный урон.
            if (Vulnerable) amount *= 2f;
            hp -= amount;
            if (!silent)
            {
                Vfx.Flash(worldPoint, Vulnerable ? 30f : 18f, Vulnerable ? Color.white : PhaseColors[Phase - 1]);
                Sfx.PlayAt(Sfx.Hit, worldPoint, 0.5f);
                hitFlash = 1f;
            }
            if (hp <= 0f) Die();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            age += dt;

            if (dying)
            {
                UpdateDeath(dt);
                return;
            }

            // --- появление: поднимается из воды, управление у игрока уже есть, враг ещё не стреляет ---
            if (!IntroDone)
            {
                introT += dt;
                height = Mathf.Lerp(-45f, HoverHeight, Mathf.SmoothStep(0f, 1f, introT / IntroTime));
                if (introT >= IntroTime)
                {
                    IntroDone = true;
                    attackTimer = 3f;
                }
            }
            else
            {
                // --- медленно смещается вдоль линии флота и держит дистанцию ---
                float theta = (theta0 + 35f * Mathf.Sin(age * 2f * Mathf.PI / 70f)) * Mathf.Deg2Rad;
                Vector3 desired = World.FleetCentroid() + new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta)) * KeepRange;
                flatPos = Vector3.MoveTowards(flatPos, desired, 12f * dt);
                height = HoverHeight + Mathf.Sin(age * 0.6f) * 3f;
            }
            transform.position = new Vector3(flatPos.x, height, flatPos.z);
            if (shaped)
            {
                // Нос к центру флота, разворот медленный, как у большого корабля.
                Vector3 toFleet = World.FleetCentroid() - flatPos;
                if (toFleet.sqrMagnitude > 1f)
                    yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(toFleet.x, toFleet.z) * Mathf.Rad2Deg, 8f * dt);
            }
            else yaw = age * 6f;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // --- фазы по остатку прочности ---
            int p = Hp01 > 0.66f ? 1 : (Hp01 > 0.33f ? 2 : 3);
            if (p != Phase)
            {
                Phase = p;
                Vfx.Flash(transform.position, 300f, PhaseColors[p - 1]);
                Sfx.PlayAt(Sfx.BigExplosion, transform.position, 0.7f);
            }

            // --- свечение: сигнал перед атакой ---
            glow = Mathf.MoveTowards(glow, glowTarget, 1.5f * dt);
            hitFlash = Mathf.MoveTowards(hitFlash, 0f, 4f * dt);
            Color c = PhaseColors[Phase - 1] * Mathf.Lerp(0.4f, 1f, glow);
            c = Color.Lerp(c, Color.white, Mathf.Max(hitFlash * 0.6f, Vulnerable ? 0.5f + 0.5f * Mathf.Sin(age * 20f) : 0f));
            c.a = 1f;
            glowMat.color = c;

            // --- расписание атак ---
            if (IntroDone && World.BattleActive && !attacking)
            {
                attackTimer -= dt;
                if (attackTimer <= 0f) StartCoroutine(AttackRoutine());
            }
        }

        // ---------- атаки ----------

        IEnumerator AttackRoutine()
        {
            attacking = true;
            int kind = PickAttack();
            lastAttack = kind;
            if (kind == 0) yield return StartCoroutine(Volley());
            else if (kind == 1) yield return StartCoroutine(BeamAttack());
            else yield return StartCoroutine(ShockwaveAttack());

            glowTarget = 0f;
            Status = "";
            // В каждой следующей фазе атаки идут чаще.
            float pause = Phase == 1 ? 6f : (Phase == 2 ? 5f : 4f);
            attackTimer = pause * Balance.AttackIntervalScale;
            attacking = false;
        }

        int PickAttack()
        {
            // Фаза 1 — только залп; фаза 2 добавляет луч; фаза 3 — ударную волну.
            if (Phase == 1) return 0;
            int kinds = Phase == 2 ? 2 : 3;
            int kind = UnityEngine.Random.Range(0, kinds);
            if (kind == lastAttack) kind = (kind + 1) % kinds;
            return kind;
        }

        Ship PickTarget()
        {
            // Доля атак по игроку — третье число сложности.
            Ship player = World.PlayerShip;
            bool playerOk = player != null && player.IsAlive;
            if (playerOk && UnityEngine.Random.value < Balance.PlayerFocus) return player;
            Ship other = World.RandomAlive(player);
            if (other != null) return other;
            return playerOk ? player : null;
        }

        /// <summary>Залп сгустков: несколько медленных светящихся снарядов по одному кораблю. Уйти — сменить курс или ход.</summary>
        IEnumerator Volley()
        {
            Status = "ЗАЛП";
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.6f);
            yield return new WaitForSeconds(1.5f);

            Ship target = PickTarget();
            const float boltSpeed = 90f;
            for (int i = 0; i < 5; i++)
            {
                if (target == null || !target.IsAlive) target = PickTarget();
                if (target == null) break;

                Vector3 from = emitter.position;
                Vector3 tp = target.AimPosition;
                Vector3 flat = tp - from; flat.y = 0f;
                float flight = flat.magnitude / boltSpeed;
                // Половинное упреждение: манёвр за время полёта уводит корабль из-под удара.
                Vector3 lead = target.transform.forward * target.motor.speed * flight * 0.5f;
                Vector2 r = UnityEngine.Random.insideUnitCircle * 28f;
                Projectile.Spawn(Team.Alien, from, tp + lead + new Vector3(r.x, 0f, r.y), boltSpeed, 0.4f, 30f, 6f, PhaseColors[Phase - 1]);
                Vfx.Flash(from, 40f, PhaseColors[Phase - 1]);
                yield return new WaitForSeconds(0.25f);
            }
        }

        /// <summary>Луч: зарядка (враг уязвим), затем луч ведёт по воде поперёк строя. Уйти — выйти с линии луча.</summary>
        IEnumerator BeamAttack()
        {
            Status = "ЗАРЯДКА ЛУЧА — УЯЗВИМ";
            Vulnerable = true;
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.8f);

            Ship target = PickTarget();
            Vector3 targetPos = target != null ? target.transform.position : World.FleetCentroid();
            targetPos.y = 0f;
            Vector3 toTarget = targetPos - flatPos; toTarget.y = 0f;
            Vector3 across = Vector3.Cross(Vector3.up, toTarget.normalized);
            if (UnityEngine.Random.value < 0.5f) across = -across;
            Vector3 a = targetPos - across * 380f;
            Vector3 b = targetPos + across * 380f;

            yield return new WaitForSeconds(3f);

            Vulnerable = false;
            Status = "ЛУЧ";
            beam.enabled = true;
            beamLoop = Sfx.Loop(Sfx.Beam, transform, 0.8f, true);

            const float duration = 5.4f;
            float t = 0f, steam = 0f;
            while (t < duration)
            {
                float dt = Time.deltaTime;
                t += dt;
                Vector3 p = Vector3.Lerp(a, b, t / duration);
                Vector3 origin = emitter.position;
                beam.SetPosition(0, origin);
                beam.SetPosition(1, p);

                steam -= dt;
                if (steam <= 0f) { steam = 0.12f; Vfx.Splash(p, 14f); }

                for (int i = 0; i < World.Fleet.Count; i++)
                {
                    Ship s = World.Fleet[i];
                    if (s == null || !s.IsAlive) continue;
                    Vector3 d = s.transform.position - p; d.y = 0f;
                    if (d.magnitude > 50f) continue;
                    s.ApplyDamage(100f * dt, s.AimPosition, (p - origin).normalized, true);
                    // Событие «Луч на корабле»: длинная тряска, пока луч держится.
                    if (s.isPlayer && s.IsAlive)
                        GameEvents.Raise(MotionEventType.BeamContact, s.transform.InverseTransformDirection(flatPos - s.transform.position), 1f);
                }
                yield return null;
            }
            StopBeam();
        }

        void StopBeam()
        {
            if (beam != null) beam.enabled = false;
            if (beamLoop != null) { Destroy(beamLoop.gameObject); beamLoop = null; }
        }

        /// <summary>Ударная волна: вспышка под корпусом, кольцо по воде. Уйти нельзя — только встретить носом.</summary>
        IEnumerator ShockwaveAttack()
        {
            Status = "УДАРНАЯ ВОЛНА";
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.8f);
            yield return new WaitForSeconds(2f);

            Vfx.Flash(emitter.position, 160f, Color.white);
            Sfx.PlayAt(Sfx.BigExplosion, transform.position, 0.9f);
            ShockRing.Spawn(flatPos, PhaseColors[Phase - 1]);
        }

        // ---------- гибель ----------

        void Die()
        {
            hp = 0f;
            IsAlive = false;
            dying = true;
            Vulnerable = false;
            Status = "УНИЧТОЖЕН";
            StopAllCoroutines();
            StopBeam();
            var handler = Destroyed;
            if (handler != null) handler(this);
        }

        void UpdateDeath(float dt)
        {
            deathT += dt;
            deathFxTimer -= dt;
            if (deathFxTimer <= 0f && deathT < 5f)
            {
                deathFxTimer = 0.3f;
                Vector3 p = transform.position + new Vector3(UnityEngine.Random.Range(-90f, 90f), UnityEngine.Random.Range(-10f, 20f), UnityEngine.Random.Range(-90f, 90f));
                Vfx.Explosion(p, 50f);
                Sfx.PlayAt(Sfx.Hit, p, 0.6f);
            }

            height -= (4f + deathT * 4f) * dt;
            transform.position = new Vector3(flatPos.x, height, flatPos.z);
            if (!shaped) yaw = age * 6f;
            transform.rotation = Quaternion.Euler(deathT * 5f, yaw, deathT * 3f);
            Color c = PhaseColors[Phase - 1] * Mathf.Abs(Mathf.Sin(age * 15f));
            c.a = 1f;
            glowMat.color = c;

            if (height < -30f && deathT < 100f)
            {
                deathT = 100f;
                Vfx.Explosion(new Vector3(flatPos.x, 10f, flatPos.z), 320f);
                Sfx.PlayAt(Sfx.BigExplosion, transform.position, 1f);
                // Событие «Взрыв врага»: короткий толчок от ударной волны.
                var player = World.PlayerShip;
                if (player != null && player.IsAlive)
                    GameEvents.Raise(MotionEventType.Explosion, player.transform.InverseTransformDirection(flatPos - player.transform.position), 0.8f);
                Destroy(gameObject, 0.1f);
            }
        }

        void OnDestroy()
        {
            if (glowMat != null) Destroy(glowMat);
        }
    }
}
