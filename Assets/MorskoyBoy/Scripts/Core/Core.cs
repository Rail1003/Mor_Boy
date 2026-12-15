using System;
using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    public enum Team { Fleet, Enemy }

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

    public interface IDamageable
    {
        Team Team { get; }
        bool IsAlive { get; }
        Vector3 AimPosition { get; }
        float Hp01 { get; }
        float MaxHp { get; }
        string DisplayName { get; }
        void ApplyDamage(float amount, Vector3 worldPoint, Vector3 fromDirection, bool silent);
    }

    public enum MotionEventType
    {
        Salvo,        // залп главного калибра
        NearMiss,     // близкий промах врага
        Hit,          // Урон игроку
        HeavyDamage,  // тяжёлое повреждение
        ShipLost,     // гибель корабля игрока
        Transfer,     // пересадка на союзника
        Explosion,    // Ближний взрыв
        BeamContact,  // Луч
        Shockwave     // Ударная волна
    }

    public struct MotionEvent
    {
        public MotionEventType type;
        public Vector3 localDir;
        public float strength;
    }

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

    public static class GameSettings
    {
        static readonly float[] StrengthSteps = { 0f, 0.5f, 0.75f, 1f, 1.25f };
        static readonly float[] VolumeSteps = { 0f, 0.25f, 0.5f, 0.75f, 1f };

        public static float PlatformStrength = 1f;
        public static float Volume = 0.75f;
        public static bool LeftHanded;
        public static GameMode Mode = GameMode.Boss;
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

    public static class Balance
    {
        public static int AllyCount = 3;
        public static float ShipHp = 1000f;

        public static float PlayerReload = 5f;
        public static float PlayerShellDamage = 30f;
        public static float AllyReload = 8f;
        public static float AllyShellDamage = 12f;
        public static float AllyInaccuracy = 70f;     // Разброс, м

        public static int MissileEvery = 3;
        public static float MissileDamage = 160f;     // За ракету
        public static float MissileAllyScale = 0.6f;

        public static float AlienHp = 2500f;          // Базовая прочность
        public static float AttackIntervalScale = 1f; // Интервал атак
        public static float PlayerFocus = 0.45f;      // доля атак по игроку
        public static float InvasionAttackScale = 1.8f;
        public static float InvasionDamageScale = 0.7f;

        public static float BossHp = 16000f;
        public static float BossScale = 2.2f;         // Множитель
        public static float BossDamageScale = 1.2f;

        public static float EnemyReload = 7f;
        public static float EnemyShellDamage = 14f;
        public static float EnemyInaccuracy = 60f;
        public static float HumansIntroTime = 6f;     // Сближение, с

        public static float TraitorDamage = 250f;

        public static float ArenaRadius = 1800f;      // мягкая граница арены
    }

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

        public static float FriendlyDamage;
        public static int FriendlyKills;
        public static bool PlayerTraitor;

        public static bool SparedByEnemy(IDamageable t)
        {
            return PlayerTraitor && PlayerShip != null && ReferenceEquals(t, PlayerShip);
        }

        public static bool CanHit(Team team, bool fromPlayer, IDamageable target)
        {
            bool targetIsPlayer = PlayerShip != null && ReferenceEquals(target, PlayerShip);
            if (PlayerTraitor && targetIsPlayer) return team == Team.Fleet && !fromPlayer;
            if (target.Team != team) return true;
            return fromPlayer && !targetIsPlayer;
        }

        public static void ReportHit(bool fromPlayer, IDamageable target, float amount)
        {
            if (!fromPlayer || target.Team != Team.Fleet || ReferenceEquals(target, PlayerShip)) return;
            FriendlyDamage += amount;
            if (!target.IsAlive) FriendlyKills++;
        }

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
