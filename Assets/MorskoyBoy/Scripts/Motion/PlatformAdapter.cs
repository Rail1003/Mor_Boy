using System.Collections.Generic;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;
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

    /// <summary>Куда уходят целевые углы. Другое железо — другая реализация этого интерфейса, остальная игра не меняется.</summary>
    public interface IPlatformOutput
    {
        /// <param name="pitchDeg">Тангаж: «+» — кресло наклоняется вперёд.</param>
        /// <param name="rollDeg">Крен: «+» — кресло наклоняется вправо.</param>
        /// <param name="dt">Время с прошлого вызова, с.</param>
        void Send(float pitchDeg, float rollDeg, float dt);
        void Close();
    }

    /// <summary>
    /// Вывод на капсулу Futurift V2 через плагин производителя (Assets/Plugins/Futurift): пакет с тангажом
    /// и креном по UDP программе капсулы на ПК. Игра идёт на этом же ПК (шлем — через Link), поэтому
    /// адрес по умолчанию 127.0.0.1:6065. Пакеты шлёт таймер плагина в своём потоке с заданным интервалом,
    /// Send только обновляет углы.
    ///
    /// Знаки: в примере плагина (SimpleController) тангаж — угол объекта по X (плюс — нос вниз, как у нас),
    /// крен — угол по Z (в Unity плюс — левый борт вниз, у нас плюс — вправо), поэтому крен по умолчанию
    /// уходит с обратным знаком. Если на капсуле окажется наоборот — переключить invertRoll / invertPitch.
    /// Пределы плагина: тангаж −15…+21°, крен ±18° — сверх них он обрезает молча.
    /// </summary>
    public class FutuRiftPlatformOutput : IPlatformOutput
    {
        public const float PitchMin = -15f, PitchMax = 21f, RollLimit = 18f;

        readonly FutuRiftController controller;
        readonly int intervalMs;
        bool closed;

        public string Host { get; private set; }
        public int Port { get; private set; }
        public int IntervalMs { get { return intervalMs; } }
        public bool InvertPitch { get; set; }
        public bool InvertRoll { get; set; }
        /// <summary>Когда последний раз пришли новые углы (по времени игры) — для экрана отладки.</summary>
        public float LastSend { get; private set; }

        public FutuRiftPlatformOutput(string host, int port, int interval)
        {
            Host = host;
            Port = port;
            intervalMs = Mathf.Clamp(interval, 10, 200);
            controller = new FutuRiftController(new UdpPortSender(new UdpOptions { ip = host, port = port }),
                                                new FutuRiftOptions { interval = intervalMs });
            controller.Start();
        }

        public void Send(float pitchDeg, float rollDeg, float dt)
        {
            if (closed) return;
            controller.Pitch = InvertPitch ? -pitchDeg : pitchDeg;
            controller.Roll = InvertRoll ? -rollDeg : rollDeg;
            LastSend = Time.unscaledTime;
        }

        /// <summary>
        /// Капсула — в ноль, затем стоп. Таймер плагина останавливается сразу, поэтому сначала даём ему
        /// отправить нули: ждём два интервала (на выходе из игры это доли секунды).
        /// </summary>
        public void Close()
        {
            if (closed) return;
            closed = true;
            try
            {
                controller.Pitch = 0f;
                controller.Roll = 0f;
                System.Threading.Thread.Sleep(intervalMs * 2 + 10);
                controller.Stop();
            }
            catch (System.Exception) { /* капсула не на связи — выходим всё равно */ }
        }
    }

    /// <summary>
    /// Адаптер платформы (разделы 2, 3 и 9 GDD): смешивает сигналы телеметрии, пропускает длительные
    /// нагрузки через washout-фильтр, добавляет толчки от именованных событий, ограничивает углы
    /// и скорость и отдаёт целевые pitch/roll.
    ///
    /// Углы уходят на капсулу Futurift V2 (FutuRiftPlatformOutput) и видны на дебаг-оверлее у пульта (BridgeMonitors).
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

        [Header("Капсула Futurift V2 (плагин Futurift, UDP)")]
        [Tooltip("Слать углы на капсулу. Если программа капсулы не запущена, пакеты просто никуда не доходят — игра этого не замечает.")]
        public bool futuriftEnabled = true;
        [Tooltip("ПК с программой капсулы. Игра запущена на нём же (шлем через Link) — 127.0.0.1.")]
        public string futuriftHost = "127.0.0.1";
        [Tooltip("Порт программы капсулы (в плагине по умолчанию 6065).")]
        public int futuriftPort = 6065;
        [Tooltip("Интервал отправки, мс. У плагина по умолчанию 100 (10 раз в секунду) — тогда тряска от попаданий (4 Гц) не передаётся; 20 мс — 50 раз в секунду. Если капсула дёргается — вернуть 100.")]
        [Range(10, 200)] public int futuriftIntervalMs = 20;
        [Tooltip("Крен на капсулу с обратным знаком: у плагина плюс — влево. Проверка: «Тест капсулы: крен вправо» должен наклонить кресло вправо.")]
        public bool invertRoll = true;
        [Tooltip("Тангаж с обратным знаком. Проверка: «Тест капсулы: наклон вперёд» должен наклонить кресло вперёд.")]
        public bool invertPitch;

        public float OutPitch { get; private set; }
        public float OutRoll { get; private set; }

        /// <summary>Связь с капсулой (null — выключена).</summary>
        public FutuRiftPlatformOutput Output { get { return shared; } }
        public bool Testing { get { return testLeft > 0f; } }
        public string TestName { get; private set; }

        // Один вывод на всю игру: переживает перезагрузку сцены (возврат в меню), закрывается на выходе из игры.
        static FutuRiftPlatformOutput shared;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shared = null; }

        static void CloseShared()
        {
            if (shared == null) return;
            shared.Close();
            shared = null;
        }

        float testPitch, testRoll, testLeft;

        /// <summary>Проверка знаков на капсуле: держит наклон seconds секунд вместо игры.</summary>
        public void Test(string name, float pitch, float roll, float seconds)
        {
            TestName = name;
            testPitch = pitch;
            testRoll = roll;
            testLeft = seconds;
        }

        [ContextMenu("Тест капсулы: наклон вперёд 6°")]
        void TestForward() { Test("наклон вперёд 6°", 6f, 0f, 3f); }

        [ContextMenu("Тест капсулы: крен вправо 6°")]
        void TestRight() { Test("крен вправо 6°", 0f, 6f, 3f); }

        void EnsureOutput()
        {
            if (shared != null && (!futuriftEnabled || shared.Host != futuriftHost || shared.Port != futuriftPort
                                   || shared.IntervalMs != Mathf.Clamp(futuriftIntervalMs, 10, 200)))
                CloseShared();
            if (futuriftEnabled && shared == null)
            {
                try
                {
                    shared = new FutuRiftPlatformOutput(futuriftHost, futuriftPort, futuriftIntervalMs);
                    Application.quitting -= CloseShared;
                    Application.quitting += CloseShared;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("Futurift: не удалось открыть связь с капсулой (" + futuriftHost + ":" + futuriftPort + "): " + e.Message);
                    futuriftEnabled = false;
                }
            }
            if (shared != null)
            {
                shared.InvertPitch = invertPitch;
                shared.InvertRoll = invertRoll;
            }
        }

        // Толчок: амплитуда · e^(−t/decay) · cos(2π·freq·t). Низкая freq — один удар без отскока, высокая — тряска.
        struct Kick { public float pitch, roll, age, decay, freq; }
        readonly List<Kick> kicks = new List<Kick>();

        float surgeHp, surgePrev, turnHp, turnPrev;
        float beamShake;
        float neutral, neutralTarget;

        void Awake() { I = this; }

        void OnEnable() { GameEvents.Motion += OnMotion; }

        void OnDisable()
        {
            GameEvents.Motion -= OnMotion;
            // Сцена перезагружается (возврат в меню) или адаптер выключен — капсула в ноль, связь остаётся.
            if (shared != null) shared.Send(0f, 0f, 0f);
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
            EnsureOutput();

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
            // Пределы — свои и капсулы: у Futurift назад только 15°, вперёд 21°, крен ±18°. Обрезаем здесь, а не
            // в плагине, чтобы OutPitch/OutRoll (оверлей, компенсация шлема в PlayerRig) совпадали с креслом.
            float pitchLo = -hardLimit, pitchHi = hardLimit, rollLim = hardLimit;
            if (futuriftEnabled)
            {
                pitchLo = Mathf.Max(pitchLo, invertPitch ? -FutuRiftPlatformOutput.PitchMax : FutuRiftPlatformOutput.PitchMin);
                pitchHi = Mathf.Min(pitchHi, invertPitch ? -FutuRiftPlatformOutput.PitchMin : FutuRiftPlatformOutput.PitchMax);
                rollLim = Mathf.Min(rollLim, FutuRiftPlatformOutput.RollLimit);
            }
            float targetPitch = Mathf.Clamp(pitch * scale, pitchLo, pitchHi);
            float targetRoll = Mathf.Clamp(roll * scale, -rollLim, rollLim);

            // Тест знаков на капсуле — вместо игры, с тем же ограничением скорости.
            if (testLeft > 0f)
            {
                testLeft -= udt;
                targetPitch = Mathf.Clamp(testPitch, pitchLo, pitchHi);
                targetRoll = Mathf.Clamp(testRoll, -rollLim, rollLim);
            }

            OutPitch = Mathf.MoveTowards(OutPitch, targetPitch, maxRate * udt);
            OutRoll = Mathf.MoveTowards(OutRoll, targetRoll, maxRate * udt);

            if (shared != null) shared.Send(OutPitch, OutRoll, udt);
        }
    }
}
