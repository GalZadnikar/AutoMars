using System.Collections.Generic;
using UnityEngine;

/// PAINTED WALLS - walls that are painted on a grid, like the ground (Level Kit > Paint walls).
/// Look "Rock": all the painted cells that touch become ONE piece of rock: an angular outline with cut corners,
/// a flat top, sides that lean back, a light bevel round the top and a light ledge part of the way up.
/// It uses the cliff material of the ground (BiomeCliff), so it takes the cliff colours of the biome it stands in.
/// Look "Cubes": every painted cell is a plain block (grey block-out).
/// The player can't walk through either. The mesh and the collider are made again from the painted cells
/// whenever the scene loads or the ground changes.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class BlockoutWalls : MonoBehaviour
{
    [Header("Grid (set before painting: changing it later moves the painting)")]
    [Tooltip("Size of one cell (m)")]
    public float cellSize = 2f;
    public int width = 100, height = 100;
    [Tooltip("Centre of the grid (world x, z)")]
    public Vector2 center;

    [Header("Walls")]
    [Tooltip("Height of ONE wall level (m). Every painted cell has a level (1, 2, 3...): a level 2 wall is twice this high")]
    public float wallHeight = 1.5f;
    public const int MaxLevel = 6;
    [Tooltip("How far the walls reach into the ground (m), so no gap shows on a slope")]
    public float sink = 1.5f;
    [Tooltip("On = every run of walls that touch has one flat top (the highest ground under it + Wall Height). Off = every block follows the ground under it")]
    public bool levelTops = true;

    public enum Look { Rock, Cubes }
    [Header("Look")]
    [Tooltip("Rock = one connected piece with an angular outline, leaning sides, bevel and ledge. Cubes = one plain block per cell")]
    public Look look = Look.Rock;
    [Tooltip("Rock: how far the outline wanders in and out of the painted cells (m). 0 = straight along the cells")]
    public float outlineJitter = 0.28f;
    [Tooltip("Rock: length of one straight piece of the outline, in cells. Between two pieces the wall makes a kink")]
    [Range(1, 8)] public int facetCells = 3;
    [Tooltip("Rock: how far the top is set back from the foot (m). The foot stays on the painted outline, so gaps you paint stay as wide as painted")]
    public float lean = 0.6f;
    [Tooltip("Rock: size of the light bevel round the top (m)")]
    public float bevel = 0.2f;
    [Tooltip("Rock: where the ledge sits, as a share of the wall's height (0.4 = 40% up). 0 = no ledge")]
    [Range(0f, 0.8f)] public float ledgeHeight = 0.42f;
    [Tooltip("Rock: width of the ledge (m). It comes and goes along the wall")]
    public float ledgeWidth = 0.32f;
    public int seed = 1;

    [SerializeField, HideInInspector] byte[] cells;   // 0 = no wall, n = a wall n levels high
    Mesh mesh;

    public Vector2 Origin => center - new Vector2(width, height) * cellSize * 0.5f;

    void OnEnable() { LowPolyGround.Rebuilt += Rebuild; Rebuild(); }
    void OnDisable() { LowPolyGround.Rebuilt -= Rebuild; }

#if UNITY_EDITOR
    void OnValidate()
    {
        width = Mathf.Clamp(width, 4, 400); height = Mathf.Clamp(height, 4, 400);
        cellSize = Mathf.Max(0.5f, cellSize);
        UnityEditor.EditorApplication.delayCall += () => { if (this != null && isActiveAndEnabled) Rebuild(); };
    }
#endif

    void EnsureCells()
    {
        if (cells != null && cells.Length == width * height) return;
        cells = new byte[width * height];
    }

    public bool Cell(int x, int z)
    {
        EnsureCells();
        return x >= 0 && z >= 0 && x < width && z < height && cells[z * width + x] != 0;
    }

    /// How many levels high the wall is in this cell (0 = no wall).
    public int Level(int x, int z)
    {
        EnsureCells();
        return x >= 0 && z >= 0 && x < width && z < height ? cells[z * width + x] : 0;
    }

    public bool Any
    {
        get { EnsureCells(); for (int i = 0; i < cells.Length; i++) if (cells[i] != 0) return true; return false; }
    }

    /// Paints a round brush: a wall 'level' levels high (0 = no wall). Painting over a wall changes its level.
    /// True when a cell changed (call Rebuild() then).
    public bool PaintCircle(Vector3 world, float radius, int level)
    {
        EnsureCells();
        Vector2 o = Origin;
        int x0 = Mathf.FloorToInt((world.x - radius - o.x) / cellSize), x1 = Mathf.FloorToInt((world.x + radius - o.x) / cellSize);
        int z0 = Mathf.FloorToInt((world.z - radius - o.y) / cellSize), z1 = Mathf.FloorToInt((world.z + radius - o.y) / cellSize);
        int ownX = Mathf.FloorToInt((world.x - o.x) / cellSize), ownZ = Mathf.FloorToInt((world.z - o.y) / cellSize);
        byte value = (byte)Mathf.Clamp(level, 0, MaxLevel);
        bool changed = false;
        for (int z = Mathf.Max(0, z0); z <= Mathf.Min(height - 1, z1); z++)
        for (int x = Mathf.Max(0, x0); x <= Mathf.Min(width - 1, x1); x++)
        {
            float dx = o.x + (x + 0.5f) * cellSize - world.x, dz = o.y + (z + 0.5f) * cellSize - world.z;
            if (dx * dx + dz * dz > radius * radius && !(x == ownX && z == ownZ)) continue;
            int i = z * width + x;
            if (cells[i] == value) continue;
            cells[i] = value; changed = true;
        }
        return changed;
    }

    public void Clear() { EnsureCells(); System.Array.Clear(cells, 0, cells.Length); }

    /// Builds the wall mesh and its collider from the painted cells.
    [ContextMenu("Rebuild Walls")]
    public void Rebuild()
    {
        EnsureCells();
        if (mesh == null) mesh = new Mesh { name = "Blockout Walls", hideFlags = HideFlags.DontSave };
        var v = new List<Vector3>();
        Vector2 o = Origin;
        Matrix4x4 toLocal = transform.worldToLocalMatrix;
        float baseY = transform.position.y;

        // 'floor' of every wall cell: the ground under its middle. Its top is floor + level x Wall Height
        var floor = new float[width * height];
        var top = new float[width * height];
        var bottom = new float[width * height];
        int maxLevel = 0;
        for (int z = 0; z < height; z++)
        for (int x = 0; x < width; x++)
        {
            int i = z * width + x;
            if (cells[i] == 0) continue;
            floor[i] = GroundUtil.Height(new Vector3(o.x + (x + 0.5f) * cellSize, 0f, o.y + (z + 0.5f) * cellSize), baseY);
            maxLevel = Mathf.Max(maxLevel, cells[i]);
        }

        // all the cells that touch each other stand on one floor (the highest ground under them): flat tops, level steps
        if (levelTops)
        {
            var done = new bool[width * height];
            var group = new List<int>();
            for (int start = 0; start < cells.Length; start++)
            {
                if (cells[start] == 0 || done[start]) continue;
                group.Clear(); group.Add(start); done[start] = true;
                float highest = floor[start];
                for (int k = 0; k < group.Count; k++)
                {
                    int i = group[k], x = i % width, z = i / width;
                    highest = Mathf.Max(highest, floor[i]);
                    if (x > 0 && cells[i - 1] != 0 && !done[i - 1]) { done[i - 1] = true; group.Add(i - 1); }
                    if (x < width - 1 && cells[i + 1] != 0 && !done[i + 1]) { done[i + 1] = true; group.Add(i + 1); }
                    if (z > 0 && cells[i - width] != 0 && !done[i - width]) { done[i - width] = true; group.Add(i - width); }
                    if (z < height - 1 && cells[i + width] != 0 && !done[i + width]) { done[i + width] = true; group.Add(i + width); }
                }
                foreach (int i in group) floor[i] = highest;
            }
        }
        for (int i = 0; i < cells.Length; i++) { top[i] = floor[i] + cells[i] * wallHeight; bottom[i] = floor[i] - sink; }

        if (look == Look.Rock) { for (int layer = 1; layer <= maxLevel; layer++) BuildRock(v, floor, layer, toLocal, baseY); }
        else BuildCubes(v, top, bottom, toLocal);

        mesh.Clear();
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v);
        var idx = new int[v.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        mesh.SetTriangles(idx, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        var col = GetComponent<MeshCollider>();
        if (col == null) col = gameObject.AddComponent<MeshCollider>();
        col.sharedMesh = null;
        if (v.Count > 0) col.sharedMesh = mesh;
        var chunks = GetComponent<MeshChunks>();   // drawn in pieces (camera culling): the pieces are cut again
        if (chunks != null) chunks.Rebuild();
    }

    // ------------------------------------------------------------------ look: cubes

    void BuildCubes(List<Vector3> v, float[] top, float[] bottom, Matrix4x4 toLocal)
    {
        Vector2 o = Origin;
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)   // clockwise seen from outside
        {
            a = toLocal.MultiplyPoint3x4(a); b = toLocal.MultiplyPoint3x4(b); c = toLocal.MultiplyPoint3x4(c); d = toLocal.MultiplyPoint3x4(d);
            v.Add(a); v.Add(b); v.Add(c); v.Add(a); v.Add(c); v.Add(d);
        }
        // one side of a cell, from 'lo' up to 'hi', between the corners p and q (p to q runs clockwise seen from above)
        void Side(float px, float pz, float qx, float qz, float lo, float hi)
        {
            if (hi - lo < 0.01f) return;
            Quad(new Vector3(px, lo, pz), new Vector3(px, hi, pz), new Vector3(qx, hi, qz), new Vector3(qx, lo, qz));
        }

        for (int z = 0; z < height; z++)
        for (int x = 0; x < width; x++)
        {
            int i = z * width + x;
            if (cells[i] == 0) continue;
            float xa = o.x + x * cellSize, xb = xa + cellSize, za = o.y + z * cellSize, zb = za + cellSize, t = top[i], b = bottom[i];
            Quad(new Vector3(xa, t, za), new Vector3(xa, t, zb), new Vector3(xb, t, zb), new Vector3(xb, t, za));
            // a side shows where the neighbour is no wall, or is a lower wall (then only the step between the two tops)
            float From(int nx, int nz) => nx >= 0 && nz >= 0 && nx < width && nz < height && cells[nz * width + nx] != 0 ? top[nz * width + nx] : b;
            Side(xa, zb, xa, za, From(x - 1, z), t);   // west
            Side(xb, za, xb, zb, From(x + 1, z), t);   // east
            Side(xa, za, xb, za, From(x, z - 1), t);   // south
            Side(xb, zb, xa, zb, From(x, z + 1), t);   // north
        }
    }

    // ------------------------------------------------------------------ look: rock (one connected piece)

    /// One point of the outline, as the five heights of the wall's profile: foot, under the ledge, back of the ledge,
    /// under the bevel, edge of the top.
    struct Ring { public Vector3 foot, ledgeA, ledgeB, shoulder, top; }

    static float Hash(int a, int b, int c)
    {
        unchecked
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    /// The outline runs between the middles of the painted cells and the middles of the empty cells next to them
    /// (marching squares): straight along the cells, cut across at every corner. Each crossing point is pushed in or
    /// out a little, the same amount for a few cells in a row, which gives long flat faces with a kink between them.
    /// The wall is built one level ('layer') at a time: layer 2 is the outline of the cells that are 2 or more levels
    /// high, standing on top of layer 1, and so on. Where a high wall meets a low one that makes a step.
    void BuildRock(List<Vector3> v, float[] floor, int layer, Matrix4x4 toLocal, float baseY)
    {
        Vector2 o = Origin;
        float c = cellSize;
        int pw = width + 2;
        var rings = new Dictionary<int, Ring>();
        int facet = Mathf.Max(1, facetCells);

        bool In(int x, int z) => x >= 0 && z >= 0 && x < width && z < height && cells[z * width + x] >= layer;
        float TopOf(int x, int z) => floor[z * width + x] + layer * wallHeight;
        Vector3 Centre(int x, int z, float y) => new Vector3(o.x + (x + 0.5f) * c, y, o.y + (z + 0.5f) * c);

        // the crossing between a painted cell and the empty cell next to it
        Ring Cross(int ix, int iz, int ox, int oz)
        {
            bool alongX = iz == oz;   // the two cells sit side by side in x: this piece of outline runs along z
            int lx = Mathf.Min(ix, ox), lz = Mathf.Min(iz, oz);
            int key = ((lz + 1) * pw + lx + 1) * 2 + (alongX ? 0 : 1);
            if (rings.TryGetValue(key, out Ring r)) return r;

            float j = alongX ? Hash(lx, Mathf.FloorToInt((float)lz / facet), seed * 2) : Hash(Mathf.FloorToInt((float)lx / facet), lz, seed * 2 + 1);
            float fine = Hash(lx * 2 + (alongX ? 0 : 1), lz, seed + 77);
            float push = Mathf.Clamp((j - 0.5f) * 2f * outlineJitter + (fine - 0.5f) * 0.08f, -c * 0.3f, c * 0.3f);
            // 'push' is in world x / z, so the same crossing is the same point whichever side it is asked from
            Vector3 p = Centre(lx, lz, 0f) + (alongX ? new Vector3(c * 0.5f + push, 0f, 0f) : new Vector3(0f, 0f, c * 0.5f + push));
            Vector3 inward = (Centre(ix, iz, 0f) - Centre(ox, oz, 0f)).normalized;
            float room = Vector3.Dot(Centre(ix, iz, 0f) - p, inward);   // from the outline to the middle of the painted cell

            int cell = iz * width + ix, level = cells[cell];
            float ground = GroundUtil.Height(p, baseY);
            float yTop = TopOf(ix, iz);
            float g = layer == 1 ? ground : yTop - wallHeight;          // this layer stands on the ground, or on the layer under it
            float h = Mathf.Max(0.3f, yTop - g);
            // the lean is shared out over the levels, so a face that goes up through several layers is one straight face
            float most = Mathf.Max(0f, room - 0.12f);
            float dBot = Mathf.Min(lean * (layer - 1) * 0.5f, most), dTop = Mathf.Min(lean * layer * 0.5f, most);
            bool last = level == layer;                                  // the wall ends here: bevel round the top
            float bv = last ? Mathf.Min(bevel, Mathf.Min((dTop - dBot) * 0.6f, h * 0.2f)) : 0f;
            // the ledge: a level step part of the way up the whole wall, wide in places and gone in others
            float full = floor[cell] + level * wallHeight - ground;
            float ly = ground + full * Mathf.Clamp(ledgeHeight + (Mathf.PerlinNoise(p.x * 0.09f + seed * 5.1f, p.z * 0.09f + seed * 2.9f) - 0.5f) * 0.22f, 0.15f, 0.8f);
            bool hasLedge = ledgeHeight > 0.01f && full > 1.2f && ly > g + 0.15f && ly < yTop - bv - 0.15f;
            float wide = hasLedge ? Mathf.Clamp01((Mathf.PerlinNoise(p.x * 0.21f + seed * 3.7f, p.z * 0.21f + seed * 1.3f) - 0.36f) * 4f) : 0f;
            float lw = Mathf.Min(ledgeWidth, (dTop - dBot) * 0.5f) * wide;
            if (!hasLedge) ly = (g + yTop - bv) * 0.5f;
            float d1 = dBot + (dTop - bv - lw - dBot) * (ly - g) / Mathf.Max(0.01f, h - bv);   // the faces under and over the ledge lean the same

            r.foot = p + inward * dBot + Vector3.up * (layer == 1 ? ground - sink : g - 0.02f);
            r.ledgeA = p + inward * d1 + Vector3.up * ly;
            r.ledgeB = p + inward * (d1 + lw) + Vector3.up * (ly + lw * 0.12f);
            r.shoulder = p + inward * (dTop - bv) + Vector3.up * (yTop - bv);
            r.top = p + inward * dTop + Vector3.up * yTop;
            rings[key] = r;
            return r;
        }

        void Tri(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 outward)
        {
            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
            if (n.sqrMagnitude < 1e-8f) return;                                  // nothing to see (a ledge of width 0)
            if (Vector3.Dot(n, outward) < 0f) { var t = p1; p1 = p2; p2 = t; }   // Unity: clockwise = facing
            v.Add(toLocal.MultiplyPoint3x4(p0)); v.Add(toLocal.MultiplyPoint3x4(p1)); v.Add(toLocal.MultiplyPoint3x4(p2));
        }

        // the side of the wall between two neighbouring points of the outline (the inside is on the left of a -> b)
        void Wall(Ring a, Ring b)
        {
            Vector3 along = b.foot - a.foot; along.y = 0f;
            Vector3 outw = new Vector3(along.z, 0f, -along.x).normalized + Vector3.up * 0.4f;
            void Strip(Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1) { Tri(a0, b0, b1, outw); Tri(a0, b1, a1, outw); }
            Strip(a.foot, b.foot, a.ledgeA, b.ledgeA);
            Strip(a.ledgeA, b.ledgeA, a.ledgeB, b.ledgeB);
            Strip(a.ledgeB, b.ledgeB, a.shoulder, b.shoulder);
            Strip(a.shoulder, b.shoulder, a.top, b.top);
        }

        var poly = new List<Vector3>(8);     // the top inside one square, counter-clockwise seen from above
        var ringAt = new List<Ring>(8);
        var isCross = new List<bool>(8);
        var cx = new int[4]; var cz = new int[4]; var ins = new bool[4];

        for (int z = -1; z < height; z++)
        for (int x = -1; x < width; x++)
        {
            // the square between the middles of four cells
            cx[0] = x; cz[0] = z; cx[1] = x + 1; cz[1] = z; cx[2] = x + 1; cz[2] = z + 1; cx[3] = x; cz[3] = z + 1;
            int count = 0;
            for (int i = 0; i < 4; i++) { ins[i] = In(cx[i], cz[i]); if (ins[i]) count++; }
            if (count == 0) continue;

            if (count == 2 && ins[0] == ins[2])
            {
                // two cells that only touch at a corner: two separate tips, not one piece
                for (int i = 0; i < 4; i++)
                {
                    if (!ins[i]) continue;
                    int nx = (i + 1) % 4, pv = (i + 3) % 4;
                    Ring a = Cross(cx[i], cz[i], cx[nx], cz[nx]), b = Cross(cx[i], cz[i], cx[pv], cz[pv]);
                    Tri(Centre(cx[i], cz[i], TopOf(cx[i], cz[i])), a.top, b.top, Vector3.up);
                    Wall(a, b);
                }
                continue;
            }

            poly.Clear(); ringAt.Clear(); isCross.Clear();
            for (int i = 0; i < 4; i++)
            {
                int nx = (i + 1) % 4;
                if (ins[i]) { poly.Add(Centre(cx[i], cz[i], TopOf(cx[i], cz[i]))); ringAt.Add(default); isCross.Add(false); }
                if (ins[i] != ins[nx])
                {
                    Ring r = ins[i] ? Cross(cx[i], cz[i], cx[nx], cz[nx]) : Cross(cx[nx], cz[nx], cx[i], cz[i]);
                    poly.Add(r.top); ringAt.Add(r); isCross.Add(true);
                }
            }
            for (int k = 1; k + 1 < poly.Count; k++) Tri(poly[0], poly[k], poly[k + 1], Vector3.up);
            for (int k = 0; k < poly.Count; k++)
            {
                int k2 = (k + 1) % poly.Count;
                if (isCross[k] && isCross[k2]) Wall(ringAt[k], ringAt[k2]);
            }
        }
    }
}
