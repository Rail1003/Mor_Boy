using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>Видимая поверхность: сетка с волнами вокруг игрока и плоская вода до горизонта.</summary>
    public class SeaSurface : MonoBehaviour
    {
        const int N = 100;
        const float Cell = 10f;
        const float FarLevel = -2.2f;

        public Transform follow;
        Mesh mesh;
        Vector3[] verts;
        float[] edgeFade;

        public static SeaSurface Create(Transform parent)
        {
            var mat = Vfx.Lit(new Color(0.07f, 0.13f, 0.19f), 0.85f);

            var go = new GameObject("Sea");
            go.transform.SetParent(parent, false);
            var sea = go.AddComponent<SeaSurface>();
            go.AddComponent<MeshFilter>().sharedMesh = sea.BuildMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;

            var far = Vfx.Prim(PrimitiveType.Quad, "SeaFar", go.transform, new Vector3(0f, FarLevel, 0f), new Vector3(40000f, 40000f, 1f), mat);
            far.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return sea;
        }

        // Сетка в сцене — плоская, для вида в редакторе; в игре строится своя, с волнами.
        void Awake() { GetComponent<MeshFilter>().sharedMesh = BuildMesh(); }

        void OnDestroy() { if (mesh != null) Destroy(mesh); }

        Mesh BuildMesh()
        {
            int side = N + 1;
            verts = new Vector3[side * side];
            edgeFade = new float[side * side];
            var tris = new int[N * N * 6];
            float half = N * Cell * 0.5f;
            for (int j = 0; j < side; j++)
            {
                for (int i = 0; i < side; i++)
                {
                    int idx = j * side + i;
                    verts[idx] = new Vector3(i * Cell - half, 0f, j * Cell - half);
                    float ex = Mathf.Min(i, N - i) / (N * 0.15f);
                    float ez = Mathf.Min(j, N - j) / (N * 0.15f);
                    edgeFade[idx] = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(ex, ez)));
                }
            }
            int t = 0;
            for (int j = 0; j < N; j++)
            {
                for (int i = 0; i < N; i++)
                {
                    int v00 = j * side + i, v10 = v00 + 1, v01 = v00 + side, v11 = v01 + 1;
                    tris[t++] = v00; tris[t++] = v01; tris[t++] = v10;
                    tris[t++] = v10; tris[t++] = v01; tris[t++] = v11;
                }
            }
            mesh = new Mesh();
            mesh.name = "SeaGrid";
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(N * Cell, 20f, N * Cell));
            return mesh;
        }

        void LateUpdate()
        {
            if (follow != null)
            {
                Vector3 p = follow.position;
                transform.position = new Vector3(Mathf.Round(p.x / Cell) * Cell, 0f, Mathf.Round(p.z / Cell) * Cell);
            }
            Vector3 origin = transform.position;
            float time = Time.time;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                float f = edgeFade[i];
                v.y = Sea.Height(origin.x + v.x, origin.z + v.z, time) * f + (1f - f) * (FarLevel + 0.05f);
                verts[i] = v;
            }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(N * Cell, 20f, N * Cell));
        }
    }
}
