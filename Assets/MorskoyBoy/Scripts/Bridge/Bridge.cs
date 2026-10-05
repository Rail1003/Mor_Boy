using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Мостик (раздел 4 GDD) — заглушка из примитивов по референсу: панорамные окна со стойками,
    /// ряд мониторов над окнами, пульт с парой рычагов перед креслом, кресло капитана по центру.
    /// Один набор геометрии на все корабли: при пересадке мостик целиком переезжает на новый корабль.
    ///
    /// Начало координат — пол под головой капитана, +Z — вперёд, к носу.
    /// Финальная модель подставляется вместо Box/Cyl; важно сохранить headAnchor, рычаги и пять холстов.
    /// </summary>
    public class Bridge : MonoBehaviour
    {
        public Transform headAnchor;
        public MenuLever menuLever;
        public Transform telegraphPivot;
        public BridgeMonitors monitors;

        float telegraphAngle, telegraphTarget;

        public static Bridge Build()
        {
            var go = new GameObject("Bridge");
            var bridge = go.AddComponent<Bridge>();
            bridge.Construct();
            return bridge;
        }

        /// <summary>Рычаг машинного телеграфа двигается сам вслед за вводом со стика (раздел 3 GDD).</summary>
        public void SetTelegraph(int step) { telegraphTarget = step * 16f; }

        void Update()
        {
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            telegraphAngle = Mathf.MoveTowards(telegraphAngle, telegraphTarget, 120f * udt);
            if (telegraphPivot != null) telegraphPivot.localRotation = Quaternion.Euler(telegraphAngle, 0f, 0f);
        }

        GameObject Box(string name, Vector3 pos, Vector3 size, Material mat)
        {
            return Vfx.Prim(PrimitiveType.Cube, name, transform, pos, size, mat);
        }

        void Construct()
        {
            // Холодная сине-серая палитра, приглушённая подсветка приборов.
            Material wall = Vfx.Lit(new Color(0.10f, 0.11f, 0.13f), 0.2f);
            Material frame = Vfx.Lit(new Color(0.04f, 0.045f, 0.055f), 0.35f);
            Material console = Vfx.Lit(new Color(0.07f, 0.08f, 0.10f), 0.45f);
            Material leather = Vfx.Lit(new Color(0.05f, 0.05f, 0.06f), 0.55f);
            Material accent = Vfx.Unlit(new Color(0.25f, 0.55f, 0.8f, 1f));

            headAnchor = new GameObject("HeadAnchor").transform;
            headAnchor.SetParent(transform, false);
            headAnchor.localPosition = new Vector3(0f, 1.5f, 0f);

            // --- коробка рубки: низкий подоконник, остекление почти до потолка ---
            Box("Floor", new Vector3(0f, -0.05f, 0.2f), new Vector3(7f, 0.1f, 6f), wall);
            Box("Roof", new Vector3(0f, 3.06f, 0.2f), new Vector3(7.3f, 0.12f, 6.3f), wall);
            Box("BackWall", new Vector3(0f, 1.5f, -2.8f), new Vector3(7f, 3f, 0.15f), wall);
            Box("SillFront", new Vector3(0f, 0.25f, 3.2f), new Vector3(7f, 0.5f, 0.15f), wall);
            Box("SillLeft", new Vector3(-3.5f, 0.25f, 0.2f), new Vector3(0.15f, 0.5f, 6f), wall);
            Box("SillRight", new Vector3(3.5f, 0.25f, 0.2f), new Vector3(0.15f, 0.5f, 6f), wall);

            // --- стойки окон: неподвижная рамка в периферийном зрении, меньше укачивает ---
            float[] frontX = { -3.5f, -2.1f, -0.7f, 0.7f, 2.1f, 3.5f };
            for (int i = 0; i < frontX.Length; i++)
                Box("PostFront", new Vector3(frontX[i], 1.75f, 3.2f), new Vector3(0.12f, 2.5f, 0.12f), frame);
            float[] sideZ = { -1.3f, 0.2f, 1.7f };
            for (int i = 0; i < sideZ.Length; i++)
            {
                Box("PostLeft", new Vector3(-3.5f, 1.75f, sideZ[i]), new Vector3(0.12f, 2.5f, 0.12f), frame);
                Box("PostRight", new Vector3(3.5f, 1.75f, sideZ[i]), new Vector3(0.12f, 2.5f, 0.12f), frame);
            }

            // --- пульт перед креслом и боковые крылья ---
            Box("ConsoleDesk", new Vector3(0f, 0.375f, 1.25f), new Vector3(2.6f, 0.75f, 0.7f), console);
            var slope = Box("ConsoleSlope", new Vector3(0f, 0.87f, 1.3f), new Vector3(2.4f, 0.05f, 0.5f), frame);
            slope.transform.localRotation = Quaternion.Euler(-25f, 0f, 0f);
            Box("ConsoleLight", new Vector3(0f, 0.755f, 0.9f), new Vector3(2.6f, 0.012f, 0.012f), accent);
            Box("WingLeft", new Vector3(-0.72f, 0.4f, 0.15f), new Vector3(0.45f, 0.8f, 1.6f), console);
            Box("WingRight", new Vector3(0.72f, 0.4f, 0.15f), new Vector3(0.45f, 0.8f, 1.6f), console);
            Box("Handset", new Vector3(-0.72f, 0.83f, 0.45f), new Vector3(0.09f, 0.06f, 0.24f), frame);

            // --- кресло капитана: совпадает с реальным креслом Futurift V2 после калибровки ---
            Vfx.Prim(PrimitiveType.Cylinder, "ChairPedestal", transform, new Vector3(0f, 0.3f, 0f), new Vector3(0.25f, 0.3f, 0.25f), frame);
            Box("ChairSeat", new Vector3(0f, 0.66f, 0f), new Vector3(0.55f, 0.12f, 0.55f), leather);
            Box("ChairBack", new Vector3(0f, 1.15f, -0.32f), new Vector3(0.55f, 0.95f, 0.1f), leather);

            // --- пара рычагов на правом крыле: рычаг меню и машинный телеграф ---
            menuLever = BuildMenuLever(new Vector3(0.6f, 0.8f, 0.45f), frame);
            Transform telegraphKnob;
            telegraphPivot = BuildLever("TelegraphLever", new Vector3(0.82f, 0.8f, 0.45f), frame,
                Vfx.Lit(new Color(0.75f, 0.75f, 0.78f), 0.6f), out telegraphKnob);

            // --- приглушённый свет приборов ---
            var lightGo = new GameObject("BridgeLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.7f, 0.6f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.55f, 0.7f, 1f);
            l.intensity = 0.8f;
            l.range = 7f;

            // --- экраны: ряд над окнами + дисплей у пульта + дебаг-оверлей платформы ---
            Color screen = new Color(0.015f, 0.04f, 0.065f, 0.96f);
            RectTransform center = Monitor("MonitorCenter", new Vector3(0f, 2.5f, 3.0f), Quaternion.Euler(-18f, 0f, 0f), 1.25f, 0.62f, frame, screen);
            RectTransform left = Monitor("MonitorLeft", new Vector3(-1.45f, 2.5f, 2.95f), Quaternion.Euler(-18f, -20f, 0f), 1.25f, 0.62f, frame, screen);
            RectTransform right = Monitor("MonitorRight", new Vector3(1.45f, 2.5f, 2.95f), Quaternion.Euler(-18f, 20f, 0f), 1.25f, 0.62f, frame, screen);

            // Дисплеи лежат на наклонной панели пульта (её нормаль смотрит вверх-назад, на игрока).
            Quaternion onSlope = Quaternion.Euler(65f, 0f, 0f);
            RectTransform consoleScreen = UiKit.MakeCanvas("ConsoleDisplay", transform, new Vector3(0.3f, 0.902f, 1.285f), onSlope, 0.9f, 0.4f, screen);
            RectTransform platformScreen = UiKit.MakeCanvas("PlatformOverlay", transform, new Vector3(-0.75f, 0.902f, 1.285f), onSlope, 0.6f, 0.4f, screen);

            monitors = gameObject.AddComponent<BridgeMonitors>();
            monitors.Build(center, left, right, consoleScreen, platformScreen);
        }

        RectTransform Monitor(string name, Vector3 pos, Quaternion rot, float w, float h, Material caseMat, Color screen)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(transform, false);
            holder.localPosition = pos;
            holder.localRotation = rot;
            Vfx.Prim(PrimitiveType.Cube, "Case", holder, new Vector3(0f, 0f, 0.04f), new Vector3(w + 0.06f, h + 0.06f, 0.05f), caseMat);
            return UiKit.MakeCanvas("Screen", holder, Vector3.zero, Quaternion.identity, w, h, screen);
        }

        /// <summary>Рычаг: основание, ось (pivot), шток и рукоятка. Возвращает ось.</summary>
        Transform BuildLever(string name, Vector3 pos, Material baseMat, Material knobMat, out Transform knob)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            root.localPosition = pos;
            Vfx.Prim(PrimitiveType.Cube, "Base", root, new Vector3(0f, 0.01f, 0f), new Vector3(0.1f, 0.02f, 0.24f), baseMat);
            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0f, 0.01f, 0f);
            Vfx.Prim(PrimitiveType.Cylinder, "Shaft", pivot, new Vector3(0f, 0.1f, 0f), new Vector3(0.025f, 0.1f, 0.025f), baseMat);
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
