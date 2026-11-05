#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Эффекты боя → префабы Resources/Fx (их зовёт Vfx): Explosion, Splash, MuzzleFlash, Smoke, Flash, Fire.
    /// Текстуры — Kenney (Smoke Particles, Particle Pack, CC0): кадры взрыва, дыма, всплеска и вспышки
    /// собираются в атласы для покадровой анимации; шейдер и готовые системы ImpactBurst, TorchFire,
    /// SparkleBurst — из набора Particle System VFX Vol.1 (вложены в наши префабы).
    /// Размер эффектов — 10 м (вспышка — 20 м) при масштабе 1. Картинки для проверки — Logs/FxPreview.
    /// Меню: «Морской бой → Собрать эффекты».
    /// </summary>
    public static class FxBuilder
    {
        const string Kenney = "Assets/ThirdParty/Kenney";
        const string Pack = "Assets/ThirdParty/ParticleSystemVFXVol1";
        const string TexDir = "Assets/MorskoyBoy/Fx/Textures";
        const string MatDir = "Assets/MorskoyBoy/Fx/Materials";
        const string PrefabDir = "Assets/MorskoyBoy/Resources/Fx";
        const string PreviewDir = "Logs/FxPreview";

        static Texture2D erosion;

        [MenuItem("Морской бой/Собрать эффекты")]
        public static void BuildMenu() { Debug.Log(Build()); }

        public static string Build()
        {
            Directory.CreateDirectory(TexDir);
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(PreviewDir);
            if (Shader.Find("Taproot/VFX Particle") == null) return "Эффекты: нет шейдера Taproot/VFX Particle (папка " + Pack + ")";
            erosion = AssetDatabase.LoadAssetAtPath<Texture2D>(Pack + "/Textures/T_Erosion.png");

            // --- атласы покадровой анимации и одиночные текстуры ---
            var explosionTex = Sheet("Explosion_Sheet", Kenney + "/SmokeParticles/Explosion", "explosion", 9, 3, 256);
            var smokeTex = Sheet("BlackSmoke_Sheet", Kenney + "/SmokeParticles/Black smoke", "blackSmoke", 25, 5, 256);
            var puffTex = Sheet("WhitePuff_Sheet", Kenney + "/SmokeParticles/White puff", "whitePuff", 25, 5, 256);
            var flashTex = Sheet("Flash_Sheet", Kenney + "/SmokeParticles/Flash", "flash", 9, 3, 256);
            var fireTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Kenney + "/ParticlePack/fire_01.png");
            var sparkTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Kenney + "/ParticlePack/spark_05.png");
            var muzzleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Kenney + "/ParticlePack/muzzle_02.png");
            var ringTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Kenney + "/ParticlePack/circle_05.png");

            // --- материалы: альфа-смешение для дыма и воды, сложение для огня и искр ---
            var mExplosion = Mat("Fx_Explosion", explosionTex, false, 0f);
            var mSmoke = Mat("Fx_Smoke", smokeTex, false, 0.5f);
            var mPuff = Mat("Fx_Puff", puffTex, false, 0.35f);
            var mFlash = Mat("Fx_Flash", flashTex, true, 0f);
            var mFire = Mat("Fx_Fire", fireTex, true, 0.3f);
            var mSpark = Mat("Fx_Spark", sparkTex, true, 0f);
            var mMuzzle = Mat("Fx_Muzzle", muzzleTex, true, 0f);
            var mRing = Mat("Fx_Ring", ringTex, false, 0f);

            var report = new StringBuilder("Эффекты:");
            report.Append(' ').Append(Save("Explosion", root => Explosion(root, mExplosion, mFlash, mSpark, mSmoke)));
            report.Append(' ').Append(Save("Splash", root => Splash(root, mPuff, mRing)));
            report.Append(' ').Append(Save("MuzzleFlash", root => MuzzleFlash(root, mMuzzle, mExplosion, mPuff)));
            report.Append(' ').Append(Save("Smoke", root => SmokeCloud(root, mSmoke)));
            report.Append(' ').Append(Save("Flash", root => Flash(root, mFlash, mSpark)));
            report.Append(' ').Append(Save("Fire", root => Fire(root, mFire, mSmoke, mSpark)));
            AssetDatabase.SaveAssets();
            return report.ToString() + " → " + PrefabDir;
        }

        // ---------- эффекты (масштаб 1 = 10 м) ----------

        static void Explosion(Transform root, Material fireball, Material flash, Material spark, Material smoke)
        {
            var f = Sys("Fireball", root, fireball);
            Burst(f, 0f, 3); Life(f, 0.7f, 0.95f); Size(f, 8f, 12f); Speed(f, 0f, 3f); RandomSpin(f);
            Sphere(f, 1.5f); Sheet(f, 3, 3); Fade(f, Color.white, Color.white, 1f, 0f); Grow(f, 0.7f, 1.3f);

            var fl = Sys("Flash", root, flash);
            Burst(fl, 0f, 1); Life(fl, 0.25f, 0.25f); Size(fl, 14f, 16f); Speed(fl, 0f, 0f); RandomSpin(fl);
            Sheet(fl, 3, 3); Tint(fl, new Color(1f, 0.85f, 0.6f));

            var s = Sys("Sparks", root, spark);
            Burst(s, 0f, 25); Life(s, 0.6f, 1.2f); Size(s, 0.4f, 0.9f); Speed(s, 12f, 25f); Gravity(s, 1.5f);
            Sphere(s, 1f); Tint(s, new Color(1f, 0.75f, 0.35f)); Fade(s, Color.white, new Color(1f, 0.4f, 0.1f), 1f, 0f);
            Stretch(s, 0.08f);

            var sm = Sys("Smoke", root, smoke);
            Burst(sm, 0.1f, 4); Life(sm, 2.5f, 3.5f); Size(sm, 8f, 14f); Speed(sm, 1f, 3f); RandomSpin(sm);
            Sphere(sm, 2f); Sheet(sm, 5, 5); Fade(sm, Color.white, Color.white, 0.85f, 0f); Grow(sm, 0.6f, 1.7f); Rise(sm, 2f);

            Nest(root, Pack + "/Prefabs/ImpactBurst.prefab", 3f);
        }

        static void Splash(Transform root, Material puff, Material ring)
        {
            var col = Sys("Column", root, puff);
            Burst(col, 0f, 10); Life(col, 1.2f, 1.8f); Size(col, 3f, 5f); Speed(col, 10f, 18f); Gravity(col, 1f); RandomSpin(col);
            Cone(col, 12f, 1.5f, new Vector3(-90f, 0f, 0f)); Sheet(col, 5, 5); Grow(col, 0.6f, 1.8f);
            Fade(col, new Color(0.92f, 0.96f, 1f), new Color(0.85f, 0.92f, 1f), 0.95f, 0f);

            var spray = Sys("Spray", root, puff);
            Burst(spray, 0f, 12); Life(spray, 0.8f, 1f); Size(spray, 2f, 3f); Speed(spray, 6f, 10f); Gravity(spray, 0.6f);
            var sh = spray.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 2f; sh.rotation = new Vector3(-90f, 0f, 0f);
            Sheet(spray, 5, 5); Fade(spray, Color.white, Color.white, 0.8f, 0f);

            var foam = Sys("Foam", root, ring);
            Burst(foam, 0f, 1); Life(foam, 1.6f, 1.6f); Size(foam, 6f, 6f); Speed(foam, 0f, 0f);
            Grow(foam, 1f, 3.5f); Fade(foam, Color.white, Color.white, 0.7f, 0f);
            foam.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            foam.transform.localPosition = Vector3.up * 0.3f;
        }

        static void MuzzleFlash(Transform root, Material muzzle, Material fireball, Material puff)
        {
            var fl = Sys("Flash", root, muzzle);
            Burst(fl, 0f, 1); Life(fl, 0.12f, 0.12f); Size(fl, 8f, 8f); Speed(fl, 0f, 0f); RandomSpin(fl);
            fl.transform.localPosition = Vector3.forward * 3f;
            Tint(fl, new Color(1f, 0.85f, 0.55f));

            var fire = Sys("Fire", root, fireball);
            Burst(fire, 0f, 2); Life(fire, 0.3f, 0.4f); Size(fire, 3f, 5f); Speed(fire, 12f, 18f);
            Cone(fire, 8f, 0.5f, Vector3.zero); Sheet(fire, 3, 3); Fade(fire, Color.white, Color.white, 1f, 0f);

            // Дым остаётся висеть там, где был выстрел, — корабль уходит из него.
            var smoke = Sys("Smoke", root, puff);
            Burst(smoke, 0f, 6); Life(smoke, 2f, 3f); Size(smoke, 4f, 7f); Speed(smoke, 6f, 14f); RandomSpin(smoke);
            Cone(smoke, 15f, 1f, Vector3.zero); Sheet(smoke, 5, 5); Grow(smoke, 0.8f, 2f); Rise(smoke, 1f);
            Fade(smoke, new Color(0.8f, 0.8f, 0.8f), new Color(0.65f, 0.65f, 0.65f), 0.6f, 0f);
            var main = smoke.main; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var drag = smoke.limitVelocityOverLifetime; drag.enabled = true; drag.drag = 1.2f;
        }

        static void SmokeCloud(Transform root, Material smoke)
        {
            var sm = Sys("Smoke", root, smoke);
            Burst(sm, 0f, 3); Life(sm, 2.5f, 3.5f); Size(sm, 8f, 12f); Speed(sm, 1f, 2f); RandomSpin(sm);
            Sphere(sm, 1.5f); Sheet(sm, 5, 5); Grow(sm, 0.6f, 1.6f); Rise(sm, 3f); Fade(sm, Color.white, Color.white, 0.75f, 0f);
        }

        /// <summary>Цветная вспышка (единица — 20 м): Vfx перекрашивает все системы в цвет фазы пришельца.</summary>
        static void Flash(Transform root, Material flash, Material spark)
        {
            var fl = Sys("Flash", root, flash);
            Burst(fl, 0f, 1); Life(fl, 0.4f, 0.4f); Size(fl, 20f, 22f); Speed(fl, 0f, 0f); RandomSpin(fl); Sheet(fl, 3, 3);

            var s = Sys("Sparks", root, spark);
            Burst(s, 0f, 15); Life(s, 0.4f, 0.6f); Size(s, 0.6f, 1f); Speed(s, 15f, 30f); Sphere(s, 1f);
            Fade(s, Color.white, Color.white, 1f, 0f); Stretch(s, 0.06f);

            Nest(root, Pack + "/Prefabs/SparkleBurst.prefab", 4f);
        }

        /// <summary>Пожар на палубе (масштаб 1 ≈ 5 м огня): пламя держится на корабле, дым тянется за ним по ветру.</summary>
        static void Fire(Transform root, Material fire, Material smoke, Material spark)
        {
            var f = Sys("Flames", root, fire);
            Loop(f, 20f); Life(f, 0.7f, 1.1f); Size(f, 5f, 9f); Speed(f, 3f, 5f); RandomSpin(f);
            Cone(f, 10f, 1.5f, new Vector3(-90f, 0f, 0f)); Grow(f, 1f, 0.4f);
            Fade(f, new Color(1f, 0.75f, 0.3f), new Color(1f, 0.25f, 0.05f), 1f, 0f);

            var sm = Sys("Smoke", root, smoke);
            Loop(sm, 4f); Life(sm, 4f, 6f); Size(sm, 5f, 8f); Speed(sm, 3f, 5f); RandomSpin(sm);
            Cone(sm, 8f, 1.5f, new Vector3(-90f, 0f, 0f)); Sheet(sm, 5, 5); Grow(sm, 1f, 2.6f);
            Fade(sm, Color.white, Color.white, 0.75f, 0f);
            var main = sm.main; main.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.transform.localPosition = Vector3.up * 3f;

            var e = Sys("Embers", root, spark);
            Loop(e, 6f); Life(e, 1.2f, 1.8f); Size(e, 0.2f, 0.4f); Speed(e, 4f, 8f);
            Cone(e, 25f, 1f, new Vector3(-90f, 0f, 0f)); Fade(e, new Color(1f, 0.7f, 0.3f), new Color(1f, 0.3f, 0.1f), 1f, 0f);

            Nest(root, Pack + "/Prefabs/TorchFire.prefab", 5f);
        }

        // ---------- настройка систем ----------

        static ParticleSystem Sys(string name, Transform parent, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 200;
            main.startColor = Color.white;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var sh = ps.shape;
            sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static void Burst(ParticleSystem ps, float time, int count)
        {
            var em = ps.emission;
            em.enabled = true;
            em.SetBursts(new[] { new ParticleSystem.Burst(time, (short)count) });
        }

        static void Loop(ParticleSystem ps, float rate)
        {
            var main = ps.main;
            main.loop = true;
            main.duration = 2f;
            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = rate;
        }

        static void Life(ParticleSystem ps, float a, float b) { var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(a, b); }
        static void Size(ParticleSystem ps, float a, float b) { var m = ps.main; m.startSize = new ParticleSystem.MinMaxCurve(a, b); }
        static void Speed(ParticleSystem ps, float a, float b) { var m = ps.main; m.startSpeed = new ParticleSystem.MinMaxCurve(a, b); }
        static void Gravity(ParticleSystem ps, float g) { var m = ps.main; m.gravityModifier = g; }
        static void Tint(ParticleSystem ps, Color c) { var m = ps.main; m.startColor = c; }
        static void RandomSpin(ParticleSystem ps) { var m = ps.main; m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f); }

        static void Sphere(ParticleSystem ps, float radius)
        {
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;
        }

        static void Cone(ParticleSystem ps, float angle, float radius, Vector3 rotation)
        {
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = angle;
            sh.radius = radius;
            sh.rotation = rotation;
        }

        static void Sheet(ParticleSystem ps, int x, int y)
        {
            var t = ps.textureSheetAnimation;
            t.enabled = true;
            t.numTilesX = x;
            t.numTilesY = y;
            t.animation = ParticleSystemAnimationType.WholeSheet;
            t.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        }

        static void Fade(ParticleSystem ps, Color from, Color to, float a0, float a1)
        {
            var c = ps.colorOverLifetime;
            c.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
                      new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a0, 0.2f), new GradientAlphaKey(a1, 1f) });
            c.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Grow(ParticleSystem ps, float s0, float s1)
        {
            var s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, s0, 1f, s1));
        }

        static void Rise(ParticleSystem ps, float speed)
        {
            var v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(0f);
            v.y = new ParticleSystem.MinMaxCurve(speed);
            v.z = new ParticleSystem.MinMaxCurve(0f);
        }

        static void Stretch(ParticleSystem ps, float velocityScale)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = velocityScale;
            r.lengthScale = 1f;
        }

        /// <summary>Готовый эффект набора внутрь нашего (вложенный префаб, масштаб под корабли).</summary>
        static void Nest(Transform root, string prefabPath, float scale)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.gameObject.scene);
            inst.transform.SetParent(root, false);
            inst.transform.localScale = Vector3.one * scale;
        }

        // ---------- материалы, атласы, сохранение ----------

        static Material Mat(string name, Texture2D tex, bool additive, float erosionAmount)
        {
            string path = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Taproot/VFX Particle"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("Taproot/VFX Particle");
            m.SetTexture("_MainTex", tex);
            m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            m.SetFloat("_Boost", 2f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetTexture("_ErosionTex", erosion);
            m.SetFloat("_Erosion", erosionAmount);
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Атлас из отдельных кадров Kenney: кадр вписывается в клетку cell × cell по центру, слева направо, сверху вниз —
        /// в том порядке, в каком их проигрывает покадровая анимация частиц. Исходные PNG читаются как файлы.
        /// </summary>
        static Texture2D Sheet(string name, string folder, string prefix, int frames, int cols, int cell)
        {
            string outPath = TexDir + "/" + name + ".png";
            int rows = Mathf.CeilToInt(frames / (float)cols);
            var sheet = new Texture2D(cols * cell, rows * cell, TextureFormat.RGBA32, false);
            var clear = new Color32[sheet.width * sheet.height];
            sheet.SetPixels32(clear);
            for (int i = 0; i < frames; i++)
            {
                string file = folder + "/" + prefix + i.ToString("00") + ".png";
                if (!File.Exists(file)) continue;
                var src = new Texture2D(2, 2);
                src.LoadImage(File.ReadAllBytes(file));
                float k = cell / (float)Mathf.Max(src.width, src.height);
                int w = Mathf.RoundToInt(src.width * k), h = Mathf.RoundToInt(src.height * k);
                int ox = (i % cols) * cell + (cell - w) / 2;
                int oy = (rows - 1 - i / cols) * cell + (cell - h) / 2;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        sheet.SetPixel(ox + x, oy + y, src.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h));
                Object.DestroyImmediate(src);
            }
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(outPath);
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        static string Save(string name, System.Action<Transform> build)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                build(root.transform);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + name + ".prefab");
                Preview(name, prefab);
                return name;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        /// <summary>Два кадра эффекта (0,2 с и 1 с), отсимулированные на месте, на фоне неба и воды.</summary>
        static void Preview(string name, GameObject prefab)
        {
            var pru = new PreviewRenderUtility();
            var water = Vfx.UnlitInstance(new Color(0.1f, 0.24f, 0.36f, 1f));
            try
            {
                var cam = pru.camera;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 1000f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.63f, 0.72f);
                var plane = Vfx.Prim(PrimitiveType.Quad, "Water", null, Vector3.zero, Vector3.one * 400f, water);
                plane.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                pru.AddSingleGO(plane);
                var go = Object.Instantiate(prefab, new Vector3(0f, name == "Splash" ? 0f : 8f, 0f), name == "MuzzleFlash" ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity);
                pru.AddSingleGO(go);
                foreach (float t in new[] { 0.2f, 1f })
                {
                    foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
                        ps.Simulate(t, false, true, true);
                    FleetBuilder.Shot(pru, PreviewDir + "/" + name + "_" + (t < 0.5f ? "early" : "late") + ".png", 640, 480,
                        new Vector3(0f, 10f, -45f), Quaternion.LookRotation(new Vector3(0f, 8f, 0f) - new Vector3(0f, 10f, -45f)), false, 50f);
                }
            }
            finally
            {
                pru.Cleanup();
                Object.DestroyImmediate(water);
            }
        }
    }
}
#endif
