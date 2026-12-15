using System;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Рычаг меню на пульте (раздел 5 GDD): игрок берёт его контроллером (боковая кнопка grip),
    /// переводит на нужный пункт и подтверждает курком. Верхний пункт — рычаг от себя, нижний — на себя.
    /// В режиме клавиатуры: стрелки вверх/вниз и Enter.
    /// </summary>
    public class MenuLever : MonoBehaviour
    {
        const float MaxAngle = 35f;
        const float GrabRadius = 0.2f;

        public Transform pivot;
        public Transform knob;
        public Renderer knobRenderer;

        /// <summary>Рычаг принимает ввод (в меню и на паузе).</summary>
        public bool Active = true;
        public int Index { get; private set; }
        public int Count { get; private set; }
        public bool Grabbed { get { return grabbedHand >= 0; } }

        public event Action<int> Confirmed;

        static readonly Color Idle = new Color(0.75f, 0.2f, 0.15f);
        static readonly Color Near = new Color(1f, 0.7f, 0.2f);
        static readonly Color Held = new Color(0.4f, 1f, 0.5f);

        int grabbedHand = -1;
        float angle;
        Material knobMat;

        public void Setup(Transform leverPivot, Transform leverKnob, Renderer leverKnobRenderer)
        {
            pivot = leverPivot;
            knob = leverKnob;
            knobRenderer = leverKnobRenderer;
        }

        void Awake()
        {
            Count = 3;
            // Свой экземпляр материала: цвет рукоятки меняется на лету, а ассет материала трогать нельзя.
            if (knobRenderer != null) knobMat = knobRenderer.material;
        }

        /// <summary>Сменить число положений (страница меню) и вернуть рычаг на первый пункт.</summary>
        public void SetCount(int count)
        {
            Count = Mathf.Max(1, count);
            Index = 0;
        }

        float AngleFor(int index)
        {
            if (Count <= 1) return 0f;
            return Mathf.Lerp(MaxAngle, -MaxAngle, index / (float)(Count - 1));
        }

        void SetIndex(int index, bool rightHand, bool haptic)
        {
            index = Mathf.Clamp(index, 0, Count - 1);
            if (index == Index) return;
            Index = index;
            Sfx.Play2D(Sfx.Click, 0.7f);
            if (haptic) HapticsAdapter.Pulse(rightHand, 0.4f, 0.04f);
        }

        void Confirm()
        {
            Sfx.Play2D(Sfx.Click, 1f);
            var handler = Confirmed;
            if (handler != null) handler(Index);
        }

        void Update()
        {
            var input = ShipInput.I;
            if (input == null || pivot == null) return;
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);   // меню работает и на паузе
            Color color = Idle;

            if (!Active)
            {
                grabbedHand = -1;
            }
            else if (input.Desktop || (grabbedHand < 0 && (input.MenuStep != 0 || input.ConfirmDown)))
            {
                grabbedHand = -1;
                int step = input.MenuStep;
                if (step != 0) SetIndex(Index + step, true, false);
                if (input.ConfirmDown) Confirm();
            }
            else if (grabbedHand < 0)
            {
                // Подсветка, когда рука рядом; захват боковой кнопкой.
                for (int h = 0; h < 2; h++)
                {
                    bool rightHand = h == 1;
                    if (!input.HandTracked(rightHand)) continue;
                    float d = Vector3.Distance(input.HandWorldPos(rightHand), knob.position);
                    if (d > GrabRadius) continue;
                    color = Near;
                    if (input.Grip(rightHand))
                    {
                        grabbedHand = h;
                        HapticsAdapter.Pulse(rightHand, 0.5f, 0.05f);
                        break;
                    }
                }
            }
            else
            {
                bool rightHand = grabbedHand == 1;
                if (!input.Grip(rightHand) || !input.HandTracked(rightHand))
                {
                    grabbedHand = -1;
                }
                else
                {
                    color = Held;
                    // Угол рычага — по положению руки относительно оси.
                    Vector3 local = transform.InverseTransformPoint(input.HandWorldPos(rightHand)) - pivot.localPosition;
                    float a = Mathf.Atan2(local.z, Mathf.Max(0.05f, local.y)) * Mathf.Rad2Deg;
                    angle = Mathf.Clamp(a, -MaxAngle, MaxAngle);
                    if (Count > 1)
                    {
                        float k = Mathf.InverseLerp(MaxAngle, -MaxAngle, angle);
                        SetIndex(Mathf.RoundToInt(k * (Count - 1)), rightHand, true);
                    }
                    if (input.TriggerDown(rightHand)) Confirm();
                }
            }

            // Отпущенный рычаг встаёт в фиксатор выбранного пункта.
            if (grabbedHand < 0) angle = Mathf.MoveTowards(angle, AngleFor(Index), 240f * udt);
            pivot.localRotation = Quaternion.Euler(angle, 0f, 0f);
            if (knobMat != null) knobMat.color = Active ? color : new Color(0.25f, 0.25f, 0.27f);
        }

        void OnDestroy() { if (knobMat != null) Destroy(knobMat); }
    }
}
