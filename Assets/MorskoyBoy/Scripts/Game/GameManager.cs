using System.Collections;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>Состояния игрового цикла со схемы в разделе 5 GDD.</summary>
    public enum GameState { Menu, Intro, Battle, Transfer, Victory, Defeat }

    public enum MenuPage { None, Main, Pause, Settings }

    /// <summary>
    /// Слой игры (разделы 5 и 9 GDD): меню на мостике → начало боя → бой → пересадка / победа / поражение.
    /// Здесь же управление кораблём игрока (раздел 3, «Схема управления») и сборка всей сцены кодом.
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

        public Bridge bridge;

        PlayerRig rig;
        ShipInput input;
        PlatformAdapter platform;
        ScreenFader fader;
        SeaSurface sea;
        AudioSource hum;
        Transform reticle;
        Material reticleMat;
        LineRenderer aimLine;

        string[] items = new string[0];
        MenuPage settingsReturn = MenuPage.Main;
        bool busy, transferRunning, stickArmed = true;
        float victoryTimer;

        public static GameManager Create()
        {
            var go = new GameObject("MorskoyBoy");
            return go.AddComponent<GameManager>();
        }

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

        // ---------- сборка сцены ----------

        void Awake()
        {
            I = this;
            GameSettings.Load();

            // Камеры сцены нам не нужны: голова игрока — в PlayerRig.
            Camera[] existing = Camera.allCameras;
            for (int i = 0; i < existing.Length; i++) existing[i].gameObject.SetActive(false);

            World.Root = new GameObject("World").transform;
            input = gameObject.AddComponent<ShipInput>();
            rig = PlayerRig.Create();
            platform = gameObject.AddComponent<PlatformAdapter>();
            gameObject.AddComponent<HapticsAdapter>();
            fader = ScreenFader.Create(rig.cam.transform);
            Sfx.Init(rig.cam.transform);
            hum = Sfx.Loop(Sfx.Hum, rig.cam.transform, 0.1f, false);

            SetupEnvironment();
            sea = SeaSurface.Create(transform);
            sea.follow = rig.transform;

            bridge = Bridge.Build();
            bridge.menuLever.Confirmed += OnMenuConfirm;

            // Прицельная марка и тонкий луч от контроллера-указки.
            reticleMat = Vfx.UnlitInstance(new Color(0.3f, 1f, 0.4f, 0.75f));
            reticle = Vfx.Prim(PrimitiveType.Sphere, "Reticle", transform, Vector3.zero, Vector3.one, reticleMat).transform;
            reticle.gameObject.SetActive(false);
            var lineGo = new GameObject("AimLine");
            lineGo.transform.SetParent(transform, false);
            aimLine = lineGo.AddComponent<LineRenderer>();
            aimLine.useWorldSpace = true;
            aimLine.positionCount = 2;
            aimLine.startWidth = 0.008f;
            aimLine.endWidth = 0.003f;
            aimLine.sharedMaterial = Vfx.Unlit(new Color(0.5f, 0.9f, 1f, 0.5f));
            aimLine.enabled = false;

            BuildMenuWorld();
        }

        void Start() { StartCoroutine(fader.Fade(0f, 1f)); }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (I == this) I = null;
        }

        /// <summary>Сумерки над открытым морем: холодный свет, туман к горизонту (раздел 6 GDD, «Арена»).</summary>
        void SetupEnvironment()
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            sunGo.transform.rotation = Quaternion.Euler(14f, -150f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.72f, 0.8f, 1f);
            sun.intensity = 0.85f;
            sun.shadows = LightShadows.None;

            Color horizon = new Color(0.27f, 0.36f, 0.46f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.2f, 0.25f, 0.32f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 500f;
            RenderSettings.fogEndDistance = 7000f;
            RenderSettings.fogColor = horizon;

            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                var sky = new Material(skyShader);
                sky.SetFloat("_SunSize", 0.03f);
                sky.SetFloat("_AtmosphereThickness", 0.9f);
                sky.SetColor("_SkyTint", new Color(0.35f, 0.45f, 0.6f));
                sky.SetColor("_GroundColor", new Color(0.12f, 0.17f, 0.22f));
                sky.SetFloat("_Exposure", 0.55f);
                RenderSettings.skybox = sky;
                RenderSettings.sun = sun;
                rig.cam.clearFlags = CameraClearFlags.Skybox;
            }
            else
            {
                rig.cam.clearFlags = CameraClearFlags.SolidColor;
                rig.cam.backgroundColor = horizon;
            }
        }

        // ---------- мир ----------

        void ResetWorld()
        {
            bridge.transform.SetParent(null, false);
            if (World.Root != null) Destroy(World.Root.gameObject);
            World.Root = new GameObject("World").transform;
            World.Fleet.Clear();
            World.FleetNames.Clear();
            World.PlayerShip = null;
            World.Alien = null;
            World.BattleActive = false;
            World.FleetInvulnerable = false;
        }

        Ship SpawnShip(int index, Vector3 pos)
        {
            string shipName = ShipBuilder.Names[index % ShipBuilder.Names.Length];
            Ship s = ShipBuilder.Build(shipName);
            s.motor.Place(pos, 0f);
            s.Destroyed += OnShipDestroyed;
            World.Fleet.Add(s);
            World.FleetNames.Add(shipName);
            return s;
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
        }

        /// <summary>Меню: линкор стоит на спокойной воде, платформа слегка покачивается (раздел 5 GDD).</summary>
        void BuildMenuWorld()
        {
            ResetWorld();
            Sea.Calm = 0.3f;
            AttachBridge(SpawnShip(0, Vector3.zero));
            State = GameState.Menu;
            BattleTime = 0f;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            platform.HoldNeutral(false);
            HideAim();
            OpenPage(MenuPage.Main);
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

            ResetWorld();
            Sea.Calm = 1f;

            Ship player = SpawnShip(0, Vector3.zero);
            float[] offsets = { -300f, 300f, -600f, 600f, -900f, 900f };
            for (int i = 0; i < Balance.AllyCount && i < offsets.Length; i++)
            {
                Ship ally = SpawnShip(i + 1, new Vector3(offsets[i], 0f, -40f * (i + 1)));
                ally.motor.telegraph = 1;
            }
            ShipsAtStart = World.Fleet.Count;
            AttachBridge(player);

            World.Alien = AlienShip.Create(new Vector3(0f, 0f, 900f));

            State = GameState.Intro;
            BattleTime = 0f;
            stickArmed = true;
            yield return StartCoroutine(fader.Fade(0f, 0.8f));
            busy = false;
        }

        IEnumerator ReturnToMenu()
        {
            busy = true;
            yield return StartCoroutine(fader.Fade(1f, 0.6f));
            fader.ShowMessage(null);
            BuildMenuWorld();
            yield return StartCoroutine(fader.Fade(0f, 0.8f));
            busy = false;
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
            fader.ShowMessage(null);
            BuildMenuWorld();
            yield return StartCoroutine(fader.Fade(0f, 0.8f));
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
