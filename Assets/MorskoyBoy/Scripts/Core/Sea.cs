using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>Волны: одна функция высоты и для картинки, и для качки кораблей (раздел 8 GDD, «Вода»).</summary>
    public static class Sea
    {
        /// <summary>0..1 — множитель волнения. В меню корабль стоит на спокойной воде.</summary>
        public static float Calm = 1f;

        struct Wave { public float dx, dz, k, omega, amp; }
        static readonly Wave[] Waves = Build();

        static Wave Make(float dirX, float dirZ, float length, float amp)
        {
            float len = Mathf.Sqrt(dirX * dirX + dirZ * dirZ);
            Wave w;
            w.dx = dirX / len; w.dz = dirZ / len;
            w.k = 2f * Mathf.PI / length;
            w.omega = Mathf.Sqrt(9.81f * w.k);   // дисперсия волн на глубокой воде
            w.amp = amp;
            return w;
        }

        static Wave[] Build()
        {
            return new[]
            {
                Make(1f, 0.35f, 160f, 1.0f),
                Make(-0.45f, 1f, 95f, 0.55f),
                Make(0.7f, -0.7f, 60f, 0.3f)
            };
        }

        public static float Height(float x, float z, float time)
        {
            float h = 0f;
            for (int i = 0; i < Waves.Length; i++)
            {
                Wave w = Waves[i];
                h += w.amp * Mathf.Sin(w.k * (w.dx * x + w.dz * z) - w.omega * time);
            }
            return h * Calm;
        }

        public static float Height(Vector3 p) { return Height(p.x, p.z, Time.time); }

        /// <summary>Ускорение вверх в м/с² для точки, движущейся по поверхности волн.</summary>
        public static float VerticalAcceleration(Vector3 position, Vector3 velocity, Vector3 acceleration, float time)
        {
            float result = 0f;
            foreach (Wave wave in Waves)
            {
                float phase = wave.k * (wave.dx * position.x + wave.dz * position.z) - wave.omega * time;
                float phaseRate = wave.k * (wave.dx * velocity.x + wave.dz * velocity.z) - wave.omega;
                float phaseAccel = wave.k * (wave.dx * acceleration.x + wave.dz * acceleration.z);
                result += wave.amp * (Mathf.Cos(phase) * phaseAccel - Mathf.Sin(phase) * phaseRate * phaseRate);
            }
            return result * Calm;
        }
    }
}
