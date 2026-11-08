using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Текстуры экранов рубки, нарисованные кодом: шкала радара, развёртка с послесвечением, точка отметки,
    /// циферблат датчика прочности, шум помех, строки развёртки и затемнение краёв экрана (как у ЭЛТ).
    /// Рисуются один раз при сборке мостика; сборщик сцены сохраняет их ассетами.
    /// </summary>
    public static class ScreenArt
    {
        public static readonly Color Phosphor = new Color(0.35f, 1f, 0.5f);
        public static readonly Color Amber = new Color(1f, 0.72f, 0.25f);

        static Texture2D New(string name, int w, int h, TextureWrapMode wrap)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.name = name;
            t.wrapMode = wrap;
            t.filterMode = FilterMode.Bilinear;
            return t;
        }

        /// <summary>Сглаженная полоса: 1 на линии, 0 дальше полуширины w (в пикселях).</summary>
        static float Line(float dist, float w) { return Mathf.Clamp01(w + 0.5f - Mathf.Abs(dist)); }

        /// <summary>
        /// Шкала кругового обзора (вверх — нос): тёмно-зелёный экран, три кольца дальности, перекрестие,
        /// риски пеленга через 5°/10°/30° и курсовая черта.
        /// </summary>
        public static Texture2D RadarScope(int size)
        {
            var t = New("RadarScope", size, size, TextureWrapMode.Clamp);
            var px = new Color[size * size];
            float c = (size - 1) * 0.5f, R = c - 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c, r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > R + 1.5f) { px[y * size + x] = Color.clear; continue; }
                    float edge = Mathf.Clamp01(R + 1.5f - r);
                    // Экран: тёмный, к центру чуть светлее — засветка люминофора.
                    float glow = 0.05f + 0.06f * (1f - r / R);
                    float a = 0f;
                    for (int k = 1; k <= 3; k++) a = Mathf.Max(a, Line(r - R * k / 3f, 0.7f) * (k == 3 ? 0.9f : 0.45f));
                    a = Mathf.Max(a, Line(dx, 0.4f) * 0.2f);
                    a = Mathf.Max(a, Line(dy, 0.4f) * 0.2f);
                    // Риски пеленга по внешнему краю.
                    float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                    if (ang < 0f) ang += 360f;
                    float near5 = Mathf.Round(ang / 5f) * 5f;
                    float len = Mathf.Approximately(near5 % 30f, 0f) ? 0.09f : (Mathf.Approximately(near5 % 10f, 0f) ? 0.055f : 0.03f);
                    if (r > R * (1f - len)) a = Mathf.Max(a, Line((ang - near5) * Mathf.Deg2Rad * r, 0.6f) * 0.8f);
                    // Курсовая черта — от центра к носу.
                    if (dy > 0f) a = Mathf.Max(a, Line(dx, 0.6f) * 0.55f);
                    Color col = Phosphor * (glow + a);
                    col.a = edge;
                    px[y * size + x] = col;
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>Луч развёртки: яркая передняя кромка вверх и затухающий след на 70° против часовой стрелки.</summary>
        public static Texture2D RadarSweep(int size)
        {
            var t = New("RadarSweep", size, size, TextureWrapMode.Clamp);
            var px = new Color[size * size];
            float c = (size - 1) * 0.5f, R = c - 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c, r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > R) { px[y * size + x] = Color.clear; continue; }
                    // Сколько градусов позади кромки (развёртка идёт по часовой стрелке).
                    float behind = -Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                    if (behind < 0f) behind += 360f;
                    float a = behind < 70f ? Mathf.Pow(1f - behind / 70f, 2.2f) * 0.5f : 0f;
                    a = Mathf.Max(a, Line(behind * Mathf.Deg2Rad * r, 0.8f) * 0.95f);
                    Color col = Phosphor;
                    col.a = a * Mathf.Clamp01(r / 6f);
                    px[y * size + x] = col;
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>Мягкая круглая отметка (цели, помехи от волн).</summary>
        public static Texture2D Dot(int size)
        {
            var t = New("Dot", size, size, TextureWrapMode.Clamp);
            var px = new Color[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01(1f - r);
                    px[y * size + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>Кольцо толщиной thickness пикселей по краю текстуры (зоны поражения и ударная волна на РЛС).</summary>
        public static Texture2D Ring(int size, float thickness)
        {
            var t = New("Ring", size, size, TextureWrapMode.Clamp);
            var px = new Color[size * size];
            float c = (size - 1) * 0.5f, r = c - thickness * 0.5f - 1f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    px[y * size + x] = new Color(1f, 1f, 1f, Line(d - r, thickness * 0.5f));
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>
        /// Циферблат прочности: дуга 240° (0% слева внизу, 100% справа внизу), цветная полоса по зонам —
        /// красная до 35%, жёлтая до 60%, зелёная выше; риски через 5% и 10%, внешнее кольцо.
        /// </summary>
        public static Texture2D GaugeDial(int size)
        {
            var t = New("GaugeDial", size, size, TextureWrapMode.Clamp);
            var px = new Color[size * size];
            float c = (size - 1) * 0.5f, R = c - 2f;
            Color red = new Color(1f, 0.25f, 0.18f), amber = Amber, green = new Color(0.35f, 0.95f, 0.5f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c, r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > R + 1.5f) { px[y * size + x] = Color.clear; continue; }
                    float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;       // 0 — вверх, по часовой +
                    float v = (ang + 120f) / 240f;                          // доля шкалы
                    Color col = new Color(0.03f, 0.04f, 0.05f, 1f) * (1f + 0.6f * (1f - r / R));
                    col.a = Mathf.Clamp01(R + 1.5f - r);

                    float a = Line(r - R, 1.2f) * 0.8f;                     // ободок
                    if (v >= 0f && v <= 1f)
                    {
                        Color zone = v < 0.35f ? red : (v < 0.6f ? amber : green);
                        if (r > R * 0.78f && r < R * 0.86f)
                            col = Color.Lerp(col, zone * 0.85f, Mathf.Clamp01(Mathf.Min(r - R * 0.78f, R * 0.86f - r)));
                        float step = 0.05f, near = Mathf.Round(v / step) * step;
                        bool major = Mathf.Abs(near * 10f - Mathf.Round(near * 10f)) < 0.01f;
                        float inner = major ? 0.66f : 0.72f;
                        if (r > R * inner && r < R * 0.77f)
                            a = Mathf.Max(a, Line((v - near) * 240f * Mathf.Deg2Rad * r, major ? 1.1f : 0.6f) * (major ? 0.95f : 0.6f));
                    }
                    col = Color.Lerp(col, new Color(0.9f, 0.93f, 0.95f, col.a), a);
                    px[y * size + x] = col;
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>Шум помех: серый «снег», повторяется — сдвиг uvRect каждый кадр даёт живую рябь.</summary>
        public static Texture2D Noise(int size)
        {
            var t = New("Noise", size, size, TextureWrapMode.Repeat);
            t.filterMode = FilterMode.Point;
            var px = new Color[size * size];
            var rng = new System.Random(7);
            for (int i = 0; i < px.Length; i++)
            {
                float v = (float)rng.NextDouble();
                px[i] = new Color(v, v, v, v * v);
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>Строки развёртки ЭЛТ: 4 пикселя по высоте, тёмная строка через светлую; повторяется.</summary>
        public static Texture2D Scanlines()
        {
            var t = New("Scanlines", 1, 4, TextureWrapMode.Repeat);
            t.SetPixels(new[] { new Color(0, 0, 0, 0.5f), new Color(0, 0, 0, 0.15f), new Color(0, 0, 0, 0f), new Color(0, 0, 0, 0.15f) });
            t.Apply();
            return t;
        }

        /// <summary>Затемнение к краям экрана — выпуклое стекло кинескопа.</summary>
        public static Texture2D Vignette(int size)
        {
            var t = New("Vignette", size, size, TextureWrapMode.Clamp);
            var px = new Color[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - c) / c, dy = Mathf.Abs(y - c) / c;
                    float d = Mathf.Pow(Mathf.Pow(dx, 4f) + Mathf.Pow(dy, 4f), 0.25f);   // скруглённый прямоугольник
                    px[y * size + x] = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 0.75f, (d - 0.7f) / 0.3f));
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }
    }
}
