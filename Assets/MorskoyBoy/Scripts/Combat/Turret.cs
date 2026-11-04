using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Башня главного калибра. Скорость поворота ограничена, поэтому перенос огня занимает время;
    /// у башни есть сектор обстрела, поэтому борт к цели позволяет стрелять всеми башнями (раздел 3 GDD).
    /// </summary>
    public class Turret : MonoBehaviour
    {
        public float halfArc = 135f;    // сектор обстрела в каждую сторону от оси башни, град
        public float turnRate = 26f;    // град/с
        public Transform barrels;
        public Transform muzzle;

        public bool Aligned { get; private set; }
        public bool InArc { get; private set; }

        Transform shipRoot;
        float centerYaw;
        float offset;

        public void Setup(Transform barrelPivot, Transform muzzlePoint)
        {
            barrels = barrelPivot;
            muzzle = muzzlePoint;
        }

        void Awake()
        {
            var ship = GetComponentInParent<Ship>();
            shipRoot = ship != null ? ship.transform : transform.parent;
            // Ось сектора — то, как башня стоит в сцене: кормовая развёрнута к корме.
            centerYaw = Mathf.DeltaAngle(0f, transform.localEulerAngles.y);
        }

        public void Track(Vector3 worldTarget, float dt)
        {
            // Направление на цель в осях корабля: башня может сидеть в модели на любой глубине иерархии.
            Vector3 local = shipRoot.InverseTransformDirection(worldTarget - transform.position);
            float desired = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(centerYaw, desired);
            InArc = Mathf.Abs(delta) <= halfArc;
            float clamped = Mathf.Clamp(delta, -halfArc, halfArc);
            // Отсчёт от оси башни: ствол никогда не проходит через «мёртвый» сектор над надстройкой.
            offset = Mathf.MoveTowards(offset, clamped, turnRate * dt);
            transform.localRotation = Quaternion.Euler(0f, centerYaw + offset, 0f);
            Aligned = InArc && Mathf.Abs(offset - clamped) < 2.5f;

            float dist = new Vector2(local.x, local.z).magnitude;
            float elevation = Mathf.Lerp(2f, 22f, Mathf.Clamp01(dist / 2500f));
            barrels.localRotation = Quaternion.Euler(-elevation, 0f, 0f);
        }
    }
}
