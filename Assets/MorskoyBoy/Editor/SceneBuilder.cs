#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Сборка сцены боя из кода. Запускается один раз — или снова, чтобы начать с чистого листа.
    /// Дальше сцена правится прямо в редакторе: точки расстановки, мостик, свет, материалы, настройки компонентов.
    /// Корабли боя случайные (каталог кораблей) и появляются во время игры в точках расстановки (см. GameManager).
    ///
    /// Материалы и меши, которые строители создают кодом, сохраняются ассетами в Generated — их тоже
    /// можно править. Пересборка затирает и сцену, и Generated.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/MorskoyBoy/Scenes/Battle.unity";
        const string GeneratedPath = "Assets/MorskoyBoy/Generated";
        const string CrosshairPath = "Assets/ThirdParty/Kenney/CrosshairPack/Glow/crosshair-007.png";

        // Расстановка в начале боя: игрок в центре, союзники уступом по бокам; противник напротив —
        // босс, четыре пришельца дугой или вражеская эскадра строем фронта носом к флоту.
        static readonly Vector3[] AllyPositions = { new Vector3(-300f, 0f, -40f), new Vector3(300f, 0f, -80f), new Vector3(-600f, 0f, -120f) };
        static readonly Vector3 BossPosition = new Vector3(0f, 0f, 1100f);
        static readonly Vector3[] AlienPositions = { new Vector3(-500f, 0f, 950f), new Vector3(-170f, 0f, 1050f), new Vector3(170f, 0f, 1050f), new Vector3(500f, 0f, 950f) };
        static readonly Vector3[] EnemyPositions = { new Vector3(-450f, 0f, 1500f), new Vector3(-150f, 0f, 1550f), new Vector3(150f, 0f, 1550f), new Vector3(450f, 0f, 1500f) };

        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("Морской бой",
                    "Сцена " + ScenePath + " и ассеты в " + GeneratedPath + " будут собраны заново из кода. " +
                    "Ручные правки в них пропадут.", "Собрать", "Отмена"))
                return;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(GeneratedPath);

            // --- игровой цикл, ввод, платформа, вибро ---
            var gm = new GameObject("MorskoyBoy").AddComponent<GameManager>();
            gm.gameObject.AddComponent<ShipInput>();
            gm.gameObject.AddComponent<PlatformAdapter>();
            gm.gameObject.AddComponent<HapticsAdapter>();
            gm.gameObject.AddComponent<BhapticsAdapter>();
            BhapticsSetup.EnsurePrefab(scene);

            // --- игрок: риг с камерой-головой, затемнение перед глазами; небо и море ---
            gm.rig = PlayerRig.Create();
            gm.fader = ScreenFader.Create(gm.rig.cam.transform);
            SetupEnvironment(gm.rig.cam);
            gm.sea = SeaSurface.Create(null);
            gm.sea.follow = gm.rig.transform;

            // --- мостик: в игре переезжает на корабль игрока; здесь стоит на высоте рубки над его точкой ---
            gm.bridge = Bridge.Build();
            gm.bridge.transform.position = new Vector3(0f, 20f, 0f);
            gm.rig.Follow(gm.bridge.headAnchor);

            // --- точки расстановки и каталог кораблей ---
            CatalogBuilder.Refresh();
            gm.catalog = CatalogBuilder.Load();
            Transform slots = new GameObject("Slots").transform;
            gm.playerSlot = Slot(slots, "Player", SlotKind.Player, Vector3.zero, 0f);
            gm.allySlots = new ShipSlot[AllyPositions.Length];
            for (int i = 0; i < AllyPositions.Length; i++) gm.allySlots[i] = Slot(slots, "Ally" + (i + 1), SlotKind.Ally, AllyPositions[i], 0f);
            gm.bossSlot = Slot(slots, "Boss", SlotKind.Boss, BossPosition, 180f);
            gm.alienSlots = new ShipSlot[AlienPositions.Length];
            for (int i = 0; i < AlienPositions.Length; i++) gm.alienSlots[i] = Slot(slots, "Alien" + (i + 1), SlotKind.Alien, AlienPositions[i], 180f);
            gm.enemySlots = new ShipSlot[EnemyPositions.Length];
            for (int i = 0; i < EnemyPositions.Length; i++) gm.enemySlots[i] = Slot(slots, "Enemy" + (i + 1), SlotKind.Enemy, EnemyPositions[i], 180f);

            BuildAim(gm);
            SaveGenerated(scene);

            EnsureFolder("Assets/MorskoyBoy/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            // Сцена — первой в списке сборки.
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            Selection.activeGameObject = gm.gameObject;
            Debug.Log("Морской бой: сцена собрана — " + ScenePath + ". Её можно править прямо в редакторе; нажмите Play.");
        }

        static ShipSlot Slot(Transform parent, string name, SlotKind kind, Vector3 pos, float heading)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, heading, 0f);
            var slot = go.AddComponent<ShipSlot>();
            slot.kind = kind;
            return slot;
        }

        /// <summary>Сумерки над открытым морем: холодный свет, туман к горизонту (раздел 6 GDD, «Арена»).</summary>
        static void SetupEnvironment(Camera cam)
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(14f, -150f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.72f, 0.8f, 1f);
            sun.intensity = 0.85f;
            sun.shadows = LightShadows.None;

            Color horizon = new Color(0.27f, 0.36f, 0.46f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.2f, 0.25f, 0.32f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 500f;
            RenderSettings.fogEndDistance = 7000f;
            RenderSettings.fogColor = horizon;

            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                var sky = new Material(skyShader);
                sky.SetFloat("_SunSize", 0.03f);
                sky.SetFloat("_AtmosphereThickness", 0.9f);
                sky.SetColor("_SkyTint", new Color(0.35f, 0.45f, 0.6f));
                sky.SetColor("_GroundColor", new Color(0.12f, 0.17f, 0.22f));
                sky.SetFloat("_Exposure", 0.55f);
                RenderSettings.skybox = sky;
                RenderSettings.sun = sun;
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            else
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = horizon;
            }
        }

        /// <summary>
        /// Прицельная марка — перекрестие Kenney (Crosshair Pack, CC0) поверх всего, — и тонкий луч
        /// от контроллера-указки; показывает их GameManager. Нет текстуры или шейдера — марка-шар.
        /// </summary>
        static void BuildAim(GameManager gm)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(CrosshairPath);
            var shader = Shader.Find("MorskoyBoy/Reticle");
            if (tex != null && shader != null)
            {
                const string matPath = "Assets/MorskoyBoy/Fx/Materials/Reticle.mat";
                EnsureFolder("Assets/MorskoyBoy/Fx/Materials");
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                mat.shader = shader;
                mat.mainTexture = tex;
                mat.color = new Color(0.3f, 1f, 0.4f, 0.9f);
                EditorUtility.SetDirty(mat);
                gm.reticle = Vfx.Prim(PrimitiveType.Quad, "Reticle", gm.transform, Vector3.zero, Vector3.one, mat).transform;
            }
            else
            {
                var reticleMat = Vfx.UnlitInstance(new Color(0.3f, 1f, 0.4f, 0.75f));
                gm.reticle = Vfx.Prim(PrimitiveType.Sphere, "Reticle", gm.transform, Vector3.zero, Vector3.one, reticleMat).transform;
            }
            gm.reticle.gameObject.SetActive(false);

            var lineGo = new GameObject("AimLine");
            lineGo.transform.SetParent(gm.transform, false);
            gm.aimLine = lineGo.AddComponent<LineRenderer>();
            gm.aimLine.useWorldSpace = true;
            gm.aimLine.positionCount = 2;
            gm.aimLine.startWidth = 0.008f;
            gm.aimLine.endWidth = 0.003f;
            gm.aimLine.sharedMaterial = Vfx.Unlit(new Color(0.5f, 0.9f, 1f, 0.5f));
            gm.aimLine.enabled = false;
        }

        /// <summary>
        /// Строители создают материалы и меши в памяти; чтобы сцена их сохранила и их можно было править,
        /// каждый становится ассетом в Generated. Модели из префабов уже ассеты — их не трогаем.
        /// </summary>
        static void SaveGenerated(Scene scene)
        {
            var saved = new HashSet<Object>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in r.sharedMaterials)
                        SaveAsset(m, r.gameObject.name, "Materials", ".mat", saved);
                foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>(true))
                    SaveAsset(f.sharedMesh, f.gameObject.name, "Meshes", ".asset", saved);
                foreach (MeshCollider c in root.GetComponentsInChildren<MeshCollider>(true))
                    SaveAsset(c.sharedMesh, c.gameObject.name, "Meshes", ".asset", saved);
                // Нарисованные кодом картинки экранов мостика (шкала РЛС, циферблат, помехи).
                foreach (UnityEngine.UI.RawImage img in root.GetComponentsInChildren<UnityEngine.UI.RawImage>(true))
                    SaveAsset(img.texture, img.gameObject.name, "Textures", ".asset", saved);
            }
            SaveAsset(RenderSettings.skybox, "Skybox", "Materials", ".mat", saved);
        }

        static void SaveAsset(Object o, string ownerName, string folder, string extension, HashSet<Object> saved)
        {
            if (o == null || EditorUtility.IsPersistent(o) || !saved.Add(o)) return;
            string dir = GeneratedPath + "/" + folder;
            EnsureFolder(dir);
            string name = o is Mesh && !string.IsNullOrEmpty(o.name) ? o.name : ownerName;
            AssetDatabase.CreateAsset(o, AssetDatabase.GenerateUniqueAssetPath(dir + "/" + name + extension));
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
#endif
