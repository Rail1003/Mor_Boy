using System.Collections.Generic;
using ThrustmasterT16000M;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using XrDevice = UnityEngine.XR.InputDevice;
using XrUsages = UnityEngine.XR.CommonUsages;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using MOZA;
#endif

namespace MorskoyBoy
{
    /// <summary>
    /// Входной слой (раздел 9 GDD): контроллеры Touch Plus через Input System → нормализованные
    /// ход, руль, направление прицела, огонь. Остальная игра не знает, с какого устройства пришёл ввод.
    ///
    /// Без гарнитуры включается режим проверки на клавиатуре и мыши:
    /// W/S — телеграф, A/D — руль, мышь — прицел, ЛКМ или пробел — залп, ПКМ — осмотреться,
    /// Esc — пауза, стрелки вверх/вниз и Enter — меню, C — центровка кресла.
    /// </summary>
    public class ShipInput : MonoBehaviour
    {
        public static ShipInput I { get; private set; }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        [Header("Управление MOZA · Windows / Pit House")]
        [SerializeField] bool mozaSteeringEnabled = true;
        [SerializeField] bool invertMozaSteering = false;
        [SerializeField, Range(0f, 0.2f)] float mozaDeadZone = 0.03f;
        [SerializeField, Range(0f, 0.2f)] float pedalDeadZone = 0.05f;
        [SerializeField, Range(1, 112)] int previousModeButton = (int)MozaButton.LeftPaddle;
        [SerializeField, Range(1, 112)] int nextModeButton = (int)MozaButton.RightPaddle;
        [SerializeField, Range(1, 112)] int centerSeatButton = (int)MozaButton.N;
#endif

        class Hand
        {
            public InputAction stick, stickClick, trigger, grip, pos, rot, aimPos, aimRot;
        }

        readonly List<InputAction> all = new List<InputAction>();
        Hand left, right;
        InputAction menu, kbMove, kbFire, kbRecenter, kbUp, kbDown, kbConfirm;
        InputAction kbHardwareStatus, kbVestTest, kbHitTest;
        BhapticsAdapter vest;
        int desktopCheckedFrame = -1;
        bool desktop;

        void Awake()
        {
            I = this;
            left = MakeHand("LeftHand");
            right = MakeHand("RightHand");

            menu = Act("Menu", InputActionType.Button, "Button",
                "<XRController>{LeftHand}/{MenuButton}",
                "<XRController>{LeftHand}/menu",
                "<XRController>{LeftHand}/menuButton",
                "<XRController>{LeftHand}/start",
                "<Keyboard>/escape");

            kbMove = new InputAction("KeyboardMove", InputActionType.Value, null, null, null, "Vector2");
            kbMove.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            kbMove.Enable();
            all.Add(kbMove);

            kbFire = Act("KeyboardFire", InputActionType.Button, "Button", "<Keyboard>/space", "<Mouse>/leftButton");
            kbRecenter = Act("KeyboardRecenter", InputActionType.Button, "Button", "<Keyboard>/c");
            kbUp = Act("KeyboardUp", InputActionType.Button, "Button", "<Keyboard>/upArrow");
            kbDown = Act("KeyboardDown", InputActionType.Button, "Button", "<Keyboard>/downArrow");
            kbConfirm = Act("KeyboardConfirm", InputActionType.Button, "Button", "<Keyboard>/enter", "<Keyboard>/numpadEnter");
            kbHardwareStatus = Act("HardwareStatus", InputActionType.Button, "Button", "<Keyboard>/f8");
            kbVestTest = Act("VestTest", InputActionType.Button, "Button", "<Keyboard>/f9");
            kbHitTest = Act("VestHitTest", InputActionType.Button, "Button", "<Keyboard>/f10");
            vest = GetComponent<BhapticsAdapter>();
        }

        void Update()
        {
            if (kbHardwareStatus.WasPressedThisFrame()) ReportInput();
            if (vest == null) return;
            if (kbVestTest.WasPressedThisFrame()) vest.TestVestMotors();
            if (kbHitTest.WasPressedThisFrame()) vest.TestHit();
        }

        void OnDestroy()
        {
            for (int i = 0; i < all.Count; i++) { all[i].Disable(); all[i].Dispose(); }
            all.Clear();
            if (I == this) I = null;
        }

        InputAction Act(string actionName, InputActionType type, string controlType, params string[] bindings)
        {
            var a = new InputAction(actionName, type, null, null, null, controlType);
            for (int i = 0; i < bindings.Length; i++) a.AddBinding(bindings[i]);
            a.Enable();
            all.Add(a);
            return a;
        }

        Hand MakeHand(string hand)
        {
            string p = "<XRController>{" + hand + "}/";
            var h = new Hand();
            // Привязки и по общим «usages», и по точным именам контролов раскладки Oculus Touch в OpenXR
            // (thumbstick, triggerPressed, gripPressed, thumbstickClicked) — что найдётся, то и сработает.
            h.stick = Act(hand + "Stick", InputActionType.Value, "Vector2", p + "{Primary2DAxis}", p + "thumbstick");
            h.stickClick = Act(hand + "StickClick", InputActionType.Button, "Button", p + "{Primary2DAxisClick}", p + "thumbstickClicked");
            h.trigger = Act(hand + "Trigger", InputActionType.Button, "Button", p + "{TriggerButton}", p + "triggerPressed", p + "{Trigger}");
            h.grip = Act(hand + "Grip", InputActionType.Button, "Button", p + "{GripButton}", p + "gripPressed", p + "{Grip}");
            h.pos = Act(hand + "Position", InputActionType.Value, "Vector3", p + "devicePosition");
            h.rot = Act(hand + "Rotation", InputActionType.Value, "Quaternion", p + "deviceRotation");
            h.aimPos = Act(hand + "AimPosition", InputActionType.Value, "Vector3", p + "pointerPosition");
            h.aimRot = Act(hand + "AimRotation", InputActionType.Value, "Quaternion", p + "pointerRotation");
            return h;
        }

        Hand H(bool rightHand) { return rightHand ? right : left; }
        Hand MoveHand { get { return GameSettings.LeftHanded ? right : left; } }
        Hand AimHand { get { return GameSettings.LeftHanded ? left : right; } }

        static bool Valid(Quaternion q)
        {
            float normSquared = Quaternion.Dot(q, q);
            return float.IsFinite(normSquared) && normSquared > 1e-6f;
        }

        // ---------- нормализованные выходы ----------

        /// <summary>Мышь используется, когда XR-сессия не активна и гарнитура не отдаёт позу.</summary>
        public bool Desktop
        {
            get
            {
                if (desktopCheckedFrame != Time.frameCount)
                {
                    desktop = !XRSettings.isDeviceActive && !TryGetHead(out _, out _, out _);
                    desktopCheckedFrame = Time.frameCount;
                }
                return desktop;
            }
        }

        /// <summary>true — прицел и залп на правом контроллере (по умолчанию).</summary>
        public bool AimHandIsRight { get { return !GameSettings.LeftHanded; } }

        /// <summary>Стик хода и руля: x — руль, y — телеграф.</summary>
        public Vector2 Move
        {
            get
            {
                Vector2 v = MoveHand.stick.ReadValue<Vector2>();
                Vector2 k = kbMove.ReadValue<Vector2>();
                return new Vector2(k.x != 0f ? k.x : v.x, k.y != 0f ? k.y : v.y);
            }
        }

        /// <summary>Абсолютное положение физического руля, включая нейтраль.</summary>
        public bool TryGetMozaRudder(out float rudder)
        {
            rudder = 0f;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!MozaConnected) return false;
            float steering = MozaWheelInput.Steering;
            if (!float.IsFinite(steering)) return false;
            float deadZone = Mathf.Clamp(mozaDeadZone, 0f, 0.2f);
            rudder = Mathf.Sign(steering) * Mathf.InverseLerp(deadZone, 1f, Mathf.Abs(steering));
            if (invertMozaSteering) rudder = -rudder;
            return true;
#else
            return false;
#endif
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        bool MozaDown(int button) => MozaConnected && MozaWheelInput.GetButtonDown(button);
#endif

        public bool MozaConnected
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                return mozaSteeringEnabled && MozaWheelInput.IsConnected;
#else
                return false;
#endif
            }
        }

        public float? PedalDrive
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                if (MozaConnected)
                {
                    float gas = Mathf.InverseLerp(pedalDeadZone, 1f, MozaWheelInput.Throttle);
                    float brake = Mathf.InverseLerp(pedalDeadZone, 1f, MozaWheelInput.Brake);
                    return gas - brake;
                }
#endif
                return null;
            }
        }

        public bool JoystickConnected => T16000MInput.IsConnected;

        public Vector2 JoystickAim => Vector2.ClampMagnitude(new Vector2(T16000MInput.StickX, T16000MInput.StickY), 1f);

        public int ModeStep
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                return (MozaDown(nextModeButton) ? 1 : 0) - (MozaDown(previousModeButton) ? 1 : 0);
#else
                return 0;
#endif
            }
        }

        public bool FireDown => (JoystickConnected && T16000MInput.GetButtonDown(T16000MButton.Trigger)) ||
                                AimHand.trigger.WasPressedThisFrame() || kbFire.WasPressedThisFrame();

        public bool MenuDown
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                if (MozaDown((int)MozaButton.Menu)) return true;
#endif
                return menu.WasPressedThisFrame();
            }
        }

        public bool RecenterDown
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                if (MozaDown(centerSeatButton)) return true;
#endif
                return AimHand.stickClick.WasPressedThisFrame() || kbRecenter.WasPressedThisFrame();
            }
        }

        public bool HandTracked(bool rightHand) { return H(rightHand).pos.controls.Count > 0; }
        public bool Grip(bool rightHand) { return H(rightHand).grip.IsPressed(); }
        public bool TriggerDown(bool rightHand) { return H(rightHand).trigger.WasPressedThisFrame(); }

        public Vector3 HandWorldPos(bool rightHand)
        {
            Vector3 local = H(rightHand).pos.ReadValue<Vector3>();
            var rig = PlayerRig.I;
            return rig != null ? rig.trackingSpace.TransformPoint(local) : local;
        }

        /// <summary>Луч прицеливания в мировых координатах: контроллер-указка или курсор мыши.</summary>
        public bool TryGetAimRay(out Ray ray)
        {
            ray = new Ray(Vector3.zero, Vector3.forward);
            var rig = PlayerRig.I;
            if (rig == null) return false;

            if (Desktop)
            {
                var mouse = Mouse.current;
                if (mouse == null || rig.cam == null) return false;
                Vector2 p = mouse.position.ReadValue();
                ray = rig.cam.ScreenPointToRay(new Vector3(p.x, p.y, 0f));
                return true;
            }

            Hand h = AimHand;
            if (h.pos.controls.Count == 0) return false;
            bool pointer = h.aimRot.controls.Count > 0 && h.aimPos.controls.Count > 0;
            Vector3 lp = pointer ? h.aimPos.ReadValue<Vector3>() : h.pos.ReadValue<Vector3>();
            Quaternion lr = pointer ? h.aimRot.ReadValue<Quaternion>() : h.rot.ReadValue<Quaternion>();
            if (!Valid(lr)) return false;
            Transform ts = rig.trackingSpace;
            ray = new Ray(ts.TransformPoint(lp), ts.rotation * lr * Vector3.forward);
            return true;
        }

        /// <summary>Ориентация головы. Позиция может временно отсутствовать при работающем вращении.</summary>
        public bool TryGetHead(out Vector3 pos, out Quaternion rot, out bool positionTracked)
        {
            XrDevice native = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (TryReadXrHead(native, out pos, out rot, out positionTracked)) return true;
            XrDevice centerEye = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (!centerEye.Equals(native) && TryReadXrHead(centerEye, out pos, out rot, out positionTracked)) return true;

            var hmd = InputSystem.GetDevice<XRHMD>();
            if (hmd == null || !hmd.enabled) return false;
            var state = (InputTrackingState)hmd.trackingState.ReadValue();
            if (!Tracked(state, hmd.isTracked.isPressed, InputTrackingState.Rotation)) return false;

            // Некоторые раскладки дают только deviceRotation, даже если centerEyeRotation зарегистрирован.
            rot = hmd.deviceRotation.ReadValue();
            bool devicePose = Valid(rot);
            if (!devicePose) rot = hmd.centerEyeRotation.ReadValue();
            if (!Valid(rot)) return false;
            rot = rot.normalized;
            if (Tracked(state, hmd.isTracked.isPressed, InputTrackingState.Position))
            {
                pos = devicePose ? hmd.devicePosition.ReadValue() : hmd.centerEyePosition.ReadValue();
                positionTracked = float.IsFinite(pos.sqrMagnitude);
            }
            return true;
        }

        static bool TryReadXrHead(XrDevice device, out Vector3 pos, out Quaternion rot, out bool positionTracked)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            positionTracked = false;
            if (!device.isValid) return false;
            bool tracked = device.TryGetFeatureValue(XrUsages.isTracked, out bool isTracked) && isTracked;
            device.TryGetFeatureValue(XrUsages.trackingState, out InputTrackingState state);
            if (!Tracked(state, tracked, InputTrackingState.Rotation)) return false;

            bool center = device.TryGetFeatureValue(XrUsages.centerEyeRotation, out rot) && Valid(rot);
            if (!center && (!device.TryGetFeatureValue(XrUsages.deviceRotation, out rot) || !Valid(rot))) return false;
            rot = rot.normalized;
            if (Tracked(state, tracked, InputTrackingState.Position))
            {
                var primary = center ? XrUsages.centerEyePosition : XrUsages.devicePosition;
                var fallback = center ? XrUsages.devicePosition : XrUsages.centerEyePosition;
                positionTracked = (device.TryGetFeatureValue(primary, out pos) || device.TryGetFeatureValue(fallback, out pos))
                                  && float.IsFinite(pos.sqrMagnitude);
            }
            return true;
        }

        static bool Tracked(InputTrackingState state, bool isTracked, InputTrackingState channel)
        {
            return state == InputTrackingState.None ? isTracked : (state & channel) != 0;
        }

        [ContextMenu("Ввод/Проверить камеру и руль")]
        void ReportInput()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("Ввод: запустите Play Mode, чтобы проверить гарнитуру и MOZA.", this);
                return;
            }

            string head = TryGetHead(out _, out Quaternion rotation, out bool hasPosition)
                ? $"XR · yaw {rotation.eulerAngles.y:F1}° · позиция {(hasPosition ? "есть" : "отсутствует")}"
                : Desktop ? "мышь · осмотр с ПКМ" : "XR запущен, поворот головы отсутствует";
            string wheel = "руль MOZA доступен в Windows";
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!mozaSteeringEnabled) wheel = "MOZA выключен в ShipInput";
            else if (TryGetMozaRudder(out float rudder))
                wheel = $"MOZA · угол {MozaWheelInput.SteeringAngleDegrees:F1}° · руль {rudder:+0.00;-0.00;0.00} · " +
                    $"газ {MozaWheelInput.Throttle:P0} · тормоз {MozaWheelInput.Brake:P0}";
            else wheel = $"MOZA · данных нет ({MozaWheelInput.LastError}). Проверьте руль в Pit House.";
#endif
            const string tag = "[MorskoyBoy Hardware]";
            Debug.Log($"{tag} Камера: {head} · {wheel}", this);
            Debug.Log(JoystickConnected
                ? $"{tag} T.16000M: {T16000MInput.DeviceName} · X {JoystickAim.x:F2} · Y {JoystickAim.y:F2} · курок {T16000MInput.GetButton(T16000MButton.Trigger)}"
                : $"{tag} T.16000M: данных нет. {T16000MManager.DescribeDevices()}", this);
            PlatformAdapter platform = PlatformAdapter.I;
            if (platform != null)
            {
                PlatformFrame frame = platform.Command;
                Debug.Log($"{tag} X-DOF: {platform.OutputError ?? platform.OutputStatus} · сила {GameSettings.PlatformStrength:P0} · " +
                    $"Pitch {frame.pitch:F2}°, Roll {frame.roll:F2}°, Yaw {frame.yaw:F2}°/с · " +
                    $"Surge {frame.surge:F2}, Sway {frame.sway:F2}, Heave {frame.heave:F2} м/с²", this);
            }
            if (vest != null)
            {
                vest.TryGetVestStatus(out string status);
                Debug.Log($"{tag} bHaptics: {status}", this);
            }
        }

        public int MenuStep
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                if (MozaDown((int)MozaButton.DpadUp)) return -1;
                if (MozaDown((int)MozaButton.DpadDown)) return 1;
#endif
                return kbUp.WasPressedThisFrame() ? -1 : kbDown.WasPressedThisFrame() ? 1 : 0;
            }
        }

        public bool ConfirmDown
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                if (MozaDown((int)MozaButton.Start)) return true;
#endif
                return kbConfirm.WasPressedThisFrame() || AimHand.trigger.WasPressedThisFrame();
            }
        }

        public bool MouseLook(out Vector2 delta)
        {
            delta = Vector2.zero;
            var mouse = Mouse.current;
            if (mouse == null || !mouse.rightButton.isPressed) return false;
            delta = mouse.delta.ReadValue();
            return true;
        }
    }
}
