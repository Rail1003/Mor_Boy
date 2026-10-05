using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace MorskoyBoy
{
    /// <summary>
    /// Точка входа. Достаточно одного пустого объекта с этим компонентом в сцене:
    /// всё остальное (риг, море, мостик, флот, враг, интерфейс) собирается кодом.
    /// Сцену можно создать из меню редактора: «Морской бой → Создать сцену».
    /// </summary>
    public class Bootstrap : MonoBehaviour
    {
        void Awake()
        {
            if (GameManager.I == null) GameManager.Create();
        }
    }
}
