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
    [Tooltip("Cells in that extra ground are this many times bigger than in the play area (1 = same). Nobody walks there, so it can be coarse")]
    [Range(1, 8)] public int skirtCoarse = 1;

    [Header("Cliff blocks: steep walls become chunky blocks with flat, light tops (submesh 2)")]
    [Tooltip("On = every wall steeper than Block Slope (zones and the crater) is covered with big blocks. Needs a third material on the renderer (BiomeMap > Cliff Material)")]
    public bool cliffBlocks = false;
    [Tooltip("On = the cliff around the big crater is blocks too. Off = it keeps the folded panels from before. (Single zones: see 'Block Walls' on each Crater Zone / Height Zone)")]
    public bool rimBlocks = true;
    [Tooltip("Length of one block along the cliff (m)")]
    public float blockLength = 3.2f;
    [Tooltip("Walls lower than this get no blocks (m)")]
    public float blockMinDrop = 1.4f;
    [Tooltip("Walls steeper than this get blocks (degrees)")]
    [Range(30f, 70f)] public float blockSlope = 44f;
    [Tooltip("How far the block tops stand above the ground behind them (m, random between the two)")]
    public Vector2 blockLip = new Vector2(0.25f, 0.85f);
    [Tooltip("Share of the blocks that get a lower step block in front (stepped cliffs)")]
    [Range(0f, 1f)] public float blockSteps = 0.3f;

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
    Vector3[] zoneAt = new Vector3[0];  // zone centre (local x, z) and its reach in y
    BiomeMap hillMap;                   // biome hills (dunes) are part of the base height
    GroundPaint paintMap;               // painted ground (GroundPaint): holes and their edges; null = solid everywhere

    void GatherZones()
    {
        zones = FindObjectsByType<GroundZone>(FindObjectsSortMode.InstanceID);
        zoneBase = new float[zones.Length];
        zoneAt = new Vector3[zones.Length];
        Vector3 o = transform.position;
        for (int i = 0; i < zones.Length; i++)
        {
            Vector3 c = zones[i].transform.position - o;
            zoneBase[i] = BaseY(c.x, c.z);
            zoneAt[i] = new Vector3(c.x, zones[i].Reach + 0.5f, c.z);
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
            float qx = x - zoneAt[i].x, qz = z - zoneAt[i].z;
            if (qx * qx + qz * qz > zoneAt[i].y * zoneAt[i].y) continue;   // out of this zone's reach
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

    /// Ground height with the zones and the drop at the edge of painted ground (everything but the big crater).
    float Shaped(float x, float z)
    {
        float y = WithZones(x, z, BaseY(x, z));
        if (paintMap != null) { Vector3 o = transform.position; y -= paintMap.EdgeDrop(x + o.x, z + o.z); }
        return y;
    }

    /// Ground height before zones: the base noise plus the biomes' hills (dunes).
    float BaseY(float x, float z)
    {
        float y = Height(x, z);
        if (hillMap != null) { Vector3 o = transform.position; y += hillMap.HillsAt(x + o.x, z + o.z); }
        return y;
    }

    int[] gridOfVerts;   // ground vertices: which grid point each one is a copy of
    int gridPoints;

    /// Smooth biomes (BiomeDef.smoothness): blends each ground vertex's face normal toward the average normal of its
    /// grid point. Call again after anything recalculates the mesh normals (GroundLeveler does).
    public void SmoothNormals()
    {
        if (mesh == null || gridOfVerts == null || gridOfVerts.Length == 0) return;
        var biomes = BiomeMap.Instance != null ? BiomeMap.Instance : FindFirstObjectByType<BiomeMap>();
        if (biomes == null || !biomes.enabled || biomes.ground != this) return;
        var verts = mesh.vertices;
        var nrm = mesh.normals;
        if (nrm.Length < gridOfVerts.Length || verts.Length < gridOfVerts.Length) return;
        Vector3 origin = transform.position;
        var avg = new Vector3[gridPoints];
        for (int i = 0; i < gridOfVerts.Length; i++) avg[gridOfVerts[i]] += nrm[i];
        bool any = false;
        for (int i = 0; i < gridOfVerts.Length; i++)
        {
            float sm = biomes.SmoothAt(verts[i].x + origin.x, verts[i].z + origin.z);
            if (sm <= 0.01f) continue;
            nrm[i] = Vector3.Slerp(nrm[i], avg[gridOfVerts[i]].normalized, sm);
            any = true;
        }
        if (any) mesh.SetNormals(nrm);
    }

    [ContextMenu("Build")]
    public void Build()
    {
        var rnd = new System.Random(seed);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        cells = Mathf.Max(1, cells);
        bool crater = craterHeight > 0f;
        if (crater) BuildRim();

        // smooth biomes (BiomeDef.smoothness): soft shading and hardly any loose rocks; biome hills: part of the height
        var biomes = BiomeMap.Instance != null ? BiomeMap.Instance : FindFirstObjectByType<BiomeMap>();
        if (biomes != null && (!biomes.enabled || biomes.ground != this)) biomes = null;
        hillMap = biomes;
        Vector3 origin = transform.position;
        paintMap = GroundPaint.Find();
        if (paintMap != null && ((paintMap.ground != null && paintMap.ground != this) || !paintMap.HasHoles)) paintMap = null;

        GatherZones();
        // with a crater the grid also covers the plateau outside 'size' (same cell size, or coarser with Skirt Coarse)
        float skirt = crater ? Mathf.Max(0f, craterSkirt) : 0f;
        float total = size + skirt * 2f;
        float[] line;   // grid line positions along one axis
        if (crater && skirtCoarse > 1 && skirt > 0f)
        {
            float fine = size / cells;
            int sk = Mathf.Max(1, Mathf.CeilToInt(skirt / (fine * skirtCoarse)));
            line = new float[cells + 1 + sk * 2];
            for (int i = 0; i < sk; i++) { line[i] = -total / 2 + skirt * i / sk; line[line.Length - 1 - i] = total / 2 - skirt * i / sk; }
            for (int i = 0; i <= cells; i++) line[sk + i] = -size / 2 + i * fine;
        }
        else
        {
            int count = crater ? Mathf.Max(1, Mathf.RoundToInt(cells * total / size)) : cells;
            float st = total / count;
            line = new float[count + 1];
            for (int i = 0; i <= count; i++) line[i] = i * st - total / 2;
        }
        int nc = line.Length - 1;
        int n = nc + 1;
        var gap = new float[n];   // jitter room at each grid line: the smaller of its two cells
        for (int i = 0; i < n; i++)
            gap[i] = Mathf.Min(i > 0 ? line[i] - line[i - 1] : float.MaxValue, i < nc ? line[i + 1] - line[i] : float.MaxValue);
        float GroundY(float x, float z)
        {
            float y = Shaped(x, z);
            if (crater) y += Crater(x, z);
            return y;
        }
        var g = new Vector3[n, n];
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            bool edge = x == 0 || z == 0 || x == nc || z == nc;
            float px = line[x] + (edge ? 0 : R(-jitter, jitter) * gap[x]);
            float pz = line[z] + (edge ? 0 : R(-jitter, jitter) * gap[z]);
            float py = Shaped(px, pz) + R(-roughness, roughness);
            if (crater) py += Crater(px, pz);
            g[x, z] = new Vector3(px, py, pz);
        }

        var v = new List<Vector3>();
        var gridOf = new List<int>();   // ground vertices only: which grid point each one is a copy of (smooth shading)
        var ground = new List<int>();
        var rocks = new List<int>();
        var cliffs = new[] { new List<int>(), new List<int>(), new List<int>() };   // dark, mid, light faces
        var blocks = new List<int>();   // cliff blocks (Cliff Blocks on)
        void Tri(List<int> t, Vector3 a, Vector3 b, Vector3 c)
        { t.Add(v.Count); v.Add(a); t.Add(v.Count); v.Add(b); t.Add(v.Count); v.Add(c); }

        // painted holes: cells far enough out over nothing get no ground; 'walk' marks where the player may stand
        bool[,] walk = null;
        if (paintMap != null) walk = new bool[nc, nc];
        for (int z = 0; z < nc; z++)
        for (int x = 0; x < nc; x++)
        {
            Vector3 a = g[x, z], b = g[x, z + 1], c = g[x + 1, z + 1], d = g[x + 1, z];
            if (paintMap != null)
            {
                float sd = paintMap.LandSD((a.x + b.x + c.x + d.x) * 0.25f + origin.x, (a.z + b.z + c.z + d.z) * 0.25f + origin.z);
                walk[x, z] = sd >= -paintMap.barrierOffset;
                if (sd < -paintMap.cutBeyond) continue;
            }
            int ia = x + z * n, ib = x + (z + 1) * n, ic = x + 1 + (z + 1) * n, id = x + 1 + z * n;
            if ((x + z) % 2 == 0) { Tri(ground, a, b, c); Tri(ground, a, c, d); gridOf.Add(ia); gridOf.Add(ib); gridOf.Add(ic); gridOf.Add(ia); gridOf.Add(ic); gridOf.Add(id); }
            else                  { Tri(ground, a, b, d); Tri(ground, b, c, d); gridOf.Add(ia); gridOf.Add(ib); gridOf.Add(id); gridOf.Add(ib); gridOf.Add(ic); gridOf.Add(id); }
        }

        // Cliff: big flat panels from the crater floor up to the plateau, one fold across each,
        // plus a rim strip on top that covers the step in the fine ground mesh behind it.
        bool panels = crater && !(cliffBlocks && rimBlocks);   // the folded cliff from before
        if (panels)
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
            if (biomes != null && ((i * 7919) % 1000) / 1000f < biomes.SmoothAt(px + origin.x, pz + origin.z) * 0.9f) continue;   // no rock here
            if (paintMap != null && paintMap.LandSD(px + origin.x, pz + origin.z) < 0.3f) continue;                                // nothing to lie on
            for (int j = 0; j < k; j++)
            {
                int nj = (j + 1) % k;
                Tri(rocks, ring[j], mid[j], mid[nj]);
                Tri(rocks, ring[j], mid[nj], ring[nj]);
                Tri(rocks, mid[j], top, mid[nj]);
            }
        }

        if (cliffBlocks) BuildBlocks(v, blocks, GroundY, crater, total);

        if (mesh == null) { mesh = new Mesh { name = "LowPolyGround" }; }
        mesh.Clear();
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v);
        // 0 ground, 1 rocks, then either 2 = cliff blocks, or (crater without blocks) 2-4 cliff faces: dark, mid, light
        int firstPanel = cliffBlocks ? 3 : 2;
        mesh.subMeshCount = firstPanel + (panels ? 3 : 0);
        mesh.SetTriangles(ground, 0);
        mesh.SetTriangles(rocks, 1);
        if (cliffBlocks) mesh.SetTriangles(blocks, 2);
        if (panels) for (int i = 0; i < 3; i++) mesh.SetTriangles(cliffs[i], firstPanel + i);
        // every submesh needs a material: extra ones copy the rock material
        var rend = GetComponent<MeshRenderer>();
        var mats = rend.sharedMaterials;
        if (mats.Length > 0 && mats.Length < mesh.subMeshCount)
        {
            var more = new Material[mesh.subMeshCount];
            for (int i = 0; i < more.Length; i++) more[i] = i < mats.Length ? mats[i] : mats[Mathf.Min(1, mats.Length - 1)];
            rend.sharedMaterials = more;
        }
        mesh.RecalculateNormals();   // unshared verts => flat shading
        gridOfVerts = gridOf.ToArray();
        gridPoints = n * n;
        SmoothNormals();
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;

        if (addCollider)
        {
            var col = GetComponent<MeshCollider>();
            if (col == null) col = gameObject.AddComponent<MeshCollider>();
            col.sharedMesh = null; col.sharedMesh = mesh;
        }
        var chunks = GetComponent<MeshChunks>();   // drawn in pieces (camera culling): the pieces are cut again
        if (chunks != null) chunks.Rebuild();
        BuildBarrier(g, walk, nc);
        if (bakedPads != null && bakedPads.Count > 0) GroundLeveler.ApplyBaked(bakedPads, 2.5f);
        GroundUtil.MarkChanged();
        Rebuilt?.Invoke();
    }

    // ---------------------------------------------------------------- invisible wall around painted holes

    Mesh barrierMesh;

    /// A wall the player can't pass, along the border between cells he may stand on and cells out over nothing.
    /// It is its own collider on the Ignore Raycast layer: it stops the character, shots and clicks go through.
    void BuildBarrier(Vector3[,] g, bool[,] walk, int nc)
    {
        var t = transform.Find("Hole Barrier");
        var bv = new List<Vector3>();
        if (walk != null)
        {
            void Wall(Vector3 p, Vector3 q)
            {
                Vector3 lo = Vector3.down * 4f, hi = Vector3.up * 6f;
                bv.Add(p + lo); bv.Add(q + lo); bv.Add(q + hi); bv.Add(p + lo); bv.Add(q + hi); bv.Add(p + hi);   // both sides
                bv.Add(q + lo); bv.Add(p + lo); bv.Add(p + hi); bv.Add(q + lo); bv.Add(p + hi); bv.Add(q + hi);
            }
            for (int z = 0; z < nc; z++)
            for (int x = 0; x < nc; x++)
            {
                if (!walk[x, z]) continue;
                if (x + 1 < nc && !walk[x + 1, z]) Wall(g[x + 1, z], g[x + 1, z + 1]);
                if (x > 0 && !walk[x - 1, z]) Wall(g[x, z], g[x, z + 1]);
                if (z + 1 < nc && !walk[x, z + 1]) Wall(g[x, z + 1], g[x + 1, z + 1]);
                if (z > 0 && !walk[x, z - 1]) Wall(g[x, z], g[x + 1, z]);
            }
        }
        if (bv.Count == 0)
        {
            if (t != null) { var old = t.GetComponent<MeshCollider>(); if (old != null) old.sharedMesh = null; }
            return;
        }
        if (t == null)
        {
            var go = new GameObject("Hole Barrier") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            go.layer = 2;   // Ignore Raycast
            go.AddComponent<MeshCollider>();
            t = go.transform;
        }
        if (barrierMesh == null) barrierMesh = new Mesh { name = "Hole Barrier", hideFlags = HideFlags.DontSave };
        barrierMesh.Clear();
        barrierMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        barrierMesh.SetVertices(bv);
        var idx = new int[bv.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        barrierMesh.SetTriangles(idx, 0);
        var col = t.GetComponent<MeshCollider>();
        col.sharedMesh = null; col.sharedMesh = barrierMesh;
    }

    // ---------------------------------------------------------------- cliff blocks

    struct CliffProbe
    {
        public Vector2 foot, top, mid, down;   // local x, z; 'down' = downhill direction
        public float yFoot, yTop, drop;
    }

    /// Looks at the slope through p: where it starts (foot) and ends (top). False when p is not on a steep wall.
    static bool ProbeCliff(System.Func<float, float, float> H, Vector2 p, float tanMin, out CliffProbe pr)
    {
        pr = default;
        const float e = 0.35f, st = 0.3f, flat = 0.34f;   // flat: under ~19 degrees the wall has ended
        float gx = (H(p.x + e, p.y) - H(p.x - e, p.y)) / (2f * e);
        float gz = (H(p.x, p.y + e) - H(p.x, p.y - e)) / (2f * e);
        float gm = Mathf.Sqrt(gx * gx + gz * gz);
        if (gm < tanMin * 0.45f) return false;
        Vector2 up = new Vector2(gx, gz) / gm;
        float steepest = gm, y0 = H(p.x, p.y);

        Vector2 a = p; float ya = y0;
        for (int i = 0; i < 30; i++)
        {
            Vector2 b = a + up * st; float yb = H(b.x, b.y);
            float sl = (yb - ya) / st;
            if (sl < flat) break;
            if (sl > steepest) steepest = sl;
            a = b; ya = yb;
        }
        pr.top = a; pr.yTop = ya;

        a = p; ya = y0;
        for (int i = 0; i < 30; i++)
        {
            Vector2 b = a - up * st; float yb = H(b.x, b.y);
            float sl = (ya - yb) / st;
            if (sl < flat) break;
            if (sl > steepest) steepest = sl;
            a = b; ya = yb;
        }
        pr.foot = a; pr.yFoot = ya;

        if (steepest < tanMin) return false;
        pr.mid = (pr.foot + pr.top) * 0.5f;
        pr.down = -up;
        pr.drop = pr.yTop - pr.yFoot;
        return true;
    }

    /// One block: a prism along 'along', from 'front' (downhill side) to 'back'. Some corners are cut off (so it is
    /// not a plain box), the sides lean in a little and the top has a small bevel that catches the light.
    void Box(List<Vector3> v, List<int> t, System.Random r, Vector2 c, Vector2 along, float halfLen, float front, float back, float yBottom, float yTop)
    {
        float W(float a, float b) => a + (float)r.NextDouble() * (b - a);
        float twist = W(-7f, 7f) * Mathf.Deg2Rad, cs = Mathf.Cos(twist), sn = Mathf.Sin(twist);
        along = new Vector2(along.x * cs - along.y * sn, along.x * sn + along.y * cs).normalized;
        Vector2 down = new Vector2(along.y, -along.x);
        float h = Mathf.Max(0.2f, yTop - yBottom);

        // footprint in (along, down) coordinates
        var rect = new[] { new Vector2(-halfLen, front), new Vector2(halfLen, front), new Vector2(halfLen, -back), new Vector2(-halfLen, -back) };
        float cut = Mathf.Min(halfLen * 0.7f, (front + back) * 0.42f);
        var fp = new List<Vector2>(8);
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = rect[i], prev = rect[(i + 3) % 4], next = rect[(i + 1) % 4];
            if (cut > 0.25f && r.NextDouble() < 0.55)
            {
                fp.Add(p + (prev - p).normalized * cut * W(0.3f, 1f));
                fp.Add(p + (next - p).normalized * cut * W(0.3f, 1f));
            }
            else fp.Add(p);
        }
        int n = fp.Count;
        Vector2 fc = Vector2.zero;
        for (int i = 0; i < n; i++) fc += fp[i];
        fc /= n;

        float bev = Mathf.Min(0.3f, h * 0.25f) * W(0.6f, 1f);
        float lean = Mathf.Min(0.5f, h * W(0.03f, 0.09f));
        float tilt = W(-0.07f, 0.07f) / Mathf.Max(0.5f, halfLen);
        Vector3 P(Vector2 q, float y) => new Vector3(c.x + along.x * q.x + down.x * q.y, y, c.y + along.y * q.x + down.y * q.y);
        var bot = new Vector3[n]; var sh = new Vector3[n]; var top = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 d = (fp[i] - fc).normalized;
            float ty = tilt * fp[i].x;
            bot[i] = P(fp[i], yBottom);
            sh[i] = P(fp[i] - d * lean, yTop - bev + ty);
            top[i] = P(fp[i] - d * (lean + bev), yTop + ty);
        }
        Vector3 centre = P(fc, (yBottom + yTop) * 0.5f);

        void Tri3(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0f) { var s = p1; p1 = p2; p2 = s; }   // Unity: clockwise = facing
            int i = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 o1 = (bot[i] + bot[j] + sh[i] + sh[j]) * 0.25f - centre; o1.y = 0f;
            Tri3(bot[i], bot[j], sh[j], o1); Tri3(bot[i], sh[j], sh[i], o1);
            Vector3 o2 = o1 + Vector3.up * o1.magnitude;
            Tri3(sh[i], sh[j], top[j], o2); Tri3(sh[i], top[j], top[i], o2);
        }
        for (int i = 1; i + 1 < n; i++) Tri3(top[0], top[i], top[i + 1], Vector3.up);
    }

    /// Covers every steep wall with a row of blocks: the walls of CraterZones / HeightZones (found by walking along
    /// the slope) and the cliff around the big crater (one block per rim piece, plus a taller row behind in places).
    void BuildBlocks(List<Vector3> v, List<int> tris, System.Func<float, float, float> H, bool crater, float total)
    {
        var r = new System.Random(seed * 23 + 11);
        float W(float a, float b) => a + (float)r.NextDouble() * (b - a);
        float L = Mathf.Max(1.2f, blockLength);
        float tanMin = Mathf.Tan(blockSlope * Mathf.Deg2Rad);
        float half = total * 0.5f - 1f;
        var placed = new List<Vector2>();

        bool Taken(Vector2 c, float rad)
        {
            float r2 = rad * rad;
            for (int i = 0; i < placed.Count; i++) if ((placed[i] - c).sqrMagnitude < r2) return true;
            return false;
        }

        // the zones only (the crater's own step is handled below, with deeper blocks)
        float Z(float x, float z) => Shaped(x, z);

        bool Probe(Vector2 p, out CliffProbe pr)
        {
            pr = default;
            if (Mathf.Abs(p.x) > half || Mathf.Abs(p.y) > half) return false;
            if (crater && p.sqrMagnitude > rimInner * rimInner && RimDist(p.x, p.y) > -1.5f) return false;   // the rim has its own blocks
            if (!ProbeCliff(Z, p, tanMin, out pr) || pr.drop < blockMinDrop) return false;
            // a wall that belongs to a zone with Block Walls off stays as it is
            Vector3 o = transform.position;
            for (int i = 0; i < zones.Length; i++)
            {
                var zn = zones[i];
                if (zn == null || zn.blockWalls) continue;
                float qx = p.x - zoneAt[i].x, qz = p.y - zoneAt[i].z;
                if (qx * qx + qz * qz > zoneAt[i].y * zoneAt[i].y) continue;
                float own = Mathf.Abs(zn.Offset(pr.top.x + o.x, pr.top.y + o.z, out _) - zn.Offset(pr.foot.x + o.x, pr.foot.y + o.z, out _));
                if (own > pr.drop * 0.5f) return false;
            }
            // the same for the edge of painted ground in an area with Block Edge off
            if (paintMap != null && !paintMap.BlockEdgeAt(pr.mid.x + o.x, pr.mid.y + o.z) &&
                paintMap.EdgeDrop(pr.foot.x + o.x, pr.foot.y + o.z) - paintMap.EdgeDrop(pr.top.x + o.x, pr.top.y + o.z) > pr.drop * 0.5f) return false;
            return true;
        }

        void Emit(CliffProbe pr)
        {
            Vector2 along = new Vector2(-pr.down.y, pr.down.x);
            float len = L * W(0.85f, 1.2f);
            float front = (pr.foot - pr.mid).magnitude + W(0.05f, 0.45f);
            float back = (pr.top - pr.mid).magnitude + W(0.5f, 1.3f);
            Vector2 behind = pr.mid - pr.down * back;
            float yTop = Mathf.Max(pr.yTop, Z(behind.x, behind.y)) + W(blockLip.x, blockLip.y);
            if (r.NextDouble() < 0.14) yTop += W(0.5f, 1.3f);   // now and then a taller one
            Box(v, tris, r, pr.mid, along, len * 0.5f + W(0.2f, 0.45f), front, back, pr.yFoot - 0.8f, yTop);
            placed.Add(pr.mid);

            if (pr.drop > 2.2f && r.NextDouble() < blockSteps)
            {
                // a lower step in front
                Vector2 c = pr.foot + pr.down * W(0.2f, 0.7f) + along * W(-len * 0.3f, len * 0.3f);
                float a = W(-0.3f, 0.3f);
                Vector2 al2 = new Vector2(along.x * Mathf.Cos(a) - along.y * Mathf.Sin(a), along.x * Mathf.Sin(a) + along.y * Mathf.Cos(a));
                Box(v, tris, r, c, al2, W(0.7f, 1.3f), W(0.5f, 1f), W(0.6f, 1f), pr.yFoot - 0.8f, pr.yFoot + pr.drop * W(0.28f, 0.55f));
            }
        }

        // a row of blocks from one seed point: place one, then walk along the wall both ways
        void Grow(Vector2 seed)
        {
            if (!Probe(seed, out var seedProbe) || Taken(seedProbe.mid, L * 0.55f)) return;
            // every row of blocks rolls its own dice (from where it starts): a new crater or hill somewhere else
            // must not reshuffle the walls that are already on the map
            r = new System.Random((Mathf.RoundToInt(seedProbe.mid.x * 7.3f) * 73856093) ^ (Mathf.RoundToInt(seedProbe.mid.y * 7.3f) * 19349663) ^ this.seed);
            Emit(seedProbe);
            for (int dir = -1; dir <= 1; dir += 2)
            {
                var cur = seedProbe;
                for (int step = 0; step < 400; step++)
                {
                    Vector2 along = new Vector2(-cur.down.y, cur.down.x) * dir;
                    Vector2 next = cur.mid + along * (L * W(0.85f, 1.1f));
                    if (!Probe(next, out var np) && !Probe(next + cur.down * 0.9f, out np) && !Probe(next - cur.down * 0.9f, out np)) break;
                    if (Taken(np.mid, L * 0.55f)) break;
                    Emit(np);
                    cur = np;
                }
            }
        }

        for (int zi = 0; zi < zones.Length; zi++)
        {
            var zn = zones[zi];
            if (zn == null || !zn.blockWalls || zn.MaxSlope < blockSlope - 6f) continue;
            float reach = zoneAt[zi].y, seedStep = L * 0.6f;
            Vector3 wo = transform.position;
            for (float z = zoneAt[zi].z - reach; z <= zoneAt[zi].z + reach; z += seedStep)
            for (float x = zoneAt[zi].x - reach; x <= zoneAt[zi].x + reach; x += seedStep)
            {
                // quick skip: this zone is level around here (most of a big zone is)
                float z0 = zn.Offset(x + wo.x, z + wo.z, out _);
                if (Mathf.Abs(zn.Offset(x + wo.x + 1.2f, z + wo.z, out _) - z0) < 0.25f && Mathf.Abs(zn.Offset(x + wo.x, z + wo.z + 1.2f, out _) - z0) < 0.25f
                    && Mathf.Abs(zn.Offset(x + wo.x - 1.2f, z + wo.z - 1.2f, out _) - z0) < 0.25f) continue;
                Grow(new Vector2(x, z));
            }
        }

        // the edge of painted ground (GroundPaint): seeds between every ground cell and the hole next to it
        if (paintMap != null)
        {
            Vector3 po = transform.position;
            float cs = paintMap.cellSize;
            for (int cz = 0; cz < paintMap.height; cz++)
            for (int cx = 0; cx < paintMap.width; cx++)
            {
                if (paintMap.Cell(cx, cz) == 0) continue;
                Vector3 c = paintMap.CellCentre(cx, cz) - po;
                if (cx + 1 < paintMap.width && paintMap.Cell(cx + 1, cz) == 0) for (float k = 0.5f; k < 2.4f; k += 0.9f) Grow(new Vector2(c.x + cs * 0.5f + k - 1.2f, c.z));
                if (cx > 0 && paintMap.Cell(cx - 1, cz) == 0) for (float k = 0.5f; k < 2.4f; k += 0.9f) Grow(new Vector2(c.x - cs * 0.5f - k + 1.2f, c.z));
                if (cz + 1 < paintMap.height && paintMap.Cell(cx, cz + 1) == 0) for (float k = 0.5f; k < 2.4f; k += 0.9f) Grow(new Vector2(c.x, c.z + cs * 0.5f + k - 1.2f));
                if (cz > 0 && paintMap.Cell(cx, cz - 1) == 0) for (float k = 0.5f; k < 2.4f; k += 0.9f) Grow(new Vector2(c.x, c.z - cs * 0.5f - k + 1.2f));
            }
        }

        if (!crater || !rimBlocks) return;
        // the cliff around the play area: one deep block per rim piece (its own dice too, see Grow)
        r = new System.Random(seed * 23 + 12);
        int rc = rim.Length;
        for (int i = 0; i < rc; i++)
        {
            Vector2 a = rim[i], b = rim[(i + 1) % rc];
            Vector2 mid = (a + b) * 0.5f, along = (b - a).normalized;
            Vector2 inward = new Vector2(-along.y, along.x);
            if (Vector2.Dot(inward, -mid) < 0f) inward = -inward;       // toward the crater floor
            Vector2 boxAlong = new Vector2(-inward.y, inward.x);        // Box: its front side faces 'inward'
            float segHalf = (b - a).magnitude * 0.5f;
            float floor = WithZones(mid.x, mid.y, BaseY(mid.x, mid.y));
            float rh = RimHeight(mid.x, mid.y);
            float lean = Mathf.Min(craterWall, rh * 0.3f) + RimGap;     // where the fine ground steps up behind the foot
            float back = lean + 0.6f + W(0.9f, 2.4f);
            float front = W(-0.3f, 0.5f);
            Box(v, tris, r, mid, boxAlong, segHalf + W(0.3f, 0.6f), front, back, floor - 0.8f, floor + rh + W(blockLip.x, blockLip.y * 1.6f));

            if (r.NextDouble() < 0.45)
            {
                // a taller block behind: a stepped skyline
                Vector2 c = mid - inward * (back + W(0.8f, 2.2f)) + along * W(-segHalf, segHalf) * 0.5f;
                float top = floor + rh + W(0.9f, 2.4f);
                Box(v, tris, r, c, boxAlong, segHalf * W(0.45f, 0.8f), W(1f, 1.8f), W(1.2f, 2.6f), floor + rh * 0.5f, top);
            }
            if (rh > 2.4f && r.NextDouble() < blockSteps)
            {
                Vector2 c = mid + inward * W(0.5f, 1.3f) + along * W(-segHalf, segHalf) * 0.6f;
                Box(v, tris, r, c, boxAlong, W(0.8f, 1.5f), W(0.5f, 1f), W(0.8f, 1.4f), floor - 0.8f, floor + rh * W(0.25f, 0.5f));
            }
        }
    }
}
