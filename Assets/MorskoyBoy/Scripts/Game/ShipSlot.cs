using UnityEngine;

namespace MorskoyBoy
{
    public enum SlotKind { Player, Ally, Boss, Alien, Enemy }

    /// <summary>
    /// Точка расстановки в начале боя: здесь появится корабль, носом по оси Z точки.
    /// В редакторе рисуется силуэтом (зелёный — флот, красный — вражеская эскадра,
    /// фиолетовый — пришельцы); точки можно двигать и поворачивать прямо в сцене.
    /// </summary>
    public class ShipSlot : MonoBehaviour
    {
        public SlotKind kind = SlotKind.Ally;

        void OnDrawGizmos()
        {
            Color c;
            Vector3 size, center;
            switch (kind)
            {
                case SlotKind.Player: c = new Color(0.3f, 1f, 0.4f); size = new Vector3(22f, 30f, 160f); center = new Vector3(0f, 12f, 0f); break;
                case SlotKind.Ally: c = new Color(0.3f, 0.8f, 0.5f); size = new Vector3(22f, 30f, 160f); center = new Vector3(0f, 12f, 0f); break;
                case SlotKind.Enemy: c = new Color(1f, 0.3f, 0.25f); size = new Vector3(22f, 30f, 160f); center = new Vector3(0f, 12f, 0f); break;
                case SlotKind.Boss: c = new Color(1f, 0.3f, 1f); size = new Vector3(400f, 80f, 440f); center = new Vector3(0f, 100f, 0f); break;
                default: c = new Color(0.8f, 0.4f, 1f); size = new Vector3(180f, 40f, 200f); center = new Vector3(0f, 55f, 0f); break;
            }
            Gizmos.color = c;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
            Gizmos.DrawWireCube(center, size);
            // Стрелка — куда смотрит нос.
            Vector3 tip = center + Vector3.forward * (size.z * 0.5f + 40f);
            Gizmos.DrawLine(center, tip);
            Gizmos.DrawLine(tip, tip + new Vector3(-15f, 0f, -25f));
            Gizmos.DrawLine(tip, tip + new Vector3(15f, 0f, -25f));
        }
    }
}
