using System.Collections.Generic;
using UnityEngine;

/// Builds small low-poly models from balls and cones, painted with vertex colours (shader AutoMars/Painted Lit).
/// The harmless creatures are made with it: a whole animal is one mesh and one material.
public class PaintedMesh
{
    readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
    readonly List<Color> c = new List<Color>();
    readonly List<int> t = new List<int>();

    static Material mat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { mat = null; }

    /// The shared material (Resources/Life/Painted Lit).
    public static Material Mat
    {
        get
        {
            if (mat == null) mat = Resources.Load<Material>("Life/Painted Lit");
            if (mat == null) mat = new Material(Shader.Find("AutoMars/Painted Lit")) { name = "Painted Lit (runtime)", enableInstancing = true };
            return mat;
        }
    }

    static Color Lin(Color k, bool glow)
    {
        k = QualitySettings.activeColorSpace == ColorSpace.Linear ? k.linear : k;
        k.a = glow ? 0f : 1f;
        return k;
    }

    /// An egg shape. top / bottom colours blend over its height. detail 1 = 80 faces, 2 = 320.
    public PaintedMesh Ball(Vector3 at, Vector3 size, Color top, Color? bottom = null, bool glow = false, int detail = 1, bool smooth = false, Quaternion? turn = null)
    {
        var faces = Ico(detail);
        Color a = Lin(top, glow), b = Lin(bottom ?? top, glow);
        Quaternion q = turn ?? Quaternion.identity;
        Vector3 half = size * 0.5f;
        for (int i = 0; i < faces.Count; i += 3)
        {
            Vector3 p0 = faces[i], p1 = faces[i + 1], p2 = faces[i + 2];
            Vector3 q0 = at + q * Vector3.Scale(p0, half), q1 = at + q * Vector3.Scale(p1, half), q2 = at + q * Vector3.Scale(p2, half);
            Vector3 flat = Vector3.Cross(q1 - q0, q2 - q0).normalized;
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = k == 0 ? p0 : k == 1 ? p1 : p2;
                t.Add(v.Count);
                v.Add(k == 0 ? q0 : k == 1 ? q1 : q2);
                n.Add(smooth ? (q * new Vector3(p.x / Mathf.Max(0.001f, half.x), p.y / Mathf.Max(0.001f, half.y), p.z / Mathf.Max(0.001f, half.z))).normalized : flat);
                c.Add(Color.Lerp(b, a, Mathf.SmoothStep(0f, 1f, p.y * 0.5f + 0.5f)));
            }
        }
        return this;
    }

    /// A cone or a tube from one point to another.
    public PaintedMesh Cone(Vector3 from, Vector3 to, float r0, float r1, Color a, Color? b = null, bool glow = false, int sides = 6)
    {
        Color ca = Lin(a, glow), cb = Lin(b ?? a, glow);
        Vector3 d = to - from;
        if (d.sqrMagnitude < 1e-6f) return this;
        Quaternion q = Quaternion.FromToRotation(Vector3.up, d.normalized);
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 e0 = q * new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), e1 = q * new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            Tri(from + e0 * r0, to + e0 * r1, to + e1 * r1, ca, cb, cb);
            Tri(from + e0 * r0, to + e1 * r1, from + e1 * r0, ca, cb, ca);
            if (r1 > 0.001f) Tri(to, to + e1 * r1, to + e0 * r1, cb, cb, cb);
            if (r0 > 0.001f) Tri(from, from + e0 * r0, from + e1 * r0, ca, ca, ca);
        }
        return this;
    }

    void Tri(Vector3 a, Vector3 b, Vector3 d, Color ca, Color cb, Color cd)
    {
        Vector3 nn = Vector3.Cross(b - a, d - a);
        if (nn.sqrMagnitude < 1e-10f) return;
        nn.Normalize();
        t.Add(v.Count); v.Add(a); n.Add(nn); c.Add(ca);
        t.Add(v.Count); v.Add(b); n.Add(nn); c.Add(cb);
        t.Add(v.Count); v.Add(d); n.Add(nn); c.Add(cd);
    }

    public Mesh Make(string name)
    {
        var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return m;
    }

    /// A child object that shows this mesh.
    public static Transform Show(Transform parent, string name, Mesh mesh, bool shadow = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Mat;
        r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go.transform;
    }

    static readonly Dictionary<int, List<Vector3>> icos = new Dictionary<int, List<Vector3>>();

    static List<Vector3> Ico(int detail)
    {
        List<Vector3> l;
        if (icos.TryGetValue(detail, out l)) return l;
        float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var p = new[]
        {
            new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0), new Vector3(0, -1, g), new Vector3(0, 1, g),
            new Vector3(0, -1, -g), new Vector3(0, 1, -g), new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
        };
        int[] f =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        l = new List<Vector3>();
        foreach (int i in f) l.Add(p[i].normalized);
        for (int d = 0; d < detail; d++)
        {
            var m = new List<Vector3>(l.Count * 4);
            for (int i = 0; i < l.Count; i += 3)
            {
                Vector3 a = l[i], b = l[i + 1], c = l[i + 2], ab = ((a + b) * 0.5f).normalized, bc = ((b + c) * 0.5f).normalized, ca = ((c + a) * 0.5f).normalized;
                m.Add(a); m.Add(ab); m.Add(ca); m.Add(ab); m.Add(b); m.Add(bc); m.Add(ca); m.Add(bc); m.Add(c); m.Add(ab); m.Add(bc); m.Add(ca);
            }
            l = m;
        }
        // Unity: clockwise = facing out
        for (int i = 0; i < l.Count; i += 3)
            if (Vector3.Dot(Vector3.Cross(l[i + 1] - l[i], l[i + 2] - l[i]), l[i]) < 0f) { var x = l[i + 1]; l[i + 1] = l[i + 2]; l[i + 2] = x; }
        icos[detail] = l;
        return l;
    }
}
