using UnityEngine;
using UnityEngine.UI;

namespace MorskoyBoy
{
    /// <summary>
    /// Помощники для экранов мостика: мировые Canvas со шрифтом игры — IBM Plex Mono (OFL, Resources/Fonts):
    /// моноширинный, как на экранах корабельных пультов, с кириллицей. Нет файла — встроенный шрифт.
    /// </summary>
    public static class UiKit
    {
        public const float PixelsPerMeter = 1000f;

        static Font font, bold;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { font = null; bold = null; }

        public static Font DefaultFont
        {
            get
            {
                if (font == null) font = Resources.Load<Font>("Fonts/IBMPlexMono-Medium");
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 32);
                return font;
            }
        }

        /// <summary>Полужирное начертание того же шрифта — для заголовков.</summary>
        public static Font BoldFont
        {
            get
            {
                if (bold == null) bold = Resources.Load<Font>("Fonts/IBMPlexMono-SemiBold");
                return bold != null ? bold : DefaultFont;
            }
        }

        public static Text Bold(Text t)
        {
            t.font = BoldFont;
            return t;
        }

        /// <summary>Картинка с текстурой (шкалы, помехи, развёртка); цвет — множитель.</summary>
        public static RawImage MakeRaw(Transform parent, string name, Vector2 pos, Vector2 size, Texture tex, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.texture = tex;
            img.color = color;
            img.raycastTarget = false;
            img.rectTransform.anchoredPosition = pos;
            img.rectTransform.sizeDelta = size;
            return img;
        }

        /// <summary>Мировой холст заданного размера в метрах. Лицевая сторона смотрит на −Z своего трансформа.</summary>
        public static RectTransform MakeCanvas(string name, Transform parent, Vector3 localPos, Quaternion localRot, float widthM, float heightM, Color background)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(widthM * PixelsPerMeter, heightM * PixelsPerMeter);
            rt.localPosition = localPos;
            rt.localRotation = localRot;
            rt.localScale = Vector3.one / PixelsPerMeter;
            if (background.a > 0f) MakeImage(rt, "Background", Vector2.zero, rt.sizeDelta, background);
            return rt;
        }

        public static RectTransform MakeGroup(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Text MakeText(Transform parent, string name, Vector2 pos, Vector2 size, int fontSize, TextAnchor anchor, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = DefaultFont;
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.color = color;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.text = "";
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = size;
            return t;
        }

        public static Image MakeImage(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            img.rectTransform.anchoredPosition = pos;
            img.rectTransform.sizeDelta = size;
            return img;
        }
    }

    /// <summary>Полоска: заполнение слева направо (прочность) или от середины в обе стороны (руль, pitch, roll).</summary>
    [System.Serializable]
    public class UiBar
    {
        [SerializeField] Image fill;
        [SerializeField] Vector2 center;
        [SerializeField] Vector2 size;

        public UiBar(Transform parent, Vector2 pos, Vector2 barSize, Color back, Color fillColor, bool centerMark)
        {
            center = pos;
            size = barSize;
            UiKit.MakeImage(parent, "BarBack", pos, barSize, back);
            fill = UiKit.MakeImage(parent, "BarFill", pos, barSize, fillColor);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            if (centerMark) UiKit.MakeImage(parent, "BarZero", pos, new Vector2(4f, barSize.y + 14f), Color.white);
            Set01(1f);
        }

        public Color FillColor { set { fill.color = value; } }

        /// <summary>0..1, слева направо.</summary>
        public void Set01(float value)
        {
            fill.rectTransform.anchoredPosition = new Vector2(center.x - size.x * 0.5f, center.y);
            fill.rectTransform.sizeDelta = new Vector2(size.x * Mathf.Clamp01(value), size.y);
        }

        /// <summary>−1..1, от середины.</summary>
        public void SetCentered(float value)
        {
            value = Mathf.Clamp(value, -1f, 1f);
            float w = size.x * 0.5f * Mathf.Abs(value);
            float x = value >= 0f ? center.x : center.x - w;
            fill.rectTransform.anchoredPosition = new Vector2(x, center.y);
            fill.rectTransform.sizeDelta = new Vector2(w, size.y);
        }
    }
}
