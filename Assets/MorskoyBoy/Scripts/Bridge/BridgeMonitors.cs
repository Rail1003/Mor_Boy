using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace MorskoyBoy
{
    /// <summary>
    /// Мониторы мостика (раздел 4 GDD) — весь интерфейс игры, без плоского HUD перед лицом:
    ///  • центральный — меню / противник / итог боя;
    ///  • левый — РЛС кругового обзора: развёртка обегает экран, отметки целей вспыхивают, когда луч
    ///    проходит по ним, и гаснут до следующего оборота; у центра — засветка от волн (больше при повреждениях);
    ///  • правый — датчик корабля: стрелка прочности корпуса, ход, курс, руль, орудия, флот; чем меньше
    ///    прочность, тем сильнее помехи — снег, полосы, мерцание, дрожь стрелки; каждое попадание — всплеск помех;
    ///  • на пульте — дебаг-оверлей платформы: pitch и roll (раздел 2 GDD).
    /// Все экраны — как кинескопы: строки развёртки и затемнение по краям.
    /// </summary>
    public class BridgeMonitors : MonoBehaviour
    {
        const float RadarRange = 2400f;   // м, шкала
        const float ScopeRadius = 290f;   // пикс, радиус шкалы
        const float SweepPeriod = 3f;     // с на оборот развёртки
        const float DialRadius = 270f;

        static readonly Color TextColor = new Color(0.75f, 0.9f, 1f);
        static readonly Color Dim = new Color(0.4f, 0.5f, 0.58f);
        static readonly Color Good = new Color(0.35f, 0.95f, 0.5f);
        static readonly Color Warn = new Color(1f, 0.85f, 0.3f);
        static readonly Color Bad = new Color(1f, 0.35f, 0.3f);
        static readonly Color BarBack = new Color(0.1f, 0.16f, 0.2f);
        static readonly Color Friendly = new Color(0.45f, 1f, 0.55f);
        static readonly Color Hostile = new Color(1f, 0.55f, 0.25f);
        static readonly Color RadarDim = new Color(0.25f, 0.65f, 0.35f);

        // Ссылки на элементы экранов сохраняются в сцене.
        // центральный
        [SerializeField] Text centerTitle, centerBody, centerFooter, enemyInfo;
        [SerializeField] RectTransform enemyGroup;
        [SerializeField] UiBar enemyBar;
        // РЛС
        [SerializeField] RawImage radarSweep;
        [SerializeField] RawImage[] blips, clutter;
        [SerializeField] Text radarInfo;
        // датчик корабля
        [SerializeField] RectTransform gaugeContent, needle;
        [SerializeField] CanvasGroup gaugeGroup;
        [SerializeField] Text hpText, shipTitle, shipInfo, fleetInfo, signalWarning;
        [SerializeField] RawImage noise;
        [SerializeField] Image[] glitchBars;
        // оверлей платформы
        [SerializeField] Text pitchText, rollText;
        [SerializeField] UiBar pitchBar, rollBar;

        readonly StringBuilder sb = new StringBuilder(512);

        // РЛС: кому принадлежит отметка, когда и где её высветил луч.
        object[] blipOwner;
        float[] blipTime, clutterTime, clutterBearing;
        float sweep;
        // Датчик: показанная прочность, всплеск помех от попадания.
        float shownHp = 1f, lastHp = 1f, burst;

        public void Build(RectTransform center, RectTransform radar, RectTransform gauge, RectTransform platform)
        {
            // --- центральный монитор ---
            centerTitle = UiKit.Bold(UiKit.MakeText(center, "Title", new Vector2(0f, 235f), new Vector2(1180f, 90f), 58, TextAnchor.MiddleCenter, TextColor));
            centerBody = UiKit.MakeText(center, "Body", new Vector2(0f, -20f), new Vector2(1180f, 380f), 44, TextAnchor.MiddleCenter, TextColor);
            centerFooter = UiKit.MakeText(center, "Footer", new Vector2(0f, -262f), new Vector2(1200f, 60f), 26, TextAnchor.MiddleCenter, Dim);
            enemyGroup = UiKit.MakeGroup(center, "Enemy");
            enemyBar = new UiBar(enemyGroup, new Vector2(0f, 60f), new Vector2(1050f, 70f), BarBack, Bad, false);
            enemyInfo = UiKit.MakeText(enemyGroup, "Info", new Vector2(0f, -70f), new Vector2(1180f, 140f), 40, TextAnchor.MiddleCenter, TextColor);
            CrtOverlay(center);

            BuildRadar(radar);
            BuildGauge(gauge);

            // --- дебаг-оверлей платформы ---
            UiKit.MakeText(platform, "Title", new Vector2(0f, 160f), new Vector2(580f, 50f), 26, TextAnchor.MiddleCenter, Dim).text = "4DOF · ТЕЛЕМЕТРИЯ";
            pitchText = UiKit.MakeText(platform, "Pitch", new Vector2(0f, 100f), new Vector2(560f, 44f), 28, TextAnchor.MiddleLeft, TextColor);
            pitchBar = new UiBar(platform, new Vector2(0f, 50f), new Vector2(520f, 34f), BarBack, Warn, true);
            rollText = UiKit.MakeText(platform, "Roll", new Vector2(0f, -20f), new Vector2(560f, 44f), 28, TextAnchor.MiddleLeft, TextColor);
            rollBar = new UiBar(platform, new Vector2(0f, -70f), new Vector2(520f, 34f), BarBack, Warn, true);
            CrtOverlay(platform);
        }

        /// <summary>РЛС: шкала слева, справа — данные обзора.</summary>
        void BuildRadar(RectTransform screen)
        {
            Vector2 c = new Vector2(-300f, 0f);
            float d = ScopeRadius * 2f;
            UiKit.MakeRaw(screen, "Scope", c, new Vector2(d, d), ScreenArt.RadarScope(512), Color.white);
            // Засветка от волн и отметки — под развёрткой.
            var dot = ScreenArt.Dot(64);
            clutter = new RawImage[40];
            for (int i = 0; i < clutter.Length; i++) clutter[i] = UiKit.MakeRaw(screen, "Clutter", c, new Vector2(10f, 10f), dot, Color.clear);
            blips = new RawImage[16];
            for (int i = 0; i < blips.Length; i++) blips[i] = UiKit.MakeRaw(screen, "Blip", c, new Vector2(28f, 28f), dot, Color.clear);
            radarSweep = UiKit.MakeRaw(screen, "Sweep", c, new Vector2(d, d), ScreenArt.RadarSweep(512), Color.white);
            UiKit.MakeRaw(screen, "Own", c, new Vector2(14f, 14f), dot, Color.white);

            // Пеленги по краю шкалы, через 30°.
            for (int b = 0; b < 360; b += 30)
            {
                float a = b * Mathf.Deg2Rad, r = ScopeRadius + 20f;
                UiKit.MakeText(screen, "Bearing", c + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r, new Vector2(60f, 26f), 18, TextAnchor.MiddleCenter, RadarDim)
                    .text = b.ToString("000");
            }

            UiKit.Bold(UiKit.MakeText(screen, "RadarTitle", new Vector2(320f, 255f), new Vector2(560f, 50f), 30, TextAnchor.MiddleLeft, ScreenArt.Phosphor)).text = "РЛС · КРУГОВОЙ ОБЗОР";
            radarInfo = UiKit.MakeText(screen, "RadarInfo", new Vector2(320f, -20f), new Vector2(560f, 480f), 28, TextAnchor.UpperLeft, ScreenArt.Phosphor);
            CrtOverlay(screen);
        }

        /// <summary>Датчик корабля: циферблат прочности слева, данные справа, поверх всего — слой помех.</summary>
        void BuildGauge(RectTransform screen)
        {
            gaugeContent = UiKit.MakeGroup(screen, "Content");
            gaugeContent.sizeDelta = screen.sizeDelta;
            gaugeGroup = gaugeContent.gameObject.AddComponent<CanvasGroup>();

            Vector2 c = new Vector2(-320f, -10f);
            UiKit.MakeRaw(gaugeContent, "Dial", c, new Vector2(DialRadius * 2f, DialRadius * 2f), ScreenArt.GaugeDial(512), Color.white);
            for (int p = 0; p <= 100; p += 20)
            {
                float a = (p / 100f * 240f - 120f) * Mathf.Deg2Rad;
                UiKit.MakeText(gaugeContent, "Mark", c + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * DialRadius * 0.55f, new Vector2(70f, 32f), 24, TextAnchor.MiddleCenter, TextColor)
                    .text = p.ToString();
            }
            var needleImg = UiKit.MakeImage(gaugeContent, "Needle", c, new Vector2(9f, DialRadius * 0.8f), new Color(1f, 0.35f, 0.25f));
            needle = needleImg.rectTransform;
            needle.pivot = new Vector2(0.5f, 0.06f);
            UiKit.MakeRaw(gaugeContent, "Cap", c, new Vector2(46f, 46f), ScreenArt.Dot(64), new Color(0.75f, 0.78f, 0.8f));
            hpText = UiKit.Bold(UiKit.MakeText(gaugeContent, "Hp", c + new Vector2(0f, -120f), new Vector2(300f, 80f), 64, TextAnchor.MiddleCenter, Good));
            UiKit.MakeText(gaugeContent, "HpLabel", c + new Vector2(0f, -175f), new Vector2(360f, 40f), 22, TextAnchor.MiddleCenter, Dim).text = "ПРОЧНОСТЬ КОРПУСА";

            shipTitle = UiKit.Bold(UiKit.MakeText(gaugeContent, "Ship", new Vector2(320f, 255f), new Vector2(560f, 50f), 32, TextAnchor.MiddleLeft, ScreenArt.Amber));
            shipInfo = UiKit.MakeText(gaugeContent, "Info", new Vector2(320f, 70f), new Vector2(560f, 300f), 27, TextAnchor.UpperLeft, TextColor);
            fleetInfo = UiKit.MakeText(gaugeContent, "Fleet", new Vector2(320f, -190f), new Vector2(560f, 200f), 22, TextAnchor.UpperLeft, Dim);

            // Помехи — поверх содержимого: снег, полосы и надпись.
            noise = UiKit.MakeRaw(screen, "Noise", Vector2.zero, screen.sizeDelta, ScreenArt.Noise(128), Color.clear);
            glitchBars = new Image[3];
            for (int i = 0; i < glitchBars.Length; i++)
                glitchBars[i] = UiKit.MakeImage(screen, "Glitch", Vector2.zero, new Vector2(screen.sizeDelta.x, 10f), Color.clear);
            signalWarning = UiKit.Bold(UiKit.MakeText(screen, "Signal", new Vector2(-320f, 245f), new Vector2(560f, 40f), 24, TextAnchor.MiddleCenter, Bad));
            signalWarning.text = "СИГНАЛ НЕСТАБИЛЕН";
            signalWarning.enabled = false;
            CrtOverlay(screen);
        }

        /// <summary>Стекло кинескопа: строки развёртки и затемнение по краям.</summary>
        static void CrtOverlay(RectTransform screen)
        {
            var lines = UiKit.MakeRaw(screen, "Scanlines", Vector2.zero, screen.sizeDelta, ScreenArt.Scanlines(), new Color(1f, 1f, 1f, 0.35f));
            lines.uvRect = new Rect(0f, 0f, 1f, screen.sizeDelta.y / 4f);
            UiKit.MakeRaw(screen, "Vignette", Vector2.zero, screen.sizeDelta, ScreenArt.Vignette(128), Color.white);
        }

        static string Hex(Color c) { return ColorUtility.ToHtmlStringRGB(c); }

        static string EnemyTitle(GameMode mode)
        {
            if (mode == GameMode.Boss)
            {
                AlienShip boss = World.Aliens.Count > 0 ? World.Aliens[0] : null;
                return "БОСС" + (boss != null ? " «" + boss.DisplayName + "»" : "");
            }
            return mode == GameMode.Invasion ? "ВТОРЖЕНИЕ" : "ВРАЖЕСКАЯ ЭСКАДРА";
        }

        static Color HpColor(float hp01) { return hp01 > 0.6f ? Good : (hp01 > 0.35f ? Warn : Bad); }

        // ---------- зоны поражения на РЛС ----------
        // Слой создаётся в игре (пересобирать сцену не нужно): над шкалой, под развёрткой; видна только шкала.
        const int CircleMarks = 24, StripMarks = 6, ShockMarks = 4;
        static readonly Vector2 ScopeCenter = new Vector2(-300f, 0f);
        RectTransform zoneLayer;
        RawImage[] zoneFill, zoneRing, shockMarks;
        Image[] stripMarks;
        Texture2D zoneDot, zoneRingTex, shockRingTex;

        void BuildZoneLayer()
        {
            Transform screen = radarSweep.transform.parent;
            zoneLayer = UiKit.MakeGroup(screen, "DangerZones");
            zoneLayer.anchoredPosition = ScopeCenter;
            zoneLayer.sizeDelta = Vector2.one * ScopeRadius * 2f;
            zoneLayer.gameObject.AddComponent<RectMask2D>();
            zoneLayer.SetSiblingIndex(radarSweep.transform.GetSiblingIndex());

            zoneDot = ScreenArt.Dot(64);
            zoneRingTex = ScreenArt.Ring(64, 6f);
            shockRingTex = ScreenArt.Ring(512, 4f);
            stripMarks = new Image[StripMarks];
            for (int i = 0; i < StripMarks; i++) stripMarks[i] = UiKit.MakeImage(zoneLayer, "ZoneStrip", Vector2.zero, Vector2.one, Color.clear);
            zoneFill = new RawImage[CircleMarks];
            zoneRing = new RawImage[CircleMarks];
            for (int i = 0; i < CircleMarks; i++)
            {
                zoneFill[i] = UiKit.MakeRaw(zoneLayer, "ZoneFill", Vector2.zero, Vector2.one, zoneDot, Color.clear);
                zoneRing[i] = UiKit.MakeRaw(zoneLayer, "ZoneRing", Vector2.zero, Vector2.one, zoneRingTex, Color.clear);
            }
            shockMarks = new RawImage[ShockMarks];
            for (int i = 0; i < ShockMarks; i++) shockMarks[i] = UiKit.MakeRaw(zoneLayer, "ShockRing", Vector2.zero, Vector2.one, shockRingTex, Color.clear);
        }

        void OnDestroy()
        {
            if (zoneDot != null) Destroy(zoneDot);
            if (zoneRingTex != null) Destroy(zoneRingTex);
            if (shockRingTex != null) Destroy(shockRingTex);
        }

        /// <summary>Точка мира на шкале РЛС в координатах слоя зон (центр — свой корабль, вверх — нос).</summary>
        static Vector2 ScopeLocal(Transform own, Vector3 world)
        {
            Vector3 to = world - own.position; to.y = 0f;
            Vector3 fwd = own.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            return new Vector2(Vector3.Dot(to, right), Vector3.Dot(to, fwd)) * (ScopeRadius / RadarRange);
        }

        static Color Alpha(Color c, float a) { c.a = a; return c; }

        /// <summary>
        /// Зоны поражения на шкале: видны всё время, не только под лучом развёртки (их рассчитывает
        /// система предупреждения), мигают всё чаще к удару. Красные — по игроку, оранжевые — по другим.
        /// Возвращает зону, под которую игрок попадёт раньше всего, если не сменит курс и ход.
        /// </summary>
        DangerZone UpdateZones(Ship own, out int threats)
        {
            threats = 0;
            DangerZone first = null;
            int ci = 0, si = 0, ri = 0;
            if (own != null && zoneLayer != null)
            {
                float k = ScopeRadius / RadarRange, now = Time.unscaledTime;
                for (int i = 0; i < DangerZone.All.Count; i++)
                {
                    DangerZone z = DangerZone.All[i];
                    if (z == null || z.Fading) continue;
                    bool mine = z.ForPlayer;
                    if (mine)
                    {
                        threats++;
                        if (first == null || z.ImpactTime < first.ImpactTime) first = z;
                    }
                    Color col = z.Shape == ZoneShape.Ring || mine ? DangerZone.PlayerColor : DangerZone.OtherColor;
                    float blink = z.Hot ? 1f : 0.55f + 0.45f * Mathf.Sin(now * Mathf.Lerp(6f, 22f, z.Countdown01));

                    if (z.Shape == ZoneShape.Circle && ci < CircleMarks)
                    {
                        Vector2 p = ScopeLocal(own.transform, z.Center);
                        if (p.magnitude > ScopeRadius + 10f) continue;
                        float d = Mathf.Max(z.Radius * k, 9f) * 2f;
                        zoneFill[ci].rectTransform.anchoredPosition = p;
                        zoneFill[ci].rectTransform.sizeDelta = new Vector2(d, d);
                        zoneFill[ci].color = Alpha(col, (z.Hot ? 0.7f : 0.4f) * blink);
                        zoneRing[ci].rectTransform.anchoredPosition = p;
                        zoneRing[ci].rectTransform.sizeDelta = new Vector2(d + 8f, d + 8f);
                        zoneRing[ci].color = Alpha(col, blink);
                        ci++;
                    }
                    else if (z.Shape == ZoneShape.Strip && si < StripMarks)
                    {
                        Vector2 a = ScopeLocal(own.transform, z.A), b = ScopeLocal(own.transform, z.B);
                        Vector2 ab = b - a;
                        RectTransform rt = stripMarks[si].rectTransform;
                        rt.anchoredPosition = (a + b) * 0.5f;
                        rt.sizeDelta = new Vector2(Mathf.Max(z.HalfWidth * 2f * k, 7f), Mathf.Max(ab.magnitude, 7f));
                        rt.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan2(ab.x, ab.y) * Mathf.Rad2Deg);
                        stripMarks[si].color = Alpha(col, (z.Hot ? 0.75f : 0.5f) * blink);
                        si++;
                    }
                    else if (z.Shape == ZoneShape.Ring && ri < ShockMarks)
                    {
                        float d = z.Radius * k * 2f;
                        shockMarks[ri].rectTransform.anchoredPosition = ScopeLocal(own.transform, z.Center);
                        shockMarks[ri].rectTransform.sizeDelta = new Vector2(d, d);
                        shockMarks[ri].color = Alpha(col, 0.9f);
                        ri++;
                    }
                }
            }
            if (zoneLayer == null) return first;
            for (int i = ci; i < CircleMarks; i++) { zoneFill[i].color = Color.clear; zoneRing[i].color = Color.clear; }
            for (int i = si; i < StripMarks; i++) stripMarks[i].color = Color.clear;
            for (int i = ri; i < ShockMarks; i++) shockMarks[i].color = Color.clear;
            return first;
        }

        Text platformStatus, platformChannels;

        void Awake()
        {
            if (radarSweep != null) BuildZoneLayer();
            if (pitchText != null)
            {
                Transform panel = pitchText.transform.parent;
                Transform oldScale = panel.Find("Scale");
                if (oldScale != null) oldScale.gameObject.SetActive(false);
                Transform title = panel.Find("Title");
                if (title != null && title.TryGetComponent(out Text label)) label.text = "4DOF · ТЕЛЕМЕТРИЯ";
                platformChannels = UiKit.MakeText(panel, "X-DofChannels", new Vector2(0f, -125f), new Vector2(580f, 68f), 22, TextAnchor.MiddleLeft, TextColor);
                platformStatus = UiKit.MakeText(panel, "X-DofStatus", new Vector2(0f, -177f), new Vector2(580f, 30f), 22, TextAnchor.MiddleCenter, Dim);
            }
            if (blips == null || clutter == null) return;
            blipOwner = new object[blips.Length];
            blipTime = new float[blips.Length];
            clutterTime = new float[clutter.Length];
            clutterBearing = new float[clutter.Length];
            for (int i = 0; i < blipTime.Length; i++) blipTime[i] = -99f;
            for (int i = 0; i < clutter.Length; i++)
            {
                clutterTime[i] = -99f;
                clutterBearing[i] = Random.Range(0f, 360f);
            }
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || centerTitle == null) return;
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            UpdateCenter(gm);
            if (blipOwner != null) UpdateRadar(udt);
            UpdateGauge(udt);
            UpdatePlatform();
        }

        void UpdateCenter(GameManager gm)
        {
            ShipInput input = ShipInput.I;
            bool desktop = input != null && input.Desktop;
            bool moza = input != null && input.MozaConnected;
            bool joystick = input != null && input.JoystickConnected;

            if (gm.Page != MenuPage.None)
            {
                enemyGroup.gameObject.SetActive(false);
                centerTitle.text = gm.MenuTitle;
                string[] items = gm.MenuItems;
                int selected = gm.MenuIndex;
                sb.Length = 0;
                for (int i = 0; i < items.Length; i++)
                {
                    if (i > 0) sb.Append('\n');
                    if (i == selected) sb.Append("<color=#").Append(Hex(Color.white)).Append(">[ ").Append(items[i]).Append(" ]</color>");
                    else sb.Append("<color=#").Append(Hex(Dim)).Append(">").Append(items[i]).Append("</color>");
                }
                centerBody.text = sb.ToString();
                if (gm.Page == MenuPage.Settings && PlatformAdapter.I != null)
                    centerFooter.text = "4DoF · " + PlatformAdapter.I.OutputStatus;
                else
                    centerFooter.text = moza
                        ? (gm.Page == MenuPage.Main ? "Лепестки — режим · " : "") + "Крестовина ↑ ↓ / START — меню · N — кресло"
                        : desktop ? "↑ ↓ / Enter — меню · C — кресло" : "Стик / курок — меню · ↑ ↓ / Enter";
                return;
            }

            switch (gm.State)
            {
                case GameState.Intro:
                case GameState.Battle:
                case GameState.Transfer:
                {
                    enemyGroup.gameObject.SetActive(true);
                    centerBody.text = "";
                    centerTitle.text = gm.State == GameState.Intro ? "ПРОТИВНИК ОБНАРУЖЕН" : EnemyTitle(gm.Mode);
                    float hp = World.EnemyHp01();
                    enemyBar.Set01(hp);
                    sb.Length = 0;
                    sb.Append("Прочность ").Append(Mathf.CeilToInt(hp * 100f)).Append("%");
                    if (gm.Mode == GameMode.Boss)
                    {
                        AlienShip boss = World.Aliens.Count > 0 ? World.Aliens[0] : null;
                        if (boss != null) sb.Append("  ·  фаза ").Append(boss.Phase).Append(" из ").Append(boss.PhaseCount);
                    }
                    else sb.Append("  ·  осталось ").Append(World.EnemiesAlive).Append(" из ").Append(World.Enemies.Count);

                    // Сигнал атаки пришельца — самый срочный: уязвимость важнее остального.
                    AlienShip signal = null;
                    for (int i = 0; i < World.Aliens.Count; i++)
                    {
                        AlienShip a = World.Aliens[i];
                        if (a == null || !a.IsAlive || string.IsNullOrEmpty(a.Status)) continue;
                        if (signal == null || (a.Vulnerable && !signal.Vulnerable)) signal = a;
                    }
                    if (signal != null)
                        sb.Append("\n<color=#").Append(Hex(signal.Vulnerable ? Good : Warn)).Append(">").Append(signal.Status).Append("</color>");
                    enemyInfo.text = sb.ToString();
                    if (World.PlayerTraitor)
                        centerFooter.text = "<color=#" + Hex(Bad) + ">ВЫ ОБЪЯВЛЕНЫ ИЗМЕННИКОМ — ФЛОТ ОТКРЫЛ ПО ВАМ ОГОНЬ</color>";
                    else if (World.FriendlyDamage > 0f)
                        centerFooter.text = "<color=#" + Hex(Warn) + ">ОГОНЬ ПО СВОИМ! Ещё попадания — и вы изменник</color>";
                    else if (gm.State == GameState.Transfer) centerFooter.text = "КОРАБЛЬ ПОТЕРЯН — ПЕРЕСАДКА";
                    else if (gm.State == GameState.Intro)
                        centerFooter.text = (moza ? "Штурвал · газ / тормоз — ход" : desktop ? "W/S — ход · A/D — штурвал" : "Стик — ход и штурвал") +
                            (joystick ? " · джойстик / курок — прицел / залп" : desktop ? " · мышь / ЛКМ — прицел / залп" : " · указка / курок — прицел / залп");
                    else centerFooter.text = "";
                    break;
                }
                case GameState.Victory:
                {
                    enemyGroup.gameObject.SetActive(false);
                    centerTitle.text = "ПОБЕДА";
                    int sec = Mathf.FloorToInt(gm.BattleTime);
                    sb.Length = 0;
                    sb.Append("Время боя: ").Append(sec / 60).Append(':').Append((sec % 60).ToString("00"));
                    sb.Append("\nУцелело кораблей: ").Append(gm.Survivors).Append(" из ").Append(gm.ShipsAtStart);
                    centerBody.text = sb.ToString();
                    centerFooter.text = desktop ? "ЛКМ — в меню" : "Курок — в меню";
                    break;
                }
                default:
                    enemyGroup.gameObject.SetActive(false);
                    centerTitle.text = "";
                    centerBody.text = "";
                    centerFooter.text = "";
                    break;
            }
        }

        // ---------- РЛС ----------

        static bool Crossed(float from, float to, float bearing)
        {
            return to >= from ? bearing > from && bearing <= to : bearing > from || bearing <= to;
        }

        /// <summary>Пеленг (0..360°, по часовой от носа) и дальность до точки.</summary>
        static void Polar(Transform own, Vector3 world, out float bearing, out float range)
        {
            Vector3 to = world - own.position; to.y = 0f;
            Vector3 fwd = own.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            bearing = Mathf.Atan2(Vector3.Dot(to, right), Vector3.Dot(to, fwd)) * Mathf.Rad2Deg;
            if (bearing < 0f) bearing += 360f;
            range = to.magnitude;
        }

        static Vector2 ScopePoint(float bearing, float range)
        {
            float a = bearing * Mathf.Deg2Rad, r = Mathf.Min(range / RadarRange, 1f) * ScopeRadius;
            return new Vector2(-300f + Mathf.Sin(a) * r, Mathf.Cos(a) * r);
        }

        void UpdateRadar(float udt)
        {
            float prev = sweep;
            sweep = Mathf.Repeat(sweep + 360f / SweepPeriod * udt, 360f);
            radarSweep.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -sweep);
            float now = Time.unscaledTime;

            Ship own = World.PlayerShip;
            int friends = 0, targets = 0;
            float nearRange = float.MaxValue, nearBearing = 0f;
            if (own != null)
            {
                for (int i = 0; i < World.Fleet.Count; i++)
                {
                    Ship s = World.Fleet[i];
                    if (s == null || !s.IsAlive || s == own) continue;
                    friends++;
                    Paint(own.transform, s, s.transform.position, prev, now, World.PlayerTraitor ? Hostile : Friendly, 24f);
                }
                for (int i = 0; i < World.Enemies.Count; i++)
                {
                    var e = World.Enemies[i];
                    if (e == null || !e.IsAlive) continue;
                    targets++;
                    var alien = e as AlienShip;
                    float b, r;
                    Polar(own.transform, e.AimPosition, out b, out r);
                    if (r < nearRange) { nearRange = r; nearBearing = b; }
                    Paint(own.transform, e, e.AimPosition, prev, now, Hostile, alien != null ? (alien.boss ? 46f : 34f) : 26f);
                }
            }

            // Отметки гаснут за оборот развёртки — до следующего прохода луча.
            for (int i = 0; i < blips.Length; i++)
            {
                Color c = blips[i].color;
                c.a = Mathf.Exp(-(now - blipTime[i]) / (SweepPeriod * 0.55f));
                blips[i].color = c;
            }

            // Засветка от волн у центра: чем сильнее повреждения, тем её больше и тем она ярче.
            float damage = own != null ? 1f - own.Hp01 : 0f;
            for (int i = 0; i < clutter.Length; i++)
            {
                if (Crossed(prev, sweep, clutterBearing[i]))
                {
                    clutterTime[i] = now;
                    float range = Random.Range(40f, 300f + 900f * damage);
                    clutter[i].rectTransform.anchoredPosition = ScopePoint(clutterBearing[i] + Random.Range(-3f, 3f), range);
                    clutter[i].rectTransform.sizeDelta = Vector2.one * Random.Range(6f, 14f);
                    clutter[i].color = new Color(Friendly.r, Friendly.g, Friendly.b, 0f);
                    clutterBearing[i] = Random.Range(0f, 360f);
                }
                bool shown = i < 14 + damage * 26f;
                Color c = clutter[i].color;
                c.a = shown ? Mathf.Exp(-(now - clutterTime[i]) / (SweepPeriod * 0.3f)) * (0.25f + 0.5f * damage) : 0f;
                clutter[i].color = c;
            }

            int threats;
            DangerZone hit = UpdateZones(own, out threats);

            sb.Length = 0;
            sb.Append("ШКАЛА    ").Append((RadarRange / 1000f).ToString("0.0")).Append(" км\n");
            sb.Append("КОЛЬЦА   ").Append((RadarRange / 3000f).ToString("0.0")).Append(" км\n");
            sb.Append("КУРС     ").Append(own != null ? Mathf.RoundToInt(Mathf.Repeat(own.transform.eulerAngles.y, 360f)).ToString("000") : "---").Append("°\n");
            sb.Append("СВОИ     ").Append(friends).Append('\n');
            sb.Append("ЦЕЛИ     <color=#").Append(Hex(Hostile)).Append('>').Append(targets).Append("</color>\n\n");
            if (targets > 0)
            {
                sb.Append("БЛИЖАЙШАЯ ЦЕЛЬ\n");
                sb.Append("  ДАЛЬН  ").Append(Mathf.RoundToInt(nearRange)).Append(" м\n");
                sb.Append("  ПЕЛЕНГ ").Append(Mathf.RoundToInt(nearBearing).ToString("000")).Append('°');
            }
            else sb.Append("ЦЕЛЕЙ НЕТ");

            // Система предупреждения: попадёт ли удар, если не менять курс и ход, и что делать.
            sb.Append("\n\n");
            if (hit != null)
            {
                bool on = hit.Hot || Mathf.Repeat(now * 3f, 1f) < 0.6f;
                sb.Append("<color=#").Append(Hex(on ? DangerZone.PlayerColor : Dim)).Append(">ПОД УДАРОМ · ")
                  .Append(hit.Hot ? "СЕЙЧАС" : hit.TimeLeft.ToString("0.0") + " с").Append("</color>\n");
                sb.Append("<color=#").Append(Hex(Warn)).Append(">  ")
                  .Append(hit.Shape == ZoneShape.Strip ? "СМЕНИТЕ ХОД" : "СМЕНИТЕ КУРС ИЛИ ХОД").Append("</color>");
                if (threats > 1) sb.Append("\n  ЗОН ПО ВАМ  ").Append(threats);
            }
            else
            {
                int aimed = 0;
                for (int i = 0; i < DangerZone.All.Count; i++)
                {
                    DangerZone z = DangerZone.All[i];
                    if (z != null && !z.Fading && z.Shape != ZoneShape.Ring && z.Target != null && z.Target == own) aimed++;
                }
                if (aimed > 0) sb.Append("<color=#").Append(Hex(Good)).Append(">ВНЕ ЗОНЫ ПОРАЖЕНИЯ</color>\n  ДЕРЖИТЕ КУРС И ХОД");
                else sb.Append("<color=#").Append(Hex(RadarDim)).Append(">УГРОЗ НЕТ</color>");
            }
            radarInfo.text = sb.ToString();
        }

        /// <summary>Отметка цели: перерисовывается, только когда луч развёртки проходит по её пеленгу.</summary>
        void Paint(Transform own, object key, Vector3 world, float prev, float now, Color color, float size)
        {
            float b, r;
            Polar(own, world, out b, out r);
            if (r > RadarRange || !Crossed(prev, sweep, b)) return;
            int slot = -1;
            for (int i = 0; i < blips.Length && slot < 0; i++) if (blipOwner[i] == key) slot = i;
            for (int i = 0; i < blips.Length && slot < 0; i++) if (now - blipTime[i] > SweepPeriod * 1.5f) slot = i;
            if (slot < 0) return;
            blipOwner[slot] = key;
            blipTime[slot] = now;
            blips[slot].rectTransform.anchoredPosition = ScopePoint(b, r);
            blips[slot].rectTransform.sizeDelta = new Vector2(size, size);
            blips[slot].color = color;
        }

        // ---------- датчик корабля ----------

        void UpdateGauge(float udt)
        {
            Ship ship = World.PlayerShip;
            float hp = ship != null ? ship.Hp01 : 1f;
            if (hp < lastHp - 0.002f) burst = 1f;               // попадание — всплеск помех
            lastHp = hp;
            burst = Mathf.MoveTowards(burst, 0f, udt * 1.6f);
            shownHp = Mathf.Lerp(shownHp, hp, 1f - Mathf.Exp(-udt * 4f));

            // Помехи: нет выше 85%, сильнее к нулю, плюс всплеск от попадания.
            float k = Mathf.Clamp01((0.85f - hp) / 0.75f);
            float n = Mathf.Clamp01(k + burst * 0.6f);

            float angle = shownHp * 240f - 120f + Random.Range(-1f, 1f) * n * 6f;
            needle.localRotation = Quaternion.Euler(0f, 0f, -angle);
            hpText.text = Mathf.CeilToInt(hp * 100f) + "%";
            hpText.color = HpColor(hp);

            noise.uvRect = new Rect(Random.value, Random.value, 6f, 3f);
            noise.color = new Color(0.8f, 0.9f, 0.85f, n * 0.5f);
            float h = gaugeContent.sizeDelta.y;
            for (int i = 0; i < glitchBars.Length; i++)
            {
                bool on = Random.value < n * 0.45f;
                glitchBars[i].color = on ? new Color(0.7f, 0.85f, 0.8f, 0.12f + 0.35f * n) : Color.clear;
                if (on)
                {
                    glitchBars[i].rectTransform.anchoredPosition = new Vector2(0f, Random.Range(-h * 0.5f, h * 0.5f));
                    glitchBars[i].rectTransform.sizeDelta = new Vector2(glitchBars[i].rectTransform.sizeDelta.x, Random.Range(4f, 18f + 30f * n));
                }
            }
            // Картинка дёргается и мигает; при тяжёлых повреждениях иногда гаснет совсем.
            gaugeContent.anchoredPosition = Random.value < n * 0.3f
                ? new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f)) * 12f * n
                : Vector2.Lerp(gaugeContent.anchoredPosition, Vector2.zero, 0.5f);
            float alpha = 1f;
            if (Random.value < n * 0.12f) alpha -= Random.Range(0.3f, 0.8f) * n;
            if (hp < 0.25f && Random.value < 0.02f) alpha = 0.08f;
            gaugeGroup.alpha = alpha;
            signalWarning.enabled = k > 0.35f && Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.5f;

            if (ship == null) return;
            ShipMotor m = ship.motor;
            MainBattery bat = ship.battery;
            shipTitle.text = "«" + ship.displayName + "»";
            sb.Length = 0;
            sb.Append("ХОД      ");
            if (m.PedalDrive is float pedal)
            {
                if (pedal == 0f) sb.Append("стоп");
                else sb.Append(pedal > 0f ? "вперёд " : "назад ").Append(Mathf.Abs(pedal).ToString("P0"));
            }
            else sb.Append(ShipMotor.TelegraphNames[Mathf.Clamp(m.telegraph, -2, 2) + 2]);
            sb.Append('\n');
            sb.Append("СКОРОСТЬ ").Append(Mathf.RoundToInt(Mathf.Abs(m.speed) * 1.944f)).Append(" уз\n");
            sb.Append("КУРС     ").Append(Mathf.RoundToInt(Mathf.Repeat(ship.transform.eulerAngles.y, 360f)).ToString("000")).Append("°\n");
            int rudder = Mathf.RoundToInt(m.rudder * 30f);
            sb.Append("РУЛЬ     ").Append(rudder == 0 ? "прямо" : (rudder < 0 ? "лево " : "право ") + Mathf.Abs(rudder) + "°").Append('\n');
            if (!ship.IsAlive) sb.Append("ОРУДИЯ   —");
            else if (!bat.Ready) sb.Append("ОРУДИЯ   <color=#").Append(Hex(Bad)).Append(">заряжаются ").Append(bat.ReloadLeft.ToString("0.0")).Append(" с</color>");
            else sb.Append("ОРУДИЯ   <color=#").Append(Hex(bat.AlignedCount == bat.TurretCount ? Good : Warn)).Append(">готовы ").Append(bat.AlignedCount).Append('/').Append(bat.TurretCount).Append("</color>");
            int toMissiles = bat.SalvosToMissiles;
            if (toMissiles >= 0)
                sb.Append("\nРАКЕТЫ   ").Append(toMissiles == 0 ? "<color=#" + Hex(Good) + ">готовы</color>" : "через " + (toMissiles + 1) + " залпа");
            shipInfo.text = sb.ToString();

            sb.Length = 0;
            sb.Append("ФЛОТ\n");
            for (int i = 0; i < World.FleetNames.Count; i++)
            {
                Ship s = i < World.Fleet.Count ? World.Fleet[i] : null;
                if (s == ship) continue;
                bool alive = s != null && s.IsAlive;
                sb.Append("<color=#").Append(Hex(alive ? HpColor(s.Hp01) : Dim)).Append('>').Append(World.FleetNames[i]).Append("  ");
                if (alive) sb.Append(Mathf.CeilToInt(s.Hp01 * 100f)).Append('%');
                else sb.Append("потоплен");
                if (alive && World.PlayerTraitor) sb.Append(" — враждебен");
                sb.Append("</color>\n");
            }
            fleetInfo.text = sb.ToString();
        }

        void UpdatePlatform()
        {
            var p = PlatformAdapter.I;
            if (p == null || platformStatus == null) return;
            PlatformFrame frame = p.Command;
            pitchText.text = $"PITCH  {frame.pitch:+0.0;-0.0;0.0}°   /   ±{p.pitchLimit:0.#}°";
            rollText.text = $"ROLL   {frame.roll:+0.0;-0.0;0.0}°   /   ±{p.rollLimit:0.#}°";
            pitchBar.SetCentered(p.pitchLimit > 0f ? frame.pitch / p.pitchLimit : 0f);
            rollBar.SetCentered(p.rollLimit > 0f ? frame.roll / p.rollLimit : 0f);
            platformChannels.text = $"YAW {frame.yaw:+0.0;-0.0;0.0}°/с   HEAVE {frame.heave:+0.00;-0.00;0.00}\n" +
                $"SURGE {frame.surge:+0.00;-0.00;0.00}   SWAY {frame.sway:+0.00;-0.00;0.00} м/с²";

            platformStatus.text = "X-DOF · " + p.OutputStatus.ToUpperInvariant();
            platformStatus.color = p.OutputError != null ? Warn : p.IsSending ? Good : Dim;
        }
    }
}
