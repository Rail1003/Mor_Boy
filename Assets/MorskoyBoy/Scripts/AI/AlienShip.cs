using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Инопланетный корабль (раздел 7 GDD). Парит низко над водой, медленно смещается вдоль линии флота,
    /// перед каждой атакой подаёт читаемый сигнал (свечение + звук), уязвим во время зарядки луча.
    ///
    /// Базовая версия («Вторжение» — их четверо): три фазы по остатку прочности — залп, луч, ударная волна.
    /// Босс («Финальный босс»): в Balance.BossScale раз крупнее, прочнее и бьёт сильнее; четыре фазы и свои атаки —
    /// веерный залп по всему флоту, двойной луч, бомбардировка помеченных зон, двойная ударная волна;
    /// в четвёртой фазе («ярость») атакует почти без пауз.
    /// </summary>
    public class AlienShip : MonoBehaviour, IDamageable
    {
        const float BaseHover = 55f;
        const float BaseKeepRange = 850f;
        const float IntroTime = 8f;

        static readonly Color[] PhaseColors =
        {
            new Color(0.2f, 0.9f, 1f, 1f),
            new Color(0.9f, 0.35f, 1f, 1f),
            new Color(1f, 0.4f, 0.2f, 1f),
            new Color(1f, 0.1f, 0.1f, 1f)     // ярость босса
        };

        enum Attack { Volley, Beam, Shockwave, FanVolley, TwinBeam, Bombard, DoubleShockwave }

        public float maxHp = 2500f;
        public float hp = 2500f;
        public bool boss;
        public string displayName = "Пришелец";

        public int Phase { get; private set; }
        public int PhaseCount { get { return boss ? 4 : 3; } }
        public bool Vulnerable { get; private set; }
        public bool IntroDone { get; private set; }
        public bool IsAlive { get; private set; }
        public string Status { get; private set; }
        public Team Team { get { return Team.Enemy; } }
        public Vector3 AimPosition { get { return transform.position; } }
        public float Hp01 { get { return Mathf.Clamp01(hp / maxHp); } }
        public float MaxHp { get { return maxHp; } }
        public string DisplayName { get { return displayName; } }

        public event Action<AlienShip> Destroyed;

        [SerializeField] Transform emitter;
        [SerializeField] LineRenderer beam, beam2;
        [Tooltip("Материал огней. В игре везде заменяется своим экземпляром, который перекрашивается по фазам.")]
        [SerializeField] Material glowSource;
        [Tooltip("У модели есть нос — она разворачивается к флоту, а не вращается диском.")]
        [SerializeField] bool shaped;

        float size = 1f, damageScale = 1f, attackScale = 1f, hover = BaseHover, keepRange = BaseKeepRange;
        const float EmergeDistance = 160f;   // м, на сколько корабль выдвигается из портала
        Vector3 portalFlat, emergeDir, fullScale = Vector3.one;
        Material glowMat;
        AudioSource beamLoop;
        Vector3 flatPos;
        float height;
        float theta0;
        float age, introT, attackTimer;
        float glow, glowTarget, hitFlash;
        bool attacking, dying;
        float yaw;
        Attack lastAttack = Attack.Shockwave;
        float deathT, deathFxTimer;

        /// <summary>Пришелец для боя: model — префаб из каталога кораблей, boss — финальный босс.</summary>
        public static AlienShip Spawn(Vector3 flatPosition, GameObject model, string title, bool boss)
        {
            var go = new GameObject(boss ? "AlienBoss" : "AlienShip");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            var alien = go.AddComponent<AlienShip>();
            alien.boss = boss;
            alien.displayName = title;
            alien.Build(model);
            go.transform.position = new Vector3(flatPosition.x, 0f, flatPosition.z);
            if (boss) go.transform.localScale = Vector3.one * Balance.BossScale;
            return alien;
        }

        void Build(GameObject model)
        {
            if (model != null)
            {
                // Модель из каталога: огни на материале Alien_Glow (если есть) перекрашиваются по фазам.
                var inst = Vfx.InstantiateModel(model, transform);
                inst.name = "Model";
                foreach (var r in inst.GetComponentsInChildren<Renderer>())
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.name == "Alien_Glow") glowSource = m;
                if (glowSource == null) glowSource = Vfx.UnlitInstance(PhaseColors[0]);
                Transform point = inst.transform.Find("Emitter");
                if (point == null)
                {
                    point = new GameObject("Emitter").transform;
                    point.SetParent(inst.transform, false);
                    point.localPosition = new Vector3(0f, -20f, 0f);
                }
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

            beam = MakeBeam("Beam");
            if (boss) beam2 = MakeBeam("Beam2");
        }

        LineRenderer MakeBeam(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            float w = boss ? 2f : 1f;
            line.startWidth = 8f * w;
            line.endWidth = 16f * w;
            line.sharedMaterial = Vfx.Unlit(Color.white);
            line.enabled = false;
            return line;
        }

        /// <summary>
        /// Начало боя: прочность и сила по режиму; на месте корабля раскрывается портал, и корабль выходит
        /// из него носом к флоту.
        /// Вызывать после того, как флот расставлен.
        /// </summary>
        public void Begin(float damageMultiplier, float attackIntervalMultiplier)
        {
            size = boss ? Balance.BossScale : 1f;
            damageScale = damageMultiplier;
            attackScale = attackIntervalMultiplier;
            hover = BaseHover * (boss ? 1.8f : 1f);
            keepRange = BaseKeepRange * (boss ? 1.3f : 1f);
            maxHp = boss ? Balance.BossHp : Balance.AlienHp;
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

            flatPos = new Vector3(transform.position.x, 0f, transform.position.z);
            height = hover;
            Vector3 fromFleet = flatPos - World.FleetCentroid();
            theta0 = Mathf.Atan2(fromFleet.x, fromFleet.z) * Mathf.Rad2Deg;
            yaw = shaped ? theta0 + 180f : 0f;
            transform.position = new Vector3(flatPos.x, height, flatPos.z);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // Свой портал на месте корабля, лицом к флоту; у босса — крупнее и зелёный.
            portalFlat = flatPos;
            emergeDir = fromFleet.sqrMagnitude > 1f ? -fromFleet.normalized : Vector3.back;
            fullScale = transform.localScale;
            transform.localScale = fullScale * 0.02f;
            AlienPortal.Spawn(new Vector3(flatPos.x, hover, flatPos.z), emergeDir, 240f * size,
                boss ? "Portal_Green" : "Portal_Blue", boss ? new Color(0.4f, 1f, 0.3f) : PhaseColors[0],
                1.5f, IntroTime - 3f, 1.5f);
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

        int PhaseFor(float hp01)
        {
            if (boss) return hp01 > 0.75f ? 1 : (hp01 > 0.5f ? 2 : (hp01 > 0.25f ? 3 : 4));
            return hp01 > 0.66f ? 1 : (hp01 > 0.33f ? 2 : 3);
        }

        void Update()
        {
            if (!IsAlive && !dying) return;   // ещё не начал бой
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            age += dt;

            if (dying)
            {
                UpdateDeath(dt);
                return;
            }

            // --- появление: выходит из своего портала — растёт из точки в кольце и выдвигается к флоту;
            //     управление у игрока уже есть, враг ещё не стреляет ---
            if (!IntroDone)
            {
                introT += dt;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f, IntroTime - 1.5f, introT));
                transform.localScale = fullScale * Mathf.Lerp(0.02f, 1f, e);
                flatPos = portalFlat + emergeDir * (EmergeDistance * size * e);
                height = hover;
                if (introT >= IntroTime)
                {
                    IntroDone = true;
                    attackTimer = 3f;
                    transform.localScale = fullScale;
                }
            }
            else
            {
                // --- медленно смещается вдоль линии флота и держит дистанцию ---
                float theta = (theta0 + 35f * Mathf.Sin(age * 2f * Mathf.PI / 70f)) * Mathf.Deg2Rad;
                Vector3 desired = World.FleetCentroid() + new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta)) * keepRange;
                flatPos = Vector3.MoveTowards(flatPos, desired, 12f * dt);
                height = hover + Mathf.Sin(age * 0.6f) * 3f * size;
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
            int p = PhaseFor(Hp01);
            if (p != Phase)
            {
                Phase = p;
                Vfx.Flash(transform.position, 300f * size, PhaseColors[p - 1]);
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
            Attack kind = PickAttack();
            lastAttack = kind;
            switch (kind)
            {
                case Attack.Volley: yield return StartCoroutine(Volley()); break;
                case Attack.Beam: yield return StartCoroutine(BeamAttack(false)); break;
                case Attack.Shockwave: yield return StartCoroutine(ShockwaveAttack(1)); break;
                case Attack.FanVolley: yield return StartCoroutine(FanVolley()); break;
                case Attack.TwinBeam: yield return StartCoroutine(BeamAttack(true)); break;
                case Attack.Bombard: yield return StartCoroutine(Bombard()); break;
                case Attack.DoubleShockwave: yield return StartCoroutine(ShockwaveAttack(2)); break;
            }

            glowTarget = 0f;
            Status = "";
            // В каждой следующей фазе атаки идут чаще; в «ярости» босс почти не делает пауз.
            float pause = boss
                ? (Phase == 1 ? 5f : (Phase == 2 ? 4f : (Phase == 3 ? 3.5f : 2.2f)))
                : (Phase == 1 ? 6f : (Phase == 2 ? 5f : 4f));
            attackTimer = pause * attackScale * Balance.AttackIntervalScale;
            attacking = false;
        }

        Attack PickAttack()
        {
            Attack[] options;
            if (boss)
            {
                // Босс: фаза 1 — веерный залп; 2 — двойной луч; 3 — бомбардировка; 4 — двойная волна.
                if (Phase == 1) options = new[] { Attack.FanVolley, Attack.Volley };
                else if (Phase == 2) options = new[] { Attack.FanVolley, Attack.TwinBeam };
                else if (Phase == 3) options = new[] { Attack.FanVolley, Attack.TwinBeam, Attack.Bombard };
                else options = new[] { Attack.TwinBeam, Attack.Bombard, Attack.DoubleShockwave, Attack.FanVolley };
            }
            else
            {
                // Базовый: фаза 1 — только залп; фаза 2 добавляет луч; фаза 3 — ударную волну.
                if (Phase == 1) options = new[] { Attack.Volley };
                else if (Phase == 2) options = new[] { Attack.Volley, Attack.Beam };
                else options = new[] { Attack.Volley, Attack.Beam, Attack.Shockwave };
            }
            int i = UnityEngine.Random.Range(0, options.Length);
            if (options.Length > 1 && options[i] == lastAttack) i = (i + 1) % options.Length;
            return options[i];
        }

        Ship PickTarget()
        {
            // Доля атак по игроку — третье число сложности. Изменника пришельцы не трогают.
            Ship player = World.PlayerShip;
            bool playerOk = player != null && player.IsAlive && !World.PlayerTraitor;
            if (playerOk && UnityEngine.Random.value < Balance.PlayerFocus) return player;
            Ship other = World.RandomAlive(player);
            if (other != null) return other;
            return playerOk ? player : null;
        }

        // ---------- зоны поражения ----------

        const float BoltSpeed = 90f;
        const float BoltDescent = 40f;   // град: сгусток падает в зону круто сверху

        // Зоны, в которые ещё не выстрелили: гибель пришельца их гасит.
        readonly List<DangerZone> armed = new List<DangerZone>();

        DangerZone Arm(DangerZone z) { armed.Add(z); return z; }

        void Disarm(DangerZone z) { if (z != null) armed.Remove(z); }

        /// <summary>
        /// Круг на воде там, где цель окажется к приходу удара, если не сменит курс и ход:
        /// через delay с вылетит первый сгусток, залп продлится spread с.
        /// </summary>
        DangerZone BoltZone(Ship target, float delay, float spread, float radius)
        {
            Vector3 from = emitter.position;
            float flight = Projectile.FlightTime(from, target.transform.position, BoltSpeed);
            Vector3 p = DangerZone.Predict(target, delay + spread * 0.5f + flight);
            flight = Projectile.FlightTime(from, p, BoltSpeed);
            p = DangerZone.Predict(target, delay + spread * 0.5f + flight);
            return Arm(DangerZone.Circle(p, radius, delay + flight, spread, target));
        }

        /// <summary>Сгусток в зону: падает навесом в случайную точку круга.</summary>
        void Bolt(DangerZone zone, float damage)
        {
            Vector3 from = emitter.position;
            Vector2 r = UnityEngine.Random.insideUnitCircle * (zone.Radius * 0.8f);
            Vector3 target = zone.Center + new Vector3(r.x, 0f, r.y);
            float g = Projectile.LobGravity(from, target, BoltSpeed, BoltDescent, 0.4f);
            Projectile.Spawn(Team.Enemy, from, target, BoltSpeed, g, damage, 6f * Mathf.Sqrt(size), PhaseColors[Phase - 1]);
        }

        /// <summary>Залп сгустков: зона на воде, через полторы секунды — пять сгустков в неё. Уйти — сменить курс или ход.</summary>
        IEnumerator Volley()
        {
            const float charge = 1.5f, gap = 0.25f;
            const int shots = 5;
            Status = "ЗАЛП";
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.6f);

            Ship target = PickTarget();
            DangerZone zone = target != null ? BoltZone(target, charge, gap * (shots - 1), 34f * Mathf.Sqrt(size)) : null;
            yield return new WaitForSeconds(charge);
            if (zone == null) yield break;

            Disarm(zone);
            for (int i = 0; i < shots; i++)
            {
                Bolt(zone, 30f * damageScale);
                Vfx.Flash(emitter.position, 40f * size, PhaseColors[Phase - 1]);
                yield return new WaitForSeconds(gap);
            }
        }

        /// <summary>Босс: веерный залп — зона у каждого корабля флота, затем три волны сгустков в них.</summary>
        IEnumerator FanVolley()
        {
            const float charge = 1.2f, gap = 0.6f;
            const int waves = 3;
            Status = "ВЕЕРНЫЙ ЗАЛП — СМЕНИТЕ КУРС";
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.8f);

            var zones = new List<DangerZone>();
            for (int i = 0; i < World.Fleet.Count; i++)
            {
                Ship s = World.Fleet[i];
                if (s != null && s.IsAlive && !World.SparedByEnemy(s)) zones.Add(BoltZone(s, charge, gap * (waves - 1), 44f));
            }
            yield return new WaitForSeconds(charge);

            for (int i = 0; i < zones.Count; i++) Disarm(zones[i]);
            for (int wave = 0; wave < waves; wave++)
            {
                for (int i = 0; i < zones.Count; i++) Bolt(zones[i], 22f * damageScale);
                Vfx.Flash(emitter.position, 60f * size, PhaseColors[Phase - 1]);
                yield return new WaitForSeconds(gap);
            }
        }

        /// <summary>
        /// Луч: зарядка (враг уязвим) и полоса на воде поперёк курса цели — там, где цель будет, когда луч
        /// пройдёт по полосе. Курсом из неё не уйти, только ходом: застопорить машину или дать полный.
        /// Двойной луч босса: две полосы по двум целям, лучи идут навстречу друг другу.
        /// </summary>
        IEnumerator BeamAttack(bool twin)
        {
            const float charge = 3.5f, duration = 5.4f;
            Status = twin ? "ЗАРЯДКА ДВОЙНОГО ЛУЧА — УЯЗВИМ" : "ЗАРЯДКА ЛУЧА — УЯЗВИМ";
            Vulnerable = true;
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.8f);

            float reach = BeamReach;
            Ship first = PickTarget();
            Ship second = twin ? World.RandomAlive(first) : null;
            Vector3 a1, b1, a2 = Vector3.zero, b2 = Vector3.zero;
            SweepLine(first, false, charge + duration * 0.5f, out a1, out b1);
            DangerZone z1 = Arm(DangerZone.Strip(a1, b1, reach, charge, duration, first)), z2 = null;
            if (twin)
            {
                Ship t2 = second != null ? second : first;
                SweepLine(t2, true, charge + duration * 0.5f, out a2, out b2);
                z2 = Arm(DangerZone.Strip(a2, b2, reach, charge, duration, t2));
            }

            yield return new WaitForSeconds(charge);

            Vulnerable = false;
            Status = twin ? "ДВОЙНОЙ ЛУЧ" : "ЛУЧ";
            beamLoop = Sfx.Loop(Sfx.Beam, transform, 0.8f, true);
            StartCoroutine(Sweep(beam, a1, b1, duration, z1));
            if (twin) StartCoroutine(Sweep(beam2, a2, b2, duration, z2));
            yield return new WaitForSeconds(duration);
            StopBeam();
        }

        float BeamReach { get { return 50f * Mathf.Sqrt(size); } }

        /// <summary>Полоса луча: поперёк курса цели через её место к моменту, когда луч дойдёт до середины.</summary>
        void SweepLine(Ship target, bool reverse, float crossIn, out Vector3 a, out Vector3 b)
        {
            Vector3 targetPos, across;
            if (target != null)
            {
                float heading;
                targetPos = DangerZone.Predict(target, crossIn, out heading);
                across = Quaternion.Euler(0f, heading + 90f, 0f) * Vector3.forward;
            }
            else
            {
                targetPos = World.FleetCentroid();
                targetPos.y = 0f;
                Vector3 toTarget = targetPos - flatPos; toTarget.y = 0f;
                across = Vector3.Cross(Vector3.up, toTarget.sqrMagnitude > 1f ? toTarget.normalized : Vector3.forward);
            }
            if (UnityEngine.Random.value < 0.5f != reverse) across = -across;
            a = targetPos - across * 380f;
            b = targetPos + across * 380f;
        }

        IEnumerator Sweep(LineRenderer line, Vector3 a, Vector3 b, float duration, DangerZone zone)
        {
            line.enabled = true;
            float t = 0f, steam = 0f, reach = BeamReach;
            while (t < duration && IsAlive)
            {
                float dt = Time.deltaTime;
                t += dt;
                Vector3 p = Vector3.Lerp(a, b, t / duration);
                Vector3 origin = emitter.position;
                line.SetPosition(0, origin);
                line.SetPosition(1, p);
                // Пройденная лучом часть полосы гаснет.
                if (zone != null) zone.SetStripStart(p);

                steam -= dt;
                if (steam <= 0f) { steam = 0.12f; Vfx.Splash(p, 14f * Mathf.Sqrt(size)); }

                for (int i = 0; i < World.Fleet.Count; i++)
                {
                    Ship s = World.Fleet[i];
                    if (s == null || !s.IsAlive || World.SparedByEnemy(s)) continue;
                    Vector3 d = s.transform.position - p; d.y = 0f;
                    if (d.magnitude > reach) continue;
                    s.ApplyDamage(100f * damageScale * dt, s.AimPosition, (p - origin).normalized, true);
                    // Событие «Луч на корабле»: длинная тряска, пока луч держится.
                    if (s.isPlayer && s.IsAlive)
                        GameEvents.Raise(MotionEventType.BeamContact, s.transform.InverseTransformDirection(flatPos - s.transform.position), 1f);
                }
                yield return null;
            }
            line.enabled = false;
            Disarm(zone);
        }

        void StopBeam()
        {
            if (beam != null) beam.enabled = false;
            if (beam2 != null) beam2.enabled = false;
            if (beamLoop != null) { Destroy(beamLoop.gameObject); beamLoop = null; }
        }

        /// <summary>
        /// Ударная волна: вспышка под корпусом, кольцо по воде. Уйти нельзя — только встретить носом.
        /// У босса — две волны подряд.
        /// </summary>
        IEnumerator ShockwaveAttack(int rings)
        {
            Status = rings > 1 ? "ДВОЙНАЯ УДАРНАЯ ВОЛНА" : "УДАРНАЯ ВОЛНА";
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.8f);
            yield return new WaitForSeconds(2f);

            for (int i = 0; i < rings; i++)
            {
                if (i > 0) yield return new WaitForSeconds(1.8f);
                Vfx.Flash(emitter.position, 160f * size, Color.white);
                Sfx.PlayAt(Sfx.BigExplosion, transform.position, 0.9f);
                ShockRing.Spawn(flatPos, PhaseColors[Phase - 1], ShockRing.BaseDamage * damageScale);
            }
        }

        /// <summary>
        /// Босс: бомбардировка — зоны на воде там, где корабли будут через 6,5 с, если не сменят курс и ход;
        /// затем удар сверху. Корабль уходит, если его центр к удару вне круга.
        /// </summary>
        IEnumerator Bombard()
        {
            Status = "БОМБАРДИРОВКА — СМЕНИТЕ КУРС И ХОД";
            glowTarget = 1f;
            Sfx.PlayAt(Sfx.Charge, transform.position, 0.8f);

            const float delay = 6.5f;
            for (int i = 0; i < World.Fleet.Count; i++)
            {
                Ship s = World.Fleet[i];
                if (s == null || !s.IsAlive || World.SparedByEnemy(s)) continue;
                BombardMarker.Spawn(DangerZone.Predict(s, delay), 55f, delay, 90f * damageScale, s);
            }
            yield return new WaitForSeconds(delay);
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
            // Удары, в которые ещё не выстрелили, не придут — их зоны гаснут.
            for (int i = 0; i < armed.Count; i++) if (armed[i] != null) armed[i].Cancel();
            armed.Clear();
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
                Vector3 p = transform.position + new Vector3(UnityEngine.Random.Range(-90f, 90f), UnityEngine.Random.Range(-10f, 20f), UnityEngine.Random.Range(-90f, 90f)) * size;
                Vfx.Explosion(p, 50f * size);
                Sfx.PlayAt(Sfx.Hit, p, 0.6f);
            }

            height -= (4f + deathT * 4f) * dt;
            transform.position = new Vector3(flatPos.x, height, flatPos.z);
            if (!shaped) yaw = age * 6f;
            transform.rotation = Quaternion.Euler(deathT * 5f, yaw, deathT * 3f);
            Color c = PhaseColors[Phase - 1] * Mathf.Abs(Mathf.Sin(age * 15f));
            c.a = 1f;
            glowMat.color = c;

            if (height < -30f * size && deathT < 100f)
            {
                deathT = 100f;
                Vfx.Explosion(new Vector3(flatPos.x, 10f, flatPos.z), 320f * size);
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
