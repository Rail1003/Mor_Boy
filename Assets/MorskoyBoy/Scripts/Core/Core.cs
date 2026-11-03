using System;
using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    public enum Team { Fleet, Alien }

    /// <summary>Всё, во что можно попасть: корабли флота и инопланетный корабль.</summary>
    public interface IDamageable
    {
        Team Team { get; }
        bool IsAlive { get; }
        Vector3 AimPosition { get; }
        /// <param name="amount">Урон.</param>
        /// <param name="worldPoint">Точка попадания.</param>
        /// <param name="fromDirection">Направление полёта снаряда (мировое).</param>
        /// <param name="silent">true — без вспышки, звука и события платформы (луч наносит урон каждый кадр).</param>
        void ApplyDamage(float amount, Vector3 worldPoint, Vector3 fromDirection, bool silent);
    }

    /// <summary>Именованные события из раздела 3 GDD («Таблица событий и отклика»).</summary>
    public enum MotionEventType
    {
        Salvo,        // залп главного калибра
        NearMiss,     // близкий промах врага
        Hit,          // попадание в корабль игрока
        HeavyDamage,  // тяжёлое повреждение
        ShipLost,     // гибель корабля игрока
        Transfer,     // пересадка на союзника
        Explosion,    // взрыв союзника или врага рядом
        BeamContact,  // луч держится на корабле игрока
        Shockwave     // ударная волна дошла до корабля игрока
    }

    public struct MotionEvent
    {
        public MotionEventType type;
        /// <summary>Откуда пришло воздействие (или куда стреляли) в осях корабля игрока: x — вправо, z — к носу.</summary>
        public Vector3 localDir;
        /// <summary>Сила 0..1.</summary>
        public float strength;
    }

    /// <summary>Генератор событий (раздел 9 GDD): на него подписаны адаптер платформы и адаптер контроллеров.</summary>
    public static class GameEvents
    {
        public static event Action<MotionEvent> Motion;

        public static void Raise(MotionEventType type, Vector3 localDir, float strength)
        {
            localDir.y = 0f;
            if (localDir.sqrMagnitude > 1e-6f) localDir.Normalize();
            var handler = Motion;
            if (handler != null)
            {
                MotionEvent e;
                e.type = type;
                e.localDir = localDir;
                e.strength = Mathf.Clamp01(strength);
                handler(e);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Motion = null; }
    }

    /// <summary>Настройки из меню (раздел 5 GDD): сила платформы, громкость, ведущая рука.</summary>
    public static class GameSettings
    {
        static readonly float[] StrengthSteps = { 0f, 0.5f, 0.75f, 1f, 1.25f };
        static readonly float[] VolumeSteps = { 0f, 0.25f, 0.5f, 0.75f, 1f };

        public static float PlatformStrength = 1f;
        public static float Volume = 0.75f;
        public static bool LeftHanded;

        public static void Load()
        {
            PlatformStrength = PlayerPrefs.GetFloat("mb_platform", 1f);
            Volume = PlayerPrefs.GetFloat("mb_volume", 0.75f);
            LeftHanded = PlayerPrefs.GetInt("mb_left", 0) == 1;
            Apply();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("mb_platform", PlatformStrength);
            PlayerPrefs.SetFloat("mb_volume", Volume);
            PlayerPrefs.SetInt("mb_left", LeftHanded ? 1 : 0);
            PlayerPrefs.Save();
            Apply();
        }

        static void Apply() { AudioListener.volume = Volume; }

        static float Next(float[] steps, float current)
        {
            for (int i = 0; i < steps.Length; i++)
                if (steps[i] > current + 0.01f) return steps[i];
            return steps[0];
        }

        public static void CycleStrength() { PlatformStrength = Next(StrengthSteps, PlatformStrength); Save(); }
        public static void CycleVolume() { Volume = Next(VolumeSteps, Volume); Save(); }
        public static void ToggleHand() { LeftHanded = !LeftHanded; Save(); }
    }

    /// <summary>Баланс. Три числа сложности из раздела 7 GDD — AlienHp, AttackIntervalScale, PlayerFocus.</summary>
    public static class Balance
    {
        public static int AllyCount = 3;              // раздел 6: три союзника + корабль игрока (столько ставит «Собрать сцену»; в игре — сколько их в сцене)
        public static float ShipHp = 1000f;

        public static float PlayerReload = 5f;
        public static float PlayerShellDamage = 14f;
        public static float AllyReload = 8f;
        public static float AllyShellDamage = 4f;      // союзники стреляют слабее игрока: исход боя зависит от него
        public static float AllyInaccuracy = 70f;     // м, разброс точки прицеливания союзников

        public static float AlienHp = 7000f;          // прочность врага (расчёт на бой 4–5 минут, игрой не проверено)
        public static float AttackIntervalScale = 1f; // частота атак (меньше — чаще)
        public static float PlayerFocus = 0.45f;      // доля атак по игроку

        public static float ArenaRadius = 1800f;      // мягкая граница арены
    }

    /// <summary>Общее состояние мира: флот, враг и Root — куда складываются снаряды, взрывы и звуки.</summary>
    public static class World
    {
        public static Transform Root;
        public static readonly List<Ship> Fleet = new List<Ship>();
        public static readonly List<string> FleetNames = new List<string>();
        public static Ship PlayerShip;
        public static AlienShip Alien;
        public static bool BattleActive;       // враг и союзники стреляют
        public static bool FleetInvulnerable;  // после победы

        public static int AliveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Fleet.Count; i++)
                    if (Fleet[i] != null && Fleet[i].IsAlive) n++;
                return n;
            }
        }

        public static Vector3 FleetCentroid()
        {
            Vector3 sum = Vector3.zero; int n = 0;
            for (int i = 0; i < Fleet.Count; i++)
            {
                var s = Fleet[i];
                if (s != null && s.IsAlive) { sum += s.transform.position; n++; }
            }
            if (n == 0) return Vector3.zero;
            sum /= n; sum.y = 0f;
            return sum;
        }

        public static Ship NearestAlive(Vector3 pos)
        {
            Ship best = null; float bestD = float.MaxValue;
            for (int i = 0; i < Fleet.Count; i++)
            {
                var s = Fleet[i];
                if (s == null || !s.IsAlive) continue;
                float d = (s.transform.position - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        public static Ship RandomAlive(Ship exclude)
        {
            int count = 0;
            for (int i = 0; i < Fleet.Count; i++)
                if (Fleet[i] != null && Fleet[i].IsAlive && Fleet[i] != exclude) count++;
            if (count == 0) return null;
            int pick = UnityEngine.Random.Range(0, count);
            for (int i = 0; i < Fleet.Count; i++)
            {
                var s = Fleet[i];
                if (s == null || !s.IsAlive || s == exclude) continue;
                if (pick == 0) return s;
                pick--;
            }
            return null;
        }

        /// <summary>Забыть прежний мир — при запуске и при перезагрузке сцены.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear()
        {
            Root = null; Fleet.Clear(); FleetNames.Clear(); PlayerShip = null; Alien = null;
            BattleActive = false; FleetInvulnerable = false;
        }
    }
}
