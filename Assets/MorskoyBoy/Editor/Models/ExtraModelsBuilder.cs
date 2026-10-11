#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Настройка остальных моделей:
    ///  • Poseidon → префаб инопланетного корабля (Resources/Ships/Poseidon): нос к +Z, длина 220 м,
    ///    огни на материале Alien_Glow (AlienShip перекрашивает его по фазам), корпус — тёмный металл;
    ///  • Admiral Gorshkov → префаб фрегата в реальном масштабе (135 м) с текстурой;
    ///  • Simple Warships → материалы переведены на URP (иначе розовые).
    /// Меню: «Морской бой → Настроить остальные модели».
    /// </summary>
    public static class ExtraModelsBuilder
    {
        const string PoseidonFbx = "Assets/MorskoyBoy/Models/Poseidon/Poseidon.fbx";
        const string PoseidonDir = "Assets/MorskoyBoy/Models/Poseidon";
        public const string PoseidonPrefab = "Assets/MorskoyBoy/Resources/Ships/Poseidon.prefab";
        const float PoseidonLength = 220f;

        const string GorshkovObj = "Assets/MorskoyBoy/Models/AdmiralGorshkov/AdmiralGorshkov.obj";
        const string GorshkovDir = "Assets/MorskoyBoy/Models/AdmiralGorshkov";
        const string GorshkovPrefab = "Assets/MorskoyBoy/Models/AdmiralGorshkov/AdmiralGorshkov.prefab";
        const float GorshkovLength = 135f;

        static readonly string[] PoseidonGlow = { "light", "light1", "light2", "light3", "porta" };

        [MenuItem("Морской бой/Настроить остальные модели")]
        public static void BuildMenu() { Debug.Log(Build()); }

        public static string Build()
        {
            return BuildPoseidon() + "\n" + BuildGorshkov() + "\n" + FixSimpleWarships();
        }

        static Material Mat(string path, string shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = Shader.Find(shader);
            return m;
        }

        static string BuildPoseidon()
        {
            var hull = Mat(PoseidonDir + "/Alien_Hull.mat", "Universal Render Pipeline/Lit");
            hull.SetColor("_BaseColor", new Color(0.07f, 0.08f, 0.11f));
            hull.SetFloat("_Metallic", 0.6f);
            hull.SetFloat("_Smoothness", 0.85f);
            var glow = Mat(PoseidonDir + "/Alien_Glow.mat", "Universal Render Pipeline/Unlit");
            glow.SetColor("_BaseColor", new Color(0.2f, 0.9f, 1f));
            EditorUtility.SetDirty(hull);
            EditorUtility.SetDirty(glow);

            // Все материалы FBX подменяются на два своих.
            var importer = (ModelImporter)AssetImporter.GetAtPath(PoseidonFbx);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(PoseidonFbx))
            {
                if (!(m is Material)) continue;
                bool isGlow = System.Array.IndexOf(PoseidonGlow, m.name) >= 0;
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), isGlow ? glow : hull);
            }
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();

            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(PoseidonFbx);
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Poseidon");
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, scene);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                // Нос модели смотрит в +X — разворачиваем к +Z.
                model.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                Bounds b = WorldBounds(model);
                float scale = PoseidonLength / b.size.z;
                model.transform.localScale = Vector3.one * scale;
                b = WorldBounds(model);
                model.transform.localPosition = -b.center;
                b = WorldBounds(model);

                var emitter = new GameObject("Emitter").transform;
                emitter.SetParent(root.transform, false);
                emitter.localPosition = new Vector3(0f, b.min.y - 6f, 0f);

                var col = root.AddComponent<BoxCollider>();
                col.center = b.center;
                col.size = Vector3.Scale(b.size, new Vector3(0.85f, 0.8f, 0.95f));

                PrefabUtility.SaveAsPrefabAsset(root, PoseidonPrefab);
                return "Poseidon: " + PoseidonPrefab + " size=" + b.size.ToString("F0");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static string BuildGorshkov()
        {
            var mat = Mat(GorshkovDir + "/AdmiralGorshkov.mat", "Universal Render Pipeline/Lit");
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(GorshkovDir + "/AdmiralGorshkov.png"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(mat);

            var importer = (ModelImporter)AssetImporter.GetAtPath(GorshkovObj);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(GorshkovObj))
                if (m is Material) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
            importer.SaveAndReimport();

            var src = AssetDatabase.LoadAssetAtPath<GameObject>(GorshkovObj);
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("AdmiralGorshkov");
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                Bounds b = WorldBounds(model);
                model.transform.localScale = Vector3.one * (GorshkovLength / b.size.z);
                b = WorldBounds(model);
                model.transform.localPosition = new Vector3(-b.center.x, 0f, -b.center.z);
                PrefabUtility.SaveAsPrefabAsset(root, GorshkovPrefab);
                b = WorldBounds(root);
                return "Gorshkov: " + GorshkovPrefab + " size=" + b.size.ToString("F0") + " minY=" + b.min.y.ToString("F1");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static string FixSimpleWarships()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Simple Warships" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline")) continue;
                Color c = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                Texture t = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                m.shader = Shader.Find("Universal Render Pipeline/Lit");
                m.SetColor("_BaseColor", c);
                if (t != null) m.SetTexture("_BaseMap", t);
                m.SetFloat("_Smoothness", 0.2f);
                EditorUtility.SetDirty(m);
                n++;
            }
            AssetDatabase.SaveAssets();
            return "Simple Warships: материалов переведено на URP — " + n;
        }

        static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
#endif
