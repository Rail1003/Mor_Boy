#if UNITY_EDITOR
using System;
using System.IO;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.UnityLinker;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorskoyBoy.EditorTools
{
    public sealed class BhapticsSetup : IUnityLinkerProcessor
    {
        const string PrefabName = "[bhaptics]";
        const string PrefabPath = "Assets/Bhaptics/SDK2/Prefabs/[bhaptics].prefab";

        [MenuItem("Морской бой/bHaptics/Добавить префаб SDK2 в сцену")]
        static void AddPrefabToBattle()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != SceneBuilder.ScenePath)
            {
                Debug.LogWarning("bHaptics: откройте сцену Battle и повторите команду.");
                return;
            }

            GameObject root = EnsurePrefab(scene);
            if (root == null)
            {
                Debug.LogWarning("bHaptics: импортируйте bHaptics Haptic Plugin из Unity Asset Store.");
                return;
            }

            Selection.activeGameObject = root;
            Debug.Log("bHaptics: префаб SDK2 есть в сцене Battle. Сохраните сцену после добавления.", root);
        }

        internal static GameObject EnsurePrefab(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(root);
                if (string.Equals(root.name, PrefabName, StringComparison.OrdinalIgnoreCase) ||
                    (source != null && string.Equals(source.name, PrefabName, StringComparison.OrdinalIgnoreCase)))
                    return root;
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return null;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            foreach (MonoBehaviour behaviour in instance.GetComponents<MonoBehaviour>())
            {
                if (behaviour == null || behaviour.GetType().FullName != "Bhaptics.SDK2.BhapticsSDK2") continue;
                var settings = new SerializedObject(behaviour);
                var autoRun = settings.FindProperty("autoRunBhapticsPlayer");
                if (autoRun == null) continue;
                autoRun.boolValue = true;
                settings.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(behaviour);
            }
            Undo.RegisterCreatedObjectUndo(instance, "Добавить bHaptics SDK2");
            EditorSceneManager.MarkSceneDirty(scene);
            return instance;
        }

        // SDK2 ставится отдельно. Сохраняем отражаемые методы в сборке, когда SDK импортирован.
        public int callbackOrder => 0;

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            var linker = new XElement("linker");
            Type library = BhapticsAdapter.FindLibrary();
            if (library != null)
            {
                linker.Add(new XElement("assembly", new XAttribute("fullname", library.Assembly.GetName().Name),
                    new XAttribute("ignoreIfMissing", "1"),
                    new XElement("type", new XAttribute("fullname", library.FullName), new XAttribute("preserve", "methods"))));
            }

            // Unity ожидает путь даже в проекте, где SDK ещё не установлен.
            string path = Path.GetFullPath("Temp/MorskoyBoy-Bhaptics-link.xml");
            linker.Save(path);
            return path;
        }
    }
}
#endif
