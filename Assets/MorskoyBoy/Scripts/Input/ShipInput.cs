using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MorskoyBoy
{
    /// <summary>
    /// Входной слой (раздел 9 GDD): контроллеры Touch Plus через Input System → нормализованные
    /// ход, руль, направление прицела, огонь. Остальная игра не знает, с какого устройства пришёл ввод.
    ///
    /// Без гарнитуры включается режим проверки на клавиатуре и мыши:
    /// W/S — телеграф, A/D — руль, мышь — прицел, ЛКМ или пробел — залп, ПКМ — осмотреться,
    /// Esc — пауза, стрелки вверх/вниз и Enter — рычаг меню, C — калибровка кресла.
    /// </summary>
    public class ShipInput : MonoBehaviour
    {
        public static ShipInput I { get; private set; }

        class Hand
        {
            public InputAction stick, stickClick, trigger, grip, pos, rot, aimPos, aimRot;
        }

        readonly List<InputAction> all = new List<InputAction>();
        Hand left, right;
        InputAction hmdPos, hmdRot, menu, kbMove, kbFire, kbRecenter, kbUp, kbDown, kbConfirm;

        void Awake()
        {
            I = this;
            left = MakeHand("LeftHand");
            right = MakeHand("RightHand");

            hmdPos = Act("HmdPosition", InputActionType.Value, "Vector3", "<XRHMD>/centerEyePosition");
            hmdRot = Act("HmdRotation", InputActionType.Value, "Quaternion", "<XRHMD>/centerEyeRotation");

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

        static bool Valid(Quaternion q) { return q.x != 0f || q.y != 0f || q.z != 0f || q.w != 0f; }

        // ---------- нормализованные выходы ----------

        /// <summary>Гарнитура не найдена — режим проверки на клавиатуре и мыши.</summary>
        public bool Desktop { get { return hmdPos.controls.Count == 0; } }

        /// <summary>true — прицел и залп на правом контроллере (по умолчанию).</summary>
        public bool AimHandIsRight { get { return !GameSettings.LeftHanded; } }

        /// <summary>Стик хода и руля: x — руль, y — телеграф.</summary>
        public Vector2 Move
        {
            get
            {
                Vector2 v = MoveHand.stick.ReadValue<Vector2>();
                Vector2 k = kbMove.ReadValue<Vector2>();
                return k.sqrMagnitude > v.sqrMagnitude ? k : v;
            }
        }

        public bool FireDown { get { return AimHand.trigger.WasPressedThisFrame() || kbFire.WasPressedThisFrame(); } }
        public bool MenuDown { get { return menu.WasPressedThisFrame(); } }

        public bool RecenterDown
        {
            get { return AimHand.stickClick.WasPressedThisFrame() || kbRecenter.WasPressedThisFrame(); }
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

        /// <summary>Поза головы в пространстве трекинга.</summary>
        public bool TryGetHead(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero; rot = Quaternion.identity;
            if (hmdPos.controls.Count == 0 || hmdRot.controls.Count == 0) return false;
            Quaternion r = hmdRot.ReadValue<Quaternion>();
            if (!Valid(r)) return false;
            pos = hmdPos.ReadValue<Vector3>();
            rot = r;
            return true;
        }

        // ---------- только для режима клавиатуры ----------

        public int MenuStep { get { return kbUp.WasPressedThisFrame() ? -1 : (kbDown.WasPressedThisFrame() ? 1 : 0); } }
        public bool ConfirmDown { get { return kbConfirm.WasPressedThisFrame(); } }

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
