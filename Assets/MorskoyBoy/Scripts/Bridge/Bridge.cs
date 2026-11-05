using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Мостик (раздел 4 GDD) из примитивов: панорамные окна со стойками и подоконной полкой, ряд мониторов
    /// на кронштейнах, пульт с кнопками и индикаторами, кресло капитана, шкафы аппаратуры, ночная подсветка.
    /// По бокам кресла — настоящие рычаги: справа машинный телеграф (пять положений хода), слева руль;
    /// впереди на правом крыле — красный рычаг меню.
    /// Один набор геометрии на все корабли: при пересадке мостик целиком переезжает на новый корабль.
    ///
    /// Начало координат — пол под головой капитана, +Z — вперёд, к носу.
    /// </summary>
    public class Bridge : MonoBehaviour
    {
        public Transform headAnchor;
        public MenuLever menuLever;
        [Tooltip("Машинный телеграф справа от кресла: 0 — полный назад … 2 — стоп … 4 — полный вперёд.")]
        public ControlLever engineLever;
        [Tooltip("Рычаг руля слева от кресла: −1 лево … +1 право.")]
        public ControlLever rudderLever;
        public BridgeMonitors monitors;

        public static Bridge Build()
        {
            var go = new GameObject("Bridge");
            var bridge = go.AddComponent<Bridge>();
            bridge.Construct();
            return bridge;
        }

        GameObject Box(string name, Vector3 pos, Vector3 size, Material mat) { return Box(name, transform, pos, size, mat); }

        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            return Vfx.Prim(PrimitiveType.Cube, name, parent, pos, size, mat);
        }

        static GameObject Cyl(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            return Vfx.Prim(PrimitiveType.Cylinder, name, parent, pos, scale, mat);
        }

        static Transform Group(string name, Transform parent, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localRotation = rot;
            return t;
        }

        void Construct()
        {
            // Холодная сине-серая сталь, тёмный палубный настил, латунь рычагов, приглушённая подсветка приборов.
            Material hull = Vfx.Lit(new Color(0.15f, 0.17f, 0.2f), 0.35f, 0.2f);
            Material lower = Vfx.Lit(new Color(0.1f, 0.11f, 0.13f), 0.3f, 0.2f);
            Material frame = Vfx.Lit(new Color(0.045f, 0.05f, 0.06f), 0.5f, 0.6f);
            Material deck = Vfx.Lit(new Color(0.07f, 0.075f, 0.085f), 0.25f, 0.3f);
            Material rubber = Vfx.Lit(new Color(0.03f, 0.03f, 0.035f), 0.05f);
            Material console = Vfx.Lit(new Color(0.08f, 0.09f, 0.11f), 0.5f, 0.3f);
            Material leather = Vfx.Lit(new Color(0.06f, 0.055f, 0.06f), 0.6f);
            Material brass = Vfx.Lit(new Color(0.78f, 0.6f, 0.3f), 0.75f, 0.9f);
            Material steel = Vfx.Lit(new Color(0.55f, 0.57f, 0.6f), 0.7f, 0.9f);
            Material accent = Vfx.Unlit(new Color(0.2f, 0.5f, 0.8f, 1f));
            Material night = Vfx.Unlit(new Color(0.55f, 0.08f, 0.06f, 1f));
            Material lamp = Vfx.Unlit(new Color(0.75f, 0.78f, 0.72f, 1f));
            Material[] leds =
            {
                Vfx.Unlit(new Color(0.3f, 1f, 0.45f, 1f)), Vfx.Unlit(new Color(1f, 0.7f, 0.2f, 1f)),
                Vfx.Unlit(new Color(1f, 0.25f, 0.2f, 1f)), Vfx.Unlit(new Color(0.3f, 0.6f, 1f, 1f))
            };

            headAnchor = new GameObject("HeadAnchor").transform;
            headAnchor.SetParent(transform, false);
            headAnchor.localPosition = new Vector3(0f, 1.5f, 0f);

            // --- коробка рубки: низкий подоконник, остекление почти до потолка ---
            Box("Floor", new Vector3(0f, -0.05f, 0.2f), new Vector3(7f, 0.1f, 6f), deck);
            Box("FloorMat", new Vector3(0f, 0.006f, 0.4f), new Vector3(2.6f, 0.012f, 2.4f), rubber);
            Box("Roof", new Vector3(0f, 3.06f, 0.2f), new Vector3(7.3f, 0.12f, 6.3f), hull);
            Box("BackWall", new Vector3(0f, 1.5f, -2.8f), new Vector3(7f, 3f, 0.15f), hull);
            Box("SillFront", new Vector3(0f, 0.25f, 3.2f), new Vector3(7f, 0.5f, 0.15f), lower);
            Box("SillLeft", new Vector3(-3.5f, 0.25f, 0.2f), new Vector3(0.15f, 0.5f, 6f), lower);
            Box("SillRight", new Vector3(3.5f, 0.25f, 0.2f), new Vector3(0.15f, 0.5f, 6f), lower);
            // Подоконная полка и ночная красная подсветка у пола — глаз не слепит, пол видно.
            Box("LedgeFront", new Vector3(0f, 0.52f, 3.06f), new Vector3(7f, 0.04f, 0.4f), frame);
            Box("LedgeLeft", new Vector3(-3.36f, 0.52f, 0.2f), new Vector3(0.4f, 0.04f, 6f), frame);
            Box("LedgeRight", new Vector3(3.36f, 0.52f, 0.2f), new Vector3(0.4f, 0.04f, 6f), frame);
            Box("NightFront", new Vector3(0f, 0.05f, 3.1f), new Vector3(6.8f, 0.02f, 0.02f), night);
            Box("NightLeft", new Vector3(-3.4f, 0.05f, 0.2f), new Vector3(0.02f, 0.02f, 5.8f), night);
            Box("NightRight", new Vector3(3.4f, 0.05f, 0.2f), new Vector3(0.02f, 0.02f, 5.8f), night);

            // --- стойки окон и верхняя балка: неподвижная рамка в периферийном зрении, меньше укачивает ---
            float[] frontX = { -3.5f, -2.1f, -0.7f, 0.7f, 2.1f, 3.5f };
            for (int i = 0; i < frontX.Length; i++)
                Box("PostFront", new Vector3(frontX[i], 1.75f, 3.2f), new Vector3(0.12f, 2.5f, 0.12f), frame);
            float[] sideZ = { -1.3f, 0.2f, 1.7f };
            for (int i = 0; i < sideZ.Length; i++)
            {
                Box("PostLeft", new Vector3(-3.5f, 1.75f, sideZ[i]), new Vector3(0.12f, 2.5f, 0.12f), frame);
                Box("PostRight", new Vector3(3.5f, 1.75f, sideZ[i]), new Vector3(0.12f, 2.5f, 0.12f), frame);
            }
            Box("HeaderFront", new Vector3(0f, 2.96f, 3.18f), new Vector3(7.1f, 0.22f, 0.2f), frame);
            Box("HeaderLeft", new Vector3(-3.48f, 2.96f, 0.2f), new Vector3(0.2f, 0.22f, 6f), frame);
            Box("HeaderRight", new Vector3(3.48f, 2.96f, 0.2f), new Vector3(0.2f, 0.22f, 6f), frame);

            // --- потолок: светильники-полосы и кабельный лоток ---
            foreach (float x in new[] { -1.7f, 1.7f })
            {
                Box("LightHousing", new Vector3(x, 2.985f, 0.2f), new Vector3(0.34f, 0.05f, 3.4f), frame);
                Box("LightStrip", new Vector3(x, 2.957f, 0.2f), new Vector3(0.22f, 0.01f, 3.2f), lamp);
            }
            Box("CableTray", new Vector3(0f, 2.95f, -1.6f), new Vector3(5.6f, 0.06f, 0.3f), frame);

            // --- шкафы аппаратуры у задней стенки и боковые пульты под окнами ---
            for (int i = 0; i < 5; i++)
            {
                float x = -2.6f + i * 1.3f;
                Box("Cabinet", new Vector3(x, 0.85f, -2.47f), new Vector3(1.15f, 1.7f, 0.5f), lower);
                Box("CabinetPanel", new Vector3(x, 1.2f, -2.218f), new Vector3(0.9f, 0.5f, 0.01f), console);
                Leds("CabinetLeds", transform, new Vector3(x - 0.35f, 1.35f, -2.21f), Vector3.right * 0.1f, 8, Upright, leds, i * 7);
                Leds("CabinetLeds", transform, new Vector3(x - 0.35f, 1.05f, -2.21f), Vector3.right * 0.1f, 8, Upright, leds, i * 7 + 3);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Box("SideConsole", new Vector3(s * 3.12f, 0.45f, 0.6f), new Vector3(0.5f, 0.9f, 2.2f), console);
                Box("SideConsoleTop", new Vector3(s * 3.12f, 0.905f, 0.6f), new Vector3(0.52f, 0.012f, 2.22f), frame);
                Leds("SideLeds", transform, new Vector3(s * 3.12f, 0.915f, -0.3f), Vector3.forward * 0.12f, 14, Flat, leds, s > 0 ? 5 : 11);
            }

            // --- пульт перед креслом: скошенная панель с кнопками и индикаторами ---
            Box("ConsoleDesk", new Vector3(0f, 0.375f, 1.25f), new Vector3(2.6f, 0.75f, 0.7f), console);
            var slope = Box("ConsoleSlope", new Vector3(0f, 0.87f, 1.3f), new Vector3(2.4f, 0.05f, 0.5f), frame);
            slope.transform.localRotation = Quaternion.Euler(-25f, 0f, 0f);
            Box("ConsoleLight", new Vector3(0f, 0.74f, 0.895f), new Vector3(2.6f, 0.012f, 0.012f), accent);
            var panel = Group("SlopePanel", transform, new Vector3(0f, 0.87f, 1.3f), Quaternion.Euler(-25f, 0f, 0f));
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 7; col++)
                {
                    Vector3 p = new Vector3(0.25f + col * 0.13f, 0.03f, -0.13f + row * 0.13f);
                    Box("Button", panel, p, new Vector3(0.07f, 0.02f, 0.05f), console);
                    var led = Box("ButtonLed", panel, p + new Vector3(0f, 0.012f, 0f), new Vector3(0.05f, 0.006f, 0.03f), leds[(row * 7 + col * 3) % leds.Length]);
                    if ((row + col) % 3 == 0) Blink(led, 0.6f + 0.3f * col, 0.5f, row * 0.37f);
                }
            Cyl("Knob", panel, new Vector3(-0.25f, 0.04f, -0.08f), new Vector3(0.07f, 0.02f, 0.07f), steel);
            Cyl("Knob", panel, new Vector3(-0.1f, 0.04f, -0.08f), new Vector3(0.07f, 0.02f, 0.07f), steel);

            // --- крылья по бокам кресла: на них рычаги ---
            foreach (float s in new[] { -1f, 1f })
            {
                Box(s < 0 ? "WingLeft" : "WingRight", new Vector3(s * 0.72f, 0.4f, 0.15f), new Vector3(0.45f, 0.8f, 1.6f), console);
                Box("WingTop", new Vector3(s * 0.72f, 0.806f, 0.15f), new Vector3(0.47f, 0.012f, 1.62f), frame);
            }
            Box("Handset", new Vector3(-0.72f, 0.84f, 0.78f), new Vector3(0.09f, 0.06f, 0.24f), frame);

            // --- кресло капитана: совпадает с реальным креслом Futurift V2 после калибровки ---
            Cyl("ChairBase", transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.6f, 0.02f, 0.6f), steel);
            Cyl("ChairPedestal", transform, new Vector3(0f, 0.3f, 0f), new Vector3(0.18f, 0.3f, 0.18f), frame);
            Box("ChairSeat", new Vector3(0f, 0.66f, 0f), new Vector3(0.55f, 0.12f, 0.55f), leather);
            Box("ChairBack", new Vector3(0f, 1.15f, -0.32f), new Vector3(0.55f, 0.95f, 0.1f), leather);
            Box("ChairHeadrest", new Vector3(0f, 1.72f, -0.34f), new Vector3(0.32f, 0.18f, 0.12f), leather);
            foreach (float s in new[] { -1f, 1f })
            {
                Box("ArmPost", new Vector3(s * 0.31f, 0.77f, -0.1f), new Vector3(0.04f, 0.18f, 0.04f), frame);
                Box("Armrest", new Vector3(s * 0.31f, 0.87f, 0.0f), new Vector3(0.07f, 0.05f, 0.42f), leather);
            }

            // --- рычаги: телеграф справа, руль слева, меню — впереди на правом крыле ---
            engineLever = BuildControlLever("EngineTelegraph", new Vector3(0.68f, 0.81f, 0.15f), ControlLever.Axis.ForwardBack, 5,
                "МАШИННЫЙ ТЕЛЕГРАФ", new[] { "ПОЛН\nНАЗАД", "МАЛ\nНАЗАД", "СТОП", "МАЛ\nВПЕРЁД", "ПОЛН\nВПЕРЁД" }, frame, brass, steel, accent);
            rudderLever = BuildControlLever("RudderLever", new Vector3(-0.68f, 0.81f, 0.15f), ControlLever.Axis.LeftRight, 0,
                "РУЛЬ", new[] { "ЛЕВО", "15°", "0", "15°", "ПРАВО" }, frame, brass, steel, accent);
            menuLever = BuildMenuLever(new Vector3(0.62f, 0.81f, 0.8f), frame);

            // --- свет: холодный общий и тёплый от приборов ---
            var lightGo = new GameObject("BridgeLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.7f, 0.6f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.55f, 0.7f, 1f);
            l.intensity = 0.8f;
            l.range = 7f;
            var glowGo = new GameObject("ConsoleGlow");
            glowGo.transform.SetParent(transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 1.1f, 1.0f);
            var g = glowGo.AddComponent<Light>();
            g.type = LightType.Point;
            g.color = new Color(1f, 0.75f, 0.45f);
            g.intensity = 0.35f;
            g.range = 2.5f;

            // --- экраны: РЛС слева, центральный, датчик корабля справа; оверлей платформы на пульте ---
            Color screen = new Color(0.01f, 0.03f, 0.04f, 0.97f);
            RectTransform center = Monitor("MonitorCenter", new Vector3(0f, 2.5f, 3.0f), Quaternion.Euler(-18f, 0f, 0f), 1.25f, 0.62f, frame, screen);
            RectTransform radar = Monitor("MonitorRadar", new Vector3(-1.45f, 2.5f, 2.95f), Quaternion.Euler(-18f, -20f, 0f), 1.25f, 0.62f, frame, screen);
            RectTransform gauge = Monitor("MonitorStatus", new Vector3(1.45f, 2.5f, 2.95f), Quaternion.Euler(-18f, 20f, 0f), 1.25f, 0.62f, frame, screen);
            Quaternion onSlope = Quaternion.Euler(65f, 0f, 0f);
            RectTransform platformScreen = UiKit.MakeCanvas("PlatformOverlay", transform, new Vector3(-0.75f, 0.902f, 1.285f), onSlope, 0.6f, 0.4f, screen);

            monitors = gameObject.AddComponent<BridgeMonitors>();
            monitors.Build(center, radar, gauge, platformScreen);
        }

        /// <summary>Ряд индикаторов; часть мигает вразнобой, как на настоящей аппаратуре.</summary>
        static readonly Vector3 Upright = new Vector3(0.025f, 0.025f, 0.012f), Flat = new Vector3(0.025f, 0.012f, 0.025f);

        static void Leds(string name, Transform parent, Vector3 start, Vector3 step, int count, Vector3 size, Material[] mats, int seed)
        {
            for (int i = 0; i < count; i++)
            {
                var led = Box(name, parent, start + step * i, size, mats[(seed + i * 5) % mats.Length]);
                if ((seed + i) % 4 == 0) Blink(led, 0.7f + ((seed + i) % 5) * 0.35f, 0.55f, (seed * 0.13f + i * 0.29f) % 1f);
            }
        }

        static void Blink(GameObject go, float period, float duty, float phase)
        {
            var b = go.AddComponent<PanelLight>();
            b.period = period;
            b.duty = duty;
            b.phase = phase;
        }

        RectTransform Monitor(string name, Vector3 pos, Quaternion rot, float w, float h, Material caseMat, Color screen)
        {
            var holder = Group(name, transform, pos, rot);
            Box("Bezel", holder, new Vector3(0f, 0f, 0.045f), new Vector3(w + 0.1f, h + 0.1f, 0.07f), caseMat);
            Box("Housing", holder, new Vector3(0f, 0f, 0.13f), new Vector3(w * 0.8f, h * 0.7f, 0.12f), caseMat);
            foreach (float s in new[] { -1f, 1f })
                Box("Mount", holder, new Vector3(s * w * 0.3f, h * 0.5f + 0.2f, 0.12f), new Vector3(0.04f, 0.4f, 0.04f), caseMat);
            return UiKit.MakeCanvas("Screen", holder, Vector3.zero, Quaternion.identity, w, h, screen);
        }

        /// <summary>
        /// Рычаг управления: корпус на крыле, сектор со шкалой и рисками, латунная рукоятка на стальном штоке.
        /// Телеграф качается вперёд-назад, шкала — на его стороне к креслу; руль — влево-вправо, шкала за ним.
        /// </summary>
        ControlLever BuildControlLever(string name, Vector3 pos, ControlLever.Axis axis, int detents, string title, string[] labels,
                                       Material housing, Material brass, Material steel, Material tick)
        {
            const float maxAngle = 38f, tickR = 0.2f, labelR = 0.29f, pivotY = 0.06f, plateOff = 0.1f;
            bool fb = axis == ControlLever.Axis.ForwardBack;
            var root = Group(name, transform, pos, Quaternion.identity);
            Box("Base", root, new Vector3(0f, 0.03f, 0f), fb ? new Vector3(0.22f, 0.06f, 0.34f) : new Vector3(0.34f, 0.06f, 0.22f), housing);

            // Сектор шкалы: у телеграфа — плита сбоку, обращённая к креслу; у руля — плита позади рычага.
            float inner = -Mathf.Sign(pos.x);
            Vector3 platePos = fb ? new Vector3(inner * plateOff, 0.2f, 0f) : new Vector3(0f, 0.2f, plateOff);
            Box("Quadrant", root, platePos, fb ? new Vector3(0.01f, 0.32f, 0.5f) : new Vector3(0.5f, 0.32f, 0.01f), housing);

            // Риски положений по дуге хода рукоятки.
            int ticks = detents > 1 ? detents : 9;
            for (int i = 0; i < ticks; i++)
            {
                float a = Mathf.Lerp(-maxAngle, maxAngle, i / (float)(ticks - 1)) * Mathf.Deg2Rad;
                float along = Mathf.Sin(a) * tickR, up = pivotY + Mathf.Cos(a) * tickR;
                Vector3 p = fb ? new Vector3(platePos.x + inner * 0.007f, up, along) : new Vector3(along, up, platePos.z - 0.007f);
                Box("Tick", root, p, new Vector3(0.012f, 0.012f, 0.012f) + (fb ? new Vector3(0f, 0f, 0.02f) : new Vector3(0.02f, 0f, 0f)), tick);
            }

            // Надписи шкалы: холст на лицевой стороне сектора, начало — на оси рычага.
            Quaternion face = fb ? Quaternion.Euler(0f, inner > 0f ? -90f : 90f, 0f) : Quaternion.identity;
            Vector3 canvasPos = fb ? new Vector3(platePos.x + inner * 0.009f, pivotY, 0f) : new Vector3(0f, pivotY, platePos.z - 0.009f);
            var canvas = UiKit.MakeCanvas("Scale", root, canvasPos, face, 0.7f, 0.75f, Color.clear);
            for (int i = 0; i < labels.Length; i++)
            {
                float a = Mathf.Lerp(-maxAngle, maxAngle, i / (float)(labels.Length - 1)) * Mathf.Deg2Rad;
                // У телеграфа ось холста смотрит вбок: «вперёд» по кораблю — влево или вправо на холсте.
                float x = Mathf.Sin(a) * labelR * UiKit.PixelsPerMeter * (fb ? (inner > 0f ? 1f : -1f) : 1f);
                float y = Mathf.Cos(a) * labelR * UiKit.PixelsPerMeter;
                UiKit.Bold(UiKit.MakeText(canvas, "Label", new Vector2(x, y), new Vector2(150f, 70f), 26, TextAnchor.MiddleCenter, new Color(0.95f, 0.85f, 0.6f)))
                    .text = labels[i];
            }
            UiKit.MakeText(canvas, "Title", new Vector2(0f, 360f), new Vector2(600f, 40f), 22, TextAnchor.MiddleCenter, new Color(0.6f, 0.7f, 0.75f)).text = title;

            // Ось, шток и рукоятка; рукоятка — то, за что берут.
            var pivot = Group("Pivot", root, new Vector3(0f, pivotY, 0f), Quaternion.identity);
            Cyl("Hub", pivot, Vector3.zero, new Vector3(0.06f, 0.03f, 0.06f), steel).transform.localRotation =
                Quaternion.Euler(fb ? 0f : 90f, 0f, fb ? 90f : 0f);
            Cyl("Shaft", pivot, new Vector3(0f, 0.12f, 0f), new Vector3(0.022f, 0.12f, 0.022f), steel);
            Cyl("Collar", pivot, new Vector3(0f, 0.22f, 0f), new Vector3(0.04f, 0.015f, 0.04f), brass);
            var knob = Vfx.Prim(PrimitiveType.Sphere, "Knob", pivot, new Vector3(0f, 0.27f, 0f), Vector3.one * 0.075f, brass);
            Cyl("Grip", pivot, new Vector3(0f, 0.27f, 0f), new Vector3(0.03f, 0.07f, 0.03f), brass).transform.localRotation =
                Quaternion.Euler(0f, 0f, fb ? 90f : 0f) * Quaternion.Euler(fb ? 0f : 90f, 0f, 0f);

            var lever = root.gameObject.AddComponent<ControlLever>();
            lever.maxAngle = maxAngle;
            lever.Setup(axis, pivot, knob.transform, knob.GetComponent<Renderer>(), detents);
            if (detents > 1) lever.SetIndex(detents / 2, false);
            return lever;
        }

        /// <summary>Рычаг меню: основание, ось (pivot), шток и рукоятка. Возвращает ось.</summary>
        Transform BuildLever(string name, Vector3 pos, Material baseMat, Material knobMat, out Transform knob)
        {
            var root = Group(name, transform, pos, Quaternion.identity);
            Box("Base", root, new Vector3(0f, 0.01f, 0f), new Vector3(0.1f, 0.02f, 0.24f), baseMat);
            var pivot = Group("Pivot", root, new Vector3(0f, 0.01f, 0f), Quaternion.identity);
            Cyl("Shaft", pivot, new Vector3(0f, 0.1f, 0f), new Vector3(0.025f, 0.1f, 0.025f), baseMat);
            knob = Vfx.Prim(PrimitiveType.Sphere, "Knob", pivot, new Vector3(0f, 0.22f, 0f), Vector3.one * 0.07f, knobMat).transform;
            return pivot;
        }

        MenuLever BuildMenuLever(Vector3 pos, Material baseMat)
        {
            Transform knob;
            Transform pivot = BuildLever("MenuLever", pos, baseMat, Vfx.Lit(new Color(0.75f, 0.2f, 0.15f), 0.6f), out knob);
            var lever = pivot.parent.gameObject.AddComponent<MenuLever>();
            lever.Setup(pivot, knob, knob.GetComponent<Renderer>());
            return lever;
        }
    }
}
