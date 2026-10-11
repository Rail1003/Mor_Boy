#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Собирает префаб линкора из модели Richelieu (Source~/Richelieu.obj).
    /// Исходный OBJ хранит 133 детали без пивотов и с битыми материалами, поэтому сборка такая:
    ///  • текстуры назначаются деталям по таблице ниже (подобраны по виду);
    ///  • три башни вырезаются в отдельные меши с пивотом на оси поворота, стволы — отдельно, с пивотом на цапфах;
    ///  • всё остальное склеивается по материалам в несколько мешей — меньше draw call'ов в VR;
    ///  • геометрия внутри объёма мостика уходит в BridgeShell: у корабля игрока он скрыт, вместо него стоит интерьер.
    /// Результат: Generated/Richelieu_Parts.obj, материалы и Resources/Ships/Richelieu.prefab.
    /// Меню: «Морской бой → Собрать модель линкора».
    /// </summary>
    public static class RichelieuBuilder
    {
        public const string SourcePath = "Assets/MorskoyBoy/Models/Richelieu/Source~/Richelieu.obj";
        const string TexDir = "Assets/MorskoyBoy/Models/Richelieu/Textures/";
        const string OutDir = "Assets/MorskoyBoy/Models/Richelieu/Generated";
        const string PartsPath = OutDir + "/Richelieu_Parts.obj";
        public const string PrefabPath = "Assets/MorskoyBoy/Resources/Ships/Richelieu.prefab";

        // Пол мостика (точка BridgeAnchor) и объём рубки относительно него — как в Bridge.cs (7 × 3 × 6 м).
        public static Vector3 BridgeFloor = new Vector3(0f, 20.6f, 0.4f);
        static readonly Vector3 RoomMin = new Vector3(-3.7f, -0.3f, -3.0f);
        static readonly Vector3 RoomMax = new Vector3(3.7f, 3.3f, 3.5f);

        struct TurretDef { public string name, part; public int forward; }
        static readonly TurretDef[] Turrets =
        {
            new TurretDef { name = "TurretA", part = "090-", forward = 1 },    // 380 мм, нижняя носовая
            new TurretDef { name = "TurretB", part = "091-", forward = 1 },    // 380 мм, возвышенная носовая
            new TurretDef { name = "TurretC", part = "087-", forward = -1 },   // 152 мм, кормовая по оси
        };

        // Ключ материала → текстура (null — окрашенная сталь без текстуры).
        static readonly Dictionary<string, string> Textures = new Dictionary<string, string>
        {
            { "hull", "fsb003_richelieu_1944_a" },
            { "deckhouse", "fsb003_richelieu_1944_deckhouse_a" },
            { "main380", "fgm049_380mm_45_mle_1935_a" },
            { "sec152", "fgm047_152_55_mle_1936_rf_a" },
            { "dp100", "fgs024_100mm_45_mle_1930_a" },
            { "aa40", "fga050_40mm_bofors_a" },
            { "aa20", "fga014_20mm_oerlikon_mk4_a" },
            { "steel", null },
        };

        static string MaterialKey(int n)
        {
            if (n >= 121 && n <= 125) return "hull";
            if (n >= 126 && n <= 128) return "deckhouse";
            if (n == 90 || n == 91) return "main380";
            if (n >= 87 && n <= 89) return "sec152";
            if (n >= 92 && n <= 97) return "dp100";
            if (n >= 70 && n <= 83) return "aa40";
            if (n >= 60 && n <= 68) return "aa20";
            return "steel";
        }

        static int PartNumber(string name) { int n; return int.TryParse(name.Substring(0, 3), out n) ? n : -1; }

        class Group
        {
            public string name, mat;
            public Matrix4x4 toLocal = Matrix4x4.identity;
            public readonly List<int[]> polys = new List<int[]>();
        }

        class TurretInfo
        {
            public TurretDef def;
            public Vector3 pos;          // в осях корабля
            public Vector3 barrelsLocal; // цапфы в осях башни
            public float muzzleLength;
        }

        [MenuItem("Морской бой/Собрать модель линкора")]
        public static void BuildMenu() { Debug.Log(Build()); }

        public static string Build()
        {
            var obj = ObjReader.Load(SourcePath);
            var groups = new List<Group>();
            var turretInfos = new List<TurretInfo>();
            var used = new HashSet<ObjReader.Part>();

            foreach (var def in Turrets)
            {
                var main = obj.Find(def.part);
                var parts = new List<ObjReader.Part> { main };
                Bounds box = main.bounds;
                box.Expand(0.4f);
                foreach (var p in obj.parts)
                {
                    int n = PartNumber(p.name);
                    if (p == main || n >= 121 || MaterialKey(n) != "steel") continue;
                    if (box.Contains(p.bounds.min) && box.Contains(p.bounds.max)) parts.Add(p);
                }
                foreach (var p in parts) used.Add(p);
                turretInfos.Add(CutTurret(obj, def, parts, groups));
            }

            // Корпус и надстройки: по материалам; треугольники внутри рубки — в BridgeShell.
            var hull = new Dictionary<string, Group>();
            var shell = new Dictionary<string, Group>();
            var room = new Bounds();
            room.SetMinMax(BridgeFloor + RoomMin, BridgeFloor + RoomMax);
            foreach (var p in obj.parts)
            {
                if (used.Contains(p)) continue;
                string key = MaterialKey(PartNumber(p.name));
                foreach (var list in p.faces)
                    foreach (var poly in list)
                    {
                        bool inRoom = room.Contains(Centroid(obj, poly));
                        var dict = inRoom ? shell : hull;
                        Group g;
                        if (!dict.TryGetValue(key, out g))
                        {
                            g = new Group { name = (inRoom ? "Shell_" : "Hull_") + key, mat = key };
                            dict[key] = g;
                            groups.Add(g);
                        }
                        g.polys.Add(poly);
                    }
            }

            Directory.CreateDirectory(OutDir);
            WriteObj(obj, groups, PartsPath);
            AssetDatabase.ImportAsset(PartsPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(PartsPath);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importNormals = ModelImporterNormals.Calculate;
            importer.normalSmoothingAngle = 50f;
            importer.importAnimation = false;
            importer.meshCompression = ModelImporterMeshCompression.Low;
            importer.SaveAndReimport();

            var meshes = new Dictionary<string, Mesh>();
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(PartsPath))
                if (a is Mesh) meshes[a.name] = (Mesh)a;

            var mats = new Dictionary<string, Material>();
            foreach (var kv in Textures) mats[kv.Key] = MakeMaterial(kv.Key, kv.Value);

            string prefabDir = Path.GetDirectoryName(PrefabPath).Replace('\\', '/');
            Directory.CreateDirectory(prefabDir);
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Richelieu");
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var hullRoot = Child(root.transform, "Hull", Vector3.zero, Quaternion.identity);
                var shellRoot = Child(root.transform, "BridgeShell", Vector3.zero, Quaternion.identity);
                foreach (var g in groups)
                {
                    if (g.name.StartsWith("Hull_")) MeshChild(hullRoot, g.name, meshes, mats[g.mat]);
                    else if (g.name.StartsWith("Shell_")) MeshChild(shellRoot, g.name, meshes, mats[g.mat]);
                }

                foreach (var t in turretInfos)
                {
                    var tr = Child(root.transform, t.def.name, t.pos, Quaternion.Euler(0f, t.def.forward > 0 ? 0f : 180f, 0f));
                    string key = t.def.forward > 0 ? "main380" : "sec152";
                    foreach (var g in groups)
                        if (g.name.StartsWith(t.def.name + "_House")) MeshChild(tr, g.name, meshes, mats[g.mat]);
                    var barrels = Child(tr, "Barrels", t.barrelsLocal, Quaternion.identity);
                    MeshChild(barrels, t.def.name + "_Barrels", meshes, mats[key]);
                    Child(barrels, "Muzzle", new Vector3(0f, 0f, t.muzzleLength), Quaternion.identity);
                }

                Child(root.transform, "BridgeAnchor", BridgeFloor, Quaternion.identity);
                Child(root.transform, "AimPoint", new Vector3(0f, 8f, 0f), Quaternion.identity);

                // Простые коллайдеры: корпус и надстройка. Попадания снарядов ищутся лучом.
                var cols = Child(root.transform, "Colliders", Vector3.zero, Quaternion.identity);
                Box(cols, "HullCollider", new Vector3(0f, 0.5f, 0f), new Vector3(21f, 12f, 160f));
                Box(cols, "SuperstructureCollider", new Vector3(0f, 14f, -8f), new Vector3(14f, 16f, 50f));
                Box(cols, "TowerCollider", new Vector3(0f, 26f, -3f), new Vector3(8f, 10f, 10f));

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }

            var sb = new StringBuilder("built " + PrefabPath);
            foreach (var t in turretInfos) sb.Append("\n").Append(t.def.name).Append(" pos=").Append(t.pos.ToString("F2"))
                .Append(" trunnion=").Append(t.barrelsLocal.ToString("F2")).Append(" muzzle=").Append(t.muzzleLength.ToString("F2"));
            foreach (var g in groups) sb.Append("\n").Append(g.name).Append(" polys=").Append(g.polys.Count);
            return sb.ToString();
        }

        static Vector3 Centroid(ObjReader obj, int[] poly)
        {
            Vector3 c = Vector3.zero;
            int n = poly.Length / 2;
            for (int k = 0; k < n; k++) c += obj.v[poly[k * 2]];
            return c / n;
        }

        /// <summary>
        /// Делит башню на корпус и стволы. Лоб башни — последний срез вдоль оси ствола, где геометрия
        /// поднимается выше 60 % высоты башни: впереди него остаются только стволы, они ниже крыши.
        /// Полигоны целиком впереди лба — стволы. Ось поворота — середина корпуса, цапфы — у лба.
        /// </summary>
        static TurretInfo CutTurret(ObjReader obj, TurretDef def, List<ObjReader.Part> parts, List<Group> groups)
        {
            float s = def.forward;
            var main = parts[0];
            var mainPolys = new List<int[]>();
            foreach (var list in main.faces) mainPolys.AddRange(list);

            const float slice = 0.5f;
            float zMin = float.MaxValue, zMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var poly in mainPolys)
                for (int k = 0; k < poly.Length; k += 2)
                {
                    Vector3 p = obj.v[poly[k]];
                    zMin = Mathf.Min(zMin, s * p.z); zMax = Mathf.Max(zMax, s * p.z);
                    yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
                }
            int count = Mathf.CeilToInt((zMax - zMin) / slice) + 1;
            var top = new float[count];
            for (int i = 0; i < count; i++) top[i] = float.MinValue;
            foreach (var poly in mainPolys)
                for (int k = 0; k < poly.Length; k += 2)
                {
                    Vector3 p = obj.v[poly[k]];
                    int i = Mathf.Clamp((int)((s * p.z - zMin) / slice), 0, count - 1);
                    top[i] = Mathf.Max(top[i], p.y);
                }
            float threshold = yMin + 0.6f * (yMax - yMin);
            int last = 0;
            for (int i = 0; i < count; i++) if (top[i] >= threshold) last = i;
            float zFront = zMin + (last + 1) * slice;

            var barrelPolys = new List<int[]>();
            var housePolys = new List<int[]>();
            float tip = zFront, by = 0f; int bn = 0;
            foreach (var poly in mainPolys)
            {
                bool ahead = true;
                for (int k = 0; k < poly.Length && ahead; k += 2) ahead = s * obj.v[poly[k]].z > zFront;
                if (!ahead) { housePolys.Add(poly); continue; }
                barrelPolys.Add(poly);
                for (int k = 0; k < poly.Length; k += 2) { by += obj.v[poly[k]].y; bn++; tip = Mathf.Max(tip, s * obj.v[poly[k]].z); }
            }
            by = bn > 0 ? by / bn : yMin + 1f;
            float pivotZ = (zMin + zFront) * 0.5f;
            float trunnionZ = zFront;

            var info = new TurretInfo { def = def };
            info.pos = new Vector3(0f, yMin, s * pivotZ);
            Quaternion rot = Quaternion.Euler(0f, s > 0 ? 0f : 180f, 0f);
            Matrix4x4 turretToShip = Matrix4x4.TRS(info.pos, rot, Vector3.one);

            var house = new Group { name = def.name + "_House", mat = s > 0 ? "main380" : "sec152", toLocal = turretToShip.inverse };
            house.polys.AddRange(housePolys);
            var houseSteel = new Group { name = def.name + "_HouseSteel", mat = "steel", toLocal = turretToShip.inverse };
            for (int pi = 1; pi < parts.Count; pi++)
                foreach (var list in parts[pi].faces) houseSteel.polys.AddRange(list);

            info.barrelsLocal = new Vector3(0f, by - yMin, trunnionZ - pivotZ);
            info.muzzleLength = tip - trunnionZ;
            var barrels = new Group { name = def.name + "_Barrels", mat = house.mat, toLocal = (turretToShip * Matrix4x4.Translate(info.barrelsLocal)).inverse };
            barrels.polys.AddRange(barrelPolys);
            groups.Add(house);
            if (houseSteel.polys.Count > 0) groups.Add(houseSteel);
            groups.Add(barrels);
            return info;
        }

        /// <summary>Пишет группы в один OBJ, каждую в своих локальных осях (обратно в правую систему OBJ: x → −x).</summary>
        static void WriteObj(ObjReader obj, List<Group> groups, string path)
        {
            var inv = CultureInfo.InvariantCulture;
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                w.WriteLine("# Generated by RichelieuBuilder from Source~/Richelieu.obj");
                int vBase = 0, tBase = 0;
                foreach (var g in groups)
                {
                    var vmap = new Dictionary<int, int>();
                    var tmap = new Dictionary<int, int>();
                    var sb = new StringBuilder();
                    sb.Append("g ").Append(g.name).Append('\n').Append("usemtl ").Append(g.mat).Append('\n');
                    var vLines = new StringBuilder();
                    var tLines = new StringBuilder();
                    foreach (var poly in g.polys)
                    {
                        sb.Append('f');
                        for (int k = 0; k < poly.Length; k += 2)
                        {
                            int vi;
                            if (!vmap.TryGetValue(poly[k], out vi))
                            {
                                vi = vmap.Count;
                                vmap[poly[k]] = vi;
                                Vector3 p = g.toLocal.MultiplyPoint3x4(obj.v[poly[k]]);
                                vLines.Append("v ").Append((-p.x).ToString("F4", inv)).Append(' ').Append(p.y.ToString("F4", inv)).Append(' ').Append(p.z.ToString("F4", inv)).Append('\n');
                            }
                            sb.Append(' ').Append(vBase + vi + 1);
                            int t = poly[k + 1];
                            if (t >= 0)
                            {
                                int ti;
                                if (!tmap.TryGetValue(t, out ti))
                                {
                                    ti = tmap.Count;
                                    tmap[t] = ti;
                                    Vector2 uv = obj.vt[t];
                                    tLines.Append("vt ").Append(uv.x.ToString("F5", inv)).Append(' ').Append(uv.y.ToString("F5", inv)).Append('\n');
                                }
                                sb.Append('/').Append(tBase + ti + 1);
                            }
                        }
                        sb.Append('\n');
                    }
                    w.Write(vLines);
                    w.Write(tLines);
                    w.Write(sb);
                    vBase += vmap.Count;
                    tBase += tmap.Count;
                }
            }
        }

        static Material MakeMaterial(string key, string texture)
        {
            string path = OutDir + "/Richelieu_" + key + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetFloat("_Smoothness", 0.22f);
            m.SetFloat("_Metallic", 0f);
            if (texture != null)
            {
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + texture + ".jpg"));
                m.SetColor("_BaseColor", Color.white);
            }
            else m.SetColor("_BaseColor", new Color(0.43f, 0.46f, 0.49f));
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Transform Child(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localRotation = rot;
            return t;
        }

        static void MeshChild(Transform parent, string name, Dictionary<string, Mesh> meshes, Material mat)
        {
            Mesh mesh;
            if (!meshes.TryGetValue(name, out mesh)) { Debug.LogWarning("Richelieu: нет меша " + name); return; }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
        }

        static void Box(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<BoxCollider>();
            c.center = center;
            c.size = size;
        }
    }
}
#endif
