#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Каталог кораблей (Data/ShipCatalog.asset) по префабам Resources/Ships: с BridgeAnchor — земной корабль,
    /// с Emitter — пришелец. Уже заданные в инспекторе названия и удалённые вручную корабли не трогаются:
    /// добавляются только новые префабы.
    /// </summary>
    public static class CatalogBuilder
    {
        public const string CatalogPath = "Assets/MorskoyBoy/Data/ShipCatalog.asset";
        const string ShipsDir = "Assets/MorskoyBoy/Resources/Ships";

        static readonly Dictionary<string, string> Titles = new Dictionary<string, string>
        {
            { "Richelieu", "Ришельё" }, { "Ticonderoga", "Тикондерога" }, { "Kotor", "Котор" },
            { "ArleighBurke", "Арли Бёрк" }, { "Kirov", "Киров" }, { "AdmiralGorshkov", "Адмирал Горшков" },
            { "SW_Battleship", "Линкор" }, { "SW_Cruiser", "Крейсер" }, { "SW_Destroyer", "Эсминец" },
            { "SW_Frigate", "Фрегат" }, { "SW_Corvette", "Корвет" }, { "Poseidon", "Посейдон" },
        };

        [MenuItem("Морской бой/Обновить каталог кораблей")]
        public static void RefreshMenu() { Debug.Log(Refresh()); }

        public static ShipCatalog Load()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ShipCatalog>(CatalogPath);
            if (catalog == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
                catalog = ScriptableObject.CreateInstance<ShipCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            return catalog;
        }

        public static string Refresh()
        {
            var catalog = Load();
            int added = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { ShipsDir }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab == null) continue;
                List<ShipCatalog.Entry> list = null;
                if (prefab.transform.Find("BridgeAnchor") != null) list = catalog.earth;
                else if (prefab.transform.Find("Emitter") != null) list = catalog.aliens;
                if (list == null || list.Exists(e => e != null && e.prefab == prefab)) continue;
                list.Add(new ShipCatalog.Entry { title = TitleFor(prefab.name), prefab = prefab });
                added++;
            }
            catalog.earth.RemoveAll(e => e == null || e.prefab == null);
            catalog.aliens.RemoveAll(e => e == null || e.prefab == null);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return "Каталог кораблей: земных " + catalog.earth.Count + ", пришельцев " + catalog.aliens.Count + " (новых " + added + ") — " + CatalogPath;
        }

        static string TitleFor(string id)
        {
            string t;
            if (Titles.TryGetValue(id, out t)) return t;
            return id.StartsWith("Alien_") ? id.Substring("Alien_".Length) : id;
        }
    }
}
#endif
