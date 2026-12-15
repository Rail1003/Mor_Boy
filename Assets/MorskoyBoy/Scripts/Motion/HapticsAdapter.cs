using UnityEngine;
using UnityEngine.XR;

namespace MorskoyBoy
{
    public class HapticsAdapter : MonoBehaviour
    {
        float humTimer, alarmTimer, fadeLeft, fadeTimer, beamLeft, beamTimer;

        public static void Pulse(bool rightHand, float amplitude, float duration)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(rightHand ? XRNode.RightHand : XRNode.LeftHand);
            if (device.isValid) device.SendHapticImpulse(0u, Mathf.Clamp01(amplitude), duration);
        }

        public static void Both(float amplitude, float duration)
        {
            Pulse(false, amplitude, duration);
            Pulse(true, amplitude, duration);
        }

        void OnEnable() { GameEvents.Motion += OnMotion; }
        void OnDisable() { GameEvents.Motion -= OnMotion; }

        void OnMotion(MotionEvent e)
        {
            bool fireHandRight = !GameSettings.LeftHanded;
            switch (e.type)
            {
                case MotionEventType.Salvo: Pulse(fireHandRight, 0.9f, 0.15f); break;        // Короткий импульс
                case MotionEventType.NearMiss: Both(0.1f + 0.2f * e.strength, 0.1f); break;  // слабый импульс в обоих
                case MotionEventType.Hit: Both(1f, 0.3f); break;                             // сильный импульс в обоих
                case MotionEventType.HeavyDamage: Both(0.5f, 0.2f); alarmTimer = 1.5f; break;
                case MotionEventType.ShipLost: fadeLeft = 2.5f; break;                       // Затухание
                case MotionEventType.Transfer: Both(0.3f, 0.25f); break;                     // один мягкий импульс
                case MotionEventType.Explosion: Both(0.6f, 0.25f); break;                    // средний импульс в обоих
                case MotionEventType.Shockwave: Both(0.8f, 0.3f); break;
                case MotionEventType.BeamContact: beamLeft = 0.2f; break;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Telemetry t = TelemetryBus.Current;

            // Фоновый гул
            humTimer -= dt;
            if (humTimer <= 0f)
            {
                humTimer = 0.1f;
                float amp = t.speed01 > 0.05f ? 0.04f + 0.18f * t.speed01 : 0f;
                if (t.surge < -0.3f) amp += 0.15f;
                if (amp > 0f) Pulse(GameSettings.LeftHanded, amp, 0.12f);
            }

            // Тревога
            Ship player = World.PlayerShip;
            if (player != null && player.IsAlive && player.heavyDamage)
            {
                alarmTimer -= dt;
                if (alarmTimer <= 0f) { alarmTimer = 1.5f; Both(0.3f, 0.08f); }
            }

            // Гибель
            if (fadeLeft > 0f)
            {
                fadeLeft -= dt;
                fadeTimer -= dt;
                if (fadeTimer <= 0f) { fadeTimer = 0.1f; Both(0.9f * Mathf.Clamp01(fadeLeft / 2.5f), 0.12f); }
            }

            // Луч на корабле.
            if (beamLeft > 0f)
            {
                beamLeft -= dt;
                beamTimer -= dt;
                if (beamTimer <= 0f) { beamTimer = 0.1f; Both(0.5f, 0.12f); }
            }
        }
    }
}
