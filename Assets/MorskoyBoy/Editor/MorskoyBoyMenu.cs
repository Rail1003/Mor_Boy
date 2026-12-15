#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace MorskoyBoy.EditorTools
{
    public static class MorskoyBoyMenu
    {
        [MenuItem("Tools/Morskoy Boy/Build Scene")]
        public static void BuildSceneFromTools() { SceneBuilder.Build(); }

        [MenuItem("Морской бой/Собрать сцену")]
        public static void BuildScene() { SceneBuilder.Build(); }

        [MenuItem("Морской бой/Собрать всё", false, 0)]
        public static void BuildAll()
        {
            Debug.Log(FleetBuilder.Build());
            Debug.Log(AlienModelsBuilder.Build());
            Debug.Log(FxBuilder.Build());
            Debug.Log(CatalogBuilder.Refresh());
            SceneBuilder.Build();
        }
    }
}
#endif
