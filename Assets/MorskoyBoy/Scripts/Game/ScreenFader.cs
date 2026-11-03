using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace MorskoyBoy
{
    /// <summary>Затемнение перед глазами (переходы между меню, боем и кораблями) и надпись экрана поражения.</summary>
    public class ScreenFader : MonoBehaviour
    {
        [SerializeField] Image black;
        [SerializeField] Text message;
        float alpha = 1f;

        // В сцене затемнение выключено, чтобы не закрывать вид из камеры; игра стартует с чёрного экрана.
        void Awake() { Apply(); }

        public static ScreenFader Create(Transform head)
        {
            Color none = new Color(0f, 0f, 0f, 0f);
            RectTransform rt = UiKit.MakeCanvas("Fader", head, new Vector3(0f, 0f, 0.25f), Quaternion.identity, 2.5f, 2.5f, none);
            rt.GetComponent<Canvas>().sortingOrder = 1000;
            var fader = rt.gameObject.AddComponent<ScreenFader>();
            fader.black = UiKit.MakeImage(rt, "Black", Vector2.zero, rt.sizeDelta, Color.black);

            RectTransform mrt = UiKit.MakeCanvas("FaderMessage", head, new Vector3(0f, 0f, 1.2f), Quaternion.identity, 1.3f, 0.5f, none);
            mrt.GetComponent<Canvas>().sortingOrder = 1001;
            fader.message = UiKit.MakeText(mrt, "Text", Vector2.zero, mrt.sizeDelta, 110, TextAnchor.MiddleCenter, Color.white);
            fader.message.enabled = false;
            fader.black.enabled = false;
            return fader;
        }

        /// <summary>Плавно к заданной непрозрачности. Идёт по реальному времени — работает и на паузе.</summary>
        public IEnumerator Fade(float target, float seconds)
        {
            float start = alpha;
            float t = 0f;
            while (t < seconds)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                alpha = Mathf.Lerp(start, target, Mathf.Clamp01(t / seconds));
                Apply();
                yield return null;
            }
            alpha = target;
            Apply();
        }

        public void ShowMessage(string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            message.text = show ? text : "";
            message.enabled = show;
        }

        void Apply()
        {
            black.color = new Color(0f, 0f, 0f, alpha);
            black.enabled = alpha > 0.001f;
        }
    }
}
