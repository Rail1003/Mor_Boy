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
    /// Инопланетные корабли из Ultimate Spaceships (Quaternius, CC0; Models/Aliens) → префабы
    /// Resources/Ships/Alien_&lt;имя&gt; в разметке Poseidon: Model, Emitter под корпусом (точка луча и сгустков),
    /// коллайдер. Длина — 200 м (у босса AlienShip увеличивает её ещё в Balance.BossScale раз), нос — к +Z.
    /// Картинки для проверки — в Logs/AlienPreview. Меню: «Морской бой → Собрать инопланетные корабли».
    /// </summary>
    public static class AlienModelsBuilder
    {
        const string AliensDir = "Assets/MorskoyBoy/Models/Aliens";
        const string PrefabDir = "Assets/MorskoyBoy/Resources/Ships";
        const string PreviewDir = "Logs/AlienPreview";
        const float Length = 200f;

        class Def
        {
            public string name, color;
            public float yaw;   // поворот модели, чтобы нос смотрел к +Z (проверено по картинкам)
        }

        // Цвета — разные, чтобы четыре пришельца «Вторжения» не сливались.
        static readonly Def[] Ships =
        {
            new Def { name = "Bob", color = "Purple" },
            new Def { name = "Challenger", color = "Red" },
            new Def { name = "Dispatcher", color = "Green" },
            new Def { name = "Executioner", color = "Purple" },
            new Def { name = "Imperial", color = "Red" },
            new Def { name = "Insurgent", color = "Orange" },
            new Def { name = "Omen", color = "Green" },
            new Def { name = "Pancake", color = "Purple" },
            new Def { name = "Spitfire", color = "Blue" },
            new Def { name = "Striker", color = "Red" },
            new Def { name = "Zenith", color = "Orange" },
        };

        [MenuItem("Морской бой/Собрать инопланетные корабли")]
        public static void BuildMenu() { Debug.Log(Build()); }

        public static string Build()
        {
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(PreviewDir);
            var report = new StringBuilder("Инопланетные корабли:");
            foreach (var def in Ships)
            {
                try { report.Append('\n').Append(BuildShip(def)); }
                catch (System.Exception e)
                {
                    report.Append('\n').Append(def.name).Append(": ОШИБКА ").Append(e.Message);
                    Debug.LogException(e);
                }
            }
            AssetDatabase.SaveAssets();
            report.Append('\n').Append(CatalogBuilder.Refresh());
            File.WriteAllText(PreviewDir + "/report.txt", report.ToString(), new UTF8Encoding(false));
            return report.ToString();
        }

        static string BuildShip(Def def)
        {
            string dir = AliensDir + "/" + def.name;
            string fbx = dir + "/" + def.name + ".fbx";
            var importer = AssetImporter.GetAtPath(fbx) as ModelImporter;
            if (importer == null) return def.name + ": нет модели " + fbx + " — пропущен";

            // Один материал на корабль: текстура-палитра выбранного цвета, металлический блеск.
            string matPath = dir + "/" + def.name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Textures/" + def.name + "_" + def.color + ".png"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", 0.45f);
            mat.SetFloat("_Smoothness", 0.6f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);

            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(fbx))
                if (a is Material) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), a.name), mat);
            importer.SaveAndReimport();

            var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            string id = "Alien_" + def.name;
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject(id);
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                foreach (var c in model.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
                foreach (var l in model.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);

                model.transform.rotation = Quaternion.Euler(0f, def.yaw, 0f) * model.transform.rotation;
                Bounds b = RenderBounds(model);
                model.transform.localScale *= Length / Mathf.Max(b.size.x, b.size.z);
                b = RenderBounds(model);
                model.transform.position -= b.center;
                b = RenderBounds(model);

                var emitter = new GameObject("Emitter").transform;
                emitter.SetParent(root.transform, false);
                emitter.localPosition = new Vector3(0f, b.min.y - 6f, 0f);

                var col = root.AddComponent<BoxCollider>();
                col.center = b.center;
                col.size = Vector3.Scale(b.size, new Vector3(0.85f, 0.8f, 0.95f));

                string path = PrefabDir + "/" + id + ".prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                RenderPreviews(id, prefab);
                return id + ": размер=" + b.size.ToString("F0") + " → " + path;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static void RenderPreviews(string id, GameObject prefab)
        {
            var pru = new PreviewRenderUtility();
            try
            {
                var cam = pru.camera;
                cam.nearClipPlane = 0.5f;
                cam.farClipPlane = 4000f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.63f, 0.72f);
                pru.lights[0].intensity = 1.2f;
                pru.lights[0].transform.rotation = Quaternion.Euler(35f, -40f, 0f);
                pru.lights[1].intensity = 0.6f;
                pru.ambientColor = new Color(0.4f, 0.42f, 0.45f);

                var ship = Object.Instantiate(prefab);
                pru.AddSingleGO(ship);
                // Красный шар — точка излучателя (луч и сгустки), должна быть под корпусом.
                var red = Vfx.UnlitInstance(new Color(1f, 0.15f, 0.1f, 1f));
                pru.AddSingleGO(Vfx.Prim(PrimitiveType.Sphere, "EmitterMark", null, ship.transform.Find("Emitter").position, Vector3.one * 8f, red));

                Bounds b = RenderBounds(ship);
                float size = Mathf.Max(b.size.x, b.size.z) * 0.62f;
                // Сверху и сбоку нос (+Z) — справа.
                FleetBuilder.Shot(pru, PreviewDir + "/" + id + "_top.png", 900, 600, b.center + Vector3.up * 400f, Quaternion.LookRotation(Vector3.down, Vector3.left), true, size);
                FleetBuilder.Shot(pru, PreviewDir + "/" + id + "_side.png", 900, 600, b.center + Vector3.right * 400f, Quaternion.LookRotation(Vector3.left, Vector3.up), true, size);
                Vector3 far = b.center + new Vector3(260f, 140f, 300f);
                FleetBuilder.Shot(pru, PreviewDir + "/" + id + "_view.png", 900, 600, far, Quaternion.LookRotation(b.center - far), false, 40f);
                Object.DestroyImmediate(red);
            }
            finally { pru.Cleanup(); }
        }

        static Bounds RenderBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
#endif
