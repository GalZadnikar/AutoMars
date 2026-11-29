using System.Collections.Generic;
using UnityEngine;

/// Generates a flat-shaded low-poly ground with scattered rocks.
/// Submesh 0 = ground, submesh 1 = rocks (assign two materials).
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class LowPolyGround : MonoBehaviour
{
    [Header("Ground")]
    public int cells = 40;
    public float size = 40f;
    [Range(0f, 0.5f)] public float jitter = 0.38f;
    public float height = 1.2f;
    public float noiseScale = 0.08f;
    [Tooltip("Small extra per-vertex bumpiness")]
    public float roughness = 0.15f;

    [Header("Rocks")]
    public int rockCount = 60;
    public Vector2 rockSize = new Vector2(0.15f, 0.6f);

    public int seed = 1;
    public bool addCollider = true;

    [Header("Crater (height 0 = off): cliffs around the play area, plateau beyond")]
    [Tooltip("Average height of the cliff around the play area. 0 = no crater (old flat ground).")]
    public float craterHeight = 0f;
    [Tooltip("How much the height changes along the cliff: 0 = same everywhere, 0.6 = from 40% to 160%")]
    [Range(0f, 0.9f)] public float craterVary = 0.6f;
    [Tooltip("Height of the cliff on the camera side (south, -Z) as a share of the rest. Low = the cliff there can't hide the player.")]
    [Range(0.1f, 1f)] public float craterFront = 1f;

    [Tooltip("Distance from the centre to the foot of the cliff")]
    public float craterRadius = 35f;
    [Tooltip("How far the cliff leans back (m). Smaller = steeper.")]
    public float craterWall = 1.6f;
    [Tooltip("Irregular outline: bays and noses (m)")]
    public float craterWobble = 2.5f;
    [Tooltip("0 = round crater, 1 = follows the square map")]
    [Range(0f, 1f)] public float craterSquare = 0.6f;
    [Tooltip("Length of one flat cliff panel (m). Bigger = fewer, larger faces.")]
    public float craterPanel = 5f;
    [Tooltip("Depth of the fold across each panel (m). 0 = perfectly flat panels.")]
    public float craterFold = 0.7f;
    [Tooltip("Extra ground outside 'size' on every side, for the plateau above the cliff (m)")]
    public float craterSkirt = 22f;

    Vector2[] rim;      // foot of the cliff (x, z), counter-clockwise
    float rimInner;     // closer to the centre than this = surely on the crater floor
    const float RimLip = 0.35f, RimCap = 2.4f, RimGap = 0.3f;

    /// Outline of the crater floor: big straight pieces, so the cliff is made of large flat panels.
    void BuildRim()
    {
        var rr = new System.Random(seed * 31 + 7);
        int count = Mathf.Clamp(Mathf.RoundToInt(2f * Mathf.PI * craterRadius / Mathf.Max(1.5f, craterPanel)), 8, 400);
        rim = new Vector2[count];
        float min = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            float ang = (i + ((float)rr.NextDouble() - 0.5f) * 0.6f) / count * Mathf.PI * 2f;
            float cx = Mathf.Cos(ang), cz = Mathf.Sin(ang);
            float q = Mathf.Pow(cx * cx * cx * cx + cz * cz * cz * cz, 0.25f);
            float r = craterRadius / Mathf.Lerp(1f, q, craterSquare);
            r += (Mathf.PerlinNoise(cx * 1.6f + seed * 3.3f + 10f, cz * 1.6f + seed * 5.1f + 10f) - 0.5f) * 2f * craterWobble;
            r += (Mathf.PerlinNoise(cx * 4.5f + seed * 9.2f + 10f, cz * 4.5f + seed * 1.7f + 10f) - 0.5f) * 0.6f * craterWobble;
            rim[i] = new Vector2(cx * r, cz * r);
            min = Mathf.Min(min, r);
        }
        rimInner = min * 0.9f;
    }

    /// Signed distance to the foot of the cliff: negative on the crater floor, positive behind it.
    float RimDist(float x, float z)
    {
        if (x * x + z * z < rimInner * rimInner) return -1f;
        float best = float.MaxValue; bool inside = false;
        for (int i = 0, j = rim.Length - 1; i < rim.Length; j = i++)
        {
            Vector2 a = rim[j], b = rim[i];
            float ex = b.x - a.x, ez = b.y - a.y;
            float u = Mathf.Clamp01(((x - a.x) * ex + (z - a.y) * ez) / (ex * ex + ez * ez));
            float dx = x - (a.x + ex * u), dz = z - (a.y + ez * u);
            float d = dx * dx + dz * dz;
            if (d < best) best = d;
            if ((a.y > z) != (b.y > z) && x < a.x + (z - a.y) / (b.y - a.y) * ex) inside = !inside;
        }
        best = Mathf.Sqrt(best);
        return inside ? -best : best;
    }

    /// How high the plateau is above the crater floor here (changes along the cliff).
float RimHeight(float x, float z)
    {
        float p = Mathf.PerlinNoise(x * 0.04f + seed * 6.1f, z * 0.04f + seed * 2.9f);
        float k = Mathf.Clamp((p - 0.5f) * 2.6f, -1f, 1f);
        float h = craterHeight * (1f + craterVary * k);
        float south = Step01(0.3f, 0.9f, -z / Mathf.Max(1f, craterRadius));
        h *= Mathf.Lerp(1f, craterFront, south);
        return Mathf.Max(1.5f, h);
    }

    static float Step01(float a, float b, float t)
    {
        t = Mathf.Clamp01((t - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    /// Extra ground height behind the cliff (the plateau). The cliff face itself is separate big panels built in Build().
float Crater(float x, float z)
    {
        float s = RimDist(x, z);
        float start = Mathf.Min(craterWall, RimHeight(x, z) * 0.3f) + RimGap;   // the step up hides under the rim strip of the cliff
        if (s <= start) return 0f;
        float far = Mathf.Clamp01((s - craterWall - 4f) / 10f);
        float hills = (Mathf.PerlinNoise(x * 0.06f + seed * 2.1f, z * 0.06f + seed * 4.3f) - 0.3f) * craterHeight * 0.5f * far;
        return Step01(start, start + 0.6f, s) * RimHeight(x, z) + hills;
    }


    /// Ground leveling baked in the editor (Tools > Trash Game > Bake Ground Leveling): applied every time the mesh is built,
    /// so hand-placed buildings / trash piles don't have to be leveled when the game starts.
    [System.Serializable]
    public struct BakedPad
    {
        public Vector3 center;
        public Vector2 half;
        public bool round;
        public float target;
    }
    [HideInInspector] public List<BakedPad> bakedPads = new List<BakedPad>();

    Mesh mesh;

    /// Fired after the mesh is (re)generated, so leveled building pads can be re-applied.
    public static event System.Action Rebuilt;

    void OnEnable()
    {
        GroundZone.Changed -= ZonesChanged; GroundZone.Changed += ZonesChanged;
        Build();
        GroundUtil.Refresh();   // more than one ground can be loaded (cave scenes)
    }

    void OnDisable() { GroundZone.Changed -= ZonesChanged; GroundUtil.Refresh(); }

    bool rebuildQueued;
    /// A CraterZone / HeightZone was moved or edited: rebuild once (edit mode only; zones don't move in play).
    void ZonesChanged()
    {
#if UNITY_EDITOR
        if (Application.isPlaying || rebuildQueued) return;
        rebuildQueued = true;
        UnityEditor.EditorApplication.delayCall += () => { rebuildQueued = false; if (this) Build(); };
#endif
    }

    // ---------------------------------------------------------------- local zones (CraterZone, HeightZone)
    GroundZone[] zones = new GroundZone[0];
    float[] zoneBase = new float[0];   // base noise height at each zone's centre (what 'flatten' levels to)

    void GatherZones()
    {
        zones = FindObjectsByType<GroundZone>(FindObjectsSortMode.InstanceID);
        zoneBase = new float[zones.Length];
        Vector3 o = transform.position;
        for (int i = 0; i < zones.Length; i++)
        {
            Vector3 c = zones[i].transform.position - o;
            zoneBase[i] = Height(c.x, c.z);
        }
    }

    /// Base height 'y' at a local point with every zone applied (levelled first, then raised / sunk).
    float WithZones(float x, float z, float y)
    {
        if (zones.Length == 0) return y;
        Vector3 o = transform.position;
        float add = 0f;
        for (int i = 0; i < zones.Length; i++)
        {
            var zn = zones[i];
            if (zn == null) continue;
            add += zn.Offset(x + o.x, z + o.z, out float level);
            if (zn.flatten > 0f && level > 0f) y = Mathf.Lerp(y, zoneBase[i], level * zn.flatten);
        }
        return y + add;
    }

#if UNITY_EDITOR
    void OnValidate() => UnityEditor.EditorApplication.delayCall += () => { if (this) Build(); };
#endif

    float Height(float x, float z) =>
        Mathf.PerlinNoise(x * noiseScale + seed * 13.1f, z * noiseScale + seed * 7.7f) * height;

[ContextMenu("Build")]
    public void Build()
    {
        var rnd = new System.Random(seed);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        cells = Mathf.Max(1, cells);
        bool crater = craterHeight > 0f;
        if (crater) BuildRim();
        GatherZones();
        // with a crater the grid also covers the plateau outside 'size' (same cell size)
        float total = size + (crater ? Mathf.Max(0f, craterSkirt) * 2f : 0f);
        int nc = crater ? Mathf.Max(1, Mathf.RoundToInt(cells * total / size)) : cells;
        int n = nc + 1; float step = total / nc;
        float GroundY(float x, float z)
        {
            float y = WithZones(x, z, Height(x, z));
            if (crater) y += Crater(x, z);
            return y;
        }
        var g = new Vector3[n, n];
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            bool edge = x == 0 || z == 0 || x == nc || z == nc;
            float px = x * step - total / 2 + (edge ? 0 : R(-jitter, jitter) * step);
            float pz = z * step - total / 2 + (edge ? 0 : R(-jitter, jitter) * step);
            float py = WithZones(px, pz, Height(px, pz)) + R(-roughness, roughness);
            if (crater) py += Crater(px, pz);
            g[x, z] = new Vector3(px, py, pz);
        }

        var v = new List<Vector3>();
        var ground = new List<int>();
        var rocks = new List<int>();
        var cliffs = new[] { new List<int>(), new List<int>(), new List<int>() };   // dark, mid, light faces
        void Tri(List<int> t, Vector3 a, Vector3 b, Vector3 c)
        { t.Add(v.Count); v.Add(a); t.Add(v.Count); v.Add(b); t.Add(v.Count); v.Add(c); }

        for (int z = 0; z < nc; z++)
        for (int x = 0; x < nc; x++)
        {
            Vector3 a = g[x, z], b = g[x, z + 1], c = g[x + 1, z + 1], d = g[x + 1, z];
            if ((x + z) % 2 == 0) { Tri(ground, a, b, c); Tri(ground, a, c, d); }
            else                  { Tri(ground, a, b, d); Tri(ground, b, c, d); }
        }

        // Cliff: big flat panels from the crater floor up to the plateau, one fold across each,
        // plus a rim strip on top that covers the step in the fine ground mesh behind it.
        if (crater)
        {
            var wr = new System.Random(seed * 17 + 3);
            float W(float a, float b) => a + (float)wr.NextDouble() * (b - a);
            int rc = rim.Length;
            var footV = new Vector3[rc]; var foldV = new Vector3[rc]; var topV = new Vector3[rc]; var capV = new Vector3[rc];
            for (int i = 0; i < rc; i++)
            {
                Vector2 p = rim[i], prev = rim[(i + rc - 1) % rc], next = rim[(i + 1) % rc];
                Vector2 e0 = (p - prev).normalized, e1 = (next - p).normalized;
                Vector2 o0 = new Vector2(e0.y, -e0.x), o1 = new Vector2(e1.y, -e1.x);   // away from the crater
                Vector2 ov = (o0 + o1).normalized;
                float miter = Mathf.Min(1.6f, 1f / Mathf.Max(0.3f, Vector2.Dot(ov, o1)));
                float lean = Mathf.Min(craterWall, RimHeight(p.x, p.y) * 0.3f);   // low parts stay steep, nobody walks up
                Vector2 tp = p + ov * (lean * miter * W(0.8f, 1f));
                Vector2 cp = p + ov * ((lean + RimCap) * miter);
                footV[i] = new Vector3(p.x, Height(p.x, p.y) - 0.4f, p.y);
                topV[i] = new Vector3(tp.x, Height(tp.x, tp.y) + RimHeight(tp.x, tp.y) + RimLip, tp.y);
                capV[i] = new Vector3(cp.x, Height(cp.x, cp.y) + RimHeight(cp.x, cp.y) - 0.35f, cp.y);
                float u = W(0.3f, 0.7f);
                float push = Mathf.Max(W(-1f, 1f) * craterFold, -u * lean * 0.8f);   // never in front of the foot
                foldV[i] = Vector3.Lerp(footV[i], topV[i], u) + new Vector3(ov.x, 0, ov.y) * push;
            }
            int Shade() { int r = wr.Next(10); return r < 4 ? 0 : r < 8 ? 1 : 2; }
            
void Quad(List<int> list, Vector3 lowA, Vector3 lowB, Vector3 upB, Vector3 upA, bool flip)
            {
                // list == null: cliff, every face gets its own shade so the folds stay visible in any light
                List<int> l1 = list ?? cliffs[Shade()], l2 = list ?? cliffs[Shade()];
                if (flip) { Tri(l1, lowA, lowB, upB); Tri(l2, lowA, upB, upA); }
                else      { Tri(l1, lowA, lowB, upA); Tri(l2, lowB, upB, upA); }
            }
            for (int i = 0; i < rc; i++)
            {
                int j = (i + 1) % rc;
                Quad(null, footV[i], footV[j], foldV[j], foldV[i], wr.Next(2) == 0);
                Quad(null, foldV[i], foldV[j], topV[j], topV[i], wr.Next(2) == 0);
                Quad(ground, topV[i], topV[j], capV[j], capV[i], wr.Next(2) == 0);
            }
        }

        // Rocks: jittered low-poly lumps (ring of 5-6 + peak), half-sunk into ground
        for (int i = 0; i < rockCount; i++)
        {
            float px = R(-size / 2 + 1, size / 2 - 1), pz = R(-size / 2 + 1, size / 2 - 1);
            float s = Mathf.Lerp(rockSize.x, rockSize.y, Mathf.Pow((float)rnd.NextDouble(), 2.5f));
            var center = new Vector3(px, GroundY(px, pz) - s * 0.35f, pz);
            int k = rnd.Next(5, 7);
            float rot = R(0, Mathf.PI * 2);
            var ring = new Vector3[k];
            var mid = new Vector3[k];
            for (int j = 0; j < k; j++)
            {
                float ang = rot + j * Mathf.PI * 2 / k + R(-0.3f, 0.3f);
                float r = s * R(0.7f, 1.1f);
                ring[j] = center + new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r);
                mid[j] = center + new Vector3(Mathf.Cos(ang) * r * 0.7f, s * R(0.5f, 0.8f), Mathf.Sin(ang) * r * 0.7f);
            }
            var top = center + new Vector3(R(-0.3f, 0.3f) * s, s * R(0.9f, 1.4f), R(-0.3f, 0.3f) * s);
            for (int j = 0; j < k; j++)
            {
                int nj = (j + 1) % k;
                Tri(rocks, ring[j], mid[j], mid[nj]);
                Tri(rocks, ring[j], mid[nj], ring[nj]);
                Tri(rocks, mid[j], top, mid[nj]);
            }
        }

        if (mesh == null) { mesh = new Mesh { name = "LowPolyGround" }; }
        mesh.Clear();
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v);
        mesh.subMeshCount = crater ? 5 : 2;   // 0 ground, 1 rocks, 2-4 cliff faces: dark, mid, light (crater only)
        mesh.SetTriangles(ground, 0);
        mesh.SetTriangles(rocks, 1);
        if (crater) for (int i = 0; i < 3; i++) mesh.SetTriangles(cliffs[i], 2 + i);
        mesh.RecalculateNormals();   // unshared verts => flat shading
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;

        if (addCollider)
        {
            var col = GetComponent<MeshCollider>();
            if (col == null) col = gameObject.AddComponent<MeshCollider>();
            col.sharedMesh = null; col.sharedMesh = mesh;
        }
        if (bakedPads != null && bakedPads.Count > 0) GroundLeveler.ApplyBaked(bakedPads, 2.5f);
        GroundUtil.MarkChanged();
        Rebuilt?.Invoke();
    }
}
