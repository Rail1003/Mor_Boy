using System;
using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Каталог кораблей: из него игрок выбирает свой корабль, а союзники, вражеская эскадра и пришельцы
    /// берутся случайно. Ассет правится в инспекторе — названия, состав; заполняется сборщиками моделей
    /// («Морской бой → Собрать корабли флота» / «… инопланетные корабли»).
    /// </summary>
    [CreateAssetMenu(fileName = "ShipCatalog", menuName = "Морской бой/Каталог кораблей")]
    public class ShipCatalog : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("Название на мониторах и в меню.")]
            public string title;
            [Tooltip("Префаб модели с разметкой (BridgeAnchor, Turret*… у земных; Emitter у пришельцев).")]
            public GameObject prefab;
        }

        [Tooltip("Земные корабли: флот игрока и вражеская эскадра в «Битве людей».")]
        public List<Entry> earth = new List<Entry>();
        [Tooltip("Инопланетные корабли: во «Вторжении» и как финальный босс.")]
        public List<Entry> aliens = new List<Entry>();

        public Entry FindEarth(string prefabName)
        {
            foreach (var e in earth)
                if (e != null && e.prefab != null && e.prefab.name == prefabName) return e;
            return null;
        }

        public Entry RandomEarth(ICollection<Entry> avoid) { return Pick(earth, avoid); }
        public Entry RandomAlien(ICollection<Entry> avoid) { return Pick(aliens, avoid); }

        /// <summary>Случайный корабль, по возможности не из avoid — чтобы в бою было разнообразие.</summary>
        static Entry Pick(List<Entry> list, ICollection<Entry> avoid)
        {
            var fresh = new List<Entry>();
            var any = new List<Entry>();
            foreach (var e in list)
            {
                if (e == null || e.prefab == null) continue;
                any.Add(e);
                if (avoid == null || !avoid.Contains(e)) fresh.Add(e);
            }
            var from = fresh.Count > 0 ? fresh : any;
            return from.Count > 0 ? from[UnityEngine.Random.Range(0, from.Count)] : null;
        }
    }
}
