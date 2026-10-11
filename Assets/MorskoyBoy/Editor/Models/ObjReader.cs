#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace MorskoyBoy.EditorTools
{
    /// <summary>
    /// Простой читатель OBJ, который, в отличие от импортёра Unity, сохраняет объекты «o» по отдельности.
    /// Координаты переводятся в левую систему Unity так же, как это делает стандартный импорт (x → −x).
    /// </summary>
    public class ObjReader
    {
        public class Part
        {
            public string name;
            public readonly List<string> materials = new List<string>();
            public readonly List<List<int[]>> faces = new List<List<int[]>>();   // по материалам: список полигонов (тройки v/vt)
            public Bounds bounds;
            public int FaceCount { get { int n = 0; foreach (var f in faces) n += f.Count; return n; } }
        }

        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> vt = new List<Vector2>();
        public readonly List<Part> parts = new List<Part>();

        public static ObjReader Load(string path)
        {
            var r = new ObjReader();
            Part cur = null;
            List<int[]> curFaces = null;
            var inv = CultureInfo.InvariantCulture;
            foreach (var line in File.ReadLines(path))
            {
                if (line.Length < 2) continue;
                if (line[0] == 'v' && line[1] == ' ')
                {
                    var p = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                    r.v.Add(new Vector3(-float.Parse(p[1], inv), float.Parse(p[2], inv), float.Parse(p[3], inv)));
                }
                else if (line[0] == 'v' && line[1] == 't')
                {
                    var p = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                    r.vt.Add(new Vector2(float.Parse(p[1], inv), float.Parse(p[2], inv)));
                }
                else if (line[0] == 'o' && line[1] == ' ')
                {
                    cur = new Part { name = line.Substring(2).Trim() };
                    r.parts.Add(cur);
                    curFaces = null;
                }
                else if (line.StartsWith("usemtl "))
                {
                    if (cur == null) { cur = new Part { name = "default" }; r.parts.Add(cur); }
                    string m = line.Substring(7).Trim();
                    int i = cur.materials.IndexOf(m);
                    if (i < 0) { cur.materials.Add(m); cur.faces.Add(new List<int[]>()); i = cur.materials.Count - 1; }
                    curFaces = cur.faces[i];
                }
                else if (line[0] == 'f' && line[1] == ' ')
                {
                    if (cur == null) { cur = new Part { name = "default" }; r.parts.Add(cur); }
                    if (curFaces == null) { cur.materials.Add(""); cur.faces.Add(new List<int[]>()); curFaces = cur.faces[cur.faces.Count - 1]; }
                    var p = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                    var poly = new int[(p.Length - 1) * 2];
                    for (int k = 1; k < p.Length; k++)
                    {
                        var s = p[k].Split('/');
                        int vi = int.Parse(s[0]);
                        int ti = s.Length > 1 && s[1].Length > 0 ? int.Parse(s[1]) : 0;
                        poly[(k - 1) * 2] = vi < 0 ? r.v.Count + vi : vi - 1;
                        poly[(k - 1) * 2 + 1] = ti == 0 ? -1 : (ti < 0 ? r.vt.Count + ti : ti - 1);
                    }
                    curFaces.Add(poly);
                }
            }
            foreach (var part in r.parts) part.bounds = r.PartBounds(part);
            return r;
        }

        Bounds PartBounds(Part part)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var list in part.faces)
                foreach (var poly in list)
                    for (int k = 0; k < poly.Length; k += 2)
                    {
                        if (!any) { b = new Bounds(v[poly[k]], Vector3.zero); any = true; }
                        else b.Encapsulate(v[poly[k]]);
                    }
            return b;
        }

        public Part Find(string prefix)
        {
            foreach (var p in parts) if (p.name.StartsWith(prefix)) return p;
            return null;
        }
    }
}
#endif
