using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>Кольцо ударной волны: расходится по воде и бьёт каждый корабль один раз.</summary>
    public class ShockRing : MonoBehaviour
    {
        const int Segments = 72;
        const float Speed = 170f;
        const float MaxRadius = 2400f;
        public const float BaseDamage = 60f;

        LineRenderer line;
        Vector3 center;
        float radius = 60f;
        float damage = BaseDamage;
        readonly HashSet<Ship> struck = new HashSet<Ship>();
        DangerZone zone;   // для РЛС: кольцо видно на экране, пока расходится

        public static void Spawn(Vector3 flatCenter, Color color, float damage)
        {
            var go = new GameObject("ShockRing");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            var ring = go.AddComponent<ShockRing>();
            ring.damage = damage;
            ring.center = new Vector3(flatCenter.x, 0f, flatCenter.z);
            ring.line = go.AddComponent<LineRenderer>();
            ring.line.useWorldSpace = true;
            ring.line.loop = true;
            ring.line.positionCount = Segments;
            ring.line.startWidth = 7f;
            ring.line.endWidth = 7f;
            ring.line.sharedMaterial = Vfx.Unlit(Color.white);
            ring.line.startColor = color;
            ring.line.endColor = color;
            ring.zone = DangerZone.Ring(go, ring.center);
            ring.zone.SetRadius(ring.radius);
            ring.Redraw();
        }

        void Redraw()
        {
            for (int i = 0; i < Segments; i++)
            {
                float a = i * 2f * Mathf.PI / Segments;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 2f, Mathf.Sin(a) * radius));
            }
        }

        void Update()
        {
            radius += Speed * Time.deltaTime;
            if (zone != null) zone.SetRadius(radius);
            Redraw();

            for (int i = 0; i < World.Fleet.Count; i++)
            {
                Ship s = World.Fleet[i];
                if (s == null || !s.IsAlive || struck.Contains(s) || World.SparedByEnemy(s)) continue;
                Vector3 d = s.transform.position - center; d.y = 0f;
                if (d.magnitude > radius) continue;
                struck.Add(s);

                // Носом к волне — урон втрое меньше.
                Vector3 toSource = -d.normalized;
                float bowOn = Mathf.Clamp01(Vector3.Dot(s.transform.forward, toSource));
                float factor = Mathf.Lerp(1f, 0.3f, bowOn);
                bool player = s.isPlayer;
                Vector3 localFrom = s.transform.InverseTransformDirection(toSource);
                Vfx.Splash(s.transform.position, 40f);
                s.ApplyDamage(damage * factor, s.AimPosition, d.normalized, true);
                // Событие «Ударная волна»: один сильный удар по тангажу.
                if (player && s.IsAlive) GameEvents.Raise(MotionEventType.Shockwave, localFrom, factor);
            }

            if (radius > MaxRadius) Destroy(gameObject);
        }
    }
}
