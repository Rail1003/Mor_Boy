#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Меню редактора «Морской бой». Создаёт сцену с единственным объектом Bootstrap —
    /// остальное игра собирает кодом при запуске.
    /// </summary>
    public static class MorskoyBoyMenu
    {
        const string ScenePath = "Assets/MorskoyBoy/Scenes/Battle.unity";

        // Тот же пункт продублирован в стандартном меню Tools — на случай, если своё меню не видно.
        [MenuItem("Tools/Morskoy Boy/Create Scene")]
        public static void CreateSceneFromTools() { CreateScene(); }

        [MenuItem("Морской бой/Создать сцену")]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("MorskoyBoy Bootstrap");
            go.AddComponent<Bootstrap>();

            // Папки создаются, даже если скрипты положили не в Assets/MorskoyBoy.
            if (!AssetDatabase.IsValidFolder("Assets/MorskoyBoy"))
                AssetDatabase.CreateFolder("Assets", "MorskoyBoy");
            if (!AssetDatabase.IsValidFolder("Assets/MorskoyBoy/Scenes"))
                AssetDatabase.CreateFolder("Assets/MorskoyBoy", "Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            // Сцена — первой в списке сборки.
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log("Морской бой: сцена создана — " + ScenePath + ". Нажмите Play.");
        }
    }
}
#endif
