using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bhaptics.SDK2
{
    public enum AppleBluetoothState
    {
        Unknown = 0,
        Resetting = 1,
        Unsupported = 2,
        Unauthorized = 3,
        PoweredOff = 4,
        PoweredOn = 5,
    }

    public static class BhapticsAppleDevices
    {
        [Serializable]
        private class AppleDevice
        {
            public string name;
            public string id;
            public string position;
            public bool connected;
            public bool paired;
        }

        [Serializable]
        private class AppleDeviceList
        {
            public AppleDevice[] devices;
        }

        private static readonly PositionType[] EmptyCandidates = new PositionType[0];

        public static bool IsSupported
        {
            get
            {
#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public static void Scan() => BhapticsPluginNative.Scan();

        public static void StopScan() => BhapticsPluginNative.StopScan();

        public static bool IsScanning() => BhapticsPluginNative.IsScanning();

        public static AppleBluetoothState GetBluetoothState()
        {
            var raw = BhapticsPluginNative.GetBluetoothState();
            if (raw < (int)AppleBluetoothState.Unknown || raw > (int)AppleBluetoothState.PoweredOn)
            {
                // Future/unexpected CBManagerState values degrade to Unknown.
                return AppleBluetoothState.Unknown;
            }

            return (AppleBluetoothState)raw;
        }

        public static void OpenAppSettings() => BhapticsPluginNative.OpenAppSettings();

        public static void Pair(string deviceId) => BhapticsPluginNative.Pair(deviceId);

        public static void Unpair(string deviceId) => BhapticsPluginNative.Unpair(deviceId);

        public static List<HapticDevice> GetDevices()
        {
            var res = new List<HapticDevice>();

            try
            {
                var json = BhapticsPluginNative.GetDevicesJson();
                if (string.IsNullOrEmpty(json))
                {
                    return res;
                }

                var list = JsonUtility.FromJson<AppleDeviceList>("{\"devices\":" + json + "}");
                if (list == null || list.devices == null)
                {
                    return res;
                }

                foreach (var d in list.devices)
                {
                    res.Add(new HapticDevice
                    {
                        DeviceName = d.name,
                        Address = d.id,
                        IsConnected = d.connected,
                        IsPaired = d.paired,
                        Position = ParsePosition(d.position),
                        Candidates = EmptyCandidates,
                        Battery = 0,
                        IsAudioJack = false,
                    });
                }
            }
            catch (Exception e)
            {
                BhapticsLogManager.LogErrorFormat("[bHaptics] BhapticsAppleDevices.GetDevices() {0}", e.Message);
            }

            return res;
        }

        // Swift BhapticsPosition.name yields exactly the C# PositionType names
        // (Vest/Head/HandL/HandR/FootL/FootR/ForearmL/ForearmR/GloveL/GloveR) or "Unknown".
        private static PositionType ParsePosition(string position)
        {
            if (!string.IsNullOrEmpty(position) && Enum.TryParse<PositionType>(position, true, out var parsed))
            {
                return parsed;
            }

            return PositionType.Vest;
        }
    }
}
