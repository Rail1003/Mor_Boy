using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace MorskoyBoy
{
    /// <summary>
    /// Мониторы мостика (раздел 4 GDD) — весь интерфейс игры, без плоского HUD перед лицом:
    /// центральный — меню / прочность врага / итог боя; левый — прочность своего корабля и флот;
    /// правый — обзор сверху; у пульта — ход, руль, готовность орудий.
    /// Пятый экран — дебаг-оверлей платформы: две полоски pitch и roll (раздел 2 GDD).
    /// </summary>
    public class BridgeMonitors : MonoBehaviour
    {
        const float RadarRange = 1500f;   // м
        const float RadarRadius = 270f;   // пикс

        static readonly Color TextColor = new Color(0.75f, 0.9f, 1f);
        static readonly Color Dim = new Color(0.4f, 0.5f, 0.58f);
        static readonly Color Good = new Color(0.35f, 0.95f, 0.5f);
        static readonly Color Warn = new Color(1f, 0.85f, 0.3f);
        static readonly Color Bad = new Color(1f, 0.35f, 0.3f);
        static readonly Color BarBack = new Color(0.1f, 0.16f, 0.2f);
        static readonly Color AlienColor = new Color(1f, 0.35f, 0.95f);
        static readonly Color EnemyShipColor = new Color(1f, 0.35f, 0.3f);

        // Ссылки на элементы экранов сохраняются в сцене.
        // центральный
        [SerializeField] Text centerTitle, centerBody, centerFooter, enemyInfo;
        [SerializeField] RectTransform enemyGroup;
        [SerializeField] UiBar enemyBar;
        // левый
        [SerializeField] Text ownTitle, fleetList;
        [SerializeField] UiBar ownBar;
        // правый
        [SerializeField] Image[] fleetDots;
        [SerializeField] Image[] enemyDots;
        // пульт
        [SerializeField] Text telegraphText, speedText, gunsText;
        [SerializeField] UiBar rudderBar;
        // оверлей платформы
        [SerializeField] Text pitchText, rollText;
        [SerializeField] UiBar pitchBar, rollBar;

        readonly StringBuilder sb = new StringBuilder(512);

        public void Build(RectTransform center, RectTransform left, RectTransform right, RectTransform console, RectTransform platform)
        {
            // --- центральный монитор ---
            centerTitle = UiKit.MakeText(center, "Title", new Vector2(0f, 235f), new Vector2(1180f, 90f), 66, TextAnchor.MiddleCenter, TextColor);
            centerBody = UiKit.MakeText(center, "Body", new Vector2(0f, -20f), new Vector2(1180f, 380f), 54, TextAnchor.MiddleCenter, TextColor);
            centerFooter = UiKit.MakeText(center, "Footer", new Vector2(0f, -262f), new Vector2(1200f, 60f), 32, TextAnchor.MiddleCenter, Dim);
            enemyGroup = UiKit.MakeGroup(center, "Enemy");
            enemyBar = new UiBar(enemyGroup, new Vector2(0f, 60f), new Vector2(1050f, 80f), BarBack, Bad, false);
            enemyInfo = UiKit.MakeText(enemyGroup, "Info", new Vector2(0f, -70f), new Vector2(1180f, 140f), 50, TextAnchor.MiddleCenter, TextColor);

            // --- левый монитор ---
            ownTitle = UiKit.MakeText(left, "Title", new Vector2(0f, 245f), new Vector2(1180f, 80f), 50, TextAnchor.MiddleCenter, TextColor);
            ownBar = new UiBar(left, new Vector2(0f, 165f), new Vector2(1050f, 60f), BarBack, Good, false);
            UiKit.MakeText(left, "FleetHeader", new Vector2(0f, 85f), new Vector2(1050f, 60f), 38, TextAnchor.MiddleLeft, Dim).text = "ФЛОТ";
            fleetList = UiKit.MakeText(left, "Fleet", new Vector2(0f, -110f), new Vector2(1050f, 320f), 46, TextAnchor.UpperLeft, TextColor);

            // --- правый монитор: обзор сверху, нос своего корабля — вверх ---
            UiKit.MakeImage(right, "RadarBack", Vector2.zero, new Vector2(RadarRadius * 2f + 20f, RadarRadius * 2f + 20f), new Color(0.03f, 0.09f, 0.13f));
            UiKit.MakeImage(right, "RadarLineH", Vector2.zero, new Vector2(RadarRadius * 2f, 2f), BarBack);
            UiKit.MakeImage(right, "RadarLineV", Vector2.zero, new Vector2(2f, RadarRadius * 2f), BarBack);
            UiKit.MakeText(right, "RadarLabel", new Vector2(-460f, 250f), new Vector2(300f, 100f), 34, TextAnchor.UpperLeft, Dim).text = "ОБЗОР\n1,5 км";
            UiKit.MakeText(right, "RadarLegend", new Vector2(460f, 200f), new Vector2(300f, 200f), 30, TextAnchor.UpperLeft, Dim).text =
                "<color=#FFFFFF>■</color> вы\n<color=#59F27F>■</color> флот\n<color=#FF59F2>■</color> пришельцы\n<color=#FF5A4D>■</color> враг";
            enemyDots = new Image[8];
            for (int i = 0; i < enemyDots.Length; i++)
                enemyDots[i] = UiKit.MakeImage(right, "EnemyDot", Vector2.zero, new Vector2(30f, 30f), AlienColor);
            fleetDots = new Image[8];
            for (int i = 0; i < fleetDots.Length; i++)
                fleetDots[i] = UiKit.MakeImage(right, "FleetDot", Vector2.zero, new Vector2(20f, 20f), Good);

            // --- дисплей у пульта ---
            telegraphText = UiKit.MakeText(console, "Telegraph", new Vector2(0f, 135f), new Vector2(860f, 70f), 52, TextAnchor.MiddleCenter, TextColor);
            speedText = UiKit.MakeText(console, "Speed", new Vector2(0f, 70f), new Vector2(860f, 50f), 38, TextAnchor.MiddleCenter, Dim);
            UiKit.MakeText(console, "RudderLabel", new Vector2(0f, 15f), new Vector2(860f, 40f), 30, TextAnchor.MiddleCenter, Dim).text = "РУЛЬ";
            rudderBar = new UiBar(console, new Vector2(0f, -30f), new Vector2(720f, 34f), BarBack, TextColor, true);
            gunsText = UiKit.MakeText(console, "Guns", new Vector2(0f, -125f), new Vector2(860f, 70f), 50, TextAnchor.MiddleCenter, Good);

            // --- дебаг-оверлей платформы ---
            UiKit.MakeText(platform, "Title", new Vector2(0f, 160f), new Vector2(580f, 50f), 32, TextAnchor.MiddleCenter, Dim).text = "ПЛАТФОРМА · отладка";
            pitchText = UiKit.MakeText(platform, "Pitch", new Vector2(0f, 100f), new Vector2(560f, 44f), 34, TextAnchor.MiddleLeft, TextColor);
            pitchBar = new UiBar(platform, new Vector2(0f, 50f), new Vector2(520f, 34f), BarBack, Warn, true);
            rollText = UiKit.MakeText(platform, "Roll", new Vector2(0f, -20f), new Vector2(560f, 44f), 34, TextAnchor.MiddleLeft, TextColor);
            rollBar = new UiBar(platform, new Vector2(0f, -70f), new Vector2(520f, 34f), BarBack, Warn, true);
            UiKit.MakeText(platform, "Scale", new Vector2(0f, -150f), new Vector2(580f, 40f), 26, TextAnchor.MiddleCenter, Dim).text = "шкала ±20°";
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

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || centerTitle == null) return;
            UpdateCenter(gm);
            UpdateLeft();
            UpdateRadar();
            UpdateConsole();
            UpdatePlatform();
        }

        void UpdateCenter(GameManager gm)
        {
            bool desktop = ShipInput.I != null && ShipInput.I.Desktop;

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
                    if (i == selected) sb.Append("<color=#").Append(Hex(Color.white)).Append("><b>[ ").Append(items[i]).Append(" ]</b></color>");
                    else sb.Append("<color=#").Append(Hex(Dim)).Append(">").Append(items[i]).Append("</color>");
                }
                centerBody.text = sb.ToString();
                centerFooter.text = desktop
                    ? "Стрелки ↑ ↓ — рычаг, Enter — выбрать"
                    : "Возьмите рычаг справа боковой кнопкой, выберите пункт, нажмите курок";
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
                    if (gm.State == GameState.Transfer) centerFooter.text = "КОРАБЛЬ ПОТЕРЯН — ПЕРЕСАДКА";
                    else if (gm.State == GameState.Intro)
                        centerFooter.text = desktop
                            ? "W/S — ход, A/D — руль, мышь — прицел, ЛКМ — залп, Esc — пауза"
                            : "Стик — ход и руль · контроллер-указка — прицел · курок — залп";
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

        void UpdateLeft()
        {
            Ship player = World.PlayerShip;
            if (player != null)
            {
                ownTitle.text = "НАШ КОРАБЛЬ: «" + player.displayName + "»";
                ownBar.Set01(player.Hp01);
                ownBar.FillColor = HpColor(player.Hp01);
            }

            sb.Length = 0;
            for (int i = 0; i < World.FleetNames.Count; i++)
            {
                Ship s = i < World.Fleet.Count ? World.Fleet[i] : null;
                bool alive = s != null && s.IsAlive;
                Color c = alive ? HpColor(s.Hp01) : Dim;
                if (i > 0) sb.Append('\n');
                sb.Append("<color=#").Append(Hex(c)).Append(">«").Append(World.FleetNames[i]).Append("»  ");
                if (alive) sb.Append(Mathf.CeilToInt(s.Hp01 * 100f)).Append("%");
                else sb.Append("потоплен");
                if (alive && s == player) sb.Append("  — вы");
                sb.Append("</color>");
            }
            fleetList.text = sb.ToString();
        }

        void UpdateRadar()
        {
            Ship player = World.PlayerShip;
            for (int i = 0; i < fleetDots.Length; i++)
            {
                Ship s = i < World.Fleet.Count ? World.Fleet[i] : null;
                bool show = player != null && s != null && s.IsAlive;
                fleetDots[i].enabled = show;
                if (!show) continue;
                fleetDots[i].color = s == player ? Color.white : Good;
                fleetDots[i].rectTransform.anchoredPosition = RadarPoint(player.transform, s.transform.position);
            }

            // Противник: пришельцы — крупные фиолетовые точки (босс — ещё крупнее), корабли — красные.
            for (int i = 0; i < enemyDots.Length; i++)
            {
                IDamageable e = i < World.Enemies.Count ? World.Enemies[i] : null;
                bool show = player != null && e != null && e.IsAlive;
                enemyDots[i].enabled = show;
                if (!show) continue;
                var alien = e as AlienShip;
                enemyDots[i].color = alien != null ? AlienColor : EnemyShipColor;
                float size = alien != null ? (alien.boss ? 52f : 36f) : 24f;
                enemyDots[i].rectTransform.sizeDelta = new Vector2(size, size);
                enemyDots[i].rectTransform.anchoredPosition = RadarPoint(player.transform, e.AimPosition);
            }
        }

        static Vector2 RadarPoint(Transform origin, Vector3 worldPos)
        {
            Vector3 to = worldPos - origin.position;
            to.y = 0f;
            Vector3 fwd = origin.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            Vector2 p = new Vector2(Vector3.Dot(to, right), Vector3.Dot(to, fwd)) * (RadarRadius / RadarRange);
            if (p.magnitude > RadarRadius) p = p.normalized * RadarRadius;
            return p;
        }

        void UpdateConsole()
        {
            Ship player = World.PlayerShip;
            if (player == null) return;
            ShipMotor m = player.motor;
            telegraphText.text = "ХОД: " + ShipMotor.TelegraphNames[Mathf.Clamp(m.telegraph, -2, 2) + 2];
            speedText.text = "Скорость " + Mathf.RoundToInt(Mathf.Abs(m.speed) * 1.944f) + " уз";
            rudderBar.SetCentered(m.rudder);

            MainBattery b = player.battery;
            if (!player.IsAlive)
            {
                gunsText.text = "ОРУДИЯ: —";
                gunsText.color = Dim;
            }
            else if (!b.Ready)
            {
                gunsText.text = "ПЕРЕЗАРЯДКА " + b.ReloadLeft.ToString("0.0") + " с";
                gunsText.color = Bad;
            }
            else
            {
                gunsText.text = "ОРУДИЯ ГОТОВЫ " + b.AlignedCount + "/" + b.TurretCount;
                gunsText.color = b.AlignedCount == b.TurretCount ? Good : Warn;
            }
        }

        void UpdatePlatform()
        {
            var p = PlatformAdapter.I;
            if (p == null) return;
            pitchText.text = "PITCH  " + p.OutPitch.ToString("+0.0;-0.0") + "°";
            rollText.text = "ROLL   " + p.OutRoll.ToString("+0.0;-0.0") + "°";
            pitchBar.SetCentered(p.OutPitch / 20f);
            rollBar.SetCentered(p.OutRoll / 20f);
        }
    }
}
