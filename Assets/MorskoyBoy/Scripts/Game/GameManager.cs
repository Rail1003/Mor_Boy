using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorskoyBoy
{
    /// <summary>Состояния игрового цикла со схемы в разделе 5 GDD.</summary>
    public enum GameState { Menu, Intro, Battle, Transfer, Victory, Defeat }

    public enum MenuPage { None, Main, Pause, Settings }

    /// <summary>
    /// Слой игры (разделы 5 и 9 GDD): меню на мостике → начало боя → бой → пересадка / победа / поражение.
    /// Здесь же управление кораблём игрока (раздел 3, «Схема управления»).
    ///
    /// Всё, что видно в игре, расставлено в сцене (её собирает «Морской бой → Собрать сцену», дальше
    /// она правится в редакторе). Союзники и враг в меню скрыты и появляются по «Начать бой» там,
    /// где стоят в сцене. Возврат в меню — перезагрузка сцены.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        public GameState State { get; private set; }
        public MenuPage Page { get; private set; }
        public float BattleTime { get; private set; }
        public int ShipsAtStart { get; private set; }
        public int Survivors { get; private set; }
        public string[] MenuItems { get { return items; } }
        public int MenuIndex { get { return bridge != null ? bridge.menuLever.Index : 0; } }

        [Header("Игрок")]
        public PlayerRig rig;
        public ScreenFader fader;
        [Tooltip("Мостик переезжает на корабль игрока и при пересадке — на следующий; смещение от BridgeAnchor сохраняется.")]
        public Bridge bridge;

        [Header("Мир")]
        public SeaSurface sea;
        [Tooltip("Корабль, на мостике которого игрок начинает.")]
        public Ship playerShip;
        [Tooltip("Союзники: в меню скрыты, по «Начать бой» появляются там, где стоят в сцене.")]
        public Ship[] allies = new Ship[0];
        [Tooltip("Инопланетный корабль: в меню скрыт, по «Начать бой» поднимается из воды в своей точке сцены.")]
        public AlienShip alien;

        [Header("Прицел")]
        public Transform reticle;
        public LineRenderer aimLine;

        ShipInput input;
        PlatformAdapter platform;
        AudioSource hum;
        Material reticleMat;

        string[] items = new string[0];
        MenuPage settingsReturn = MenuPage.Main;
        bool busy, transferRunning, stickArmed = true;
        float victoryTimer;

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
            World.Root = new GameObject("Effects").transform;   // снаряды, взрывы, звуки — то, что живёт секунды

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

            bridge.menuLever.Confirmed += OnMenuConfirm;

            // Свой экземпляр материала прицела: его цвет меняется каждый кадр.
            reticleMat = reticle.GetComponent<Renderer>().material;
            HideAim();

            // Союзники и враг ждут начала боя.
            for (int i = 0; i < allies.Length; i++)
                if (allies[i] != null) allies[i].gameObject.SetActive(false);
            if (alien != null) alien.gameObject.SetActive(false);
        }

        /// <summary>Меню: линкор стоит на спокойной воде, платформа слегка покачивается (раздел 5 GDD).</summary>
        void Start()
        {
            Sea.Calm = 0.3f;
            AddToFleet(playerShip);
            AttachBridge(playerShip);
            State = GameState.Menu;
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

        // ---------- мир ----------

        void AddToFleet(Ship s)
        {
            s.Destroyed += OnShipDestroyed;
            World.Fleet.Add(s);
            World.FleetNames.Add(s.displayName);
        }

        /// <summary>
        /// Посадить игрока на мостик корабля. Мостик один на весь флот и просто переезжает (раздел 4 GDD);
        /// его смещение от BridgeAnchor, выставленное в сцене, сохраняется.
        /// </summary>
        void AttachBridge(Ship s)
        {
            Vector3 localPos = bridge.transform.localPosition;
            Quaternion localRot = bridge.transform.localRotation;
            bridge.transform.SetParent(s.bridgeAnchor, false);
            bridge.transform.localPosition = localPos;
            bridge.transform.localRotation = localRot;
            s.SetPlayer(true);
            World.PlayerShip = s;
            rig.Follow(bridge.headAnchor);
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

        void RefreshItems()
        {
            switch (Page)
            {
                case MenuPage.Main:
                    items = new[] { "Начать бой", "Настройки", "Выход из игры" };
                    break;
                case MenuPage.Pause:
                    items = new[] { "Продолжить", "Настройки", "В главное меню" };
                    break;
                case MenuPage.Settings:
                    items = new[]
                    {
                        "Сила платформы: " + Percent(GameSettings.PlatformStrength),
                        "Громкость: " + Percent(GameSettings.Volume),
                        "Калибровка кресла",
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
            Page = page;
            RefreshItems();
            bridge.menuLever.Active = page != MenuPage.None;
            bridge.menuLever.SetCount(Mathf.Max(1, items.Length));
        }

        void OnMenuConfirm(int index)
        {
            if (busy) return;
            switch (Page)
            {
                case MenuPage.Main:
                    if (index == 0) StartCoroutine(StartBattle());
                    else if (index == 1) { settingsReturn = MenuPage.Main; OpenPage(MenuPage.Settings); }
                    else Quit();
                    break;

                case MenuPage.Pause:
                    if (index == 0) Resume();
                    else if (index == 1) { settingsReturn = MenuPage.Pause; OpenPage(MenuPage.Settings); }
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
                    else if (index == 1) GameSettings.CycleVolume();
                    else if (index == 2) rig.Calibrate();
                    else if (index == 3) GameSettings.ToggleHand();
                    else { OpenPage(settingsReturn); return; }
                    RefreshItems();
                    break;
            }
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

        /// <summary>«Начать бой»: затемнение, открытое море, союзники рядом, враг напротив (раздел 5 GDD).</summary>
        IEnumerator StartBattle()
        {
            busy = true;
            OpenPage(MenuPage.None);
            yield return StartCoroutine(fader.Fade(1f, 0.6f));

            Sea.Calm = 1f;
            for (int i = 0; i < allies.Length; i++)
            {
                Ship ally = allies[i];
                if (ally == null) continue;
                ally.gameObject.SetActive(true);
                ally.motor.telegraph = 1;
                AddToFleet(ally);
            }
            ShipsAtStart = World.Fleet.Count;

            // Враг — после флота: разворачивается к его центру.
            if (alien != null)
            {
                alien.gameObject.SetActive(true);
                alien.Begin();
                World.Alien = alien;
            }

            State = GameState.Intro;
            BattleTime = 0f;
            stickArmed = true;
            yield return StartCoroutine(fader.Fade(0f, 0.8f));
            busy = false;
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
            if (State == GameState.Intro || State == GameState.Battle) StartCoroutine(TransferRoutine());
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

        /// <summary>Победа: прочность инопланетного корабля упала до нуля. Итог — на центральном мониторе.</summary>
        void CheckVictory()
        {
            if (World.Alien != null && World.Alien.IsAlive) return;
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
            if (input.RecenterDown) rig.Calibrate();

            float speed01 = TelemetryBus.Current.speed01;
            if (hum != null)
            {
                hum.volume = 0.06f + 0.22f * speed01;
                hum.pitch = 0.8f + 0.5f * speed01;
            }
            bridge.SetTelegraph(ship != null ? ship.motor.telegraph : 0);

            if (Page != MenuPage.None)
            {
                // Кнопка меню на паузе возвращает в бой.
                bool inPause = Page == MenuPage.Pause || (Page == MenuPage.Settings && settingsReturn == MenuPage.Pause);
                if (inPause && input.MenuDown && !busy) Resume();
                return;
            }

            switch (State)
            {
                case GameState.Intro:
                    UpdatePlayerControl(ship);
                    if (World.Alien != null && World.Alien.IntroDone)
                    {
                        State = GameState.Battle;
                        World.BattleActive = true;
                    }
                    if (input.MenuDown) Pause();
                    break;

                case GameState.Battle:
                    BattleTime += Time.deltaTime;
                    UpdatePlayerControl(ship);
                    CheckVictory();
                    if (State == GameState.Battle && input.MenuDown) Pause();
                    break;

                case GameState.Victory:
                    UpdatePlayerControl(ship);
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
        void UpdatePlayerControl(Ship ship)
        {
            if (ship == null || !ship.IsAlive) { HideAim(); return; }

            // Стик вверх-вниз щёлкает телеграф на одно положение; влево-вправо — руль.
            Vector2 move = input.Move;
            if (Mathf.Abs(move.y) < 0.3f)
            {
                stickArmed = true;
            }
            else if (stickArmed && Mathf.Abs(move.y) > 0.6f)
            {
                stickArmed = false;
                int next = Mathf.Clamp(ship.motor.telegraph + (move.y > 0f ? 1 : -1), -2, 2);
                if (next != ship.motor.telegraph)
                {
                    ship.motor.telegraph = next;
                    Sfx.Play2D(Sfx.Click, 0.8f);
                    HapticsAdapter.Pulse(GameSettings.LeftHanded, 0.5f, 0.05f);
                }
            }
            ship.motor.rudderCmd = Mathf.Abs(move.x) < 0.15f ? 0f : move.x;

            // Контроллер-указка: прицельная марка на воде и на цели, башни доворачиваются за ней.
            Ray ray;
            bool hasRay = input.TryGetAimRay(out ray);
            MainBattery battery = ship.battery;
            if (hasRay)
            {
                battery.AimPoint = ComputeAimPoint(ray, ship.transform.position);
                battery.HasAim = true;
            }

            reticle.gameObject.SetActive(hasRay);
            if (hasRay)
            {
                reticle.position = battery.AimPoint;
                float d = Vector3.Distance(rig.cam.transform.position, battery.AimPoint);
                reticle.localScale = Vector3.one * Mathf.Clamp(d * 0.012f, 1.5f, 40f);
                Color c;
                if (!battery.Ready) c = new Color(1f, 0.25f, 0.2f, 0.75f);                                   // перезарядка
                else if (battery.AlignedCount == battery.TurretCount) c = new Color(0.3f, 1f, 0.4f, 0.75f);  // все башни навелись
                else if (battery.AlignedCount > 0) c = new Color(1f, 0.9f, 0.3f, 0.75f);                     // часть башен
                else c = new Color(1f, 0.6f, 0.2f, 0.75f);                                                   // башни доворачиваются
                reticleMat.color = c;
            }

            bool showLine = hasRay && !input.Desktop;
            aimLine.enabled = showLine;
            if (showLine)
            {
                aimLine.SetPosition(0, ray.origin);
                aimLine.SetPosition(1, ray.origin + ray.direction * 30f);
            }

            // Курок — залп, когда башни навелись; затем перезарядка.
            if (input.FireDown) battery.Fire();
        }

        static Vector3 ComputeAimPoint(Ray ray, Vector3 shipPos)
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
            return origin + flatDir * maxRange;
        }

        void HideAim()
        {
            if (reticle != null) reticle.gameObject.SetActive(false);
            if (aimLine != null) aimLine.enabled = false;
        }
    }
}
