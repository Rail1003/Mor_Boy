using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Рычаг управления на мостике: машинный телеграф (вперёд-назад, пять фиксированных положений)
    /// или руль (влево-вправо, плавно). Игрок берёт рукоятку контроллером (боковая кнопка grip) и ведёт рукой;
    /// отпущенный телеграф встаёт в ближайший фиксатор, руль остаётся где оставлен. Код ставит положение
    /// со стика и клавиатуры (SetIndex / SetValue) — рычаг плавно доходит туда сам.
    /// </summary>
    public class ControlLever : MonoBehaviour
    {
        public enum Axis { ForwardBack, LeftRight }

        const float GrabRadius = 0.2f;

        public Axis axis = Axis.ForwardBack;
        public Transform pivot;
        public Transform knob;
        public Renderer knobRenderer;
        [Tooltip("Наклон рычага до упора, град.")]
        public float maxAngle = 38f;
        [Tooltip("Число фиксированных положений; 0 — плавный рычаг.")]
        public int detents = 0;

        // Положение хранится в сцене: телеграф, собранный в редакторе, стоит на «стоп», а не на «полный назад».
        [SerializeField, HideInInspector] float value;
        [SerializeField, HideInInspector] int index;

        /// <summary>Положение −1..1 (вперёд / вправо — плюс).</summary>
        public float Value { get { return value; } private set { this.value = value; } }
        /// <summary>Номер фиксатора 0..detents−1 (у плавного рычага — 0).</summary>
        public int Index { get { return index; } private set { index = value; } }
        public bool Grabbed { get { return grabbedHand >= 0; } }

        static readonly Color Idle = new Color(0.8f, 0.62f, 0.28f);
        static readonly Color Near = new Color(1f, 0.85f, 0.4f);
        static readonly Color Held = new Color(0.45f, 1f, 0.55f);

        int grabbedHand = -1;
        float angle;
        Material knobMat;

        public void Setup(Axis leverAxis, Transform leverPivot, Transform leverKnob, Renderer leverKnobRenderer, int detentCount)
        {
            axis = leverAxis;
            pivot = leverPivot;
            knob = leverKnob;
            knobRenderer = leverKnobRenderer;
            detents = detentCount;
        }

        void Awake()
        {
            // Свой экземпляр материала: цвет рукоятки меняется на лету.
            if (knobRenderer != null) knobMat = knobRenderer.material;
            angle = Value * maxAngle;
        }

        void OnDestroy() { if (knobMat != null) Destroy(knobMat); }

        float ValueOf(int index) { return detents > 1 ? Mathf.Lerp(-1f, 1f, index / (float)(detents - 1)) : 0f; }

        /// <summary>Поставить в фиксатор (со стика или при пересадке). Рука на рычаге важнее.</summary>
        public void SetIndex(int detent, bool click = true)
        {
            if (Grabbed || detents < 2) return;
            detent = Mathf.Clamp(detent, 0, detents - 1);
            if (detent != Index && click) Sfx.Play2D(Sfx.Click, 0.8f);
            Index = detent;
            Value = ValueOf(detent);
            if (!Application.isPlaying) Pose();
        }

        /// <summary>Плавное положение −1..1 (руль со стика). Рука на рычаге важнее.</summary>
        public void SetValue(float value)
        {
            if (Grabbed) return;
            Value = Mathf.Clamp(value, -1f, 1f);
            if (!Application.isPlaying) Pose();
        }

        /// <summary>Сразу поставить рычаг в положение (сборка сцены в редакторе).</summary>
        void Pose()
        {
            angle = Value * maxAngle;
            if (pivot != null)
                pivot.localRotation = axis == Axis.ForwardBack ? Quaternion.Euler(angle, 0f, 0f) : Quaternion.Euler(0f, 0f, -angle);
        }

        void Update()
        {
            var input = ShipInput.I;
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Color color = Idle;

            if (input != null && !input.Desktop && pivot != null)
            {
                if (grabbedHand < 0)
                {
                    // Подсветка, когда рука рядом; захват боковой кнопкой.
                    for (int h = 0; h < 2; h++)
                    {
                        bool rightHand = h == 1;
                        if (!input.HandTracked(rightHand)) continue;
                        if (Vector3.Distance(input.HandWorldPos(rightHand), knob.position) > GrabRadius) continue;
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
                        if (detents > 1) Value = ValueOf(Index);   // в ближайший фиксатор
                    }
                    else
                    {
                        color = Held;
                        // Угол — по положению руки относительно оси рычага.
                        Vector3 local = transform.InverseTransformPoint(input.HandWorldPos(rightHand)) - pivot.localPosition;
                        float side = axis == Axis.ForwardBack ? local.z : local.x;
                        float a = Mathf.Clamp(Mathf.Atan2(side, Mathf.Max(0.05f, local.y)) * Mathf.Rad2Deg, -maxAngle, maxAngle);
                        Value = a / maxAngle;
                        if (detents > 1)
                        {
                            int i = Mathf.RoundToInt((Value + 1f) * 0.5f * (detents - 1));
                            if (i != Index)
                            {
                                Index = i;
                                Sfx.Play2D(Sfx.Click, 0.9f);
                                HapticsAdapter.Pulse(rightHand, 0.6f, 0.05f);
                            }
                        }
                    }
                }
            }

            // Рука ведёт рычаг напрямую, иначе он доходит до заданного положения.
            float target = Value * maxAngle;
            angle = Grabbed ? target : Mathf.MoveTowards(angle, target, 200f * udt);
            if (pivot != null)
                pivot.localRotation = axis == Axis.ForwardBack ? Quaternion.Euler(angle, 0f, 0f) : Quaternion.Euler(0f, 0f, -angle);
            if (knobMat != null) knobMat.color = color;
        }
    }
}
