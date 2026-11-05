using System.Collections.Generic;
using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Материалы и эффекты. Взрывы, всплески, дульное пламя, вспышки и пожары — системы частиц из Resources/Fx
    /// («Морской бой → Собрать эффекты», текстуры Kenney и набор Particle System VFX); если их нет —
    /// заглушки из примитивов.
    /// </summary>
    public static class Vfx
    {
        // CreatePrimitive в сборке требует, чтобы эти типы не вырезал стриппинг кода, — держим ссылки на них.
        static readonly System.Type[] KeepForPrimitives =
        {
            typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider), typeof(SphereCollider),
            typeof(CapsuleCollider), typeof(MeshCollider)
        };

        static Material baseLit;
        static Material baseUnlit;
        static readonly Dictionary<Color, Material> sharedUnlit = new Dictionary<Color, Material>();
        static readonly Dictionary<string, GameObject> fxPrefabs = new Dictionary<string, GameObject>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { baseLit = null; baseUnlit = null; sharedUnlit.Clear(); fxPrefabs.Clear(); }

        static GameObject FxPrefab(string name)
        {
            GameObject p;
            if (!fxPrefabs.TryGetValue(name, out p))
            {
                p = Resources.Load<GameObject>("Fx/" + name);
                fxPrefabs[name] = p;
            }
            return p;
        }

        /// <summary>Разовый эффект из Resources/Fx: размер — масштабом, цвет — перекраской всех систем; удаляется сам.</summary>
        static bool SpawnFx(string name, Vector3 pos, Quaternion rot, float scale, Color? tint)
        {
            var prefab = FxPrefab(name);
            if (prefab == null) return false;
            var go = Object.Instantiate(prefab, pos, rot, World.Root);
            go.transform.localScale = Vector3.one * scale;
            float ttl = 0f;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
            {
                var main = ps.main;
                if (tint.HasValue) main.startColor = tint.Value;
                ttl = Mathf.Max(ttl, main.duration + main.startLifetime.constantMax);
            }
            Object.Destroy(go, ttl + 0.5f);
            return true;
        }

        /// <summary>
        /// Цвет материала: у частичного шейдера (Taproot/VFX Particle) это _TintColor с учётом его усиления,
        /// у остальных — обычный цвет.
        /// </summary>
        public static void SetTint(Material m, Color c)
        {
            if (m.HasProperty("_TintColor"))
            {
                float boost = m.HasProperty("_Boost") ? Mathf.Max(0.01f, m.GetFloat("_Boost")) : 1f;
                m.SetColor("_TintColor", new Color(c.r / boost, c.g / boost, c.b / boost, c.a / boost));
            }
            else m.color = c;
        }

        /// <summary>Пожар на палубе: пламя и чёрный дым, горит, пока жив объект-родитель.</summary>
        public static GameObject AttachFire(Transform parent, Vector3 localPos, float scale)
        {
            var prefab = FxPrefab("Fire");
            GameObject go;
            if (prefab != null)
            {
                go = Object.Instantiate(prefab, parent);
            }
            else
            {
                go = new GameObject("Fire");
                go.transform.SetParent(parent, false);
                go.AddComponent<SmokeTrail>();
            }
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

        static void Ensure()
        {
            if (baseLit != null) return;
            // Материал примитива по умолчанию есть в любом рендер-пайплайне (Built-in, URP).
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseLit = new Material(tmp.GetComponent<Renderer>().sharedMaterial);
            Object.DestroyImmediate(tmp);

            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Unlit/Color");
            baseUnlit = s != null ? new Material(s) : new Material(baseLit);
        }

        /// <summary>Освещаемый металл: латунь, сталь, окрашенные панели.</summary>
        public static Material Lit(Color color, float smoothness, float metallic)
        {
            var m = Lit(color, smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>Освещаемый матовый/глянцевый материал.</summary>
        public static Material Lit(Color color, float smoothness)
        {
            Ensure();
            var m = new Material(baseLit);
            m.color = color;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        /// <summary>Неосвещаемый материал (свечение, лучи, прицел). Общий на цвет — не менять его цвет на лету.</summary>
        public static Material Unlit(Color color)
        {
            Ensure();
            Material m;
            if (!sharedUnlit.TryGetValue(color, out m) || m == null)
            {
                m = new Material(baseUnlit);
                m.color = color;
                sharedUnlit[color] = m;
            }
            return m;
        }

        /// <summary>Отдельный экземпляр неосвещаемого материала, цвет которого можно менять.</summary>
        public static Material UnlitInstance(Color color)
        {
            Ensure();
            var m = new Material(baseUnlit);
            m.color = color;
            return m;
        }

        /// <summary>
        /// Копия модели. При сборке сцены в редакторе — экземпляр префаба: правки префаба модели
        /// доходят до кораблей в сцене.
        /// </summary>
        public static GameObject InstantiateModel(GameObject model, Transform parent)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) return (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(model, parent);
#endif
            return Object.Instantiate(model, parent, false);
        }

        public static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider)
            {
                var c = go.GetComponent<Collider>();
                if (c != null)
                {
                    c.enabled = false;
                    // Превью сцены в редакторе строится вне Play, там Destroy недоступен.
                    if (Application.isPlaying) Object.Destroy(c); else Object.DestroyImmediate(c);
                }
            }
            return go;
        }

        /// <summary>
        /// Эллипсоид, построенный кодом, с коллайдером по тому же мешу: форма попаданий точно совпадает
        /// с тем, что видно (SphereCollider на сплюснутой сфере был бы огромным шаром).
        /// </summary>
        public static GameObject Ellipsoid(string name, Transform parent, Vector3 localPos, Vector3 radii, Material mat, bool withCollider)
        {
            const int rings = 12, segments = 24;
            var verts = new Vector3[(rings + 1) * (segments + 1)];
            var tris = new int[rings * segments * 6];
            for (int i = 0; i <= rings; i++)
            {
                float phi = Mathf.PI * i / rings;   // 0 — верх, π — низ
                for (int j = 0; j <= segments; j++)
                {
                    float th = 2f * Mathf.PI * j / segments;
                    verts[i * (segments + 1) + j] = new Vector3(
                        radii.x * Mathf.Sin(phi) * Mathf.Cos(th),
                        radii.y * Mathf.Cos(phi),
                        radii.z * Mathf.Sin(phi) * Mathf.Sin(th));
                }
            }
            int t = 0;
            for (int i = 0; i < rings; i++)
            {
                for (int j = 0; j < segments; j++)
                {
                    int a = i * (segments + 1) + j, b = a + 1, c = a + segments + 1, d = c + 1;
                    tris[t++] = a; tris[t++] = b; tris[t++] = c;
                    tris[t++] = b; tris[t++] = d; tris[t++] = c;
                }
            }
            var mesh = new Mesh();
            mesh.name = name;
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (withCollider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        public static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
        }

        static void Puff(PrimitiveType type, Vector3 pos, Vector3 s0, Vector3 s1, Color c0, Color c1, float life, Vector3 vel)
        {
            Ensure();
            var go = Prim(type, "Fx", World.Root, pos, s0, baseUnlit);
            go.AddComponent<TimedFx>().Init(s0, s1, c0, c1, life, vel);
        }

        // Эффекты из Resources/Fx собраны под размер 10 м (вспышка — 20 м); size переводится в масштаб.

        /// <summary>Всплеск от промаха.</summary>
        public static void Splash(Vector3 pos, float size)
        {
            pos.y = 0f;
            if (SpawnFx("Splash", pos, Quaternion.identity, size / 10f, null)) return;
            Puff(PrimitiveType.Cylinder, pos, new Vector3(size * 0.5f, 0.2f, size * 0.5f), new Vector3(size, size * 1.6f, size),
                new Color(0.9f, 0.95f, 1f, 0.9f), new Color(0.9f, 0.95f, 1f, 0f), 1.6f, Vector3.zero);
        }

        /// <summary>Вспышка попадания или взрыв.</summary>
        public static void Explosion(Vector3 pos, float size)
        {
            if (SpawnFx("Explosion", pos, Quaternion.identity, size / 10f, null)) return;
            Puff(PrimitiveType.Sphere, pos, Vector3.one * size * 0.3f, Vector3.one * size,
                new Color(1f, 0.78f, 0.35f, 1f), new Color(1f, 0.2f, 0.05f, 0f), 0.7f, Vector3.zero);
            Puff(PrimitiveType.Sphere, pos, Vector3.one * size * 0.4f, Vector3.one * size * 1.6f,
                new Color(0.12f, 0.12f, 0.12f, 0.8f), new Color(0.2f, 0.2f, 0.2f, 0f), 2.2f, Vector3.up * size * 0.25f);
        }

        /// <summary>Дульное пламя и дым.</summary>
        public static void MuzzleFlash(Vector3 pos, Vector3 dir)
        {
            if (SpawnFx("MuzzleFlash", pos, Quaternion.LookRotation(dir), 1f, null)) return;
            Puff(PrimitiveType.Sphere, pos + dir * 4f, Vector3.one * 3f, Vector3.one * 9f,
                new Color(1f, 0.85f, 0.5f, 1f), new Color(1f, 0.4f, 0.1f, 0f), 0.25f, dir * 10f);
            Puff(PrimitiveType.Sphere, pos + dir * 6f, Vector3.one * 4f, Vector3.one * 16f,
                new Color(0.6f, 0.6f, 0.6f, 0.7f), new Color(0.6f, 0.6f, 0.6f, 0f), 2.5f, dir * 6f + Vector3.up * 2f);
        }

        /// <summary>Клуб чёрного дыма.</summary>
        public static void Smoke(Vector3 pos, float size)
        {
            if (SpawnFx("Smoke", pos, Quaternion.identity, size / 10f, null)) return;
            Puff(PrimitiveType.Sphere, pos, Vector3.one * size * 0.5f, Vector3.one * size * 2f,
                new Color(0.08f, 0.08f, 0.08f, 0.7f), new Color(0.2f, 0.2f, 0.2f, 0f), 3.5f, new Vector3(3f, 7f, 1f));
        }

        /// <summary>Цветная вспышка (сигналы и попадания по пришельцу).</summary>
        public static void Flash(Vector3 pos, float size, Color color)
        {
            if (SpawnFx("Flash", pos, Quaternion.identity, size / 20f, color)) return;
            Color end = color; end.a = 0f;
            Puff(PrimitiveType.Sphere, pos, Vector3.one * size * 0.4f, Vector3.one * size, color, end, 0.5f, Vector3.zero);
        }
    }
}
