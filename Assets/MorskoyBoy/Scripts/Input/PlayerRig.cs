using UnityEngine;
using UnityEngine.InputSystem;

namespace MorskoyBoy
{
    /// <summary>
    /// Что делать с тем, что Quest 3 читает наклон кресла как движение головы (раздел 2 GDD, риск 2).
    /// Выбирается на первом тесте с железом.
    /// </summary>
    public enum MotionCompMode
    {
        /// <summary>Ничего не компенсировать — пока платформа не подключена.</summary>
        Off,
        /// <summary>Корабль в кадре наклоняется только за счёт трекинга: риг держится ровно, наклон даёт само кресло.</summary>
        TrackingOnly,
        /// <summary>Движение платформы вычитается из позы камеры (по командным углам адаптера).</summary>
        SubtractPlatform
    }

    /// <summary>
    /// Риг игрока: точка посадки капитана → пространство трекинга → камера-голова.
    /// Риг каждый кадр следует за якорем головы на мостике текущего корабля, поэтому пересадка —
    /// это просто смена якоря (раздел 4 GDD).
    /// </summary>
    public class PlayerRig : MonoBehaviour
    {
        public static PlayerRig I { get; private set; }

        public Transform trackingSpace;
        public Camera cam;
        public MotionCompMode motionComp = MotionCompMode.Off;
        [Tooltip("Центр вращения платформы относительно головы сидящего игрока, м.")]
        public Vector3 platformPivot = new Vector3(0f, -1.1f, 0f);

        Transform anchor;
        Vector3 calibPos = Vector3.zero;
        Quaternion calibRot = Quaternion.identity;
        bool calibrated;
        float trackedTime;
        float deskYaw, deskPitch;

        public static PlayerRig Create()
        {
            var go = new GameObject("PlayerRig");
            var rig = go.AddComponent<PlayerRig>();
            rig.Build();
            return rig;
        }

        void Build()
        {
            trackingSpace = new GameObject("TrackingSpace").transform;
            trackingSpace.SetParent(transform, false);

            var camGo = new GameObject("Head");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(trackingSpace, false);
            cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 9000f;
            camGo.AddComponent<AudioListener>();
        }

        void Awake() { I = this; }
        void OnEnable() { InputSystem.onAfterUpdate += ApplyHeadPose; }
        void OnDisable() { InputSystem.onAfterUpdate -= ApplyHeadPose; }
        void OnDestroy() { if (I == this) I = null; }

        /// <summary>Посадить игрока в точку головы капитана на мостике.</summary>
        public void Follow(Transform headAnchor)
        {
            anchor = headAnchor;
            SnapToAnchor();
        }

        /// <summary>
        /// Калибровка одной кнопкой (раздел 4 GDD): текущее положение и направление головы
        /// становятся положением головы капитана в кресле.
        /// </summary>
        public void Calibrate()
        {
            Vector3 hp; Quaternion hr;
            if (ShipInput.I == null || !ShipInput.I.TryGetHead(out hp, out hr)) return;
            Vector3 f = hr * Vector3.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) return;
            float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            calibRot = Quaternion.Euler(0f, -yaw, 0f);
            calibPos = -(calibRot * hp);
            calibrated = true;
        }

        void Update()
        {
            var input = ShipInput.I;
            if (input == null) return;

            if (input.Desktop)
            {
                // Режим проверки без гарнитуры: голова в точке посадки, осмотр мышью с зажатой ПКМ.
                Vector2 d;
                if (input.MouseLook(out d))
                {
                    deskYaw += d.x * 0.15f;
                    deskPitch = Mathf.Clamp(deskPitch - d.y * 0.15f, -70f, 70f);
                }
                cam.transform.localPosition = Vector3.zero;
                cam.transform.localRotation = Quaternion.Euler(deskPitch, deskYaw, 0f);
                return;
            }

            // Первая автоматическая калибровка — через секунду после появления трекинга.
            if (!calibrated)
            {
                Vector3 hp; Quaternion hr;
                if (input.TryGetHead(out hp, out hr) && hp.sqrMagnitude > 1e-6f)
                {
                    trackedTime += Time.unscaledDeltaTime;
                    if (trackedTime > 1f) Calibrate();
                }
            }
        }

        void LateUpdate()
        {
            SnapToAnchor();
            ApplyTrackingSpace();
        }

        void SnapToAnchor()
        {
            if (anchor == null) return;
            transform.position = anchor.position;
            transform.rotation = motionComp == MotionCompMode.TrackingOnly
                ? Quaternion.Euler(0f, anchor.eulerAngles.y, 0f)
                : anchor.rotation;
        }

        void ApplyTrackingSpace()
        {
            bool desktop = ShipInput.I != null && ShipInput.I.Desktop;
            Vector3 pos = desktop ? Vector3.zero : calibPos;
            Quaternion rot = desktop ? Quaternion.identity : calibRot;

            if (!desktop && motionComp == MotionCompMode.SubtractPlatform && PlatformAdapter.I != null)
            {
                // Командный наклон платформы: тангаж «+» — вперёд, крен «+» — вправо.
                Quaternion platform = Quaternion.Euler(PlatformAdapter.I.OutPitch, 0f, -PlatformAdapter.I.OutRoll);
                Quaternion inv = Quaternion.Inverse(platform);
                rot = inv * calibRot;
                pos = platformPivot + inv * (calibPos - platformPivot);
            }

            trackingSpace.localPosition = pos;
            trackingSpace.localRotation = rot;
        }

        // Вызывается после каждого обновления ввода, в том числе прямо перед рендером, — минимальная задержка головы.
        void ApplyHeadPose()
        {
            if (cam == null || ShipInput.I == null) return;
            Vector3 p; Quaternion r;
            if (ShipInput.I.TryGetHead(out p, out r))
            {
                cam.transform.localPosition = p;
                cam.transform.localRotation = r;
            }
        }
    }
}
