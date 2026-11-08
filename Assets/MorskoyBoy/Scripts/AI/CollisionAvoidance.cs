using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Манёвр ИИ: не столкнуться и не попасть под удар. Корабль смотрит на Horizon секунд вперёд.
    /// Свой ход проигрывается по той же модели, что у ShipMotor (руль с запаздыванием, разгон и торможение),
    /// для нескольких манёвров — руль как задумано / лево на борт / прямо / право на борт, ход как задуман /
    /// полный / стоп. Чужие корабли (свои, противник, корабль игрока) идут по дуге своего текущего поворота.
    ///
    ///  • Столкновение топит обоих: расстояние меряется между корпусами — отрезками от кормы до носа минус
    ///    полуширины; желаемый зазор — Margin.
    ///  • Зоны поражения (DangerZone): манёвр плох, если корабль окажется в зоне, пока в неё бьёт удар, —
    ///    по тем же правилам, по которым зона красится красным у игрока.
    ///
    /// Если задуманный манёвр безопасен, ИИ ничего не меняет. Иначе берёт лучший: столкновение хуже
    /// попадания, попадание хуже отклонения от курса; при равенстве — ближе к задуманному, с предпочтением
    /// поворота вправо (как по правилам расхождения судов: встречные отворачивают вправо).
    /// </summary>
    public static class CollisionAvoidance
    {
        public const float Horizon = 20f;     // с вперёд
        const float Step = 0.5f;
        const int Steps = (int)(Horizon / Step);
        public const float Margin = 45f;      // м, желаемый зазор между корпусами
        const float ScanRange = 1100f;        // дальше — не успеют сойтись за горизонт
        const int MaxOthers = 16;
        const int MaxZones = 32;
        const float ZonePenalty = 45f;        // очков за зону, под которую попадёт манёвр (зазор — 2 очка за метр до Margin)
        const float ZoneStayPenalty = 6f;     // и за каждые полсекунды в ней под ударом

        static readonly List<Ship> others = new List<Ship>(MaxOthers);
        static readonly Vector3[,] otherPos = new Vector3[MaxOthers, Steps + 1];
        static readonly Vector3[,] otherDir = new Vector3[MaxOthers, Steps + 1];
        static readonly float[] otherHalf = new float[MaxOthers];
        static readonly float[] otherBeam = new float[MaxOthers];

        static readonly List<DangerZone> zones = new List<DangerZone>(MaxZones);
        static readonly float[] zoneFrom = new float[MaxZones];   // с от сейчас: удар начинается…
        static readonly float[] zoneTo = new float[MaxZones];     // …и заканчивается

        static readonly float[] rudders = new float[4];
        static readonly int[] telegraphs = new int[3];

        /// <summary>
        /// false — задуманный манёвр (navRudder, navTelegraph) безопасен. true — нужен другой:
        /// rudder и telegraph — лучший манёвр, minGap — какой зазор между корпусами он даёт
        /// (м, отрицательный — столкновение), zoneHits — под сколько ударов он всё же попадёт.
        /// </summary>
        public static bool Choose(Ship me, float navRudder, int navTelegraph, out float rudder, out int telegraph, out float minGap, out int zoneHits)
        {
            rudder = navRudder;
            telegraph = navTelegraph;
            minGap = float.MaxValue;
            zoneHits = 0;
            if (me == null || me.motor == null || !Gather(me)) return false;

            float navStay;
            int navHits;
            float navGap = Simulate(me, navRudder, navTelegraph, out navHits, out navStay);
            if (navGap >= Margin && navHits == 0) return false;

            rudders[0] = navRudder; rudders[1] = -1f; rudders[2] = 0f; rudders[3] = 1f;
            telegraphs[0] = navTelegraph; telegraphs[1] = 2; telegraphs[2] = 0;
            float best = float.NegativeInfinity;
            for (int ri = 0; ri < rudders.Length; ri++)
                for (int ti = 0; ti < telegraphs.Length; ti++)
                {
                    float r = rudders[ri];
                    int t = telegraphs[ti];
                    if ((ri > 0 && Mathf.Approximately(r, navRudder)) || (ti > 0 && t == navTelegraph)) continue;
                    int hits;
                    float stay, gap;
                    if (ri == 0 && ti == 0) { gap = navGap; hits = navHits; stay = navStay; }
                    else gap = Simulate(me, r, t, out hits, out stay);
                    // Столкновение — хуже всего; зазор меньше желаемого — немного хуже; попадание — между ними.
                    float score = (gap >= 0f ? Mathf.Min(gap, Margin) * 2f : -300f + gap * 2f)
                                - hits * ZonePenalty - stay * ZoneStayPenalty
                                - Mathf.Abs(r - navRudder) * 6f
                                - (t != navTelegraph ? 8f : 0f)
                                + (r > 0.5f ? 3f : 0f);
                    if (score > best)
                    {
                        best = score;
                        minGap = gap;
                        zoneHits = hits;
                        rudder = r;
                        telegraph = t;
                    }
                }
            return true;
        }

        /// <summary>Кто может оказаться рядом за горизонт (их путь — по дуге текущего поворота) и какие удары опасны.</summary>
        static bool Gather(Ship me)
        {
            others.Clear();
            Vector3 mine = me.transform.position;
            Collect(World.Fleet, me, mine);
            Collect(World.EnemyShips, me, mine);
            for (int i = 0; i < others.Count; i++)
            {
                Ship o = others[i];
                otherHalf[i] = o.hullLength * 0.46f;
                otherBeam[i] = o.hullBeam * 0.42f;
                for (int k = 0; k <= Steps; k++)
                {
                    float heading;
                    otherPos[i, k] = DangerZone.Predict(o, k * Step, out heading);
                    otherDir[i, k] = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
                }
            }

            zones.Clear();
            float now = Time.time;
            for (int i = 0; i < DangerZone.All.Count && zones.Count < MaxZones; i++)
            {
                DangerZone z = DangerZone.All[i];
                if (z == null || !z.Threatens(me) || z.ImpactTime - now > Horizon) continue;
                zoneFrom[zones.Count] = z.ImpactTime - now;
                zoneTo[zones.Count] = z.EndTime - now;
                zones.Add(z);
            }
            return others.Count > 0 || zones.Count > 0;
        }

        static void Collect(List<Ship> list, Ship me, Vector3 mine)
        {
            for (int i = 0; i < list.Count && others.Count < MaxOthers; i++)
            {
                Ship s = list[i];
                if (s == null || s == me || !s.IsAlive || others.Contains(s)) continue;
                Vector3 d = s.transform.position - mine; d.y = 0f;
                if (d.magnitude > ScanRange + (s.hullLength + me.hullLength) * 0.5f) continue;
                others.Add(s);
            }
        }

        /// <summary>
        /// Свой ход при постоянных руле и телеграфе. Возвращает наименьший зазор между корпусами за горизонт;
        /// zoneHits — под сколько ударов попадёт корабль, stay — сколько шагов по полсекунды он простоит под ними.
        /// </summary>
        static float Simulate(Ship me, float cmd, int telegraphCmd, out int zoneHits, out float stay)
        {
            ShipMotor m = me.motor;
            Vector3 pos = me.transform.position; pos.y = 0f;
            float heading = m.heading, speed = m.speed, rudder = m.rudder, yawRate = m.yawRate;
            float targetSpeed = ShipMotor.SpeedFactor(telegraphCmd) * m.maxSpeed;
            float half = me.hullLength * 0.46f, beam = me.hullBeam * 0.42f;
            float zoneHalf = me.hullLength * 0.45f, zoneBeam = me.hullBeam * 0.5f;
            float minGap = float.MaxValue;
            int hitMask = 0;
            stay = 0f;

            for (int k = 1; k <= Steps; k++)
            {
                bool speedingUp = Mathf.Abs(targetSpeed) > Mathf.Abs(speed);
                float tau = (speedingUp ? m.accelTime : m.brakeTime) / 3f;
                speed = Mathf.Lerp(speed, targetSpeed, 1f - Mathf.Exp(-Step / tau));
                rudder = Mathf.MoveTowards(rudder, cmd, m.rudderRate * Step);
                float speed01 = Mathf.Clamp01(Mathf.Abs(speed) / m.maxSpeed);
                float targetYaw = rudder * m.maxTurnRate * Mathf.Sign(speed) * Mathf.Sqrt(speed01);
                yawRate = Mathf.Lerp(yawRate, targetYaw, 1f - Mathf.Exp(-Step / m.turnLag));
                heading += yawRate * Step;
                Vector3 dir = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
                pos += dir * speed * Step;

                for (int i = 0; i < others.Count; i++)
                {
                    float gap = SegmentDistance(pos - dir * half, pos + dir * half,
                                    otherPos[i, k] - otherDir[i, k] * otherHalf[i], otherPos[i, k] + otherDir[i, k] * otherHalf[i])
                                - beam - otherBeam[i];
                    if (gap < minGap) minGap = gap;
                }

                // Под ударом ли корабль на этом шаге: удар идёт (с запасом в полшага) и корпус в зоне.
                float t = k * Step;
                for (int i = 0; i < zones.Count; i++)
                {
                    if (t < zoneFrom[i] - Step * 0.5f || t > zoneTo[i] + Step * 0.5f) continue;
                    if (!zones[i].HitsPose(pos, heading, zoneHalf, zoneBeam)) continue;
                    hitMask |= 1 << i;
                    stay += 1f;
                }
            }

            zoneHits = 0;
            for (int i = 0; i < zones.Count; i++) if ((hitMask & (1 << i)) != 0) zoneHits++;
            return minGap;
        }

        /// <summary>Наименьшее расстояние между отрезками ab и cd на воде (0 — пересекаются).</summary>
        public static float SegmentDistance(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (Cross(b - a, c - a) * Cross(b - a, d - a) < 0f && Cross(d - c, a - c) * Cross(d - c, b - c) < 0f) return 0f;
            return Mathf.Min(Mathf.Min(PointSegment(a, c, d), PointSegment(b, c, d)),
                             Mathf.Min(PointSegment(c, a, b), PointSegment(d, a, b)));
        }

        static float Cross(Vector3 u, Vector3 v) { return u.x * v.z - u.z * v.x; }

        static float PointSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a; ab.y = 0f;
            Vector3 ap = p - a; ap.y = 0f;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-4f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / len2) : 0f;
            return (ap - ab * t).magnitude;
        }
    }
}
