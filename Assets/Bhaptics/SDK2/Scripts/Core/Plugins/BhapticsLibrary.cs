using System.Collections.Generic;
using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
using System.Linq;
#endif

namespace Bhaptics.SDK2
{
    public class BhapticsLibrary
    {
        private static readonly object Lock = new object();
        private static readonly List<HapticDevice> EmptyDevices = new List<HapticDevice>();

        private static readonly int[] WaveformMotors = new int[8];
        private static readonly int[] WaveformPlayTimes = new int[8];
        private static readonly int[] WaveformShapes = new int[8];

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidHaptic android = null;
#endif
#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
        private static readonly IBhapticsBackend AppleBackend = new AppleBleBackend();
#endif

        private static bool _initialized = false;
        private static bool isAvailable = false;
        private static bool isAvailableChecked = false;

        private static bool enableUniversalConf = true;
        private static RuntimePlatform[] excludeUniversalPlatforms =
        {
            RuntimePlatform.Android,
            RuntimePlatform.WindowsPlayer,
            RuntimePlatform.OSXPlayer,
            RuntimePlatform.IPhonePlayer
        };

        public static bool enableUniversal = UniversalEnabled();

        private static Universal.BhapticsTcpClient _client = new Universal.BhapticsTcpClient();


        private static bool UniversalEnabled()
        {
            if (!enableUniversalConf)
            {
                return false;
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return false;
#else
            foreach (var excludeUniversalPlatform in excludeUniversalPlatforms)
            {
                if (Application.platform == excludeUniversalPlatform)
                {
                    return false;
                }
            }

            return true;
#endif
        }


        public static bool IsBhapticsAvailable(bool isAutoRunPlayer)
        {
            if (isAvailableChecked)
            {
                return isAvailable;
            }

            return IsBhapticsAvailableForce(isAutoRunPlayer);
        }

        public static bool IsBhapticsAvailableForce(bool isAutoRunPlayer)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (android == null)
            {
                BhapticsLogManager.LogErrorFormat("IsBhapticsAvailable() android object not initialized.");
                isAvailable = false;
                return isAvailable;
            }

            android.RefreshPairing();
            isAvailable = android.CheckBhapticsAvailable();
            isAvailableChecked = true;
            return isAvailable;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (!bhaptics_library.isPlayerInstalled())
            {
                isAvailable = false;
                isAvailableChecked = true;
                return isAvailable;
            }

            if (!bhaptics_library.isPlayerRunning() && isAutoRunPlayer)
            {
                BhapticsLogManager.LogFormat("bHaptics Player(PC) is not running, so try launch it.");
                bhaptics_library.launchPlayer(true);
            }
            isAvailable = true;
            isAvailableChecked = true;

            return isAvailable;
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            isAvailable = bhaptics_library.wsIsConnected();
            if (isAvailable)
            {
                isAvailableChecked = true;
            }
            return isAvailable;
#else
            isAvailable = true;
            isAvailableChecked = true;

            return isAvailable;
#endif
        }



        public static bool Initialize(string appId, string apiKey, string json, bool autoRequestBluetoothPermission = true)
        {
            lock (Lock)
            {
                if (_initialized)
                {
                    return false;
                }
                _initialized = true;
            }

            if (enableUniversal)
            {
                _client.Initialize(appId, apiKey, json);
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            BhapticsLogManager.LogFormat("BhapticsLibrary - Initialize() Apple {0} {1}", apiKey, appId);
            return AppleBackend.Initialize(appId, apiKey, json);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android == null)
            {
                BhapticsLogManager.Log("BhapticsLibrary - Initialize ");
                android = new AndroidHaptic();
                android.InitializeWithPermission(appId, apiKey, json, autoRequestBluetoothPermission);
                _initialized = true;
                return true;
            }

            return false;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            if (bhaptics_library.wsIsConnected())
            {
                BhapticsLogManager.Log("BhapticsLibrary - connection already opened");
                //return false;       // NOTE-230117      Temporary comment out for IL2CPP
            }

            BhapticsLogManager.LogFormat("BhapticsLibrary - Initialize() {0} {1}", apiKey, appId);
            return bhaptics_library.registryAndInit(apiKey, appId, json);
#else
            return false;
#endif
        }

        public static void Destroy()
        {
            if (enableUniversal)
            {
                _client.Destroy();
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            AppleBackend.StopAll();
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                android.Dispose();
                android = null;
            }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            BhapticsLogManager.LogFormat("Destroy()");
            bhaptics_library.wsClose();
#endif

            _initialized = false;
        }

        public static bool IsConnect(PositionType type)
        {
            if (!isAvailable)
            {
                return false;
            }

            return GetConnectedDevices(type).Count > 0;
        }

        public static int PlayParam(string eventId, float intensity = 1.0f, float duration = 1.0f, float angleX = 0.0f, float offsetY = 0.0f, int requestId = -1)
        {
            return Play(eventId, 0, intensity, duration, angleX, offsetY, requestId);
        }

        public static int PlayAngle(string eventId, float angleX, float offsetY)
        {
            return PlayParam(eventId, 1.0f, 1.0f, angleX, offsetY);
        }


        public static int Play(string eventId, int startMillis = 0, float intensity = 1f, float duration = 1.0f, float angleX = 0.0f, float offsetY = 0.0f, int requestId = -1)
        {
            if (!isAvailable)
            {
                return -1;
            }

            if (eventId == null || eventId.Equals(string.Empty))
            {
                return -1;
            }

            if (startMillis < 0)
            {
                return -1;
            }

            if (requestId < 0)
            {
                requestId = UnityEngine.Random.Range(1, int.MaxValue);
            }

            if (enableUniversal)
            {
                int result = _client.Play(eventId, requestId, startMillis, intensity, duration, angleX, offsetY);

                // In the Editor(universal test mode), fall through so the native path also plays.
                if (!Application.isEditor)
                {
                    return result;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.Play(eventId, requestId, startMillis, intensity, duration, angleX, offsetY);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.Play(eventId, requestId, startMillis, intensity, duration, angleX, offsetY);
            }

            return -1;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.playWithStartTime(eventId, requestId, startMillis, intensity, duration, angleX, offsetY);
#else
            return -1;
#endif
        }

        public static int PlayLoop(string eventId, float intensity = 1.0f, float duration = 1.0f, float angleX = 0.0f, float offsetY = 0.0f, int interval = 200, int maxCount = 999999)
        {
            if (!isAvailable)
            {
                return -1;
            }

            if (eventId == null || eventId.Equals(string.Empty))
            {
                return -1;
            }

            int requestId = UnityEngine.Random.Range(1, int.MaxValue);

            if (enableUniversal)
            {
                int result = _client.PlayLoop(eventId, requestId, intensity, duration, angleX, offsetY, interval, maxCount);

                if (!Application.isEditor)
                {
                    return result;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.PlayLoop(eventId, intensity, duration, angleX, offsetY, interval, maxCount);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.PlayLoop(eventId, requestId, intensity, duration, angleX, offsetY, interval, maxCount);
            }

            return -1;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.playLoop(eventId, requestId, intensity, duration, angleX, offsetY, interval, maxCount);
#else
            return -1;
#endif
        }

        public static int PlayLoopOnly(string eventId, int interval = 200, int maxCount = 999999)
        {
            return PlayLoop(eventId, 1.0f, 1.0f, 0.0f, 0.0f, interval, maxCount);
        }

        public static int PlayMotors(int position, int[] motors, int durationMillis)
        {
            if (!isAvailable)
            {
                return -1;
            }

            int requestId = UnityEngine.Random.Range(1, int.MaxValue);

            if (enableUniversal)
            {
                int result = _client.PlayMotors(position, requestId, motors, durationMillis);

                if (!Application.isEditor)
                {
                    return result;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.PlayMotors(position, motors, durationMillis);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.PlayMotors(position, motors, durationMillis);
            }

            return -1;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.playDot(requestId, position, durationMillis, motors, motors.Length);
#else
            return -1;
#endif
        }

        public static int PlaySingleMotor(PositionType position, int motorNumber, int intensity, int durationMillis)
        {
            int[] devices;
            switch (position)
            {
                case PositionType.Vest: devices = new int[32]; break;
                case PositionType.ForearmL: devices = new int[3]; break;
                case PositionType.ForearmR: devices = new int[3]; break;
                case PositionType.Head: devices = new int[4]; break;
                case PositionType.HandL: devices = new int[3]; break;
                case PositionType.HandR: devices = new int[3]; break;
                case PositionType.FootL: devices = new int[3]; break;
                case PositionType.FootR: devices = new int[3]; break;
                case PositionType.GloveL: devices = new int[8]; break;
                case PositionType.GloveR: devices = new int[8]; break;

                default: Debug.LogError($"Invalid position type."); return -1;
            }
            devices[motorNumber] = intensity;

            return PlayMotors((int)position, devices, durationMillis);
        }

        public static int PlayWaveform(PositionType positionType, int[] motorValues, GlovePlayTime[] playTimeValues, GloveShapeValue[] shapeValues, int frequency = 80, int repeatCount = 0)
        {
            if (!isAvailable)
            {
                return -1;
            }

            // DK2 = 6 motors, DK3 = 8 motors
            int motorLen = motorValues.Length;
            if ((motorLen != 6 && motorLen != 8) || playTimeValues.Length != motorLen || shapeValues.Length != motorLen)
            {
                BhapticsLogManager.LogError("[bHaptics] BhapticsLibrary - PlayWaveform() 'motorValues, playTimeValues, shapeValues' require 6 (DK2) or 8 (DK3) values each, all the same length.");
                return -1;
            }

            for (int i = 0; i < 8; i++)
            {
                WaveformMotors[i]    = i < motorLen ? motorValues[i]         : 0;
                WaveformPlayTimes[i] = i < motorLen ? (int)playTimeValues[i] : 0;
                WaveformShapes[i]    = i < motorLen ? (int)shapeValues[i]    : 0;
            }

            int requestId = UnityEngine.Random.Range(1, int.MaxValue);

            if (enableUniversal)
            {
                int result = _client.PlayWaveform((int)positionType, requestId, WaveformMotors, WaveformPlayTimes, WaveformShapes, frequency, repeatCount);

                if (!Application.isEditor)
                {
                    return result;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.PlayWaveform((int)positionType, WaveformMotors, WaveformPlayTimes, WaveformShapes, motorLen, frequency, repeatCount);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.PlayGloveDK3((int)positionType, WaveformMotors, WaveformPlayTimes, WaveformShapes, frequency, repeatCount);
            }

            return -1;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.playWaveformDk3(requestId, (int)positionType, WaveformMotors, WaveformPlayTimes, WaveformShapes, frequency, repeatCount, 8);
#else
            return -1;
#endif
        }

        public static int PlayPath(int position, float[] xValues, float[] yValues, int[] intensityValues, int duration)
        {
            if (!isAvailable)
            {
                return -1;
            }

            int requestId = UnityEngine.Random.Range(1, int.MaxValue);

            if (enableUniversal)
            {
                int result = _client.PlayPath(position, requestId, xValues, yValues, intensityValues, duration);

                if (!Application.isEditor)
                {
                    return result;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.PlayPath(position, xValues, yValues, intensityValues, duration);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.PlayPath(position, xValues, yValues, intensityValues, duration);
            }

            return -1;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.playPath(requestId, position, duration, xValues, yValues, intensityValues, xValues.Count());
#else
            return -1;
#endif
        }

        public static void PauseByEventId(string eventId)
        {
            if (!isAvailable)
            {
                return;
            }

            if (eventId == null || eventId.Equals(string.Empty))
            {
                return;
            }

            if (enableUniversal)
            {
                _client.PausePlay(eventId);

                if (!Application.isEditor)
                {
                    return;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            AppleBackend.PauseByEventId(eventId);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                android.Pause(eventId);
            }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            bhaptics_library.pause(eventId);
#endif
        }

        public static void ResumeByEventId(string eventId)
        {
            if (!isAvailable)
            {
                return;
            }

            if (eventId == null || eventId.Equals(string.Empty))
            {
                return;
            }

            if (enableUniversal)
            {
                _client.ResumePlay(eventId);

                if (!Application.isEditor)
                {
                    return;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            AppleBackend.ResumeByEventId(eventId);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                android.Resume(eventId);
            }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            bhaptics_library.resume(eventId);
#endif
        }

        public static bool StopByEventId(string eventId)
        {
            if (!isAvailable)
            {
                return false;
            }

            if (enableUniversal)
            {
                _client.StopByEventId(eventId);

                if (!Application.isEditor)
                {
                    return true;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.StopByEventId(eventId);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.StopByEventId(eventId);
            }

            return false;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.stopByEventId(eventId);
#else
            return false;
#endif
        }

        public static bool StopInt(int requestId)
        {
            if (!isAvailable)
            {
                return false;
            }

            if (enableUniversal)
            {
                _client.StopByRequestId(requestId);

                if (!Application.isEditor)
                {
                    return true;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.StopByRequestId(requestId);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.StopByRequestId(requestId);
            }

            return false;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.stop(requestId);
#else
            return false;
#endif
        }

        public static bool StopAll()
        {
            if (!isAvailable)
            {
                return false;
            }

            if (enableUniversal)
            {
                _client.StopAll();

                if (!Application.isEditor)
                {
                    return true;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.StopAll();
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.Stop();
            }

            return false;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.stopAll();
#else
            return false;
#endif
        }

        public static bool IsPlaying()
        {
            if (!isAvailable)
            {
                return false;
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.IsPlaying();
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.IsPlaying();
            }

            return false;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.isPlaying();
#else
            return false;
#endif
        }

        public static bool IsPlayingByEventId(string eventId)
        {
            if (!isAvailable)
            {
                return false;
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.IsPlayingByEventId(eventId);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.IsPlayingByEventId(eventId);
            }

            return false;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.isPlayingByEventId(eventId);
#else
            return false;
#endif
        }

        public static bool IsPlayingByRequestId(int requestId)
        {
            if (!isAvailable)
            {
                return false;
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return AppleBackend.IsPlayingByRequestId(requestId);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.IsPlayingByRequestId(requestId);
            }

            return false;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.isPlayingByRequestId(requestId);
#else
            return false;
#endif
        }

        public static List<HapticDevice> GetDevices()
        {
            if (!isAvailable)
            {
                return EmptyDevices;
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            return BhapticsAppleDevices.GetDevices();
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                return android.GetDevices();
            }

            return EmptyDevices;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return bhaptics_library.GetDevices();
#else
            if (enableUniversal)
            {
                return _client.GetDevices();
            }

            return EmptyDevices;
#endif
        }

        public static List<HapticDevice> GetConnectedDevices(PositionType pos)
        {
            if (!isAvailable)
            {
                return EmptyDevices;
            }

            var pairedDeviceList = new List<HapticDevice>();
            var devices = GetDevices();
            foreach (var device in devices)
            {
                if (device.IsPaired && device.Position == pos && device.IsConnected)
                {
                    pairedDeviceList.Add(device);
                }
            }

            return pairedDeviceList;
        }

        public static List<HapticDevice> GetPairedDevices(PositionType pos)
        {
            if (!isAvailable)
            {
                return EmptyDevices;
            }

            var res = new List<HapticDevice>();
            var devices = GetDevices();
            foreach (var device in devices)
            {
                if (device.IsPaired && device.Position == pos)
                {
                    res.Add(device);
                }
            }

            return res;
        }

        public static void Ping(PositionType pos)
        {
            if (!isAvailable)
            {
                return;
            }

            var currentDevices = GetConnectedDevices(pos);

            foreach (var device in currentDevices)
            {
                Ping(device);
            }
        }

        public static void Ping(HapticDevice targetDevice)
        {
            if (!isAvailable)
            {
                return;
            }

            if (enableUniversal)
            {
                _client.Ping(targetDevice.Address);

                if (!Application.isEditor)
                {
                    return;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            AppleBackend.Ping(targetDevice.Address);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                android.Ping(targetDevice.Address);
            }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            bhaptics_library.ping(targetDevice.Address);
#endif
        }

        public static void PingAll()
        {
            if (!isAvailable)
            {
                return;
            }

            if (enableUniversal)
            {
                _client.PingAll();

                if (!Application.isEditor)
                {
                    return;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            AppleBackend.PingAll();
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                android.PingAll();
            }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            bhaptics_library.pingAll();
#endif
        }

        public static void TogglePosition(HapticDevice targetDevice)
        {
            if (!isAvailable)
            {
                return;
            }

            if (enableUniversal)
            {
                _client.TogglePosition(targetDevice.Address);

                if (!Application.isEditor)
                {
                    return;
                }
            }

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            // TODO: TogglePosition not yet supported on iOS/visionOS (no matching native export).
            BhapticsLogManager.Log("[bHaptics] TODO: TogglePosition() is not supported on iOS/visionOS yet.");
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (android != null)
            {
                android.TogglePosition(targetDevice.Address);
            }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            bhaptics_library.swapPosition(targetDevice.Address);
#endif
        }

        public static void OnApplicationFocus()
        {
            IsBhapticsAvailableForce(false);
        }

        public static void OnApplicationPause()
        {
            StopAll();
        }

        public static void OnApplicationQuit()
        {
            Destroy();
        }
    }
}
