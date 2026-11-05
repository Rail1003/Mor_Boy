#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Корабли флота из скачанных моделей (Models/Fleet — авторы в CREDITS.md, Simple Warships, Admiral Gorshkov) →
    /// готовые к бою префабы Resources/Ships/&lt;id&gt; с той же разметкой, что у Richelieu:
    /// BridgeAnchor, AimPoint, BridgeShell, башни Turret* с Barrels/Muzzle и коллайдеры.
    ///
    /// Модели скачаны в разном виде, поэтому сборка такая:
    ///  • ориентация: нос к +Z, верх к +Y (если модель лежит на боку, вверх ногами или кормой вперёд — разворот);
    ///  • масштаб по реальной длине корабля, днище — на глубину осадки (у модели, срезанной по ватерлинии, — у воды);
    ///  • орудия: если в модели есть отдельные объекты орудий — они становятся поворотными башнями;
    ///    если модель цельная — на палубе ставится точка орудия (в бою стреляет, но ствол не поворачивается);
    ///  • мостик и палуба ищутся по карте высот модели; точку мостика можно задать вручную (Def.bridge).
    /// Для проверки рисуются картинки (сбоку, сверху, вид из кресла) в Logs/FleetPreview.
    /// Меню: «Морской бой → Собрать корабли флота».
    /// </summary>
    public static class FleetBuilder
    {
        const string FleetDir = "Assets/MorskoyBoy/Models/Fleet";
        const string PrefabDir = "Assets/MorskoyBoy/Resources/Ships";
        const string GeneratedDir = FleetDir + "/Generated";   // меши, разрезанные под мостик
        const string PreviewDir = "Logs/FleetPreview";   // вне Assets: картинки для проверки в проект не импортируются

        // Объём рубки относительно пола мостика — как в Bridge.cs (7 × 3 × 6 м).
        static readonly Vector3 RoomMin = new Vector3(-3.7f, -0.3f, -3.0f);
        static readonly Vector3 RoomMax = new Vector3(3.7f, 3.3f, 3.5f);

        /// <summary>Орудие: детали модели (поворачиваются) или точка на палубе.</summary>
        class Gun
        {
            public string[] parts;     // объекты модели — установка целиком (или корпус башни)
            public string[] barrels;   // объекты модели — стволы, качаются по углу возвышения
            public float at = -1f;     // точка на палубе: доля длины от кормы (0) к носу (1)
            public bool aft;           // сектор обстрела — к корме
        }

        static Gun Parts(string part, string barrels = null)
        {
            return new Gun { parts = new[] { part }, barrels = barrels != null ? new[] { barrels } : new string[0] };
        }

        static Gun Deck(float at, bool aft = false) { return new Gun { at = at, aft = aft }; }

        class Def
        {
            public string id, source;
            public float length, draft;          // м, по реальному кораблю
            public string texture;               // одна текстура на всю модель (OBJ без материалов)
            public string texturePrefix;         // текстуры по имени материала: prefix + имя + _BaseColor/_Normal.png
            public Gun[] guns = new Gun[0];
            public bool keepTurrets;             // Simple Warships: башни со стволами уже есть в модели
            public bool autoOrient = true;
            public Vector3? bridge;              // точка мостика вручную (проверено по картинкам); высота — не ниже крыши под рубкой
            public string[] missiles;            // объекты модели — ракетные установки (пуск с переднего конца)
        }

        static readonly Def[] Ships =
        {
            new Def { id = "Ticonderoga", source = FleetDir + "/Ticonderoga/Ticonderoga.fbx", length = 173f, draft = 10.2f,
                texturePrefix = FleetDir + "/Ticonderoga/Textures/ticonderoga_",
                guns = new[] { Parts("MK_45_gun"), Parts("MK_45_gun2") }, bridge = new Vector3(0f, 16f, 30.1f) },
            new Def { id = "Kotor", source = FleetDir + "/Kotor/Kotor-ClassFrigate.fbx", length = 96.7f, draft = 4.2f,
                guns = new[] { Parts("AK726_turret", "AK726_cannons"), Parts("AK230_left_turret", "AK230_left_cannons"),
                               Parts("AK230_left_turret.001", "AK230_left_cannons.001") }, bridge = new Vector3(0f, 7.2f, 5.9f),
                missiles = new[] { "P15_front_left", "P15_front_right", "P15_back_left", "P15_back_right" } },
            // glTF-вариант загрузки Sketchfab. Mk 45 вклеена в корпус, а Mk 38 и CIWS — по нескольку установок
            // в одном меше, поэтому орудия — точки на палубе.
            new Def { id = "ArleighBurke", source = FleetDir + "/ArleighBurke/scene.gltf", length = 154f, draft = 9.3f,
                guns = new[] { Deck(0.8f), Deck(0.27f, true) }, bridge = new Vector3(0f, 16.6f, 22.6f) },
            new Def { id = "Kirov", source = FleetDir + "/Kirov/Kirov.glb", length = 252f, draft = 9.1f,
                guns = new[] { Deck(0.78f), Deck(0.7f), Deck(0.17f, true) } },
            new Def { id = "AdmiralGorshkov", source = "Assets/MorskoyBoy/Models/AdmiralGorshkov/AdmiralGorshkov.obj",
                texture = "Assets/MorskoyBoy/Models/AdmiralGorshkov/AdmiralGorshkov.png",
                length = 135f, draft = 4.5f, guns = new[] { Deck(0.82f), Deck(0.76f) }, bridge = new Vector3(0f, 11.4f, 10.1f) },
            new Def { id = "SW_Battleship", source = "Assets/Simple Warships/Battleship.prefab", length = 230f, draft = 9f, keepTurrets = true, autoOrient = false },
            new Def { id = "SW_Cruiser", source = "Assets/Simple Warships/Cruiser.prefab", length = 185f, draft = 7.5f, keepTurrets = true, autoOrient = false },
            new Def { id = "SW_Destroyer", source = "Assets/Simple Warships/Destroyer.prefab", length = 150f, draft = 6f, keepTurrets = true, autoOrient = false },
            new Def { id = "SW_Frigate", source = "Assets/Simple Warships/Frigate.prefab", length = 130f, draft = 5f, keepTurrets = true, autoOrient = false },
            new Def { id = "SW_Corvette", source = "Assets/Simple Warships/Corvette.prefab", length = 95f, draft = 4f, keepTurrets = true, autoOrient = false },
        };

        [MenuItem("Морской бой/Собрать корабли флота")]
        public static void BuildMenu() { Debug.Log(Build()); }

        public static string Build()
        {
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(PreviewDir);
            var report = new StringBuilder("Корабли флота:");
            foreach (var def in Ships)
            {
                try { report.Append('\n').Append(BuildShip(def)); }
                catch (System.Exception e)
                {
                    report.Append('\n').Append(def.id).Append(": ОШИБКА ").Append(e.Message);
                    Debug.LogException(e);
                }
            }
            AssetDatabase.SaveAssets();
            report.Append('\n').Append(CatalogBuilder.Refresh());
            File.WriteAllText(PreviewDir + "/report.txt", report.ToString(), new UTF8Encoding(false));
            return report.ToString();
        }

        // ---------- один корабль ----------

        static string BuildShip(Def def)
        {
            if (AssetDatabase.LoadMainAssetAtPath(def.source) == null)
                return def.id + ": нет модели " + def.source + " — пропущен";
            SetupImport(def);
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(def.source);
            if (src == null) return def.id + ": " + def.source + " не импортируется как модель (для .glb/.gltf нужен пакет glTFast) — пропущен";

            var log = new StringBuilder(def.id);
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject(def.id);
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var model = PrefabUtility.InstantiatePrefab(src, scene) as GameObject;
                if (model == null)
                {
                    model = Object.Instantiate(src);
                    SceneManager.MoveGameObjectToScene(model, scene);
                }
                // Детали модели переезжают в башни — связь с исходным префабом здесь только мешает.
                if (PrefabUtility.IsPartOfPrefabInstance(model))
                    PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                foreach (var c in model.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
                foreach (var l in model.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);

                if (def.autoOrient) Orient(model.transform, log);
                Bounds b = PointBounds(Points(model.transform));
                model.transform.localScale *= def.length / b.size.z;
                bool waterlineCut = PlaceOnWater(model.transform, def, log);
                b = PointBounds(Points(model.transform));
                log.Append(" размер=").Append(b.size.ToString("F0")).Append(waterlineCut ? " (срезана по ватерлинии)" : "");

                var hm = new HeightMap(model.transform, b);
                float deck = hm.DeckHeight();
                log.Append(" палуба=").Append(deck.ToString("F1"));

                int made = def.keepTurrets ? KeepTurrets(model.transform, log) : MakeGuns(def, root.transform, model.transform, hm, b.size.z, log);
                log.Append(" башен=").Append(made);

                // Рубка игрока стоит на крыше надстройки, а не внутри неё: изнутри модели видны обрезки её стен,
                // а рубка, утопленная в надстройку, сидит слишком низко.
                // Мостик ищется по надстройкам без башен: возвышенная башня — не передняя стенка рубки
                // и не крыша для неё (у линкора рубка иначе встаёт прямо на башню).
                var roofs = new HeightMap(model.transform, b, true);
                Vector3 floor = def.bridge ?? FindBridge(roofs, b.size.z, deck);
                float raised = roofs.RoofUnder(floor, RoomMin, RoomMax) + 0.1f - floor.y;
                if (raised > 0f) floor.y += raised;
                Child(root.transform, "BridgeAnchor", floor, Quaternion.identity);
                Child(root.transform, "AimPoint", new Vector3(0f, deck * 0.6f, 0f), Quaternion.identity);
                var shell = Child(root.transform, "BridgeShell", Vector3.zero, Quaternion.identity);
                int cut = CutBridgeShell(model.transform, shell, floor, GeneratedDir + "/" + def.id);
                log.Append(" мостик=").Append(floor.ToString("F1")).Append(def.bridge.HasValue ? " (точка вручную)" : "")
                   .Append(raised > 0f ? " поднят на крышу на " + raised.ToString("F1") + " м" : "")
                   .Append(" вырезано под мостик треугольников=").Append(cut);

                int launchers = MakeLaunchers(def, root.transform, model.transform, log);
                if (launchers > 0) log.Append(" ракетных установок=").Append(launchers);

                // Коллайдеры: корпус и надстройка коробками (у Simple Warships свои).
                if (model.GetComponentInChildren<Collider>(true) == null) AddColliders(root.transform, hm, b, deck);

                string path = PrefabDir + "/" + def.id + ".prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                RenderPreviews(def.id, prefab);
                log.Append(" → ").Append(path);
                return log.ToString();
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        // ---------- импорт и материалы ----------

        static void SetupImport(Def def)
        {
            var importer = AssetImporter.GetAtPath(def.source) as ModelImporter;
            if (importer == null) return;   // префаб Simple Warships или glTF (свой импортёр)
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;

            if (def.texture != null || def.texturePrefix != null)
            {
                string dir = Path.GetDirectoryName(def.source).Replace('\\', '/');
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath(def.source))
                {
                    var src = a as Material;
                    if (src == null) continue;
                    Material m = def.texture != null
                        ? MakeMaterial(dir + "/" + Path.GetFileNameWithoutExtension(def.source) + ".mat", def.texture, null)
                        : MakeMaterial(dir + "/Materials/" + src.name + ".mat", def.texturePrefix + src.name + "_BaseColor.png", def.texturePrefix + src.name + "_Normal.png");
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), src.name), m);
                }
            }
            importer.SaveAndReimport();
        }

        static Material MakeMaterial(string path, string baseMap, string normalMap)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(baseMap));
            m.SetFloat("_Smoothness", 0.3f);
            m.SetFloat("_Metallic", 0.15f);
            if (normalMap != null && File.Exists(normalMap))
            {
                var ti = AssetImporter.GetAtPath(normalMap) as TextureImporter;
                if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.SaveAndReimport();
                }
                m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalMap));
                m.EnableKeyword("_NORMALMAP");
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------- ориентация, масштаб, вода ----------

        /// <summary>Нос к +Z, верх к +Y. Корабль длиннее, чем высок, а высок — чем широк; корма шире носа.</summary>
        static void Orient(Transform model, StringBuilder log)
        {
            Bounds b = PointBounds(Points(model));
            if (b.size.y > b.size.x && b.size.y > b.size.z)
            {
                model.rotation = Quaternion.Euler(-90f, 0f, 0f) * model.rotation;   // экспорт с осью Z вверх
                log.Append(" [лежала на боку]");
                b = PointBounds(Points(model));
            }
            if (b.size.x > b.size.z)
            {
                model.rotation = Quaternion.Euler(0f, 90f, 0f) * model.rotation;
                b = PointBounds(Points(model));
            }

            // Самый широкий срез — борт у палубы — в нижней половине; наверху только мачты.
            var pts = Points(model);
            const int bins = 24;
            var width = new float[bins];
            foreach (var p in pts)
            {
                int i = Mathf.Clamp((int)((p.y - b.min.y) / b.size.y * bins), 0, bins - 1);
                width[i] = Mathf.Max(width[i], Mathf.Abs(p.x - b.center.x));
            }
            int widest = 0;
            for (int i = 1; i < bins; i++) if (width[i] > width[widest]) widest = i;
            if (widest >= bins / 2)
            {
                model.rotation = Quaternion.Euler(0f, 0f, 180f) * model.rotation;
                log.Append(" [была вверх дном]");
                pts = Points(model);
                b = PointBounds(pts);
            }

            // Нос острее кормы: сравниваем ширину корпуса у концов.
            float front = 0f, back = 0f, edge = b.size.z * 0.12f, hullTop = b.min.y + b.size.y * 0.4f;
            foreach (var p in pts)
            {
                if (p.y > hullTop) continue;
                float w = Mathf.Abs(p.x - b.center.x);
                if (p.z > b.max.z - edge) front = Mathf.Max(front, w);
                else if (p.z < b.min.z + edge) back = Mathf.Max(back, w);
            }
            if (front > back)
            {
                model.rotation = Quaternion.Euler(0f, 180f, 0f) * model.rotation;
                log.Append(" [развёрнута носом вперёд]");
            }
        }

        /// <summary>
        /// Ставит модель на воду: центр по X/Z в нуле, днище — на глубине осадки. Если днище плоское
        /// во всю длину и ширину, модель срезана по ватерлинии — тогда ставим её у самой воды.
        /// </summary>
        static bool PlaceOnWater(Transform model, Def def, StringBuilder log)
        {
            var pts = Points(model);
            Bounds b = PointBounds(pts);
            float near = b.min.y + Mathf.Max(0.05f, b.size.y * 0.01f);
            float zMin = float.MaxValue, zMax = float.MinValue, xMin = float.MaxValue, xMax = float.MinValue;
            foreach (var p in pts)
            {
                if (p.y > near) continue;
                zMin = Mathf.Min(zMin, p.z); zMax = Mathf.Max(zMax, p.z);
                xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x);
            }
            bool cut = zMax - zMin > 0.75f * b.size.z && xMax - xMin > 0.85f * b.size.x;
            float bottom = cut ? -0.3f : -def.draft;
            model.position += new Vector3(-b.center.x, bottom - b.min.y, -b.center.z);
            return cut;
        }

        // ---------- орудия ----------

        static int MakeGuns(Def def, Transform root, Transform model, HeightMap hm, float length, StringBuilder log)
        {
            int n = 0;
            foreach (var gun in def.guns)
            {
                string name = "Turret" + (char)('A' + n);
                if (gun.parts != null ? GunFromParts(name, gun, root, model, log) : GunOnDeck(name, gun, root, hm, length)) n++;
            }
            return n;
        }

        /// <summary>Орудие из объектов модели: ось поворота — под центром установки, цапфы — у казны стволов.</summary>
        static bool GunFromParts(string name, Gun gun, Transform root, Transform model, StringBuilder log)
        {
            var house = FindAll(model, gun.parts, log);
            var barrels = FindAll(model, gun.barrels, log);
            if (house.Count == 0) return false;

            // Стволы бывают дочерними объектами установки: в её габарит их не берём, иначе ось уедет вперёд.
            Bounds hb = PartBounds(house, barrels);
            bool aft = gun.aft || hb.center.z < 0f;
            float s = aft ? -1f : 1f;
            var turret = Child(root, name, new Vector3(hb.center.x, hb.min.y, hb.center.z), Quaternion.Euler(0f, aft ? 180f : 0f, 0f));
            foreach (var t in house) t.SetParent(turret, true);

            Bounds bb = barrels.Count > 0 ? PartBounds(barrels, null) : PartBounds(house, null);
            float rear = aft ? bb.max.z : bb.min.z, tip = aft ? bb.min.z : bb.max.z;
            var pivot = new GameObject("Barrels").transform;
            pivot.SetParent(turret, false);
            pivot.position = new Vector3(bb.center.x, bb.center.y, barrels.Count > 0 ? rear : hb.center.z);
            foreach (var t in barrels) t.SetParent(pivot, true);
            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(pivot, false);
            muzzle.position = new Vector3(bb.center.x, bb.center.y, tip + s * 0.3f);
            return true;
        }

        /// <summary>
        /// Точка орудия на палубе цельной модели: стреляет, но ствол не поворачивается. Высота — по палубе
        /// рядом (самая низкая точка в ±4 м), иначе точка всплывёт на крышу самой установки.
        /// </summary>
        static bool GunOnDeck(string name, Gun gun, Transform root, HeightMap hm, float length)
        {
            float z = (gun.at - 0.5f) * length;
            float deck = float.PositiveInfinity;
            for (float d = -4f; d <= 4f; d += 0.5f)
            {
                float h = hm.Center(z + d);
                if (!float.IsNegativeInfinity(h)) deck = Mathf.Min(deck, h);
            }
            if (float.IsPositiveInfinity(deck)) return false;
            var turret = Child(root, name, new Vector3(0f, deck, z), Quaternion.Euler(0f, gun.aft ? 180f : 0f, 0f));
            var pivot = Child(turret, "Barrels", new Vector3(0f, 1.8f, 0f), Quaternion.identity);
            Child(pivot, "Muzzle", new Vector3(0f, 0f, 5f), Quaternion.identity);
            return true;
        }

        /// <summary>
        /// Ракетные установки: точка пуска Missile* у переднего конца каждой установки, ракета уходит вперёд
        /// и чуть вверх. Сами установки остаются в модели — неподвижные, как и на настоящем корабле.
        /// </summary>
        static int MakeLaunchers(Def def, Transform root, Transform model, StringBuilder log)
        {
            if (def.missiles == null) return 0;
            int n = 0;
            foreach (var t in FindAll(model, def.missiles, log))
            {
                Bounds lb = PartBounds(new List<Transform> { t }, null);
                var point = Child(root, "Missile" + (char)('A' + n), Vector3.zero, Quaternion.Euler(-12f, 0f, 0f));
                point.position = new Vector3(lb.center.x, lb.center.y + lb.extents.y * 0.3f, lb.max.z + 1f);
                n++;
            }
            return n;
        }

        /// <summary>Simple Warships: «X Turret» с «X Cannons» внутри → Turret*/Barrels/Muzzle.</summary>
        static int KeepTurrets(Transform model, StringBuilder log)
        {
            int n = 0;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.EndsWith("Turret")) continue;
                Transform cannons = null;
                foreach (Transform c in t) if (c.name.EndsWith("Cannons")) cannons = c;
                if (cannons == null) continue;

                t.name = "Turret" + (char)('A' + n) + "_" + t.name.Replace(" ", "");
                cannons.name = "Barrels";
                Bounds cb = PartBounds(new List<Transform> { cannons }, null);
                Vector3 fwd = t.forward;
                float tip = 0f;
                Vector3 e = cb.extents;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = cb.center + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    tip = Mathf.Max(tip, Vector3.Dot(corner - cannons.position, fwd));
                }
                var muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(cannons, false);
                muzzle.position = new Vector3(cannons.position.x, cb.center.y, cannons.position.z) + fwd * (tip + 0.3f);
                muzzle.rotation = t.rotation;
                n++;
            }
            return n;
        }

        // ---------- мостик и коллайдеры ----------

        /// <summary>
        /// Пол мостика: передняя надстройка — первый от носа участок, поднятый над палубой выше 5 м на 15 м длины
        /// (короче — это башня или рубка на баке); пол — на 3,6 м ниже её крыши, а комната стоит так,
        /// чтобы окна были у передней стенки на уровне глаз.
        /// </summary>
        static Vector3 FindBridge(HeightMap hm, float length, float deck)
        {
            const float step = 0.5f;
            float half = length * 0.5f;
            float block = float.NaN;
            for (float z = half; z > -half; z -= step)
                if (Above(hm, z, 15f, deck + 5f)) { block = z; break; }
            if (float.IsNaN(block)) block = length * 0.15f;

            float roof = float.MaxValue;
            for (float z = block - 10f; z <= block - 3f; z += step) roof = Mathf.Min(roof, hm.Center(z));
            if (roof == float.MaxValue || float.IsNegativeInfinity(roof)) roof = deck + 6f;
            float floor = Mathf.Max(deck + 2f, roof - 3.6f);

            float eye = floor + 1.5f, front = block;
            for (float z = half; z > -half; z -= step)
                if (Above(hm, z, 3f, eye + 0.5f)) { front = z; break; }
            return new Vector3(0f, floor, front - 3.4f);
        }

        static bool InTurret(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.StartsWith("Turret")) return true;
            return false;
        }

        static bool Above(HeightMap hm, float z, float span, float height)
        {
            for (float d = 0f; d <= span; d += 0.5f)
                if (!(hm.Center(z - d) > height)) return false;
            return true;
        }

        /// <summary>
        /// Геометрия корабля внутри рубки и в 2 м перед её окнами переезжает в BridgeShell — у корабля игрока
        /// он скрыт, и стены модели не загораживают вид из окон (у многих моделей стены видны и изнутри).
        /// Меши режутся по треугольникам: копия без них остаётся на месте, копия только с ними — в BridgeShell.
        /// Башни не режутся никогда: они поворачиваются и должны оставаться целыми.
        /// </summary>
        static int CutBridgeShell(Transform model, Transform shell, Vector3 floor, string meshDir)
        {
            // Снизу — от самого пола: крыша, на которой стоит рубка, остаётся целой.
            var room = new Bounds();
            room.SetMinMax(floor + new Vector3(RoomMin.x - 0.3f, 0.05f, RoomMin.z - 0.3f), floor + RoomMax + new Vector3(0.3f, 0.3f, 2f));
            AssetDatabase.DeleteAsset(meshDir);
            int total = 0;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (InTurret(mf.transform)) continue;
                var mesh = mf.sharedMesh;
                var renderer = mf.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null) continue;
                var m = mf.transform.localToWorldMatrix;
                var v = mesh.vertices;
                for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);

                var outer = new List<int>[mesh.subMeshCount];
                var inner = new List<int>[mesh.subMeshCount];
                int cut = 0;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    outer[s] = new List<int>();
                    inner[s] = new List<int>();
                    var tris = mesh.GetTriangles(s);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        bool inside = TriBox(v[tris[i]], v[tris[i + 1]], v[tris[i + 2]], room);
                        var list = inside ? inner[s] : outer[s];
                        list.Add(tris[i]); list.Add(tris[i + 1]); list.Add(tris[i + 2]);
                        if (inside) cut++;
                    }
                }
                if (cut == 0) continue;
                total += cut;

                Directory.CreateDirectory(meshDir);
                var hull = SplitCopy(mesh, outer, mesh.name + "_hull", meshDir);
                var part = SplitCopy(mesh, inner, mesh.name + "_bridge", meshDir);
                mf.sharedMesh = hull;

                var go = new GameObject(mf.name);
                go.transform.SetParent(mf.transform.parent, false);
                go.transform.localPosition = mf.transform.localPosition;
                go.transform.localRotation = mf.transform.localRotation;
                go.transform.localScale = mf.transform.localScale;
                go.transform.SetParent(shell, true);
                go.AddComponent<MeshFilter>().sharedMesh = part;
                go.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            return total;
        }

        static Mesh SplitCopy(Mesh src, List<int>[] subTris, string name, string dir)
        {
            var mesh = Object.Instantiate(src);
            mesh.name = name;
            for (int s = 0; s < subTris.Length; s++) mesh.SetTriangles(subTris[s], s, false);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath(dir + "/" + name + ".asset"));
            return mesh;
        }

        /// <summary>Пересекает ли треугольник коробку (теорема о разделяющей оси, Akenine-Möller).</summary>
        static bool TriBox(Vector3 a, Vector3 b, Vector3 c, Bounds box)
        {
            Vector3 h = box.extents;
            a -= box.center; b -= box.center; c -= box.center;
            for (int k = 0; k < 3; k++)
                if (Mathf.Max(a[k], Mathf.Max(b[k], c[k])) < -h[k] || Mathf.Min(a[k], Mathf.Min(b[k], c[k])) > h[k]) return false;

            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Mathf.Abs(Vector3.Dot(n, a)) > Project(h, n)) return false;

            Vector3[] edges = { b - a, c - b, a - c };
            Vector3[] units = { Vector3.right, Vector3.up, Vector3.forward };
            foreach (var e in edges)
                foreach (var u in units)
                {
                    Vector3 axis = Vector3.Cross(u, e);
                    if (axis.sqrMagnitude < 1e-12f) continue;
                    float p0 = Vector3.Dot(a, axis), p1 = Vector3.Dot(b, axis), p2 = Vector3.Dot(c, axis);
                    float r = Project(h, axis);
                    if (Mathf.Min(p0, Mathf.Min(p1, p2)) > r || Mathf.Max(p0, Mathf.Max(p1, p2)) < -r) return false;
                }
            return true;
        }

        static float Project(Vector3 h, Vector3 axis)
        {
            return h.x * Mathf.Abs(axis.x) + h.y * Mathf.Abs(axis.y) + h.z * Mathf.Abs(axis.z);
        }

        static void AddColliders(Transform root, HeightMap hm, Bounds b, float deck)
        {
            var cols = Child(root, "Colliders", Vector3.zero, Quaternion.identity);
            Box(cols, "HullCollider", new Vector3(0f, (deck + b.min.y) * 0.5f, 0f), new Vector3(b.size.x * 0.9f, deck - b.min.y, b.size.z * 0.9f));

            float zMin = float.MaxValue, zMax = float.MinValue;
            var tops = new List<float>();
            for (float z = b.min.z; z < b.max.z; z += 0.5f)
            {
                float h = hm.Center(z);
                if (!(h > deck + 3f)) continue;
                zMin = Mathf.Min(zMin, z); zMax = Mathf.Max(zMax, z);
                tops.Add(h);
            }
            if (tops.Count == 0) return;
            tops.Sort();
            float top = tops[tops.Count / 2];
            Box(cols, "SuperstructureCollider", new Vector3(0f, (deck + top) * 0.5f, (zMin + zMax) * 0.5f),
                new Vector3(b.size.x * 0.55f, top - deck, zMax - zMin));
        }

        // ---------- картинки для проверки ----------

        static void RenderPreviews(string id, GameObject prefab)
        {
            var pru = new PreviewRenderUtility();
            var temp = new List<Object>();
            try
            {
                var cam = pru.camera;
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = 6000f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.63f, 0.72f);
                pru.lights[0].intensity = 1.2f;
                pru.lights[0].transform.rotation = Quaternion.Euler(35f, -40f, 0f);
                pru.lights[1].intensity = 0.6f;
                pru.ambientColor = new Color(0.4f, 0.42f, 0.45f);

                var ship = Object.Instantiate(prefab);
                pru.AddSingleGO(ship);
                Bounds b = WorldBounds(ship);
                float length = b.size.z;

                // Вода непрозрачная: поверхность до горизонта и толща под ней — сбоку видно, где ватерлиния.
                var waterMat = Vfx.UnlitInstance(new Color(0.1f, 0.24f, 0.36f, 1f));
                temp.Add(waterMat);
                var water = Vfx.Prim(PrimitiveType.Quad, "Water", null, Vector3.zero, Vector3.one * length * 6f, waterMat);
                water.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                pru.AddSingleGO(water);
                pru.AddSingleGO(Vfx.Prim(PrimitiveType.Cube, "WaterBody", null, new Vector3(0f, -30.05f, 0f), new Vector3(length * 1.2f, 60f, length * 3f), waterMat));

                // Дульные срезы — красные шары, точки пуска ракет — синие, рамка мостика — жёлтая,
                // внутри интерьер мостика игрока.
                var red = Vfx.UnlitInstance(new Color(1f, 0.15f, 0.1f, 1f));
                var blue = Vfx.UnlitInstance(new Color(0.2f, 0.5f, 1f, 1f));
                var yellow = Vfx.UnlitInstance(new Color(1f, 0.85f, 0.1f, 1f));
                temp.Add(red); temp.Add(blue); temp.Add(yellow);
                float mark = Mathf.Max(1.5f, length * 0.012f);
                foreach (var t in ship.GetComponentsInChildren<Transform>())
                {
                    if (t.name == "Muzzle")
                        pru.AddSingleGO(Vfx.Prim(PrimitiveType.Sphere, "MuzzleMark", null, t.position, Vector3.one * mark, red));
                    else if (t.name.StartsWith("Missile"))
                        pru.AddSingleGO(Vfx.Prim(PrimitiveType.Sphere, "MissileMark", null, t.position, Vector3.one * mark, blue));
                }
                Transform anchor = ship.transform.Find("BridgeAnchor");
                var frame = RoomFrame(anchor.position, yellow);
                pru.AddSingleGO(frame);
                var bridge = Bridge.Build();
                bridge.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
                pru.AddSingleGO(bridge.gameObject);

                float side = Mathf.Max(length * 0.172f, b.size.y * 0.62f);
                Shot(pru, PreviewDir + "/" + id + "_side.png", 1600, 500, new Vector3(length * 2f, b.center.y, b.center.z), Quaternion.LookRotation(Vector3.left, Vector3.up), true, side);
                Shot(pru, PreviewDir + "/" + id + "_top.png", 1600, 500, new Vector3(b.center.x, b.max.y + 100f, b.center.z), Quaternion.LookRotation(Vector3.down, Vector3.left), true, Mathf.Max(length * 0.172f, b.size.x * 0.62f));
                Vector3 far = b.center + new Vector3(length * 0.75f, length * 0.35f, length * 0.6f);
                Shot(pru, PreviewDir + "/" + id + "_view.png", 1280, 720, far, Quaternion.LookRotation(b.center - far), false, 35f);

                // Вид из кресла — как у корабля игрока: BridgeShell скрыт.
                ship.transform.Find("BridgeShell").gameObject.SetActive(false);
                frame.SetActive(false);
                Shot(pru, PreviewDir + "/" + id + "_bridge.png", 1280, 720, anchor.position + Vector3.up * 1.5f, Quaternion.Euler(8f, 0f, 0f), false, 75f);
            }
            finally
            {
                pru.Cleanup();
                foreach (var o in temp) Object.DestroyImmediate(o);
            }
        }

        internal static void Shot(PreviewRenderUtility pru, string path, int w, int h, Vector3 pos, Quaternion rot, bool ortho, float sizeOrFov)
        {
            var cam = pru.camera;
            cam.orthographic = ortho;
            if (ortho) cam.orthographicSize = sizeOrFov;
            else cam.fieldOfView = sizeOrFov;
            cam.transform.SetPositionAndRotation(pos, rot);
            pru.BeginStaticPreview(new Rect(0, 0, w, h));
            pru.Render(true, false);
            Texture2D tex = pru.EndStaticPreview();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static GameObject RoomFrame(Vector3 floor, Material mat)
        {
            var go = new GameObject("RoomFrame");
            Vector3 a = floor + RoomMin, c = floor + RoomMax, size = c - a, mid = (a + c) * 0.5f;
            const float w = 0.12f;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sy = (i & 2) == 0 ? -1f : 1f;
                Vfx.Prim(PrimitiveType.Cube, "Edge", go.transform, mid + new Vector3(sx * size.x, sy * size.y, 0f) * 0.5f, new Vector3(w, w, size.z), mat);
                Vfx.Prim(PrimitiveType.Cube, "Edge", go.transform, mid + new Vector3(sx * size.x, 0f, sy * size.z) * 0.5f, new Vector3(w, size.y, w), mat);
                Vfx.Prim(PrimitiveType.Cube, "Edge", go.transform, mid + new Vector3(0f, sx * size.y, sy * size.z) * 0.5f, new Vector3(size.x, w, w), mat);
            }
            return go;
        }

        // ---------- геометрия ----------

        /// <summary>Вершины всех мешей в мировых осях (не больше maxPerMesh с каждого меша).</summary>
        static List<Vector3> Points(Transform t, int maxPerMesh = 6000)
        {
            var list = new List<Vector3>();
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var v = mf.sharedMesh.vertices;
                var m = mf.transform.localToWorldMatrix;
                int stride = Mathf.Max(1, v.Length / maxPerMesh);
                for (int i = 0; i < v.Length; i += stride) list.Add(m.MultiplyPoint3x4(v[i]));
            }
            return list;
        }

        static Bounds PointBounds(List<Vector3> pts)
        {
            var b = new Bounds(pts.Count > 0 ? pts[0] : Vector3.zero, Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            return b;
        }

        static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Габарит объектов вместе с дочерними, кроме поддеревьев из exclude.</summary>
        static Bounds PartBounds(List<Transform> ts, List<Transform> exclude)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var t in ts)
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                {
                    if (exclude != null && Under(r.transform, exclude)) continue;
                    if (!any) { b = r.bounds; any = true; }
                    else b.Encapsulate(r.bounds);
                }
            return any ? b : new Bounds(ts[0].position, Vector3.zero);
        }

        static bool Under(Transform t, List<Transform> roots)
        {
            for (; t != null; t = t.parent)
                if (roots.Contains(t)) return true;
            return false;
        }

        static List<Transform> FindAll(Transform model, string[] names, StringBuilder log)
        {
            var list = new List<Transform>();
            if (names == null) return list;
            foreach (var n in names)
            {
                Transform found = null;
                foreach (var t in model.GetComponentsInChildren<Transform>(true))
                    if (t.name == n) { found = t; break; }
                if (found != null) list.Add(found);
                else log.Append(" [нет объекта ").Append(n).Append(']');
            }
            return list;
        }

        static Transform Child(Transform parent, string name, Vector3 localPos, Quaternion localRot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = localRot;
            return t;
        }

        static void Box(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<BoxCollider>();
            c.center = center;
            c.size = size;
        }

        /// <summary>Карта высот корабля сверху: верхняя точка геометрии в каждой клетке 0,5 × 0,5 м.</summary>
        class HeightMap
        {
            const float Cell = 0.5f;
            readonly float x0, z0;
            readonly int nx, nz;
            readonly float[] top;

            /// <param name="withoutTurrets">Не учитывать башни Turret* (для поиска мостика по надстройкам).</param>
            public HeightMap(Transform model, Bounds b, bool withoutTurrets = false)
            {
                x0 = b.min.x; z0 = b.min.z;
                nx = Mathf.CeilToInt(b.size.x / Cell) + 1;
                nz = Mathf.CeilToInt(b.size.z / Cell) + 1;
                top = new float[nx * nz];
                for (int i = 0; i < top.Length; i++) top[i] = float.NegativeInfinity;

                foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (withoutTurrets && InTurret(mf.transform)) continue;
                    var mesh = mf.sharedMesh;
                    if (mesh == null) continue;
                    var m = mf.transform.localToWorldMatrix;
                    var v = mesh.vertices;
                    for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                    var tris = mesh.triangles;
                    for (int i = 0; i < tris.Length; i += 3) Triangle(v[tris[i]], v[tris[i + 1]], v[tris[i + 2]]);
                }
            }

            // Треугольник засеивается точками с шагом меньше клетки: большие наклонные грани не завышают высоту.
            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                float e = Mathf.Max(Flat(a, b), Mathf.Max(Flat(b, c), Flat(c, a)));
                int n = Mathf.Clamp(Mathf.CeilToInt(e / (Cell * 0.7f)), 1, 400);
                for (int i = 0; i <= n; i++)
                    for (int j = 0; j <= n - i; j++)
                        Put(a + (b - a) * (i / (float)n) + (c - a) * (j / (float)n));
            }

            static float Flat(Vector3 a, Vector3 b) { return new Vector2(a.x - b.x, a.z - b.z).magnitude; }

            void Put(Vector3 p)
            {
                int ix = (int)((p.x - x0) / Cell), iz = (int)((p.z - z0) / Cell);
                if (ix < 0 || iz < 0 || ix >= nx || iz >= nz) return;
                int k = iz * nx + ix;
                if (p.y > top[k]) top[k] = p.y;
            }

            public float At(float x, float z)
            {
                int ix = (int)((x - x0) / Cell), iz = (int)((z - z0) / Cell);
                if (ix < 0 || iz < 0 || ix >= nx || iz >= nz) return float.NegativeInfinity;
                return top[iz * nx + ix];
            }

            /// <summary>Высота по диаметральной плоскости: медиана по полосе ±1,5 м — тонкие мачты и антенны не в счёт.</summary>
            public float Center(float z)
            {
                var hs = new List<float>(7);
                for (float x = -1.5f; x <= 1.5f; x += 0.5f)
                {
                    float h = At(x, z);
                    if (!float.IsNegativeInfinity(h)) hs.Add(h);
                }
                if (hs.Count == 0) return float.NegativeInfinity;
                hs.Sort();
                return hs[hs.Count / 2];
            }

            /// <summary>
            /// Крыша под рубкой: высота, которую перекрывает три четверти площади рубки. Тонкие мачты и антенны
            /// занимают малую долю площади и не поднимают рубку на свою верхушку.
            /// </summary>
            public float RoofUnder(Vector3 floor, Vector3 roomMin, Vector3 roomMax)
            {
                var hs = new List<float>();
                for (float x = roomMin.x + 0.5f; x <= roomMax.x - 0.5f; x += Cell)
                    for (float z = roomMin.z; z <= roomMax.z; z += Cell)
                    {
                        float h = At(floor.x + x, floor.z + z);
                        if (!float.IsNegativeInfinity(h)) hs.Add(h);
                    }
                if (hs.Count == 0) return float.NegativeInfinity;
                hs.Sort();
                return hs[hs.Count * 3 / 4];
            }

            /// <summary>Высота открытой палубы: нижняя треть высот по длине (надстройки выше).</summary>
            public float DeckHeight()
            {
                var hs = new List<float>();
                for (int iz = 0; iz < nz; iz++)
                {
                    float h = Center(z0 + (iz + 0.5f) * Cell);
                    if (!float.IsNegativeInfinity(h)) hs.Add(h);
                }
                if (hs.Count == 0) return 0f;
                hs.Sort();
                return hs[hs.Count * 3 / 10];
            }
        }
    }
}
#endif
