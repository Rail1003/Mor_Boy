using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Звуки. Залп, попадание, взрыв, всплески и ход корабля — записи из Naval Battle Sound Set (qubodup, CC0)
    /// в Resources/Audio/NavalBattle; тревога, зарядка и луч пришельца, щелчок рычага — синтез кодом.
    /// Если записей нет, всё синтезируется.
    /// </summary>
    public static class Sfx
    {
        const int Rate = 44100;
        const string Recorded = "Audio/NavalBattle/";

        public static AudioClip Boom, Hit, BigExplosion, Alarm, Warning, Hum, Charge, Beam, Click, Splash;
        public static AudioClip[] Splashes = new AudioClip[0];
        static AudioSource ui;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { ui = null; Boom = null; Splashes = new AudioClip[0]; }

        public static void Init(Transform listener)
        {
            if (Boom == null)
            {
                BuildClips();
                LoadRecorded();
            }
            var go = new GameObject("Sfx2D");
            go.transform.SetParent(listener, false);
            ui = go.AddComponent<AudioSource>();
            ui.spatialBlend = 0f;
            ui.playOnAwake = false;
            ui.ignoreListenerPause = true;   // щелчки рычага слышны и на паузе
        }

        static void LoadRecorded()
        {
            Boom = Load("GunShotGverb", Boom);
            Hit = Load("ExplosionMetal", Hit);
            BigExplosion = Load("ExplosionMetalGverb", BigExplosion);
            Splash = Load("Splash", Splash);
            Hum = Load("BattleShipMovementAmbient", Hum);
            var list = new System.Collections.Generic.List<AudioClip>();
            for (int i = 1; i <= 8; i++)
            {
                var c = Resources.Load<AudioClip>(Recorded + "WaterSurfaceExplosion0" + i);
                if (c != null) list.Add(c);
            }
            Splashes = list.ToArray();
        }

        static AudioClip Load(string name, AudioClip fallback)
        {
            var c = Resources.Load<AudioClip>(Recorded + name);
            return c != null ? c : fallback;
        }

        /// <summary>Всплеск от промаха: случайная запись из нескольких, чтобы залп не звучал одним щелчком.</summary>
        public static void PlaySplash(Vector3 pos, float volume)
        {
            var clip = Splashes.Length > 0 ? Splashes[Random.Range(0, Splashes.Length)] : Splash;
            PlayAt(clip, pos, volume);
        }

        public static void Play2D(AudioClip clip, float volume)
        {
            if (ui != null && clip != null) ui.PlayOneShot(clip, volume);
        }

        public static void PlayAt(AudioClip clip, Vector3 pos, float volume)
        {
            if (clip == null) return;
            var go = new GameObject("Sfx");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            Setup3D(src);
            src.clip = clip;
            src.volume = volume;
            src.Play();
            Object.Destroy(go, clip.length + 0.2f);
        }

        public static AudioSource Loop(AudioClip clip, Transform parent, float volume, bool spatial)
        {
            var go = new GameObject("SfxLoop");
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            if (spatial) Setup3D(src); else src.spatialBlend = 0f;
            src.clip = clip;
            src.loop = true;
            src.volume = volume;
            src.Play();
            return src;
        }

        static void Setup3D(AudioSource src)
        {
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 80f;
            src.maxDistance = 3500f;
            src.dopplerLevel = 0f;
            src.playOnAwake = false;
        }

        // ---------- синтез ----------

        static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float[] Noise(float seconds, float lowpass, float decay, int seed)
        {
            int n = (int)(seconds * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * lowpass;
                d[i] = lp * Mathf.Exp(-t * decay);
            }
            return d;
        }

        static void AddTone(float[] d, float freq, float freqSlide, float amp, float decay)
        {
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float f = freq * (1f + freqSlide * t);
                phase += 2f * Mathf.PI * f / Rate;
                d[i] += Mathf.Sin(phase) * amp * Mathf.Exp(-t * decay);
            }
        }

        static void Normalize(float[] d, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < d.Length; i++) max = Mathf.Max(max, Mathf.Abs(d[i]));
            float k = peak / max;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        static void BuildClips()
        {
            // Залп: низкий удар + шум.
            var boom = Noise(1.4f, 0.08f, 3.5f, 11);
            AddTone(boom, 55f, -0.3f, 0.5f, 5f);
            Normalize(boom, 0.95f);
            Boom = Make("Boom", boom);

            // Попадание: металлический удар.
            var hit = Noise(0.7f, 0.25f, 6f, 23);
            AddTone(hit, 180f, -0.4f, 0.3f, 9f);
            Normalize(hit, 0.9f);
            Hit = Make("Hit", hit);

            // Большой взрыв: гибель корабля.
            var big = Noise(2.6f, 0.04f, 1.6f, 37);
            AddTone(big, 40f, -0.2f, 0.4f, 2.5f);
            Normalize(big, 0.95f);
            BigExplosion = Make("BigExplosion", big);

            // Всплеск.
            var splash = Noise(0.8f, 0.5f, 5f, 41);
            Normalize(splash, 0.5f);
            Splash = Make("Splash", splash);

            // Тревога: два тона.
            int an = (int)(0.9f * Rate);
            var alarm = new float[an];
            for (int i = 0; i < an; i++)
            {
                float t = i / (float)Rate;
                float f = t < 0.45f ? 880f : 660f;
                float env = Mathf.Min(1f, Mathf.Min(t, 0.9f - t) * 40f);
                alarm[i] = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.25f * env;
            }
            Alarm = Make("Alarm", alarm);

            // Предупреждение о зоне поражения: три коротких высоких сигнала, как у системы предупреждения об облучении.
            int wn = (int)(0.5f * Rate);
            var warning = new float[wn];
            for (int i = 0; i < wn; i++)
            {
                float t = i / (float)Rate;
                float local = Mathf.Repeat(t, 0.16f);
                if (t > 0.48f || local > 0.09f) continue;
                float env = Mathf.Min(1f, Mathf.Min(local, 0.09f - local) * 200f);
                warning[i] = (Mathf.Sin(2f * Mathf.PI * 1250f * t) * 0.7f + Mathf.Sin(2f * Mathf.PI * 2500f * t) * 0.15f) * 0.3f * env;
            }
            Warning = Make("Warning", warning);

            // Гул машин: частоты кратны 0,5 Гц, чтобы 2-секундная петля замыкалась без щелчка.
            int hn = 2 * Rate;
            var hum = new float[hn];
            for (int i = 0; i < hn; i++)
            {
                float t = i / (float)Rate;
                hum[i] = Mathf.Sin(2f * Mathf.PI * 48f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 96f * t) * 0.2f
                       + Mathf.Sin(2f * Mathf.PI * 31.5f * t) * 0.25f;
            }
            Normalize(hum, 0.6f);
            Hum = Make("Hum", hum);

            // Зарядка пришельца: растущий тон.
            int cn = 3 * Rate;
            var charge = new float[cn];
            float phase = 0f;
            for (int i = 0; i < cn; i++)
            {
                float t = i / (float)Rate;
                float f = 120f * Mathf.Pow(7.5f, t / 3f);
                phase += 2f * Mathf.PI * f / Rate;
                charge[i] = Mathf.Sin(phase) * (0.15f + 0.6f * t / 3f) * Mathf.Min(1f, (3f - t) * 20f);
            }
            Charge = Make("Charge", charge);

            // Луч: гудение, петля 1 с.
            int bn = Rate;
            var beam = new float[bn];
            for (int i = 0; i < bn; i++)
            {
                float t = i / (float)Rate;
                beam[i] = Mathf.Sin(2f * Mathf.PI * 220f * t) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 30f * t))
                        + Mathf.Sin(2f * Mathf.PI * 440f * t) * 0.3f;
            }
            Normalize(beam, 0.6f);
            Beam = Make("Beam", beam);

            // Щелчок рычага.
            var click = Noise(0.05f, 0.6f, 80f, 53);
            Normalize(click, 0.6f);
            Click = Make("Click", click);
        }
    }
}
