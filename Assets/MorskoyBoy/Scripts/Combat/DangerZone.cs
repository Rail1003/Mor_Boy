using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    public enum ZoneShape { Circle, Strip, Ring }

    /// <summary>
    /// Зона поражения: куда придёт удар врага. Появляется на воде заранее, до выстрела, и видна на РЛС мостика.
    /// Враг ставит её туда, где окажется цель, если не сменит курс и ход, — уйти можно рулём или телеграфом.
    ///
    /// На воде: светящаяся заливка, контур и полупрозрачная «стена» по краю, видная издалека. Внутри растёт
    /// яркое ядро — когда оно доходит до контура, приходит удар. Красная зона — удар по игроку (или игрок
    /// в ней), оранжевая — по другому кораблю.
    ///  • Circle — залп, сгустки, бомбардировка, ракеты;
    ///  • Strip — полоса, по которой пройдёт луч; по мере прохода луча пройденная часть гаснет;
    ///  • Ring — расходящееся кольцо ударной волны (только для РЛС, на воде его рисует ShockRing).
    /// </summary>
    public class DangerZone : MonoBehaviour
    {
        public static readonly List<DangerZone> All = new List<DangerZone>();

        public static readonly Color PlayerColor = new Color(1f, 0.16f, 0.08f, 1f);
        public static readonly Color OtherColor = new Color(1f, 0.55f, 0.12f, 1f);

        const float WallHeight = 16f;
        const float Lift = 1f;            // м над волной
        const float FadeTime = 0.6f;
        const int CircleSegments = 48;
        const int StripSegments = 18;     // на каждую длинную сторону

        static float lastAlarm = -99f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); lastAlarm = -99f; }

        public ZoneShape Shape { get; private set; }
        public Vector3 Center { get; private set; }
        public float Radius { get; private set; }
        public Vector3 A { get; private set; }
        public Vector3 B { get; private set; }
        public float HalfWidth { get; private set; }
        public Ship Target { get; private set; }
        public float StartTime { get; private set; }
        public float ImpactTime { get; private set; }
        public float EndTime { get; private set; }

        public float TimeLeft { get { return Mathf.Max(0f, ImpactTime - Time.time); } }
        public bool Hot { get { return Time.time >= ImpactTime; } }
        public bool Fading { get { return Time.time > EndTime; } }
        /// <summary>0 — зона только появилась, 1 — удар.</summary>
        public float Countdown01
        {
            get { return ImpactTime > StartTime ? Mathf.Clamp01((Time.time - StartTime) / (ImpactTime - StartTime)) : 1f; }
        }

        /// <summary>Игрок попадёт под удар, если не сменит курс и ход. Увернулся — зона из красной становится оранжевой.</summary>
        public bool ForPlayer
        {
            get
            {
                Ship p = World.PlayerShip;
                if (p == null || !p.IsAlive) return false;
                return WillHit(p);
            }
        }

        bool centerHit;          // удар по площади (бомбардировка): попадает, если в круге центр корабля
        Vector3[] poly;          // контур на воде (y = 0), выпуклый
        Vector3[] verts;
        Color[] cols;
        Mesh mesh;
        LineRenderer outline;
        float phase;

        // ---------- создание ----------

        static DangerZone Make(GameObject host, ZoneShape shape, Ship target, float impactIn, float duration)
        {
            if (host == null)
            {
                host = new GameObject("DangerZone");
                if (World.Root != null) host.transform.SetParent(World.Root, false);
            }
            var z = host.AddComponent<DangerZone>();
            z.Shape = shape;
            z.Target = target;
            z.StartTime = Time.time;
            z.ImpactTime = Time.time + Mathf.Max(0.1f, impactIn);
            z.EndTime = z.ImpactTime + Mathf.Max(0f, duration);
            All.Add(z);
            return z;
        }

        /// <summary>
        /// Круг: удар через impactIn с, сыплется ещё duration с (залп из нескольких снарядов).
        /// centerHit — удар по площади: опасно, только если в круг заходит центр корабля, а не любой край корпуса.
        /// </summary>
        public static DangerZone Circle(Vector3 center, float radius, float impactIn, float duration, Ship target, bool centerHit = false)
        {
            var z = Make(null, ZoneShape.Circle, target, impactIn, duration);
            z.Center = Flat(center);
            z.Radius = radius;
            z.centerHit = centerHit;
            z.BuildVisual();
            z.Warn();
            return z;
        }

        /// <summary>Полоса шириной 2·halfWidth от a до b: луч войдёт в неё через impactIn с и пройдёт за duration с.</summary>
        public static DangerZone Strip(Vector3 a, Vector3 b, float halfWidth, float impactIn, float duration, Ship target)
        {
            var z = Make(null, ZoneShape.Strip, target, impactIn, duration);
            z.A = Flat(a);
            z.B = Flat(b);
            z.Center = (z.A + z.B) * 0.5f;
            z.HalfWidth = halfWidth;
            z.BuildVisual();
            z.Warn();
            return z;
        }

        /// <summary>Кольцо ударной волны: живёт на объекте волны, радиус ставит она сама.</summary>
        public static DangerZone Ring(GameObject host, Vector3 center)
        {
            var z = Make(host, ZoneShape.Ring, null, 0f, float.PositiveInfinity);
            z.Center = Flat(center);
            return z;
        }

        public void SetRadius(float r) { Radius = r; }

        /// <summary>Луч прошёл часть полосы: она гаснет, зона сжимается к концу b.</summary>
        public void SetStripStart(Vector3 a)
        {
            A = Flat(a);
            Center = (A + B) * 0.5f;
            if (poly != null) FillPoly();
        }

        /// <summary>Удара не будет (стрелок погиб, цель потеряна): зона быстро гаснет.</summary>
        public void Cancel()
        {
            float now = Time.time;
            if (EndTime > now) EndTime = now;
            if (ImpactTime > now) ImpactTime = now;
        }

        /// <summary>Где окажется корабль через t секунд, если не тронет руль и телеграф: по дуге текущего поворота.</summary>
        public static Vector3 Predict(Ship s, float t)
        {
            float heading;
            return Predict(s, t, out heading);
        }

        public static Vector3 Predict(Ship s, float t, out float headingDeg)
        {
            Vector3 p = Flat(s.transform.position);
            headingDeg = s.motor != null ? s.motor.heading : s.transform.eulerAngles.y;
            if (s.motor == null || t <= 0f) return p;
            float v = s.motor.speed;
            float h0 = headingDeg * Mathf.Deg2Rad;
            float w = s.motor.yawRate * Mathf.Deg2Rad;
            headingDeg += s.motor.yawRate * t;
            if (Mathf.Abs(w) < 0.002f)
                return p + new Vector3(Mathf.Sin(h0), 0f, Mathf.Cos(h0)) * (v * t);
            float h1 = h0 + w * t;
            return p + new Vector3(Mathf.Cos(h0) - Mathf.Cos(h1), 0f, Mathf.Sin(h1) - Mathf.Sin(h0)) * (v / w);
        }

        /// <summary>
        /// Попадёт ли удар в корабль, если тот не сменит курс и ход: корпус (отрезок от кормы до носа)
        /// в момент удара заходит в зону. У луча считается центр корабля — так бьёт сам луч.
        /// </summary>
        public bool WillHit(Ship s)
        {
            if (s == null || !s.IsAlive || Shape == ZoneShape.Ring || Fading) return false;
            float heading;
            Vector3 p = Predict(s, TimeLeft, out heading);
            return HitsPose(p, heading, s.hullLength * 0.45f, s.hullBeam * 0.5f);
        }

        /// <summary>Заденет ли удар корабль, стоящий так: центр pos, курс headingDeg, полудлина и полуширина корпуса.</summary>
        public bool HitsPose(Vector3 pos, float headingDeg, float halfLength, float halfBeam)
        {
            if (Shape == ZoneShape.Ring) return false;
            if (Shape == ZoneShape.Strip || centerHit) return Contains(pos, 0f);
            Vector3 p = Flat(pos);
            Vector3 half = Quaternion.Euler(0f, headingDeg, 0f) * Vector3.forward * halfLength;
            Vector3 a = p - half, ab = half * 2f;
            float k = ab.sqrMagnitude > 0.01f ? Mathf.Clamp01(Vector3.Dot(Center - a, ab) / ab.sqrMagnitude) : 0f;
            return (Center - (a + ab * k)).magnitude <= Radius + halfBeam;
        }

        /// <summary>
        /// Удар флоту не по своему: флот стреляет только по изменнику, и его залп опасен лишь цели —
        /// союзникам их собственные снаряды не страшны.
        /// </summary>
        public bool OnlyTarget { get; set; }

        /// <summary>
        /// Опасен ли удар этому кораблю: пришельцы и вражеские корабли бьют по флоту, залп флота по изменнику —
        /// только по нему. Кольцо ударной волны не обойти, его ИИ не учитывает.
        /// </summary>
        public bool Threatens(Ship s)
        {
            if (s == null || !s.IsAlive || Shape == ZoneShape.Ring || Fading) return false;
            return OnlyTarget ? s == Target : s.Team == Team.Fleet;
        }

        /// <summary>Выстрел ушёл позже, чем планировалось: удар через impactIn с, длится duration с.</summary>
        public void SetImpact(float impactIn, float duration)
        {
            ImpactTime = Time.time + Mathf.Max(0.05f, impactIn);
            EndTime = ImpactTime + Mathf.Max(0f, duration);
        }

        public bool Contains(Vector3 world, float margin)
        {
            Vector3 p = Flat(world);
            switch (Shape)
            {
                case ZoneShape.Circle:
                    return (p - Center).magnitude <= Radius + margin;
                case ZoneShape.Strip:
                {
                    Vector3 ab = B - A;
                    float len = ab.magnitude;
                    if (len < 0.01f) return (p - A).magnitude <= HalfWidth + margin;
                    Vector3 dir = ab / len;
                    float along = Vector3.Dot(p - A, dir);
                    if (along < -margin || along > len + margin) return false;
                    float across = Mathf.Abs(Vector3.Dot(p - A, new Vector3(dir.z, 0f, -dir.x)));
                    return across <= HalfWidth + margin;
                }
                default:
                    return false;
            }
        }

        static Vector3 Flat(Vector3 v) { return new Vector3(v.x, 0f, v.z); }

        /// <summary>Короткий сигнал на мостике, если удар идёт по игроку.</summary>
        void Warn()
        {
            bool aimed = Target != null && Target == World.PlayerShip;
            if (!(aimed || ForPlayer) || Time.unscaledTime - lastAlarm < 1.5f) return;
            lastAlarm = Time.unscaledTime;
            Sfx.Play2D(Sfx.Warning, 0.55f);
        }

        // ---------- вид на воде ----------

        void BuildVisual()
        {
            poly = new Vector3[Shape == ZoneShape.Circle ? CircleSegments : StripSegments * 2];
            FillPoly();
            int n = poly.Length;

            // Вершины: центр, ядро, край ядра, контур заливки, низ и верх стены.
            verts = new Vector3[5 * n + 1];
            cols = new Color[verts.Length];
            var tris = new List<int>(n * 24);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                tris.Add(0); tris.Add(1 + i); tris.Add(1 + j);
                Quad(tris, 1, i, j, n);
                Quad(tris, 1 + n, i, j, n);
                Quad(tris, 1 + 3 * n, i, j, n);
            }

            mesh = new Mesh { name = "DangerZone" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.colors = cols;
            mesh.SetTriangles(tris, 0);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Vfx.Unlit(Color.white);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            outline = gameObject.AddComponent<LineRenderer>();
            outline.useWorldSpace = true;
            outline.loop = true;
            outline.positionCount = n;
            outline.sharedMaterial = Vfx.Unlit(Color.white);
            outline.startWidth = outline.endWidth = Shape == ZoneShape.Circle ? Mathf.Clamp(Radius * 0.06f, 2f, 5f) : 3f;
            outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Refresh(0f);
        }

        /// <summary>Четырёхугольник между кольцом ring и следующим за ним (ring + n).</summary>
        static void Quad(List<int> tris, int ring, int i, int j, int n)
        {
            int a = ring + i, b = ring + j, c = ring + n + i, d = ring + n + j;
            tris.Add(a); tris.Add(c); tris.Add(d);
            tris.Add(a); tris.Add(d); tris.Add(b);
        }

        void FillPoly()
        {
            if (Shape == ZoneShape.Circle)
            {
                for (int i = 0; i < poly.Length; i++)
                {
                    float a = i * 2f * Mathf.PI / poly.Length;
                    poly[i] = Center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Radius;
                }
                return;
            }
            Vector3 ab = B - A;
            Vector3 dir = ab.sqrMagnitude > 0.01f ? ab.normalized : Vector3.forward;
            Vector3 side = new Vector3(dir.z, 0f, -dir.x) * HalfWidth;
            int m = StripSegments;
            for (int i = 0; i < m; i++)
            {
                Vector3 p = Vector3.Lerp(A, B, i / (float)(m - 1));
                poly[i] = p + side;
                poly[2 * m - 1 - i] = p - side;
            }
        }

        void LateUpdate()
        {
            if (Shape == ZoneShape.Ring) return;
            float now = Time.time;
            float fade = now > EndTime ? 1f - (now - EndTime) / FadeTime : 1f;
            if (fade <= 0f) { Destroy(gameObject); return; }
            Refresh(fade);
        }

        void Refresh(float fade)
        {
            float now = Time.time;
            float c = Countdown01;
            bool hot = now >= ImpactTime;
            // Пульс всё чаще к удару; во время удара зона горит ровно.
            phase += Time.deltaTime * Mathf.Lerp(2.5f, 11f, c) * 2f * Mathf.PI;
            float pulse = hot ? 1f : 0.65f + 0.35f * Mathf.Sin(phase);
            Color baseColor = ForPlayer ? PlayerColor : OtherColor;

            int n = poly.Length;
            Vector3 mid = Center;
            float core = hot ? 1f : Mathf.Lerp(0.05f, 1f, c);
            float coreEdge = Mathf.Min(1f, core + 0.03f);
            Color coreCol = WithAlpha(baseColor, (hot ? 0.5f : 0.3f) * fade * pulse);
            Color fillCol = WithAlpha(baseColor, 0.1f * fade);
            Color wallCol = WithAlpha(baseColor, 0.3f * fade * pulse);
            Color topCol = WithAlpha(baseColor, 0f);

            verts[0] = OnWater(mid, Lift);
            cols[0] = coreCol;
            for (int i = 0; i < n; i++)
            {
                Vector3 edge = poly[i];
                verts[1 + i] = OnWater(Vector3.LerpUnclamped(mid, edge, core), Lift);
                verts[1 + n + i] = OnWater(Vector3.LerpUnclamped(mid, edge, coreEdge), Lift);
                verts[1 + 2 * n + i] = OnWater(edge, Lift);
                Vector3 w = verts[1 + 2 * n + i];
                verts[1 + 3 * n + i] = w;
                verts[1 + 4 * n + i] = w + Vector3.up * WallHeight;
                cols[1 + i] = coreCol;
                cols[1 + n + i] = fillCol;
                cols[1 + 2 * n + i] = fillCol;
                cols[1 + 3 * n + i] = wallCol;
                cols[1 + 4 * n + i] = topCol;
                outline.SetPosition(i, w + Vector3.up * 0.3f);
            }
            mesh.vertices = verts;
            mesh.colors = cols;
            mesh.RecalculateBounds();

            Color line = WithAlpha(Color.Lerp(baseColor, Color.white, hot ? 0.4f : 0.15f * pulse), 0.95f * fade * pulse);
            outline.startColor = outline.endColor = line;
        }

        static Vector3 OnWater(Vector3 flat, float lift)
        {
            return new Vector3(flat.x, Sea.Height(flat.x, flat.z, Time.time) + lift, flat.z);
        }

        static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        void OnDestroy()
        {
            All.Remove(this);
            if (mesh != null) Destroy(mesh);
        }
    }
}
