using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorskoyBoy
{
    /// <summary>Состояния игрового цикла со схемы в разделе 5 GDD; Ending — альтернативная концовка изменника.</summary>
    public enum GameState { Menu, Intro, Battle, Transfer, Victory, Defeat, Ending }

    public enum MenuPage { None, Main, Pause, Settings }

    /// <summary>
    /// Слой игры (разделы 5 и 9 GDD): меню на мостике → начало боя → бой → пересадка / победа / поражение.
    /// Здесь же управление кораблём игрока (раздел 3, «Схема управления»).
    ///
    /// Режимы: «Финальный босс» — флот из 4 кораблей против увеличенного пришельца; «Вторжение инопланетян» —
    /// 4 против 4 пришельцев базовой версии; «Битва людей» — 4 против вражеской эскадры из 4 кораблей.
    /// Корабль игрока выбирается в меню (или случайный), союзники, враги и пришельцы — случайные из каталога
    /// кораблей. Встают они в точки расстановки (ShipSlot), которые правятся прямо в сцене.
    /// Столкнувшиеся корабли гибнут оба. Огонь по своим делает игрока изменником: флот охотится за ним,
    /// противник щадит; концовки — «принят в ряды противника» (флот погиб, противник цел) или
    /// «военный трибунал» (противник разбит или корабль изменника потоплен).
    /// Возврат в меню — перезагрузка сцены.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        public GameState State { get; private set; }
        public MenuPage Page { get; private set; }
        public GameMode Mode { get { return GameSettings.Mode; } }
        public float BattleTime { get; private set; }
        public int ShipsAtStart { get; private set; }
        public int Survivors { get; private set; }
        public string[] MenuItems { get { return items; } }
        public int MenuIndex { get; private set; }

        [Header("Игрок")]
        public PlayerRig rig;
        public ScreenFader fader;
        [Tooltip("Мостик переезжает на корабль игрока и при пересадке — на следующий.")]
        public Bridge bridge;

        [Header("Мир")]
        public SeaSurface sea;
        [Tooltip("Земные и инопланетные корабли, из которых выбираются участники боя.")]
        public ShipCatalog catalog;

        [Header("Точки расстановки")]
        public ShipSlot playerSlot;
        public ShipSlot[] allySlots = new ShipSlot[0];
        [Tooltip("«Финальный босс».")]
        public ShipSlot bossSlot;
        [Tooltip("«Вторжение инопланетян».")]
        public ShipSlot[] alienSlots = new ShipSlot[0];
        [Tooltip("«Битва людей».")]
        public ShipSlot[] enemySlots = new ShipSlot[0];

        [Header("Прицел")]
        public Transform reticle;
        public LineRenderer aimLine;
        [Tooltip("Максимальная скорость поворота прицела джойстиком по горизонтали и вертикали, в градусах в секунду.")]
        [SerializeField] Vector2 joystickAimSpeed = new Vector2(52f, 16f);
        [SerializeField] bool invertJoystickAimY;

        ShipInput input;
        PlatformAdapter platform;
        AudioSource hum;
        Material reticleMat;
        ShipCatalog.Entry playerEntry;

        string[] items = new string[0];
        MenuPage settingsReturn = MenuPage.Main;
        bool busy, transferRunning, stickArmed = true, menuStickArmed;
        bool recenterPending, joystickAiming;
        float aimYaw, aimElevation;
        float victoryTimer, introTimer;

        public string MenuTitle
        {
            get
            {
                switch (Page)
                {
                    case MenuPage.Main: return "МОРСКОЙ БОЙ";
                    case MenuPage.Pause: return "ПАУЗА";
                    case MenuPage.Settings: return "НАСТРОЙКИ";
                    default: return "";
                }
            }
        }

        // ---------- запуск ----------

        void Awake()
        {
            I = this;
            GameSettings.Load();
            World.Clear();
            World.Root = new GameObject("Runtime").transform;   // корабли боя, снаряды, взрывы, звуки

            input = GetOrAdd<ShipInput>();
            platform = GetOrAdd<PlatformAdapter>();
            GetOrAdd<HapticsAdapter>();

            // Других камер не нужно: голова игрока — в PlayerRig.
            Camera[] existing = Camera.allCameras;
            for (int i = 0; i < existing.Length; i++)
                if (existing[i] != rig.cam) existing[i].gameObject.SetActive(false);

            Sfx.Init(rig.cam.transform);
            hum = Sfx.Loop(Sfx.Hum, rig.cam.transform, 0.1f, false);
            if (sea != null && sea.follow == null) sea.follow = rig.transform;

            // Свой экземпляр материала прицела: его цвет меняется каждый кадр.
            reticleMat = reticle.GetComponent<Renderer>().material;
            HideAim();
        }

        /// <summary>Меню: выбранный корабль стоит на спокойной воде, платформа слегка покачивается (раздел 5 GDD).</summary>
        void Start()
        {
            Sea.Calm = 0.3f;
            SpawnPlayerShip();
            State = GameState.Menu;
            platform.HoldNeutral(true);
            OpenPage(MenuPage.Main);
            StartCoroutine(fader.Fade(0f, 1f));
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (I == this) I = null;
        }

        T GetOrAdd<T>() where T : Component
        {
            T c = GetComponent<T>();
            return c != null ? c : gameObject.AddComponent<T>();
        }

        // ---------- корабли ----------

        Ship SpawnShip(ShipCatalog.Entry entry, ShipSlot slot, Team team)
        {
            Ship s = ShipBuilder.Build(entry != null ? entry.title : "Корабль", entry != null ? entry.prefab : null);
            s.team = team;
            s.SetPlayer(false);
            Transform t = slot != null ? slot.transform : transform;
            s.motor.Place(t.position, t.eulerAngles.y);
            return s;
        }

        void AddToFleet(Ship s)
        {
            s.Destroyed += OnShipDestroyed;
            World.Fleet.Add(s);
            World.FleetNames.Add(s.displayName);
        }

        void AddEnemy(IDamageable e)
        {
            World.Enemies.Add(e);
            var alien = e as AlienShip;
            if (alien != null) World.Aliens.Add(alien);
            var ship = e as Ship;
            if (ship != null) World.EnemyShips.Add(ship);
        }

        /// <summary>Корабль игрока для меню: выбранный в настройках или случайный. При смене выбора — пересоздаётся.</summary>
        void SpawnPlayerShip()
        {
            Ship old = World.PlayerShip;
            if (old != null)
            {
                bridge.transform.SetParent(null, true);
                int i = World.Fleet.IndexOf(old);
                if (i >= 0) { World.Fleet.RemoveAt(i); World.FleetNames.RemoveAt(i); }
                Destroy(old.gameObject);
                World.PlayerShip = null;
            }

            playerEntry = catalog != null ? catalog.FindEarth(GameSettings.PlayerShip) : null;
            if (playerEntry == null && catalog != null) playerEntry = catalog.RandomEarth(null);
            Ship s = SpawnShip(playerEntry, playerSlot, Team.Fleet);
            AddToFleet(s);
            AttachBridge(s);
        }

        /// <summary>Посадить игрока на мостик корабля. Мостик один на весь флот и просто переезжает (раздел 4 GDD).</summary>
        void AttachBridge(Ship s)
        {
            bridge.transform.SetParent(s.bridgeAnchor, false);
            bridge.transform.localPosition = Vector3.zero;
            bridge.transform.localRotation = Quaternion.identity;
            s.SetPlayer(true);
            World.PlayerShip = s;
            rig.Follow(bridge.headAnchor);
            bridge.SetHelm(0f);
            joystickAiming = false;
        }

        /// <summary>Возврат в меню — перезагрузка сцены: всё снова стоит так, как расставлено в редакторе.</summary>
        void ReloadScene()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Scene scene = gameObject.scene;
#if UNITY_EDITOR
            if (scene.buildIndex < 0)
            {
                // Сцены нет в списке сборки — в редакторе её всё равно можно перезагрузить.
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
                return;
            }
#endif
            SceneManager.LoadScene(scene.buildIndex);
        }

        // ---------- меню ----------

        static string Percent(float v) { return v <= 0.001f ? "выкл" : Mathf.RoundToInt(v * 100f) + "%"; }

        string ShipLabel()
        {
            string title = playerEntry != null ? playerEntry.title : "—";
            return string.IsNullOrEmpty(GameSettings.PlayerShip) ? "случайный (" + title + ")" : title;
        }

        void RefreshItems()
        {
            switch (Page)
            {
                case MenuPage.Main:
                    items = new[]
                    {
                        "Начать бой",
                        "Режим: " + GameModes.Title(Mode),
                        "Корабль: " + ShipLabel(),
                        SeatCenterLabel(),
                        "Настройки",
                        "Выход из игры"
                    };
                    break;
                case MenuPage.Pause:
                    items = new[] { "Продолжить", SeatCenterLabel(), "Настройки", "В главное меню" };
                    break;
                case MenuPage.Settings:
                    items = new[]
                    {
                        "Сила платформы: " + Percent(GameSettings.PlatformStrength),
                        platform.xDofEnabled ? "Вывод 4DoF: вкл." : "Вывод 4DoF: выкл.",
                        "Тест наклона 4DoF",
                        "Громкость: " + Percent(GameSettings.Volume),
                        "Ведущая рука: " + (GameSettings.LeftHanded ? "левая" : "правая"),
                        "Назад"
                    };
                    break;
                default:
                    items = new string[0];
                    break;
            }
        }

        void OpenPage(MenuPage page)
        {
            if (page != MenuPage.Settings) platform.CancelTiltTest();
            Page = page;
            MenuIndex = 0;
            menuStickArmed = false;
            RefreshItems();
        }

        string SeatCenterLabel() => platform.SeatCenterHeld ? "Возобновить движение кресла" : "Центровка кресла";

        void ToggleSeatCenter()
        {
            bool hold = !platform.SeatCenterHeld;
            platform.SetSeatCenter(hold);
            recenterPending = hold;
            RefreshItems();
        }

        void UpdateMenu()
        {
            if (busy) return;
            int modeStep = input.ModeStep;
            if (Page == MenuPage.Main && modeStep != 0)
            {
                GameSettings.CycleMode(modeStep);
                RefreshItems();
                Sfx.Play2D(Sfx.Click, 0.7f);
            }

            int step = input.MenuStep;
            float vertical = input.Move.y;
            if (Mathf.Abs(vertical) < 0.3f) menuStickArmed = true;
            else if (menuStickArmed && Mathf.Abs(vertical) > 0.6f)
            {
                menuStickArmed = false;
                if (step == 0) step = vertical > 0f ? -1 : 1;
            }
            int next = Mathf.Clamp(MenuIndex + step, 0, items.Length - 1);
            if (next != MenuIndex)
            {
                MenuIndex = next;
                Sfx.Play2D(Sfx.Click, 0.7f);
            }
            if (input.ConfirmDown)
            {
                Sfx.Play2D(Sfx.Click, 1f);
                OnMenuConfirm(MenuIndex);
            }
        }

        void OnMenuConfirm(int index)
        {
            if (busy) return;
            switch (Page)
            {
                case MenuPage.Main:
                    if (index == 0) StartCoroutine(StartBattle());
                    else if (index == 1) { GameSettings.CycleMode(); RefreshItems(); }
                    else if (index == 2) StartCoroutine(NextPlayerShip());
                    else if (index == 3) ToggleSeatCenter();
                    else if (index == 4) { settingsReturn = MenuPage.Main; OpenPage(MenuPage.Settings); }
                    else Quit();
                    break;

                case MenuPage.Pause:
                    if (index == 0) Resume();
                    else if (index == 1) ToggleSeatCenter();
                    else if (index == 2) { settingsReturn = MenuPage.Pause; OpenPage(MenuPage.Settings); }
                    else
                    {
                        Time.timeScale = 1f;
                        AudioListener.pause = false;
                        OpenPage(MenuPage.None);
                        StartCoroutine(ReturnToMenu());
                    }
                    break;

                case MenuPage.Settings:
                    if (index == 0) GameSettings.CycleStrength();
                    else if (index == 1) platform.SetOutputEnabled(!platform.xDofEnabled);
                    else if (index == 2)
                    {
                        if (platform.IsTiltTesting) platform.CancelTiltTest();
                        else if (!platform.TryStartTiltTest())
                            Debug.Log("4DoF: для теста включите вывод, снимите центровку и дождитесь нейтральной команды.", this);
                    }
                    else if (index == 3) GameSettings.CycleVolume();
                    else if (index == 4) GameSettings.ToggleHand();
                    else { OpenPage(settingsReturn); return; }
                    RefreshItems();
                    break;
            }
        }

        /// <summary>«Корабль»: случайный → корабли каталога по порядку → снова случайный. Игрок сразу оказывается на мостике нового.</summary>
        IEnumerator NextPlayerShip()
        {
            if (catalog == null || catalog.earth.Count == 0) yield break;
            busy = true;
            int current = -1;
            for (int i = 0; i < catalog.earth.Count; i++)
                if (catalog.earth[i].prefab != null && catalog.earth[i].prefab.name == GameSettings.PlayerShip) current = i;
            int next = current + 1;
            GameSettings.PlayerShip = next < catalog.earth.Count && catalog.earth[next].prefab != null ? catalog.earth[next].prefab.name : "";
            GameSettings.Save();

            yield return StartCoroutine(fader.Fade(1f, 0.25f));
            SpawnPlayerShip();
            RefreshItems();
            yield return StartCoroutine(fader.Fade(0f, 0.35f));
            busy = false;
        }

        void Pause()
        {
            if (busy) return;
            OpenPage(MenuPage.Pause);
            Time.timeScale = 0f;
            AudioListener.pause = true;
            platform.HoldNeutral(true);
            HideAim();
        }

        void Resume()
        {
            OpenPage(MenuPage.None);
            Time.timeScale = 1f;
            AudioListener.pause = false;
            platform.HoldNeutral(false);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- переходы ----------

        /// <summary>«Начать бой»: затемнение, открытое море, союзники рядом, противник по режиму (раздел 5 GDD).</summary>
        IEnumerator StartBattle()
        {
            busy = true;
            OpenPage(MenuPage.None);
            yield return StartCoroutine(fader.Fade(1f, 0.6f));

            Sea.Calm = 1f;
            // Союзники — случайные, по возможности разные и не такие, как у игрока.
            var used = new List<ShipCatalog.Entry> { playerEntry };
            for (int i = 0; i < allySlots.Length; i++)
            {
                var entry = catalog != null ? catalog.RandomEarth(used) : null;
                used.Add(entry);
                Ship ally = SpawnShip(entry, allySlots[i], Team.Fleet);
                ally.motor.telegraph = 1;
                AddToFleet(ally);
            }
            ShipsAtStart = World.Fleet.Count;

            // Противник — после флота: пришельцы разворачиваются к его центру.
            switch (Mode)
            {
                case GameMode.Boss:
                    SpawnAlien(bossSlot, null, true);
                    break;
                case GameMode.Invasion:
                    var usedAliens = new List<ShipCatalog.Entry>();
                    for (int i = 0; i < alienSlots.Length; i++) SpawnAlien(alienSlots[i], usedAliens, false);
                    break;
                default:
                    var usedEnemy = new List<ShipCatalog.Entry>();
                    for (int i = 0; i < enemySlots.Length; i++)
                    {
                        var entry = catalog != null ? catalog.RandomEarth(usedEnemy) : null;
                        usedEnemy.Add(entry);
                        Ship enemy = SpawnShip(entry, enemySlots[i], Team.Enemy);
                        enemy.motor.telegraph = 1;
                        AddEnemy(enemy);
                    }
                    break;
            }

            State = GameState.Intro;
            platform.HoldNeutral(false);
            BattleTime = 0f;
            introTimer = 0f;
            stickArmed = true;
            yield return StartCoroutine(fader.Fade(0f, 0.8f));
            busy = false;
        }

        void SpawnAlien(ShipSlot slot, List<ShipCatalog.Entry> used, bool boss)
        {
            var entry = catalog != null ? catalog.RandomAlien(used) : null;
            if (used != null) used.Add(entry);
            Vector3 pos = slot != null ? slot.transform.position : new Vector3(0f, 0f, 900f);
            var alien = AlienShip.Spawn(pos, entry != null ? entry.prefab : null, entry != null ? entry.title : "Пришелец", boss);
            if (boss) alien.Begin(Balance.BossDamageScale, 1f);
            else alien.Begin(Balance.InvasionDamageScale, Balance.InvasionAttackScale);
            AddEnemy(alien);
        }

        /// <summary>Пришельцы поднимаются из воды; эскадры людей сначала сходятся. Потом — огонь.</summary>
        bool IntroFinished()
        {
            if (Mode == GameMode.Humans) return introTimer >= Balance.HumansIntroTime;
            for (int i = 0; i < World.Aliens.Count; i++)
                if (World.Aliens[i] != null && World.Aliens[i].IsAlive && !World.Aliens[i].IntroDone) return false;
            return true;
        }

        IEnumerator ReturnToMenu()
        {
            busy = true;
            platform.HoldNeutral(true);   // платформа уходит в нейтраль за время затемнения
            yield return StartCoroutine(fader.Fade(1f, 0.6f));
            ReloadScene();
        }

        void OnShipDestroyed(Ship s)
        {
            if (s != World.PlayerShip || transferRunning) return;
            if (State != GameState.Intro && State != GameState.Battle) return;
            // Изменнику пересаживаться не на что: свои корабли его не примут.
            if (World.PlayerTraitor)
                StartCoroutine(EndingRoutine("ВОЕННЫЙ ТРИБУНАЛ",
                    "Ваш корабль потоплен. Вас подняли из воды и отдали под военный суд за огонь по своим.", 2.5f));
            else StartCoroutine(TransferRoutine());
        }

        /// <summary>
        /// Гибель корабля и пересадка (раздел 5 GDD): тревога, взрывы, нарастающий крен, затемнение;
        /// затем игрок появляется на мостике ближайшего уцелевшего союзника. Нет союзников — поражение.
        /// </summary>
        IEnumerator TransferRoutine()
        {
            transferRunning = true;
            State = GameState.Transfer;
            HideAim();

            while (true)
            {
                Ship old = World.PlayerShip;
                Vector3 oldPos = old != null ? old.transform.position : Vector3.zero;

                Sfx.Play2D(Sfx.Alarm, 1f);
                yield return new WaitForSeconds(1.2f);
                Sfx.Play2D(Sfx.Alarm, 1f);
                yield return new WaitForSeconds(1.3f);

                platform.HoldNeutral(true);   // платформа возвращается в нейтраль за время затемнения
                yield return StartCoroutine(fader.Fade(1f, 0.8f));

                Ship next = World.NearestAlive(oldPos);
                if (next == null)
                {
                    yield return StartCoroutine(DefeatRoutine());
                    transferRunning = false;
                    yield break;
                }

                if (old != null) old.isPlayer = false;
                AttachBridge(next);   // новый корабль сохраняет свою прочность
                yield return new WaitForSeconds(0.7f);

                platform.HoldNeutral(false);
                GameEvents.Raise(MotionEventType.Transfer, Vector3.zero, 1f);
                yield return StartCoroutine(fader.Fade(0f, 0.8f));

                // Новый корабль могли потопить, пока шло затемнение, — тогда пересаживаемся ещё раз.
                if (World.PlayerShip != null && World.PlayerShip.IsAlive) break;
            }

            State = World.BattleActive ? GameState.Battle : GameState.Intro;
            stickArmed = true;
            transferRunning = false;
        }

        /// <summary>Поражение: уничтожены все дружеские корабли. Экран поражения, затем меню.</summary>
        IEnumerator DefeatRoutine()
        {
            State = GameState.Defeat;
            World.BattleActive = false;
            fader.ShowMessage("ПОРАЖЕНИЕ\n<size=44>Все корабли флота уничтожены</size>");
            yield return new WaitForSeconds(5f);
            ReloadScene();   // экран уже тёмный — меню откроется из затемнения
        }

        /// <summary>
        /// Альтернативная концовка изменника: затемнение, надпись, затем меню. delay — сколько секунд
        /// ещё видно поле боя (например, как тонет корабль).
        /// </summary>
        IEnumerator EndingRoutine(string title, string text, float delay)
        {
            busy = true;
            transferRunning = true;
            State = GameState.Ending;
            World.BattleActive = false;
            HideAim();
            Sfx.Play2D(Sfx.Alarm, 1f);
            yield return new WaitForSeconds(delay);
            platform.HoldNeutral(true);
            yield return StartCoroutine(fader.Fade(1f, 1.2f));
            fader.ShowMessage(title + "\n<size=44>" + text + "</size>");
            yield return new WaitForSeconds(7f);
            ReloadScene();
        }

        /// <summary>Огонь по своим: набрал порог урона по союзникам или потопил союзника — изменник.</summary>
        void CheckTraitor()
        {
            if (World.PlayerTraitor) return;
            if (World.FriendlyDamage < Balance.TraitorDamage && World.FriendlyKills == 0) return;
            World.PlayerTraitor = true;
            Sfx.Play2D(Sfx.Alarm, 1f);
            HapticsAdapter.Pulse(GameSettings.LeftHanded, 1f, 0.4f);
        }

        /// <summary>
        /// Столкновения: корпуса — прямоугольники длины × ширины в плоскости воды; пересеклись — гибнут оба.
        /// Касается всех надводных кораблей: игрока, союзников и вражеской эскадры.
        /// </summary>
        void CheckCollisions()
        {
            collisionShips.Clear();
            for (int i = 0; i < World.Fleet.Count; i++)
                if (World.Fleet[i] != null && World.Fleet[i].IsAlive) collisionShips.Add(World.Fleet[i]);
            for (int i = 0; i < World.EnemyShips.Count; i++)
                if (World.EnemyShips[i] != null && World.EnemyShips[i].IsAlive) collisionShips.Add(World.EnemyShips[i]);

            for (int i = 0; i < collisionShips.Count; i++)
                for (int j = i + 1; j < collisionShips.Count; j++)
                {
                    Ship a = collisionShips[i], b = collisionShips[j];
                    if (!a.IsAlive || !b.IsAlive || !HullsOverlap(a, b)) continue;
                    Vector3 contact = (a.transform.position + b.transform.position) * 0.5f + Vector3.up * 6f;
                    Sfx.PlayAt(Sfx.BigExplosion, contact, 1f);
                    a.Collide(contact);
                    b.Collide(contact);
                }
        }

        readonly List<Ship> collisionShips = new List<Ship>();

        /// <summary>Пересечение двух повёрнутых прямоугольников корпусов (теорема о разделяющей оси, 4 оси).</summary>
        static bool HullsOverlap(Ship a, Ship b)
        {
            Vector3 d = b.transform.position - a.transform.position; d.y = 0f;
            if (d.magnitude > (a.hullLength + b.hullLength) * 0.5f) return false;
            Vector3 af = Flat(a.transform.forward), ar = new Vector3(af.z, 0f, -af.x);
            Vector3 bf = Flat(b.transform.forward), br = new Vector3(bf.z, 0f, -bf.x);
            float aL = a.hullLength * 0.46f, aB = a.hullBeam * 0.42f;
            float bL = b.hullLength * 0.46f, bB = b.hullBeam * 0.42f;
            foreach (var n in new[] { af, ar, bf, br })
            {
                float ra = Mathf.Abs(Vector3.Dot(af, n)) * aL + Mathf.Abs(Vector3.Dot(ar, n)) * aB;
                float rb = Mathf.Abs(Vector3.Dot(bf, n)) * bL + Mathf.Abs(Vector3.Dot(br, n)) * bB;
                if (Mathf.Abs(Vector3.Dot(d, n)) > ra + rb) return false;
            }
            return true;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        /// <summary>
        /// Конец боя. Обычный: противник уничтожен — победа, итог на центральном мониторе.
        /// Изменника: противник разбит — трибунал; флот погиб, а противник цел — игрока принимают к себе.
        /// </summary>
        void CheckVictory()
        {
            bool enemyDown = World.Enemies.Count > 0 && World.EnemiesAlive == 0;
            if (World.PlayerTraitor)
            {
                bool aliens = Mode != GameMode.Humans;
                if (enemyDown)
                    StartCoroutine(EndingRoutine("ВОЕННЫЙ ТРИБУНАЛ",
                        (aliens ? "Пришельцы разбиты" : "Вражеская эскадра разбита") + ", но за огонь по своим вы отданы под военный суд.", 3f));
                else if (World.AlliesAlive == 0)
                    StartCoroutine(EndingRoutine(aliens ? "В РЯДАХ ПРИШЕЛЬЦЕВ" : "НА СТОРОНЕ ВРАГА",
                        aliens ? "Флот Земли уничтожен. Пришельцы принимают вас в свои ряды."
                               : "Флот уничтожен. Вражеский адмирал принимает вас в свою эскадру.", 3f));
                return;
            }
            if (!enemyDown) return;
            State = GameState.Victory;
            World.BattleActive = false;
            World.FleetInvulnerable = true;
            Survivors = World.AliveCount;
            victoryTimer = 0f;
        }

        // ---------- кадр ----------

        void Update()
        {
            Ship ship = World.PlayerShip;
            TelemetryBus.FromShip(ship);
            if (input.RecenterDown) ToggleSeatCenter();
            if (recenterPending && platform.NeutralCommand)
            {
                rig.Calibrate();
                recenterPending = false;
            }

            float speed01 = TelemetryBus.Current.speed01;
            if (hum != null)
            {
                hum.volume = 0.06f + 0.22f * speed01;
                hum.pitch = 0.8f + 0.5f * speed01;
            }

            float rudder = ReadRudder();
            bridge.SetHelm(rudder);
            if (Page != MenuPage.None)
            {
                // Кнопка меню на паузе возвращает в бой.
                bool inPause = Page == MenuPage.Pause || (Page == MenuPage.Settings && settingsReturn == MenuPage.Pause);
                if (inPause && input.MenuDown && !busy) Resume();
                else UpdateMenu();
                return;
            }

            switch (State)
            {
                case GameState.Intro:
                    introTimer += Time.deltaTime;
                    UpdatePlayerControl(ship, rudder);
                    CheckCollisions();
                    CheckTraitor();
                    if (IntroFinished())
                    {
                        State = GameState.Battle;
                        World.BattleActive = true;
                    }
                    if (input.MenuDown) Pause();
                    break;

                case GameState.Battle:
                    BattleTime += Time.deltaTime;
                    UpdatePlayerControl(ship, rudder);
                    CheckCollisions();
                    CheckTraitor();
                    CheckVictory();
                    if (State == GameState.Battle && input.MenuDown) Pause();
                    break;

                case GameState.Transfer:
                    HideAim();
                    CheckCollisions();
                    break;

                case GameState.Victory:
                    UpdatePlayerControl(ship, rudder);
                    victoryTimer += Time.deltaTime;
                    if (!busy && (victoryTimer > 15f || (victoryTimer > 4f && input.FireDown)))
                        StartCoroutine(ReturnToMenu());
                    break;

                default:
                    HideAim();
                    break;
            }
        }

        /// <summary>Схема управления из раздела 3 GDD.</summary>
        void UpdatePlayerControl(Ship ship, float rudder)
        {
            if (ship == null || !ship.IsAlive) { HideAim(); return; }

            ShipMotor motor = ship.motor;
            motor.PedalDrive = input.PedalDrive;
            if (motor.PedalDrive.HasValue)
            {
                stickArmed = false;
                motor.telegraph = 0;
            }
            else
            {
                float vertical = input.Move.y;
                if (Mathf.Abs(vertical) < 0.3f) stickArmed = true;
                else if (stickArmed && Mathf.Abs(vertical) > 0.6f)
                {
                    stickArmed = false;
                    int before = motor.telegraph;
                    motor.telegraph = Mathf.Clamp(before + (vertical > 0f ? 1 : -1), -2, 2);
                    if (motor.telegraph != before) HapticsAdapter.Pulse(GameSettings.LeftHanded, 0.5f, 0.05f);
                }
            }
            motor.rudderCmd = rudder;

            MainBattery battery = ship.battery;
            bool hasRay = TryGetPlayerAimRay(ship.motor.heading, out Ray ray);
            battery.HasAim = hasRay;
            if (hasRay) battery.AimPoint = ComputeAimPoint(ray, ship.transform.position, joystickAiming);

            reticle.gameObject.SetActive(hasRay);
            if (hasRay)
            {
                // Перекрестие всегда смотрит на игрока и держит один угловой размер.
                Vector3 eye = rig.cam.transform.position;
                reticle.position = battery.AimPoint;
                reticle.rotation = Quaternion.LookRotation(battery.AimPoint - eye);
                float d = Vector3.Distance(eye, battery.AimPoint);
                reticle.localScale = Vector3.one * Mathf.Clamp(d * 0.04f, 2f, 120f);
                Color c;
                if (!battery.Ready) c = new Color(1f, 0.25f, 0.2f, 0.9f);                                   // перезарядка
                else if (battery.AlignedCount == battery.TurretCount) c = new Color(0.3f, 1f, 0.4f, 0.9f);  // все башни навелись
                else if (battery.AlignedCount > 0) c = new Color(1f, 0.9f, 0.3f, 0.9f);                     // часть башен
                else c = new Color(1f, 0.6f, 0.2f, 0.9f);                                                   // башни доворачиваются
                Vfx.SetTint(reticleMat, c);
            }

            bool showLine = hasRay && !joystickAiming && !input.Desktop;
            aimLine.enabled = showLine;
            if (showLine)
            {
                aimLine.SetPosition(0, ray.origin);
                aimLine.SetPosition(1, ray.origin + ray.direction * 30f);
            }

            // Курок — залп, когда башни навелись; затем перезарядка.
            if (hasRay && input.FireDown) battery.Fire();
        }

        float ReadRudder()
        {
            if (input.TryGetMozaRudder(out float wheel)) return wheel;
            float steering = input.Move.x;
            return Mathf.Abs(steering) >= 0.15f ? steering : 0f;
        }

        bool TryGetPlayerAimRay(float heading, out Ray ray)
        {
            if (!input.JoystickConnected)
            {
                joystickAiming = false;
                return input.TryGetAimRay(out ray);
            }

            if (!joystickAiming)
            {
                aimYaw = 0f;
                aimElevation = -1.5f;
                joystickAiming = true;
            }

            Vector2 stick = input.JoystickAim;
            float dt = Time.deltaTime;
            aimYaw = Mathf.Repeat(aimYaw + stick.x * joystickAimSpeed.x * dt, 360f);
            float vertical = invertJoystickAimY ? -stick.y : stick.y;
            aimElevation = Mathf.Clamp(aimElevation + vertical * joystickAimSpeed.y * dt, -40f, 15f);
            Vector3 direction = Quaternion.Euler(-aimElevation, heading + aimYaw, 0f) * Vector3.forward;
            ray = new Ray(rig.cam.transform.position, direction);
            return true;
        }

        static Vector3 ComputeAimPoint(Ray ray, Vector3 shipPos, bool keepElevation)
        {
            const float maxRange = 3000f;
            RaycastHit hit;
            // Собственный корабль лежит в слое Ignore Raycast и в маску по умолчанию не попадает.
            if (Physics.Raycast(ray, out hit, 5000f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point;

            Vector3 flatDir = new Vector3(ray.direction.x, 0f, ray.direction.z);
            if (flatDir.sqrMagnitude < 1e-6f) flatDir = Vector3.forward;
            flatDir.Normalize();
            Vector3 origin = new Vector3(ray.origin.x, 0f, ray.origin.z);

            if (ray.direction.y < -0.002f)
            {
                float t = -ray.origin.y / ray.direction.y;
                Vector3 p = ray.origin + ray.direction * t;
                p.y = 0f;
                Vector3 fromShip = p - new Vector3(shipPos.x, 0f, shipPos.z);
                if (fromShip.magnitude <= maxRange) return p;
            }
            return keepElevation ? ray.GetPoint(maxRange) : origin + flatDir * maxRange;
        }

        void HideAim()
        {
            if (reticle != null) reticle.gameObject.SetActive(false);
            if (aimLine != null) aimLine.enabled = false;
        }
    }
}
