using System.Collections.Generic;
using UnityEngine;

/// Builds crystals as meshes: six-sided columns with a crooked tip (shader AutoMars/Crystal). The rocks to mine are made
/// with it in the editor; the shards that fly out of them and the pieces he picks up are made with it in the game.
public class CrystalMesh
{
    readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
    readonly List<Color> c = new List<Color>();
    readonly List<int> t = new List<int>();

    static Mesh piece, splinter;
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { piece = null; splinter = null; mats.Clear(); }

    /// The crystal colours of the game: Resources/World/Crystal Teal, Crystal Pink ...
    public static Material Mat(string colour)
    {
        if (mats.TryGetValue(colour, out var m) && m != null) return m;
        m = Resources.Load<Material>("World/Crystal " + colour);
        if (m == null) m = Resources.Load<Material>("World/Crystal Teal");
        if (m == null) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.1f, 0.85f, 0.8f) };
        return mats[colour] = m;
    }

    public bool Empty => t.Count == 0;

    /// One crystal. foot = where it grows out, dir = where it points to, seed = any number (the same number gives the same crystal).
    public CrystalMesh Shard(Vector3 foot, Vector3 dir, float length, float radius, int seed, int sides = 6)
    {
        var r = new System.Random(seed * 7919 + 13);
        float Rnd(float a, float b) => a + (b - a) * (float)r.NextDouble();
        Vector3 up = dir.normalized;
        Quaternion q = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, Rnd(0f, 360f), 0f);
        float shoulder = length * Rnd(0.62f, 0.74f);
        Vector3 tip = foot + up * length + q * new Vector3(Rnd(-0.35f, 0.35f), 0f, Rnd(-0.35f, 0.35f)) * radius;
        var low = new Vector3[sides];
        var mid = new Vector3[sides];
        var hs = new float[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = (i + Rnd(-0.12f, 0.12f)) * Mathf.PI * 2f / sides, w = Rnd(0.86f, 1.12f);
            Vector3 e = q * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            hs[i] = shoulder + Rnd(-0.07f, 0.07f) * length;
            low[i] = foot + e * radius * 0.72f * w;
            mid[i] = foot + up * hs[i] + e * radius * w;
        }
        for (int i = 0; i < sides; i++)
        {
            int k = (i + 1) % sides;
            float b = i % 2 == 0 ? Rnd(0.62f, 1f) : Rnd(0.25f, 0.6f);   // light and dark facets take turns
            Tri(low[i], mid[i], mid[k], 0f, hs[i] / length, hs[k] / length, b);
            Tri(low[i], mid[k], low[k], 0f, hs[k] / length, 0f, b);
            Tri(mid[i], tip, mid[k], hs[i] / length, 1f, hs[k] / length, Mathf.Min(1f, b + Rnd(0.1f, 0.3f)));
            Tri(foot, low[i], low[k], 0f, 0f, 0f, 0.2f);
        }
        return this;
    }

    void Tri(Vector3 a, Vector3 b, Vector3 d, float ha, float hb, float hd, float facet)
    {
        Vector3 nn = Vector3.Cross(b - a, d - a);
        if (nn.sqrMagnitude < 1e-12f) return;
        nn.Normalize();
        t.Add(v.Count); v.Add(a); n.Add(nn); c.Add(new Color(ha, facet, 0f, 1f));
        t.Add(v.Count); v.Add(b); n.Add(nn); c.Add(new Color(hb, facet, 0f, 1f));
        t.Add(v.Count); v.Add(d); n.Add(nn); c.Add(new Color(hd, facet, 0f, 1f));
    }

    public Mesh Make(string name)
    {
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return m;
    }

    /// What he picks up: a crystal pointed at both ends, about 1 m long.
    public static Mesh Piece()
    {
        if (piece != null) return piece;
        var b = new CrystalMesh();
        b.Shard(new Vector3(0f, -0.12f, 0f), Vector3.up, 0.62f, 0.23f, 5);
        b.Shard(new Vector3(0f, -0.12f, 0f), Vector3.down, 0.38f, 0.23f, 5);
        b.Shard(new Vector3(0.08f, -0.2f, 0f), new Vector3(0.75f, 1f, 0.2f), 0.44f, 0.13f, 9, 5);
        piece = b.Make("Crystal Piece");
        piece.hideFlags = HideFlags.DontSave;
        return piece;
    }

    /// A splinter that flies when one is hit.
    public static Mesh Splinter()
    {
        if (splinter != null) return splinter;
        splinter = new CrystalMesh().Shard(new Vector3(0f, -0.5f, 0f), Vector3.up, 1f, 0.24f, 3, 4).Make("Crystal Splinter");
        splinter.hideFlags = HideFlags.DontSave;
        return splinter;
    }
}
