using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;

namespace Bhaptics.SDK2.Glove
{
    public class BhapticsPhysicsGlove : MonoBehaviour
    {
        private const float MotorIntensityCorrectionWithDecay = 0.8f;
        private const float MotorIntensityCorrectionWithoutDecay = 0.5f;
        private int[] leftPreviousMotorValues = new int[] { 0, 0, 0, 0, 0, 0, 0, 0 };
        private int[] rightPreviousMotorValues = new int[] { 0, 0, 0, 0, 0, 0, 0, 0 };

        private static  BhapticsPhysicsGlove instance;
        public static BhapticsPhysicsGlove Instance 
        {
            get
            {
                return instance;
            }
        }

        [Header("Settings")]
        [SerializeField] private BhapticsPhysicsGloveSettings hapticSettings;
        public BhapticsPhysicsGloveSettings HapticSettings 
        {
            get 
            {
                return hapticSettings;
            }
            set 
            {
                hapticSettings = value;
            }
        }
        private Dictionary<string, float> lastEvent = new Dictionary<string, float>();


        public float HapticVolume = 1f;

        private void Awake()
        {
            if (instance == null)
            {
                instance = this;
                DontDestroyOnLoad(this);
            }
            if (hapticSettings == null)
            {
                Debug.LogError("GloveHapticSettings is not assigned.");
            }
        }

        public void ChangeHapticMode(BhapticsPhysicsGloveSettings.HapticMode mode)
        {
            hapticSettings.hapticMode = mode;
        }

        private void PlayHaptic(PositionType position, int fingerIndex, float intensity)
        {
            var currentTime = Time.time * 1000;
            var key = $"{position}_{fingerIndex}".ToLower();

            if (!lastEvent.ContainsKey(key))
            {
                lastEvent[key] = -1;
            }

            var diff = currentTime - lastEvent[key];
            if (diff < 50)
            {
                return;
            }

            var dots = new int[8] { 0, 0, 0, 0, 0, 0, 0, 0 };
            dots[fingerIndex] = Mathf.RoundToInt(intensity * HapticVolume);

            if (position == PositionType.GloveL)
            {
                BhapticsLibrary.PlayMotors((int)PositionType.GloveL, dots, 100);
            }
            else if (position == PositionType.GloveR)
            {
                BhapticsLibrary.PlayMotors((int)PositionType.GloveR, dots, 100);
            }

            lastEvent[key] = currentTime;
        }

        #region EnterHaptic
        public void SendEnterHaptic(bool isLeft, int fingerIndex)
        {
            SendEnterHaptic(isLeft, fingerIndex, hapticSettings.velocityChangeMax * Vector3.forward);
        }
        public void SendEnterHaptic(bool isLeft, int fingerIndex, Collision collision)
        {
            SendEnterHaptic(isLeft, fingerIndex, collision.relativeVelocity);
        }

        public void SendEnterHaptic(bool isLeft, int fingerIndex, Vector3 velocity)
        {
            SendEnterHaptic(isLeft ? PositionType.GloveL : PositionType.GloveR, fingerIndex, velocity);
        }

        public void SendEnterHaptic(PositionType position, int fingerIndex)
        {
            SendEnterHaptic(position, fingerIndex, hapticSettings.velocityChangeMax * Vector3.forward);
        }

        public void SendEnterHaptic(PositionType position, int fingerIndex, Collision collision)
        {
            SendEnterHaptic(position, fingerIndex, collision.relativeVelocity);
        }

        public void SendEnterHaptic(PositionType position, int fingerIndex, Vector3 velocity)
        {
            float motorValue = 0f;

            switch (hapticSettings.hapticMode)
            {
                case BhapticsPhysicsGloveSettings.HapticMode.Mode1:
                case BhapticsPhysicsGloveSettings.HapticMode.Mode2:

                    Vector3 onEnterFingerVel = velocity;
                    motorValue = ((hapticSettings.motorIntensityMax - hapticSettings.motorIntensityMin) * (onEnterFingerVel.magnitude - hapticSettings.velocityChangeMin)) / (hapticSettings.velocityChangeMax - hapticSettings.velocityChangeMin) + hapticSettings.motorIntensityMin;
                    motorValue = Mathf.Clamp(motorValue, hapticSettings.motorIntensityMin, hapticSettings.motorIntensityMax * MotorIntensityCorrectionWithDecay);

                    break;

                case BhapticsPhysicsGloveSettings.HapticMode.Mode3:
                case BhapticsPhysicsGloveSettings.HapticMode.Mode4:

                    motorValue = hapticSettings.motorIntensityMax * MotorIntensityCorrectionWithoutDecay;

                    break;
            }

            var targetMotorValues = (position == PositionType.GloveL) ? leftPreviousMotorValues : rightPreviousMotorValues;
            targetMotorValues[fingerIndex] = (int)motorValue;
            PlayHaptic(position, fingerIndex, motorValue);
        }
        #endregion

        #region StayHaptic
        public void SendStayHaptic(bool isLeft, int fingerIndex)
        {
            SendStayHaptic(isLeft, fingerIndex, this.transform, this.transform);
        }

        public void SendStayHaptic(bool isLeft, int fingerIndex, Transform slaveTransform, Transform masterTransform)
        {
            SendStayHaptic(isLeft ? PositionType.GloveL : PositionType.GloveR, fingerIndex, slaveTransform, masterTransform);
        }

        public void SendStayHaptic(PositionType position, int fingerIndex)
        {
            SendStayHaptic(position, fingerIndex, this.transform, this.transform);
        }

        public void SendStayHaptic(PositionType position, int fingerIndex, Transform slaveTransform, Transform masterTransform)
        {
            float motorValue = 0;
            var targetMotorValues = (position == PositionType.GloveL) ? leftPreviousMotorValues : rightPreviousMotorValues;
            
            switch (hapticSettings.hapticMode)
            {
                case BhapticsPhysicsGloveSettings.HapticMode.Mode1:
                    motorValue = Mathf.Max(targetMotorValues[fingerIndex] * Mathf.Pow(hapticSettings.decayRate, Time.fixedDeltaTime / hapticSettings.decayDelay), ((hapticSettings.motorIntensityMax - hapticSettings.motorIntensityMin) * Mathf.Pow((slaveTransform.position - masterTransform.position).magnitude, 2)) / Mathf.Pow(hapticSettings.masterSlaveDistanceMax / 100f, 2) + hapticSettings.motorIntensityMin);
                    motorValue = Mathf.Clamp(motorValue, hapticSettings.motorIntensityMin, hapticSettings.motorIntensityMax);

                    break;
                case BhapticsPhysicsGloveSettings.HapticMode.Mode2:

                    motorValue = Mathf.Max(targetMotorValues[fingerIndex] * Mathf.Pow(hapticSettings.decayRate, Time.fixedDeltaTime / hapticSettings.decayDelay), hapticSettings.motorIntensityMin);
                    motorValue = Mathf.Clamp(motorValue, hapticSettings.motorIntensityMin, hapticSettings.motorIntensityMax);

                    break;
                case BhapticsPhysicsGloveSettings.HapticMode.Mode3:

                    motorValue = hapticSettings.motorIntensityMin;

                    break;
                case BhapticsPhysicsGloveSettings.HapticMode.Mode4:

                    motorValue = 0;

                    break;
            }

            targetMotorValues[fingerIndex] = (int)motorValue;
            PlayHaptic(position, fingerIndex, motorValue);
        }

        public void SendStayHaptic(bool isLeft, int fingerIndex, float relativeDistance)
        {
            SendStayHaptic(isLeft ? PositionType.GloveL : PositionType.GloveR, fingerIndex, relativeDistance);
        }

        public void SendStayHaptic(PositionType position, int fingerIndex, float relativeDistance)
        {
            float motorValue = 0;
            var targetMotorValues = (position == PositionType.GloveL) ? leftPreviousMotorValues : rightPreviousMotorValues;
                        
            switch (hapticSettings.hapticMode)
            {
                case BhapticsPhysicsGloveSettings.HapticMode.Mode1:

                    motorValue = Mathf.Max(targetMotorValues[fingerIndex] * Mathf.Pow(hapticSettings.decayRate, Time.fixedDeltaTime / hapticSettings.decayDelay), (hapticSettings.motorIntensityMax - hapticSettings.motorIntensityMin) * Mathf.Pow(relativeDistance, 2) / Mathf.Pow(hapticSettings.masterSlaveDistanceMax / 100f, 2) + hapticSettings.motorIntensityMin);
                    motorValue = Mathf.Clamp(motorValue, hapticSettings.motorIntensityMin, hapticSettings.motorIntensityMax);

                    break;

                case BhapticsPhysicsGloveSettings.HapticMode.Mode2:

                    motorValue = Mathf.Max(targetMotorValues[fingerIndex] * Mathf.Pow(hapticSettings.decayRate, Time.fixedDeltaTime / hapticSettings.decayDelay), hapticSettings.motorIntensityMin);
                    motorValue = Mathf.Clamp(motorValue, hapticSettings.motorIntensityMin, hapticSettings.motorIntensityMax);

                    break;

                case BhapticsPhysicsGloveSettings.HapticMode.Mode3:

                    motorValue = hapticSettings.motorIntensityMin;

                    break;

                case BhapticsPhysicsGloveSettings.HapticMode.Mode4:

                    motorValue = 0;

                    break;
            }

            targetMotorValues[fingerIndex] = (int)motorValue;
            PlayHaptic(position, fingerIndex, motorValue);
        }
        #endregion

        #region ExitHaptic

        public void SendExitHaptic(bool isLeft, int fingerIndex)
        {
            SendExitHaptic(isLeft ? PositionType.GloveL : PositionType.GloveR, fingerIndex);
        }

        public void SendExitHaptic(PositionType position, int fingerIndex)
        {
            float motorValue = 0f;

            switch (hapticSettings.hapticMode)
            {
                case BhapticsPhysicsGloveSettings.HapticMode.Mode1:
                case BhapticsPhysicsGloveSettings.HapticMode.Mode2:
                case BhapticsPhysicsGloveSettings.HapticMode.Mode3:

                    motorValue = 0;

                    break;

                case BhapticsPhysicsGloveSettings.HapticMode.Mode4:

                    motorValue = hapticSettings.motorIntensityMin;

                    break;
            }

            var targetMotorValues = (position == PositionType.GloveL) ? leftPreviousMotorValues : rightPreviousMotorValues;
            targetMotorValues[fingerIndex] = 0;
            PlayHaptic(position, fingerIndex, motorValue);
        }
        #endregion
    }

}