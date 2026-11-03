#if UNITY_EDITOR
using UnityEditor;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Меню редактора «Морской бой». «Собрать сцену» строит сцену боя из кода со всеми объектами —
    /// дальше она правится прямо в редакторе (см. SceneBuilder).
    /// </summary>
    public static class MorskoyBoyMenu
    {
        // Тот же пункт продублирован в стандартном меню Tools — на случай, если своё меню не видно.
        [MenuItem("Tools/Morskoy Boy/Build Scene")]
        public static void BuildSceneFromTools() { SceneBuilder.Build(); }

        [MenuItem("Морской бой/Собрать сцену")]
        public static void BuildScene() { SceneBuilder.Build(); }
    }
}
#endif
