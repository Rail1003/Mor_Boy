using System;
using System.Collections.Generic;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using _4DOF;
#endif
using UnityEngine;

namespace MorskoyBoy
{
    public struct Telemetry
    {
        public float surge;      // Продольное ускорение, нормализованное для вибрации контроллеров.
        public float speed01;
        public float wavePitch, waveRoll, heel, list; // градусы, крен вправо положительный
        public float sinkPitch, sinkRoll;             // нормализованы
        public float yawRate;                         // град/с
        public float surgeAccel, swayAccel, heaveAccel; // м/с²
    }

    public static class TelemetryBus
    {
        public static Telemetry Current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { Current = default; }

        public static void FromShip(Ship ship)
        {
            Telemetry t = default;
            if (ship != null && ship.motor != null)
            {
                ShipMotor m = ship.motor;
                t.surge = Mathf.Clamp(m.surgeAccel / Mathf.Max(0.01f, m.ReferenceAccel), -1f, 1f);
                t.speed01 = Mathf.Clamp01(Mathf.Abs(m.speed) / Mathf.Max(0.01f, m.maxSpeed));
                t.wavePitch = m.wavePitchDeg;
                t.waveRoll = m.waveRollDeg;
                t.heel = m.heelDeg;
                t.list = m.listDeg;
                t.sinkPitch = m.SinkPitch01;
                t.sinkRoll = m.SinkRoll01;
                t.yawRate = m.yawRate;
                t.surgeAccel = m.surgeAccel;

                // Боковое ускорение от изменения направления скорости, в том числе на заднем ходу.
                t.swayAccel = m.speed * m.yawRate * Mathf.Deg2Rad;
                Vector3 forward = Quaternion.Euler(0f, m.heading, 0f) * Vector3.forward;
                Vector3 right = new Vector3(forward.z, 0f, -forward.x);
                Vector3 acceleration = forward * t.surgeAccel + right * t.swayAccel;
                t.heaveAccel = 0.5f * Sea.VerticalAcceleration(m.transform.position, forward * m.speed, acceleration, Time.time);
            }
            Current = t;
        }
    }

    /// <summary>Каналы X-DOF в единицах плагина. Крен здесь уже в знаке Unity по Z.</summary>
    public struct PlatformFrame
    {
        public float pitch, roll, yaw, surge, sway, heave;
    }

    /// <summary>Микширует телеметрию игрока и импульсы в шесть ограниченных каналов X-DOF.</summary>
    [DisallowMultipleComponent]
    public sealed class PlatformAdapter : MonoBehaviour
    {
        public const string EnableCommandLineFlag = "-x-dof";
        public static PlatformAdapter I { get; private set; }
        static bool? sessionOutputEnabled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSessionOutput() { sessionOutputEnabled = null; }

        [Header("X-DOF (Windows)")]
        [Tooltip("Включите перед запуском с эмулятором или на настроенной оператором платформе.")]
        public bool xDofEnabled;
        [Tooltip("Инверсия знака после перевода в формат X-DOF. Для изменения во время проверки выключите вывод.")]
        public bool invertPitch, invertRoll, invertYaw, invertSurge, invertSway, invertHeave;

        [Header("Лимиты команд, не физические пределы платформы")]
        [Min(0f)] public float pitchLimit = 6f;
        [Min(0f)] public float rollLimit = 6f;
        [Min(0f)] public float yawLimit = 4f;
        [Min(0f)] public float surgeLimit = 1.5f;
        [Min(0f)] public float swayLimit = 1.5f;
        [Min(0f)] public float heaveLimit = 0.75f;
        [Min(0f)] public float tiltSlew = 15f;        // град/с
        [Min(0f)] public float yawSlew = 12f;        // град/с²
        [Min(0f)] public float accelerationSlew = 3f; // м/с³

        [Header("Масштаб качки и импульсов")]
        [Min(0f)] public float waveGain = 1f;
        [Tooltip("Наклон от продольного ускорения, градусы на м/с². Ограничен общим лимитом тангажа.")]
        [Min(0f)] public float accelerationPitchGain = 1.2f;
        [Min(0f)] public float sinkGain = 5f;
        [Min(0f)] public float impactHeaveGain = 0.65f;

        public PlatformFrame Command { get; private set; }
        public bool SeatCenterHeld { get; private set; }
        public bool IsTiltTesting => tiltTestTime >= 0f;
        public bool NeutralCommand => Command.pitch == 0f && Command.roll == 0f && Command.yaw == 0f &&
                                      Command.surge == 0f && Command.sway == 0f && Command.heave == 0f;
        public string OutputError { get; private set; }
        public bool CanSend => Application.platform == RuntimePlatform.WindowsEditor ||
                               Application.platform == RuntimePlatform.WindowsPlayer;

        public string OutputStatus
        {
            get
            {
                if (!CanSend) return "только Windows";
                if (OutputError != null) return "ошибка вывода";
                if (!xDofEnabled) return "вывод выключен";
                if (!IsSending) return "запуск записи";
                if (IsTiltTesting) return "тест наклона";
                if (SeatCenterHeld) return NeutralCommand ? "центровка включена" : "идёт центровка";
                if (NeutralRequested || Time.timeScale <= 0f) return "запись нейтрали";
                if (GameSettings.PlatformStrength <= 0f) return "сила 0%";
                return "запись телеметрии";
            }
        }

        public bool IsSending
        {
            get
            {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                return sender != null && sender.IsSending;
#else
                return false;
#endif
            }
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        MotionTelemetrySender sender;
#endif

        struct Kick
        {
            public float pitch, roll, heave, age, decay, frequency;
        }

        readonly List<Kick> kicks = new List<Kick>();
        float beamShake, neutral;
        float tiltTestTime = -1f;
        bool holdNeutral, suspended;
        bool NeutralRequested => holdNeutral || SeatCenterHeld;

        void Awake()
        {
            I = this;
            if (!Application.isEditor && CanSend &&
                Array.IndexOf(Environment.GetCommandLineArgs(), EnableCommandLineFlag) >= 0)
                xDofEnabled = true;
            if (sessionOutputEnabled.HasValue) xDofEnabled = sessionOutputEnabled.Value && CanSend;
        }
        void OnEnable() { GameEvents.Motion += OnMotion; }

        void OnDisable()
        {
            GameEvents.Motion -= OnMotion;
            CancelTiltTest();
            ClearTransientMotion();
            Command = default;
            CloseOutput();
        }

        void OnDestroy() { if (I == this) I = null; }
        void OnApplicationQuit() { CloseOutput(); }

        void OnApplicationPause(bool paused)
        {
            suspended = paused;
            if (!paused) return;

            CancelTiltTest();
            ClearTransientMotion();
            Command = default;
            neutral = 1f;
            CloseOutput();
        }

        /// <summary>Плавная нейтраль всех каналов при паузе, пересадке и выходе в меню.</summary>
        public void HoldNeutral(bool hold)
        {
            holdNeutral = hold;
            if (hold) ClearTransientMotion();
        }

        /// <summary>Оператор удерживает нейтраль независимо от паузы и переходов игры.</summary>
        public void SetSeatCenter(bool hold)
        {
            SeatCenterHeld = hold;
            if (!hold) return;
            CancelTiltTest();
            ClearTransientMotion();
        }

        public void SetOutputEnabled(bool enabled)
        {
            if (!CanSend) return;
            sessionOutputEnabled = enabled;
            xDofEnabled = enabled;
            OutputError = null;
            if (!enabled) CancelTiltTest();
        }

        public bool TryStartTiltTest()
        {
            if (!xDofEnabled || !IsSending || !holdNeutral || SeatCenterHeld || !NeutralCommand)
                return false;
            tiltTestTime = 0f;
            return true;
        }

        public void CancelTiltTest() { tiltTestTime = -1f; }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelTiltTest();
        }

        void ClearTransientMotion()
        {
            kicks.Clear();
            beamShake = 0f;
        }

        void AddKick(Vector3 direction, float tilt, float heave, float decay, float frequency)
        {
            kicks.Add(new Kick
            {
                pitch = -direction.z * tilt,
                roll = -direction.x * tilt,
                heave = heave,
                decay = decay,
                frequency = frequency
            });
        }

        void OnMotion(MotionEvent e)
        {
            if (suspended || NeutralRequested || Time.timeScale <= 0f) return;
            Vector3 direction = e.localDir;
            float strength = Mathf.Clamp01(e.strength);
            switch (e.type)
            {
                case MotionEventType.Salvo:
                    AddKick(direction, 3.5f * strength, 0.25f * strength, 0.25f, 0.8f);
                    break;
                case MotionEventType.NearMiss:
                    AddKick(direction, 1.2f * strength, 0.2f * strength, 0.3f, 1f);
                    break;
                case MotionEventType.Hit:
                    if (direction.sqrMagnitude < 0.01f) direction = Vector3.forward;
                    AddKick(direction, Mathf.Lerp(3f, 6.5f, strength), Mathf.Lerp(0.35f, 1f, strength), 0.6f, 2f);
                    break;
                case MotionEventType.Explosion:
                    AddKick(direction, 3f * strength, 0.8f * strength, 0.4f, 1.5f);
                    break;
                case MotionEventType.Shockwave:
                    direction.z = direction.z >= 0f ? 1f : -1f;
                    AddKick(direction, Mathf.Lerp(4f, 6f, strength), Mathf.Lerp(0.5f, 1f, strength), 0.5f, 1f);
                    break;
                case MotionEventType.BeamContact:
                    beamShake = 0.25f;
                    break;
            }
        }

        void LateUpdate()
        {
            if (suspended) return;
            UpdateCommand(Time.deltaTime, Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            UpdateOutput();
        }

        void UpdateCommand(float dt, float unscaledDt)
        {
            if (IsTiltTesting)
            {
                tiltTestTime += unscaledDt;
                Vector2 angles = TestAngles(tiltTestTime);
                SetCommand(angles.x, angles.y, 0f, 0f, 0f, 0f, unscaledDt);
                if (tiltTestTime >= 4f && NeutralCommand) CancelTiltTest();
                return;
            }
            Telemetry t = TelemetryBus.Current;

            // Часть разгона ощущается как ограниченный тангаж и на стендах, у которых нет хода по Surge.
            float pitch = t.wavePitch * waveGain + t.sinkPitch * sinkGain - t.surgeAccel * accelerationPitchGain;
            float rollRight = t.waveRoll * waveGain + t.heel + t.list + t.sinkRoll * sinkGain;
            float heave = t.heaveAccel * waveGain;

            for (int i = kicks.Count - 1; i >= 0; i--)
            {
                Kick kick = kicks[i];
                float envelope = Mathf.Exp(-kick.age / kick.decay) * Mathf.Cos(2f * Mathf.PI * kick.frequency * kick.age);
                pitch += kick.pitch * envelope;
                rollRight += kick.roll * envelope;
                heave += kick.heave * envelope * impactHeaveGain;
                kick.age += dt;
                if (kick.age > kick.decay * 5f) kicks.RemoveAt(i);
                else kicks[i] = kick;
            }
            if (beamShake > 0f)
            {
                beamShake = Mathf.Max(0f, beamShake - dt);
                float vibration = Mathf.Sin(Time.time * 2f * Mathf.PI * 2f);
                pitch += 0.45f * vibration;
                heave += 0.18f * vibration * impactHeaveGain;
            }

            neutral = Mathf.MoveTowards(neutral, NeutralRequested || dt <= 0f ? 1f : 0f, unscaledDt / 0.7f);
            float scale = NeutralRequested || dt <= 0f
                ? 0f : Mathf.Clamp(GameSettings.PlatformStrength, 0f, 1.25f) * (1f - neutral);
            // Пример плагина использует Euler.z (положительный Z наклоняет влево).
            SetCommand(pitch * scale, -rollRight * scale, t.yawRate * scale, t.surgeAccel * scale,
                t.swayAccel * scale, heave * scale, unscaledDt);
        }

        static Vector2 TestAngles(float elapsed)
        {
            const float length = 1.6f;
            const float amplitude = 2f;
            float pitch = elapsed < length ? amplitude * Mathf.Sin(Mathf.PI * elapsed / length) : 0f;
            float rollTime = elapsed - 2f;
            float roll = rollTime > 0f && rollTime < length ? amplitude * Mathf.Sin(Mathf.PI * rollTime / length) : 0f;
            return new Vector2(pitch, roll);
        }

        void SetCommand(float pitch, float roll, float yaw, float surge, float sway, float heave, float dt)
        {
            PlatformFrame previous = Command;
            Command = new PlatformFrame
            {
                pitch = Channel(previous.pitch, pitch, invertPitch, pitchLimit, tiltSlew, dt),
                roll = Channel(previous.roll, roll, invertRoll, rollLimit, tiltSlew, dt),
                yaw = Channel(previous.yaw, yaw, invertYaw, yawLimit, yawSlew, dt),
                surge = Channel(previous.surge, surge, invertSurge, surgeLimit, accelerationSlew, dt),
                sway = Channel(previous.sway, sway, invertSway, swayLimit, accelerationSlew, dt),
                heave = Channel(previous.heave, heave, invertHeave, heaveLimit, accelerationSlew, dt)
            };
        }

        static float Channel(float previous, float desired, bool invert, float limit, float slew, float dt)
        {
            if (!float.IsFinite(desired) || !float.IsFinite(limit) || !float.IsFinite(slew) || slew <= 0f) return 0f;
            limit = Mathf.Max(0f, limit);
            float target = Mathf.Clamp(invert ? -desired : desired, -limit, limit);
            return Mathf.MoveTowards(Mathf.Clamp(previous, -limit, limit), target, Mathf.Max(0f, slew) * dt);
        }

        void UpdateOutput()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!xDofEnabled || !CanSend)
            {
                CloseOutput();
                OutputError = null;
                return;
            }

            if (OutputError != null) return;
            try
            {
                if (sender == null)
                {
                    Command = default;
                    neutral = 1f;
                    sender = new MotionTelemetrySender();
                    sender.Start();
                }
                if (sender.Failure != null)
                    throw sender.Failure;

                PlatformFrame frame = Command;
                sender.Data.Set(frame.pitch, frame.roll, frame.yaw, frame.surge, frame.sway, frame.heave);
            }
            catch (Exception error)
            {
                CancelTiltTest();
                OutputError = error.Message;
                Debug.LogWarning("X-DOF: " + error.Message, this);
                CloseOutput();
            }
#endif
        }

        void CloseOutput()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (sender == null) return;
            sender.Dispose();
            sender = null;
#endif
        }
    }
}
