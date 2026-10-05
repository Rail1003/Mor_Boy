#if MORSKOY_OPENXR
using System;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Включает OpenXR для ПК (Quest Link / Air Link) и для Android (Quest 3 без компьютера)
    /// и профили контроллеров Touch / Touch Plus, под которые написаны привязки в ShipInput.
    /// Срабатывает один раз сам после установки пакета; повторно — из меню «Морской бой → Настроить OpenXR».
    /// </summary>
    public static class OpenXRSetup
    {
        const string LoaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";
        const string SettingsFolder = "Assets/XR";

        static readonly string[] ControllerProfiles = { "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile" };
        const string QuestFeature = "MetaQuestFeature";

        [InitializeOnLoadMethod]
        static void AutoSetupOnce()
        {
            string key = "MorskoyBoy.OpenXRSetup.Done." + Application.dataPath;
            if (EditorPrefs.GetBool(key)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) { AutoSetupOnce(); return; }
                EditorPrefs.SetBool(key, true);
                Setup();
            };
        }

        [MenuItem("Tools/Morskoy Boy/Setup OpenXR")]
        public static void SetupFromTools() { Setup(); }

        [MenuItem("Морской бой/Настроить OpenXR")]
        public static void Setup()
        {
            var perTarget = GetOrCreatePerTargetSettings();
            Configure(perTarget, BuildTargetGroup.Standalone, false);
            Configure(perTarget, BuildTargetGroup.Android, true);
            AssetDatabase.SaveAssets();
            Debug.Log("Морской бой: OpenXR включён для ПК и Android, профили контроллеров Quest добавлены.");
        }

        static XRGeneralSettingsPerBuildTarget GetOrCreatePerTargetSettings()
        {
            XRGeneralSettingsPerBuildTarget settings;
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out settings);
            if (settings != null) return settings;

            if (!AssetDatabase.IsValidFolder(SettingsFolder)) AssetDatabase.CreateFolder("Assets", "XR");
            settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings, SettingsFolder + "/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            return settings;
        }

        static void Configure(XRGeneralSettingsPerBuildTarget perTarget, BuildTargetGroup group, bool quest)
        {
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

            var general = perTarget.SettingsForBuildTarget(group);
            general.InitManagerOnStart = true;
            if (!XRPackageMetadataStore.AssignLoader(general.AssignedSettings, LoaderType, group))
                Debug.LogWarning("Морской бой: не удалось включить OpenXR для " + group + ".");
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(general.AssignedSettings);

            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (openxr == null) return;
            foreach (var feature in openxr.GetFeatures())
            {
                string name = feature.GetType().Name;
                if (Array.IndexOf(ControllerProfiles, name) >= 0 || (quest && name == QuestFeature))
                {
                    feature.enabled = true;
                    EditorUtility.SetDirty(feature);
                }
            }
            EditorUtility.SetDirty(openxr);
        }
    }
}
#endif
