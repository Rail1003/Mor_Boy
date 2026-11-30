using System;
using System.Reflection;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>Передаёт события игры в паттерны приложения bHaptics SDK2.</summary>
    public sealed class BhapticsAdapter : MonoBehaviour
    {
        const string LibraryTypeName = "Bhaptics.SDK2.BhapticsLibrary";

        [SerializeField] bool outputEnabled = true;
        [SerializeField, Range(0f, 1f)] float intensity = 0.55f;

        [Header("Event IDs из bHaptics Developer Portal")]
        [SerializeField] string salvo = "mb_salvo";
        [SerializeField] string nearMiss = "mb_near_miss";
        [SerializeField] string hit = "mb_hit";
        [SerializeField] string heavyDamage = "mb_heavy_damage";
        [SerializeField] string shipLost = "mb_ship_lost";
        [SerializeField] string transfer = "mb_transfer";
        [SerializeField] string explosion = "mb_explosion";
        [SerializeField] string beamContact = "mb_beam_contact";
        [SerializeField] string shockwave = "mb_shockwave";

        struct Playback
        {
            public bool active;
            public int requestId;
            public float nextAllowedTime;
        }

        readonly Playback[] playback = new Playback[Enum.GetValues(typeof(MotionEventType)).Length];
        Func<string, int, float, float, float, float, int> play;
        Func<int, bool> stop;
        bool sdkErrorReported;

        void Awake() { BindSdk(); }
        void OnEnable() { GameEvents.Motion += OnMotion; }

        void OnDisable()
        {
            GameEvents.Motion -= OnMotion;
            StopPlayback();
        }

        void Update()
        {
            if (!outputEnabled || intensity <= 0f || Time.timeScale <= 0f)
                StopPlayback();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) StopPlayback();
        }

        // Проект запускается и до импорта SDK2. Сигнатуры SDK2 из лекции (6 аргументов)
        // и текущей версии (7 аргументов) различаются необязательным requestId.
        void BindSdk()
        {
            Type library = FindLibrary();
            if (library == null) return;

            var current = Bind<Func<string, int, float, float, float, float, int, int>>(library, "Play",
                typeof(string), typeof(int), typeof(float), typeof(float), typeof(float), typeof(float), typeof(int));
            if (current != null)
                play = (id, start, strength, duration, angle, offset) => current(id, start, strength, duration, angle, offset, -1);
            else
                play = Bind<Func<string, int, float, float, float, float, int>>(library, "Play",
                    typeof(string), typeof(int), typeof(float), typeof(float), typeof(float), typeof(float));
            stop = Bind<Func<int, bool>>(library, "StopInt", typeof(int))
                ?? Bind<Func<int, bool>>(library, "Stop", typeof(int));

            if (play == null)
                Debug.LogWarning("bHaptics: не найдена совместимая сигнатура BhapticsLibrary.Play.", this);
        }

        public static Type FindLibrary()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type library = assembly.GetType(LibraryTypeName, false);
                if (library != null) return library;
            }
            return null;
        }

        static T Bind<T>(Type library, string methodName, params Type[] parameters) where T : Delegate
        {
            MethodInfo method = library.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static, null, parameters, null);
            return method == null ? null : Delegate.CreateDelegate(typeof(T), method, false) as T;
        }

        void OnMotion(MotionEvent motion)
        {
            if (Time.timeScale > 0f)
                Play(motion.type, motion.localDir, motion.strength);
        }

        int Play(MotionEventType type, Vector3 direction, float strength)
        {
            if (!outputEnabled || intensity <= 0f || play == null) return -1;
            string id = EventId(type);
            if (string.IsNullOrWhiteSpace(id)) return -1;

            ref Playback previous = ref playback[(int)type];
            float now = Time.unscaledTime;
            if (now < previous.nextAllowedTime) return -1;
            previous.nextAllowedTime = now + (type == MotionEventType.BeamContact ? 0.25f : 0.1f);

            float angle = 0f;
            if (IsDirectional(type))
            {
                // У события перед паттерна соответствует +Z корабля. SDK вращает против часовой стрелки.
                angle = Mathf.Repeat(Mathf.Atan2(-direction.x, direction.z) * Mathf.Rad2Deg, 360f);
            }

            try
            {
                Stop(ref previous);
                int requestId = play(id.Trim(), 0, Mathf.Clamp01(intensity * strength), 1f, angle, 0f);
                previous.requestId = requestId;
                previous.active = requestId >= 0;
                return requestId;
            }
            catch (Exception error)
            {
                ReportSdkError(error);
                return -1;
            }
        }

        static bool IsDirectional(MotionEventType type)
        {
            switch (type)
            {
                case MotionEventType.NearMiss:
                case MotionEventType.Hit:
                case MotionEventType.Explosion:
                case MotionEventType.BeamContact:
                case MotionEventType.Shockwave:
                    return true;
                default:
                    return false;
            }
        }

        string EventId(MotionEventType type)
        {
            switch (type)
            {
                case MotionEventType.Salvo: return salvo;
                case MotionEventType.NearMiss: return nearMiss;
                case MotionEventType.Hit: return hit;
                case MotionEventType.HeavyDamage: return heavyDamage;
                case MotionEventType.ShipLost: return shipLost;
                case MotionEventType.Transfer: return transfer;
                case MotionEventType.Explosion: return explosion;
                case MotionEventType.BeamContact: return beamContact;
                case MotionEventType.Shockwave: return shockwave;
                default: return null;
            }
        }

        void Stop(ref Playback current)
        {
            if (!current.active) return;
            current.active = false;
            stop?.Invoke(current.requestId);
        }

        void StopPlayback()
        {
            foreach (ref Playback current in playback.AsSpan())
            {
                try { Stop(ref current); }
                catch (Exception error) { ReportSdkError(error); }
                current.nextAllowedTime = 0f;
            }
        }

        void ReportSdkError(Exception error)
        {
            if (sdkErrorReported) return;
            sdkErrorReported = true;
            Debug.LogWarning("bHaptics: " + error.GetType().Name + ". Проверьте SDK2 и bHaptics Player.", this);
        }

        [ContextMenu("bHaptics/Тест попадания спереди")]
        void TestHit()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || Time.timeScale <= 0f || !outputEnabled || intensity <= 0f)
            {
                Debug.LogWarning("bHaptics: запустите Play Mode, снимите паузу и включите вывод адаптера.", this);
                return;
            }

            playback[(int)MotionEventType.Hit].nextAllowedTime = 0f;
            int requestId = Play(MotionEventType.Hit, Vector3.forward, 0.5f);
            if (requestId < 0)
                Debug.LogWarning("bHaptics: тест не запустился. Проверьте SDK2, префаб [bhaptics], Player и Event ID «" + hit + "».", this);
            else
                Debug.Log("bHaptics: SDK принял тестовый запрос «" + hit + "». Проверьте отклик устройства.", this);
        }
    }
}
