using System;
using System.Diagnostics;

namespace _4DOF
{
    public sealed class MotionTelemetryData
    {
        public const int ChannelCount = 6;

        private readonly object _lock = new object();
        private readonly double[] _values = new double[ChannelCount];
        private long _lastUpdate;

        public float Pitch { get => Get(0); set => Set(0, value); }

        public float Roll { get => Get(1); set => Set(1, value); }

        public float Yaw { get => Get(2); set => Set(2, value); }

        public float Surge { get => Get(3); set => Set(3, value); }

        public float Sway { get => Get(4); set => Set(4, value); }

        public float Heave { get => Get(5); set => Set(5, value); }

        public void Set(float pitch, float roll, float yaw, float surge, float sway, float heave)
        {
            lock (_lock)
            {
                _values[0] = pitch;
                _values[1] = roll;
                _values[2] = yaw;
                _values[3] = surge;
                _values[4] = sway;
                _values[5] = heave;
                _lastUpdate = Stopwatch.GetTimestamp();
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                Array.Clear(_values, 0, ChannelCount);
                _lastUpdate = 0;
            }
        }

        public void CopyTo(double[] buffer)
        {
            lock (_lock)
            {
                Array.Copy(_values, buffer, ChannelCount);
            }
        }

        internal void CopyFreshTo(double[] buffer, long maxAgeTicks)
        {
            lock (_lock)
            {
                if (_lastUpdate == 0 || Stopwatch.GetTimestamp() - _lastUpdate > maxAgeTicks)
                    Array.Clear(buffer, 0, ChannelCount);
                else
                    Array.Copy(_values, buffer, ChannelCount);
            }
        }

        public override string ToString()
        {
            lock (_lock)
            {
                return $"Pitch {_values[0]:F1}°, Roll {_values[1]:F1}°, Yaw {_values[2]:F1}°/с, " +
                       $"Surge {_values[3]:F2}, Sway {_values[4]:F2}, Heave {_values[5]:F2} м/с²";
            }
        }

        private float Get(int index)
        {
            lock (_lock)
            {
                return (float)_values[index];
            }
        }

        private void Set(int index, float value)
        {
            lock (_lock)
            {
                _values[index] = value;
                _lastUpdate = Stopwatch.GetTimestamp();
            }
        }
    }
}
