using System.Collections.Generic;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Телеметрия (раздел 9 GDD): нормализованные сигналы −1..1 от корабля игрока.
    /// Игра не знает, что с ними делает железо.
    /// </summary>
    public struct Telemetry
    {
        public float surge;      // продольное ускорение, «+» — разгон вперёд
        public float turn;       // крен в повороте, «+» — правый борт вниз
        public float wavePitch;  // качка, «+» — нос вниз
        public float waveRoll;   // качка, «+» — правый борт вниз
        public float list;       // постоянный крен от повреждений
        public float sinkPitch;  // гибель корабля
        public float sinkRoll;
        public float speed01;    // 0..1
    }

    public static class TelemetryBus
    {
        public static Telemetry Current;

        public static void FromShip(Ship ship)
        {
            Telemetry t = new Telemetry();
            if (ship != null)
            {
                ShipMotor m = ship.motor;
                t.surge = Mathf.Clamp(m.surgeAccel / m.ReferenceAccel, -1f, 1f);
                t.turn = Mathf.Clamp(m.heelDeg / m.maxHeel, -1f, 1f);
                t.wavePitch = Mathf.Clamp(m.wavePitchDeg / 4f, -1f, 1f);
                t.waveRoll = Mathf.Clamp(m.waveRollDeg / 6f, -1f, 1f);
                t.list = Mathf.Clamp(m.listDeg / m.maxList, -1f, 1f);
                t.sinkPitch = m.SinkPitch01;
                t.sinkRoll = m.SinkRoll01;
                t.speed01 = Mathf.Clamp01(Mathf.Abs(m.speed) / m.maxSpeed);
            }
            Current = t;
        }
    }

    /// <summary>Куда уходят целевые углы. Замена протокола Futurift V2 затрагивает только реализацию этого интерфейса.</summary>
    public interface IPlatformOutput
    {
        /// <param name="pitchDeg">Тангаж: «+» — кресло наклоняется вперёд.</param>
        /// <param name="rollDeg">Крен: «+» — кресло наклоняется вправо.</param>
        /// <param name="dt">Время с прошлого вызова, с.</param>
        void Send(float pitchDeg, float rollDeg, float dt);
        void Close();
    }

    /// <summary>
    /// ЗАГЛУШКА реального вывода. Протокол Futurift V2 не выяснен (раздел 11 GDD, первый вопрос),
    /// поэтому здесь условный формат: UDP-строка «P{тангаж};R{крен}\n» 50 раз в секунду.
    /// Когда протокол станет известен — переписать Send(), остальная игра не меняется.
    /// </summary>
    public class UdpPlatformOutput : IPlatformOutput
    {
        readonly UdpClient client;
        readonly string host;
        readonly int port;
        float acc;

        public UdpPlatformOutput(string targetHost, int targetPort)
        {
            host = targetHost;
            port = targetPort;
            client = new UdpClient();
        }

        public void Send(float pitchDeg, float rollDeg, float dt)
        {
            acc += dt;
            if (acc < 0.02f) return;
            acc = 0f;
            string line = string.Format(CultureInfo.InvariantCulture, "P{0:F2};R{1:F2}\n", pitchDeg, rollDeg);
            byte[] data = Encoding.ASCII.GetBytes(line);
            try { client.Send(data, data.Length, host, port); }
            catch (System.Exception) { /* платформа не на связи — игра продолжается */ }
        }

        public void Close()
        {
            try { client.Close(); } catch (System.Exception) { }
        }
    }

    /// <summary>
    /// Адаптер платформы (разделы 2, 3 и 9 GDD): смешивает сигналы телеметрии, пропускает длительные
    /// нагрузки через washout-фильтр, добавляет толчки от именованных событий, ограничивает углы
    /// и скорость и отдаёт целевые pitch/roll.
    ///
    /// Пока железо не подключено, результат виден на дебаг-оверлее у пульта (BridgeMonitors).
    /// Знаки: тангаж «+» — вперёд (нос вниз), крен «+» — вправо.
    /// </summary>
    public class PlatformAdapter : MonoBehaviour
    {
        public static PlatformAdapter I { get; private set; }

        [Header("Пределы, град")]
        [Tooltip("Рабочий диапазон игры (раздел 2 GDD: около ±12° из доступных ±20°).")]
        public float workRange = 12f;
        [Tooltip("Жёсткий предел: запас под удары и крен тонущего корабля. У Futurift V2 физический предел ±20°.")]
        public float hardLimit = 18f;
        [Tooltip("Максимальная скорость движения оси, град/с.")]
        public float maxRate = 70f;

        [Header("Непрерывные сигналы, град на единицу телеметрии")]
        public float waveGain = 2.5f;
        public float surgeGain = 5f;
        public float turnGain = 6f;
        public float listGain = 3f;
        public float sinkGain = 17f;

        [Header("Washout")]
        [Tooltip("Постоянная времени возврата тангажа к нейтрали при разгоне/торможении, с.")]
        public float surgeTau = 2.5f;
        [Tooltip("Постоянная времени спада крена на длинной дуге, с.")]
        public float turnTau = 4f;
        [Tooltip("Какая доля крена в повороте удерживается постоянно.")]
        [Range(0f, 1f)] public float turnSustain = 0.35f;

        [Header("Реальный вывод (заглушка протокола)")]
        public bool udpEnabled;
        public string udpHost = "127.0.0.1";
        public int udpPort = 4123;

        public float OutPitch { get; private set; }
        public float OutRoll { get; private set; }

        // Толчок: амплитуда · e^(−t/decay) · cos(2π·freq·t). Низкая freq — один удар без отскока, высокая — тряска.
        struct Kick { public float pitch, roll, age, decay, freq; }
        readonly List<Kick> kicks = new List<Kick>();

        float surgeHp, surgePrev, turnHp, turnPrev;
        float beamShake;
        float neutral, neutralTarget;
        IPlatformOutput output;

        void Awake() { I = this; }

        void OnEnable() { GameEvents.Motion += OnMotion; }

        void OnDisable()
        {
            GameEvents.Motion -= OnMotion;
            if (output != null) { output.Send(0f, 0f, 1f); output.Close(); output = null; }
        }

        void OnDestroy() { if (I == this) I = null; }

        /// <summary>Плавно увести платформу в нейтраль (пересадка, пауза) и вернуть обратно.</summary>
        public void HoldNeutral(bool hold) { neutralTarget = hold ? 1f : 0f; }

        void AddKick(float pitch, float roll, float decay, float freq)
        {
            Kick k;
            k.pitch = pitch; k.roll = roll; k.age = 0f; k.decay = decay; k.freq = freq;
            kicks.Add(k);
        }

        /// <summary>Таблица событий и отклика (раздел 3 GDD): толчок всегда направлен ОТ источника.</summary>
        void OnMotion(MotionEvent e)
        {
            Vector3 d = e.localDir;
            float s = e.strength;
            switch (e.type)
            {
                case MotionEventType.Salvo:
                    // Резкий короткий толчок от стороны выстрела: крен при бортовом залпе, тангаж назад при стрельбе по носу.
                    AddKick(-d.z * 3.5f * s, -d.x * 3.5f * s, 0.25f, 0.8f);
                    break;
                case MotionEventType.NearMiss:
                    // Слабый толчок со стороны всплеска.
                    AddKick(-d.z * 1.2f * s, -d.x * 1.2f * s, 0.3f, 1f);
                    break;
                case MotionEventType.Hit:
                {
                    // Резкий удар от стороны попадания, затем затухающая тряска.
                    float a = Mathf.Lerp(3f, 6.5f, s);
                    if (d.sqrMagnitude < 0.01f) d = Vector3.forward;
                    AddKick(-d.z * a, -d.x * a, 0.6f, 4f);
                    break;
                }
                case MotionEventType.Explosion:
                    // Короткий толчок от ударной волны.
                    AddKick(-d.z * 3f * s, -d.x * 3f * s, 0.4f, 1.5f);
                    break;
                case MotionEventType.Shockwave:
                    // Один сильный удар по тангажу.
                    AddKick(-(d.z >= 0f ? 1f : -1f) * Mathf.Lerp(5f, 8f, s), -d.x * 2f, 0.5f, 1f);
                    break;
                case MotionEventType.BeamContact:
                    // Длинная тряска, пока луч на корабле.
                    beamShake = 0.25f;
                    break;
                // HeavyDamage и ShipLost приходят через телеметрию (list, sinkPitch, sinkRoll),
                // Transfer — через HoldNeutral из GameManager.
            }
        }

        void Update()
        {
            if (udpEnabled && output == null) output = new UdpPlatformOutput(udpHost, udpPort);
            if (!udpEnabled && output != null) { output.Close(); output = null; }

            float dt = Time.deltaTime;
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Telemetry t = TelemetryBus.Current;

            if (dt > 0f)
            {
                // Washout: фильтр высоких частот — резкое изменение проходит, длительная нагрузка возвращается к нейтрали.
                float aS = surgeTau / (surgeTau + dt);
                surgeHp = aS * (surgeHp + t.surge - surgePrev);
                surgePrev = t.surge;
                float aT = turnTau / (turnTau + dt);
                turnHp = aT * (turnHp + t.turn - turnPrev);
                turnPrev = t.turn;

                for (int i = kicks.Count - 1; i >= 0; i--)
                {
                    Kick k = kicks[i];
                    k.age += dt;
                    if (k.age > k.decay * 5f) kicks.RemoveAt(i);
                    else kicks[i] = k;
                }
                beamShake = Mathf.Max(0f, beamShake - dt);
            }

            // Непрерывные сигналы — в рабочем диапазоне.
            float pitch = -surgeHp * surgeGain + t.wavePitch * waveGain;
            float roll = (turnSustain * t.turn + (1f - turnSustain) * turnHp) * turnGain + t.waveRoll * waveGain + t.list * listGain;
            pitch = Mathf.Clamp(pitch, -workRange, workRange);
            roll = Mathf.Clamp(roll, -workRange, workRange);

            // Толчки событий и гибель корабля — поверх, в пределах жёсткого лимита.
            for (int i = 0; i < kicks.Count; i++)
            {
                Kick k = kicks[i];
                float e = Mathf.Exp(-k.age / k.decay) * Mathf.Cos(2f * Mathf.PI * k.freq * k.age);
                pitch += k.pitch * e;
                roll += k.roll * e;
            }
            if (beamShake > 0f)
            {
                float time = Time.time;
                roll += Mathf.Sin(time * 2f * Mathf.PI * 7f) * 1.5f;
                pitch += Mathf.Sin(time * 2f * Mathf.PI * 9f + 1f) * 1.2f;
            }
            pitch += t.sinkPitch * sinkGain;
            roll += t.sinkRoll * sinkGain;

            // Сила из настроек и увод в нейтраль.
            neutral = Mathf.MoveTowards(neutral, neutralTarget, udt / 1.2f);
            float scale = GameSettings.PlatformStrength * (1f - neutral);
            float targetPitch = Mathf.Clamp(pitch * scale, -hardLimit, hardLimit);
            float targetRoll = Mathf.Clamp(roll * scale, -hardLimit, hardLimit);

            OutPitch = Mathf.MoveTowards(OutPitch, targetPitch, maxRate * udt);
            OutRoll = Mathf.MoveTowards(OutRoll, targetRoll, maxRate * udt);

            if (output != null) output.Send(OutPitch, OutRoll, udt);
        }
    }
}
