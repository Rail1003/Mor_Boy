using UnityEngine;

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
        bool calibrated, positionCalibrated;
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
        void OnEnable() { Application.onBeforeRender += ApplyHeadPose; }
        void OnDisable() { Application.onBeforeRender -= ApplyHeadPose; }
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
            ShipInput input = ShipInput.I;
            if (input == null) return;
            if (input.Desktop)
            {
                deskYaw = deskPitch = 0f;
                return;
            }
            if (!input.TryGetHead(out Vector3 hp, out Quaternion hr, out bool positionTracked)) return;
            Vector3 f = hr * Vector3.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) return;
            float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            calibRot = Quaternion.Euler(0f, -yaw, 0f);
            if (positionTracked)
            {
                calibPos = -(calibRot * hp);
                positionCalibrated = true;
            }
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
                trackedTime = 0f;
                calibrated = positionCalibrated = false;
                calibPos = Vector3.zero;
                calibRot = Quaternion.identity;
                return;
            }

            // Ждём устойчивой позы перед первой калибровкой. Нулевая позиция допустима.
            if ((!calibrated || !positionCalibrated) && input.TryGetHead(out _, out _, out bool positionTracked))
            {
                if (!calibrated || positionTracked)
                {
                    trackedTime += Time.unscaledDeltaTime;
                    if (trackedTime > 1f)
                    {
                        Calibrate();
                        trackedTime = 0f;
                    }
                }
            }
            else trackedTime = 0f;
        }

        void LateUpdate()
        {
            SnapToAnchor();
            ApplyTrackingSpace();
            ApplyHeadPose();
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

            PlatformAdapter adapter = PlatformAdapter.I;
            if (!desktop && motionComp == MotionCompMode.SubtractPlatform && adapter != null && adapter.IsSending)
            {
                // Компенсируем только командный наклон. Yaw и Heave в X-DOF — скорости/ускорения, не поза.
                PlatformFrame command = adapter.Command;
                Quaternion platform = Quaternion.Euler(command.pitch, 0f, command.roll);
                Quaternion inv = Quaternion.Inverse(platform);
                rot = inv * calibRot;
                pos = platformPivot + inv * (calibPos - platformPivot);
            }

            trackingSpace.localPosition = pos;
            trackingSpace.localRotation = rot;
        }

        // LateUpdate обновляет позу в кадре игры, onBeforeRender снимает актуальную позу для XR.
        void ApplyHeadPose()
        {
            ShipInput input = ShipInput.I;
            if (cam == null || input == null || input.Desktop) return;
            if (input.TryGetHead(out Vector3 p, out Quaternion r, out bool positionTracked))
            {
                if (positionTracked) cam.transform.localPosition = p;
                cam.transform.localRotation = r;
            }
        }
    }
}
