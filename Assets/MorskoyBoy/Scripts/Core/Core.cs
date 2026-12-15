using System;
using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>Сторона: флот игрока или противник (пришельцы либо вражеская эскадра).</summary>
    public enum Team { Fleet, Enemy }

    /// <summary>Режимы боя из меню на мостике.</summary>
    public enum GameMode { Boss, Invasion, Humans }

    public static class GameModes
    {
        public static readonly GameMode[] All = { GameMode.Boss, GameMode.Invasion, GameMode.Humans };

        public static string Title(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Boss: return "Финальный босс";
                case GameMode.Invasion: return "Вторжение инопланетян";
                default: return "Битва людей";
            }
        }
    }

    /// <summary>Всё, во что можно попасть: корабли флота, вражеские корабли и пришельцы.</summary>
    public interface IDamageable
    {
        Team Team { get; }
        bool IsAlive { get; }
        Vector3 AimPosition { get; }
        float Hp01 { get; }
        float MaxHp { get; }
        string DisplayName { get; }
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

    /// <summary>Настройки из меню (раздел 5 GDD): сила платформы, громкость, ведущая рука, режим и корабль игрока.</summary>
    public static class GameSettings
    {
        static readonly float[] StrengthSteps = { 0f, 0.5f, 0.75f, 1f, 1.25f };
        static readonly float[] VolumeSteps = { 0f, 0.25f, 0.5f, 0.75f, 1f };

        public static float PlatformStrength = 1f;
        public static float Volume = 0.75f;
        public static bool LeftHanded;
        public static GameMode Mode = GameMode.Boss;
        /// <summary>Префаб корабля игрока по имени; пусто — случайный.</summary>
        public static string PlayerShip = "";

        public static void Load()
        {
            PlatformStrength = PlayerPrefs.GetFloat("mb_platform", 1f);
            Volume = PlayerPrefs.GetFloat("mb_volume", 0.75f);
            LeftHanded = PlayerPrefs.GetInt("mb_left", 0) == 1;
            Mode = (GameMode)Mathf.Clamp(PlayerPrefs.GetInt("mb_mode", 0), 0, GameModes.All.Length - 1);
            PlayerShip = PlayerPrefs.GetString("mb_ship", "");
            Apply();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("mb_platform", PlatformStrength);
            PlayerPrefs.SetFloat("mb_volume", Volume);
            PlayerPrefs.SetInt("mb_left", LeftHanded ? 1 : 0);
            PlayerPrefs.SetInt("mb_mode", (int)Mode);
            PlayerPrefs.SetString("mb_ship", PlayerShip);
            PlayerPrefs.Save();
            Apply();
        }

        public static void CycleMode(int step = 1)
        {
            int count = GameModes.All.Length;
            Mode = GameModes.All[((int)Mode + step + count) % count];
            Save();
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

        // Урон снаряда — для корабля с 9 стволами (3 башни × 3). У кого стволов больше, снаряд слабее,
        // у кого меньше — сильнее: залп каждого корабля весит примерно одинаково (MainBattery.FirepowerScale).
        public static float PlayerReload = 5f;
        public static float PlayerShellDamage = 30f;
        public static float AllyReload = 8f;
        public static float AllyShellDamage = 12f;     // союзники стреляют слабее игрока: исход боя зависит от него
        public static float AllyInaccuracy = 70f;     // м, разброс точки прицеливания союзников

        // Ракеты (у кого есть пусковые установки — «Котор»): уходят вместе с каждым N-м залпом.
        public static int MissileEvery = 3;
        public static float MissileDamage = 160f;     // за ракету; у союзников и врагов — MissileAllyScale от этого
        public static float MissileAllyScale = 0.6f;

        public static float AlienHp = 2500f;          // прочность пришельца базовой версии (во «Вторжении» их четыре)
        public static float AttackIntervalScale = 1f; // частота атак (меньше — чаще)
        public static float PlayerFocus = 0.45f;      // доля атак по игроку
        public static float InvasionAttackScale = 1.8f; // во «Вторжении» каждый пришелец атакует реже — их четверо
        public static float InvasionDamageScale = 0.7f;

        // Финальный босс: тот же пришелец, но крупнее, прочнее и злее (числа игрой не проверены).
        public static float BossHp = 16000f;
        public static float BossScale = 2.2f;         // во сколько раз больше базового
        public static float BossDamageScale = 1.2f;   // было 1,6 — босс топил весь флот слишком легко

        // Битва людей: вражеские корабли стреляют сильнее союзников, но слабее игрока.
        public static float EnemyReload = 7f;
        public static float EnemyShellDamage = 14f;
        public static float EnemyInaccuracy = 60f;
        public static float HumansIntroTime = 6f;     // с, эскадры сходятся, прежде чем открыть огонь

        // Огонь по своим: столько урона по союзникам (или один потопленный) — и игрок объявлен изменником.
        public static float TraitorDamage = 250f;

        public static float ArenaRadius = 1800f;      // мягкая граница арены
    }

    /// <summary>
    /// Общее состояние мира: флот игрока, противник (пришельцы и вражеские корабли) и Root —
    /// куда складываются корабли боя, снаряды, взрывы и звуки.
    /// </summary>
    public static class World
    {
        public static Transform Root;
        public static readonly List<Ship> Fleet = new List<Ship>();
        public static readonly List<string> FleetNames = new List<string>();
        public static Ship PlayerShip;
        public static readonly List<IDamageable> Enemies = new List<IDamageable>();
        public static readonly List<AlienShip> Aliens = new List<AlienShip>();
        public static readonly List<Ship> EnemyShips = new List<Ship>();
        public static bool BattleActive;       // враг и союзники стреляют
        public static bool FleetInvulnerable;  // после победы

        // Огонь по своим: игрок может бить союзников. Набрал Balance.TraitorDamage урона или потопил
        // союзника — изменник: флот охотится за ним, а противник его больше не трогает.
        public static float FriendlyDamage;
        public static int FriendlyKills;
        public static bool PlayerTraitor;

        /// <summary>Противник щадит изменника: его корабль не цель для пришельцев и вражеской эскадры.</summary>
        public static bool SparedByEnemy(IDamageable t)
        {
            return PlayerTraitor && PlayerShip != null && ReferenceEquals(t, PlayerShip);
        }

        /// <summary>
        /// Может ли выстрел стороны team поразить цель. Чужих — всегда; своих — только снаряды игрока
        /// (огонь по своим); изменника бьёт флот, но не противник.
        /// </summary>
        public static bool CanHit(Team team, bool fromPlayer, IDamageable target)
        {
            bool targetIsPlayer = PlayerShip != null && ReferenceEquals(target, PlayerShip);
            if (PlayerTraitor && targetIsPlayer) return team == Team.Fleet && !fromPlayer;
            if (target.Team != team) return true;
            return fromPlayer && !targetIsPlayer;
        }

        /// <summary>Учёт попаданий игрока по своим — после того, как урон нанесён.</summary>
        public static void ReportHit(bool fromPlayer, IDamageable target, float amount)
        {
            if (!fromPlayer || target.Team != Team.Fleet || ReferenceEquals(target, PlayerShip)) return;
            FriendlyDamage += amount;
            if (!target.IsAlive) FriendlyKills++;
        }

        /// <summary>Уцелевшие корабли флота, кроме корабля игрока.</summary>
        public static int AlliesAlive
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Fleet.Count; i++)
                    if (Fleet[i] != null && Fleet[i].IsAlive && Fleet[i] != PlayerShip) n++;
                return n;
            }
        }

        public static int EnemiesAlive
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i] != null && Enemies[i].IsAlive) n++;
                return n;
            }
        }

        /// <summary>Общая прочность противника 0..1 — полоска на центральном мониторе.</summary>
        public static float EnemyHp01()
        {
            float hp = 0f, max = 0f;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (e == null) continue;
                max += e.MaxHp;
                if (e.IsAlive) hp += e.Hp01 * e.MaxHp;
            }
            return max > 0f ? hp / max : 0f;
        }

        public static IDamageable NearestEnemy(Vector3 pos)
        {
            IDamageable best = null; float bestD = float.MaxValue;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (e == null || !e.IsAlive) continue;
                Vector3 d = e.AimPosition - pos; d.y = 0f;
                if (d.sqrMagnitude < bestD) { bestD = d.sqrMagnitude; best = e; }
            }
            return best;
        }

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

        public static Ship NearestAlive(Vector3 pos, Ship exclude = null)
        {
            Ship best = null; float bestD = float.MaxValue;
            for (int i = 0; i < Fleet.Count; i++)
            {
                var s = Fleet[i];
                if (s == null || !s.IsAlive || s == exclude) continue;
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
            Root = null; Fleet.Clear(); FleetNames.Clear(); PlayerShip = null;
            Enemies.Clear(); Aliens.Clear(); EnemyShips.Clear();
            BattleActive = false; FleetInvulnerable = false;
            FriendlyDamage = 0f; FriendlyKills = 0; PlayerTraitor = false;
        }
    }
}
