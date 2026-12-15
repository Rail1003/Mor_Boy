using UnityEngine;

namespace MorskoyBoy
{
    public class ShipMotor : MonoBehaviour
    {
        public static readonly string[] TelegraphNames =
            { "ПОЛНЫЙ НАЗАД", "МАЛЫЙ НАЗАД", "СТОП", "МАЛЫЙ ВПЕРЁД", "ПОЛНЫЙ ВПЕРЁД" };
        static readonly float[] TelegraphFactor = { -0.45f, -0.2f, 0f, 0.5f, 1f };

        public static float SpeedFactor(int telegraph) { return TelegraphFactor[Mathf.Clamp(telegraph, -2, 2) + 2]; }

        [Header("Команды")]
        [Tooltip("Машинный телеграф: -2 полный назад … 0 стоп … +2 полный вперёд.")]
        public int telegraph;
        [Range(-1f, 1f)] public float rudderCmd;

        public float? PedalDrive { get; set; }

        [Header("Настройка")]
        public float maxSpeed = 16f;        // м/с на полном ходу
        public float accelTime = 9f;        // Разгон, с
        public float brakeTime = 7f;
        public float maxTurnRate = 7f;      // град/с на полном ходу
        public float rudderRate = 0.6f;     // Перекладка, 1/с
        public float turnLag = 1.2f;        // запаздывание поворота, с
        public float maxHeel = 6f;          // крен в повороте, град
        public float maxList = 4f;          // Остаточный крен
        public float waveGain = 1.6f;       // Усиление качки

        [Header("Состояние (только чтение)")]
        public float speed;
        public float rudder;
        public float yawRate;
        public float heading;
        public float surgeAccel;
        public float heelDeg;
        public float wavePitchDeg;
        public float waveRollDeg;
        public float listDeg;
        [Tooltip("-1 / 0 / +1 — на какой борт крен от повреждений.")]
        public float listTarget;

        public float ReferenceAccel { get { return maxSpeed / (accelTime / 3f); } }

        public bool Sinking { get; private set; }
        public float SinkRoll01 { get; private set; }
        public float SinkPitch01 { get; private set; }

        Vector3 flatPos;
        float sinkT;
        float sinkSide = 1f;

        void Awake()
        {
            flatPos = new Vector3(transform.position.x, 0f, transform.position.z);
            heading = transform.eulerAngles.y;
        }

        public void Place(Vector3 pos, float headingDeg)
        {
            flatPos = new Vector3(pos.x, 0f, pos.z);
            heading = headingDeg;
            transform.position = flatPos;
            transform.rotation = Quaternion.Euler(0f, heading, 0f);
        }

        public void StartSinking(float side)
        {
            Sinking = true;
            sinkSide = side >= 0f ? 1f : -1f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (Sinking)
            {
                sinkT += dt;
                telegraph = 0;
                PedalDrive = null;
                rudderCmd = 0f;
            }

            // Ход
            float driveFactor = SpeedFactor(telegraph);
            if (PedalDrive is float pedal)
                driveFactor = pedal < 0f ? -pedal * SpeedFactor(-2) : pedal * SpeedFactor(2);
            float targetSpeed = driveFactor * maxSpeed;
            bool speedingUp = Mathf.Abs(targetSpeed) > Mathf.Abs(speed);
            float tau = (speedingUp ? accelTime : brakeTime) / 3f;
            if (Sinking) tau *= 0.5f;
            float prevSpeed = speed;
            speed = Mathf.Lerp(speed, targetSpeed, 1f - Mathf.Exp(-dt / tau));
            float rawAccel = (speed - prevSpeed) / dt;
            surgeAccel = Mathf.Lerp(surgeAccel, rawAccel, 1f - Mathf.Exp(-dt / 0.3f));

            // Граница арены
            float cmd = Mathf.Clamp(rudderCmd, -1f, 1f);
            float dist = flatPos.magnitude;
            if (dist > Balance.ArenaRadius)
            {
                Vector3 toCenter = -flatPos / dist;
                float want = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
                float steer = Mathf.Clamp(Mathf.DeltaAngle(heading, want) / 30f, -1f, 1f);
                if (speed < 0f) steer = -steer;
                cmd = Mathf.Lerp(cmd, steer, Mathf.Clamp01((dist - Balance.ArenaRadius) / 250f));
            }

            // Поворот
            rudder = Mathf.MoveTowards(rudder, cmd, rudderRate * dt);
            float speed01 = Mathf.Clamp01(Mathf.Abs(speed) / maxSpeed);
            float authority = Mathf.Sign(speed) * Mathf.Sqrt(speed01);
            float targetYaw = rudder * maxTurnRate * authority;
            yawRate = Mathf.Lerp(yawRate, targetYaw, 1f - Mathf.Exp(-dt / turnLag));
            heading = Mathf.Repeat(heading + yawRate * dt, 360f);

            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            flatPos += fwd * speed * dt;

            // Крен в повороте
            float heelTarget = -(yawRate / maxTurnRate) * speed01 * maxHeel;
            heelDeg = Mathf.Lerp(heelDeg, heelTarget, 1f - Mathf.Exp(-dt / 0.8f));

            // Качка
            float time = Time.time;
            float hBow = Sea.Height(flatPos.x + fwd.x * 45f, flatPos.z + fwd.z * 45f, time);
            float hStern = Sea.Height(flatPos.x - fwd.x * 45f, flatPos.z - fwd.z * 45f, time);
            float hStbd = Sea.Height(flatPos.x + right.x * 15f, flatPos.z + right.z * 15f, time);
            float hPort = Sea.Height(flatPos.x - right.x * 15f, flatPos.z - right.z * 15f, time);
            float rawPitch = -Mathf.Atan2(hBow - hStern, 90f) * Mathf.Rad2Deg * waveGain;
            float rawRoll = Mathf.Atan2(hPort - hStbd, 30f) * Mathf.Rad2Deg * waveGain;
            float smooth = 1f - Mathf.Exp(-dt / 0.8f);
            wavePitchDeg = Mathf.Lerp(wavePitchDeg, rawPitch, smooth);
            waveRollDeg = Mathf.Lerp(waveRollDeg, rawRoll, smooth);
            float heave = (hBow + hStern + hStbd + hPort) * 0.25f * 0.5f;

            // Крен от повреждений
            listDeg = Mathf.MoveTowards(listDeg, listTarget * maxList, 0.8f * dt);

            // Затопление
            float depth = 0f;
            if (Sinking)
            {
                SinkRoll01 = Mathf.SmoothStep(0f, 1f, sinkT / 5f) * sinkSide;
                SinkPitch01 = Mathf.SmoothStep(0f, 1f, sinkT / 7f) * 0.6f;
                float d = Mathf.Max(0f, sinkT - 2.5f);
                depth = -0.22f * d * d;
            }

            float pitch = wavePitchDeg - Mathf.Clamp(surgeAccel * 0.6f, -1.5f, 1.5f) + SinkPitch01 * 12f;
            float roll = waveRollDeg + heelDeg + listDeg + SinkRoll01 * 24f;

            transform.position = new Vector3(flatPos.x, heave + depth, flatPos.z);
            transform.rotation = Quaternion.Euler(pitch, heading, -roll);
        }
    }
}
