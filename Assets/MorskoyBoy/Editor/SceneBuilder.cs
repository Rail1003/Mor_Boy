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
    /// Дальше сцена правится прямо в редакторе: корабли, мостик, свет, материалы, настройки компонентов.
    /// Игра сама ничего не строит и берёт всё из сцены (см. GameManager).
    ///
    /// Материалы и меши, которые строители создают кодом, сохраняются ассетами в Generated — их тоже
    /// можно править. Пересборка затирает и сцену, и Generated.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/MorskoyBoy/Scenes/Battle.unity";
        const string GeneratedPath = "Assets/MorskoyBoy/Generated";

        // Расстановка в начале боя: игрок в центре, союзники уступом по бокам, враг напротив.
        static readonly float[] AllyOffsets = { -300f, 300f, -600f, 600f, -900f, 900f };
        static readonly Vector3 AlienStart = new Vector3(0f, 0f, 900f);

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

            // --- игрок: риг с камерой-головой, затемнение перед глазами; небо и море ---
            gm.rig = PlayerRig.Create();
            gm.fader = ScreenFader.Create(gm.rig.cam.transform);
            SetupEnvironment(gm.rig.cam);
            gm.sea = SeaSurface.Create(null);
            gm.sea.follow = gm.rig.transform;

            // --- флот: корабль игрока с мостиком и союзники ---
            Transform fleet = new GameObject("Fleet").transform;
            gm.playerShip = PlaceShip(fleet, 0, Vector3.zero);
            gm.bridge = Bridge.Build();
            gm.bridge.transform.SetParent(gm.playerShip.bridgeAnchor, false);
            gm.playerShip.SetPlayer(true);
            gm.rig.Follow(gm.bridge.headAnchor);

            int allyCount = Mathf.Min(Balance.AllyCount, AllyOffsets.Length);
            gm.allies = new Ship[allyCount];
            for (int i = 0; i < allyCount; i++)
                gm.allies[i] = PlaceShip(fleet, i + 1, new Vector3(AllyOffsets[i], 0f, -40f * (i + 1)));

            // --- враг ---
            gm.alien = AlienShip.Create(AlienStart);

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

        static Ship PlaceShip(Transform parent, int index, Vector3 pos)
        {
            Ship s = ShipBuilder.Build(ShipBuilder.Names[index % ShipBuilder.Names.Length]);
            s.transform.SetParent(parent, false);
            s.motor.Place(pos, 0f);
            return s;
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

        /// <summary>Прицельная марка и тонкий луч от контроллера-указки; показывает их GameManager.</summary>
        static void BuildAim(GameManager gm)
        {
            var reticleMat = Vfx.UnlitInstance(new Color(0.3f, 1f, 0.4f, 0.75f));
            gm.reticle = Vfx.Prim(PrimitiveType.Sphere, "Reticle", gm.transform, Vector3.zero, Vector3.one, reticleMat).transform;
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
