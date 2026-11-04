#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Меню редактора «Морской бой». «Собрать сцену» строит сцену боя из кода — дальше она правится прямо
    /// в редакторе (см. SceneBuilder). «Собрать всё» — по порядку корабли флота, пришельцы, эффекты,
    /// каталог кораблей и сцена.
    /// </summary>
    public static class MorskoyBoyMenu
    {
        // Тот же пункт продублирован в стандартном меню Tools — на случай, если своё меню не видно.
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
