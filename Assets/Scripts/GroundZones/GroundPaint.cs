using System.Collections.Generic;
using UnityEngine;

/// GROUND PAINT - a coarse grid over the map (2 m cells by default) that you paint in the Scene view.
/// Every cell is either NOTHING (a real hole: no ground, no collision - put water, lava or anything else there)
/// or belongs to an AREA (Crash Flats, Dunes, Canyon...). The area sets the biome of its cells.
/// Craters, plateaus, the riverbed and paths stay objects (CraterZone / HeightZone / BiomeZone) and go on top.
///
/// Select this object, press "Paint in the Scene view" in the inspector, pick an area (or Nothing) and drag.
/// The ground and the biome colours are rebuilt when you let go of the mouse.
/// Cells outside the grid count as ground, so the cliff / plateau around the map is not cut away.
[ExecuteAlways]
[DefaultExecutionOrder(-200)]
public class GroundPaint : MonoBehaviour
{
    public static GroundPaint Instance { get; private set; }

    /// The active paint in the scene (null = none: the ground is solid everywhere, like before).
    public static GroundPaint Find()
    {
        if (Instance == null) Instance = FindFirstObjectByType<GroundPaint>();
        return Instance != null && Instance.isActiveAndEnabled ? Instance : null;
    }

    [System.Serializable]
    public class Area
    {
        public string name = "Area";
        public BiomeDef biome;
        [Tooltip("Colour of this area in the paint overlay (Scene view only)")]
        public Color colour = Color.white;
        [Tooltip("Where this area ends in a hole: how wide the slope down is (m). About 1 = a cliff, 4-6 = a beach you can see going under the water")]
        public float edgeWidth = 1.2f;
        [Tooltip("On = a cliff edge of this area gets big blocks (when the ground has Cliff Blocks on). Off = the plain slope")]
        public bool blockEdge = true;
    }

    [Header("Grid")]
    [Tooltip("Size of one cell (m)")]
    public float cellSize = 2f;
    public int width = 100, height = 100;
    [Tooltip("Centre of the grid (world x, z)")]
    public Vector2 center;
    [Tooltip("Found automatically")]
    public LowPolyGround ground;

    [Header("Areas (cell value 1 = the first one)")]
    public List<Area> areas = new List<Area>();
    [SerializeField, HideInInspector] byte[] cells;   // 0 = nothing, n = areas[n - 1]

    [Header("Edge of the ground (where painted ground meets NOTHING)")]
    [Tooltip("How far the ground drops at the edge before it is cut away (m). A water plane goes somewhere above this depth")]
    public float edgeDepth = 3f;
    [Tooltip("The ground is cut away this far outside the edge (m), so the cut is under water / out of sight")]
    public float cutBeyond = 4f;
    [Tooltip("An invisible wall stops the player this far outside the edge (m)")]
    public float barrierOffset = 0.5f;
    [Tooltip("How far the painted outlines wobble in and out (m), so they are not a staircase of cells")]
    public float wobble = 1.2f;
    [Tooltip("Size of the wobbles: smaller = longer, lazier curves")]
    public float wobbleScale = 0.12f;
    [Tooltip("Width of the blend between two areas (m): hills and smoothness fade over it, the colour border stays crisp")]
    public float areaBlend = 4f;

    [Header("Scene view")]
    [Tooltip("Height of the paint overlay and of the plane the brush moves on")]
    public float overlayHeight = 1f;

    float[] sdLand;        // per cell: metres to the edge of the ground (positive on ground)
    float[][] sdArea;      // per area, per cell: metres to the edge of that area (positive inside)
    byte[] nearArea;       // per cell: its own area, or the area of the nearest ground cell
    bool fieldsDirty = true;
    bool anyHole;

    public Vector2 Origin => center - new Vector2(width, height) * cellSize * 0.5f;
    /// False while every cell is ground: the ground then skips all edge work.
    public bool HasHoles { get { Ensure(); return anyHole; } }

    void OnEnable() { Instance = this; if (ground == null) ground = FindFirstObjectByType<LowPolyGround>(); fieldsDirty = true; }
    void OnDisable() { if (Instance == this) Instance = null; }

    void OnValidate()
    {
        width = Mathf.Clamp(width, 4, 400); height = Mathf.Clamp(height, 4, 400);
        cellSize = Mathf.Max(0.5f, cellSize);
        fieldsDirty = true;
        BiomeZone.NotifyChanged();   // the biome map bakes again (area biomes may have changed)
    }

    // ------------------------------------------------------------------ cells

    void EnsureCells()
    {
        if (cells != null && cells.Length == width * height) return;
        cells = new byte[width * height];
        for (int i = 0; i < cells.Length; i++) cells[i] = 1;   // new grid: everything is ground, first area
        fieldsDirty = true;
    }

    public byte Cell(int x, int z)
    {
        EnsureCells();
        return x < 0 || z < 0 || x >= width || z >= height ? (byte)0 : cells[z * width + x];
    }

    public void SetCell(int x, int z, byte value)
    {
        EnsureCells();
        if (x < 0 || z < 0 || x >= width || z >= height) return;
        cells[z * width + x] = value; fieldsDirty = true;
    }

    public Vector3 CellCentre(int x, int z)
    {
        Vector2 o = Origin;
        return new Vector3(o.x + (x + 0.5f) * cellSize, 0f, o.y + (z + 0.5f) * cellSize);
    }

    /// Paints a round brush. value 0 = nothing (hole), n = areas[n - 1]. True when a cell changed.
    public bool PaintCircle(Vector3 world, float radius, byte value)
    {
        EnsureCells();
        if (value > areas.Count) return false;
        Vector2 o = Origin;
        int x0 = Mathf.FloorToInt((world.x - radius - o.x) / cellSize), x1 = Mathf.FloorToInt((world.x + radius - o.x) / cellSize);
        int z0 = Mathf.FloorToInt((world.z - radius - o.y) / cellSize), z1 = Mathf.FloorToInt((world.z + radius - o.y) / cellSize);
        bool changed = false;
        for (int z = Mathf.Max(0, z0); z <= Mathf.Min(height - 1, z1); z++)
        for (int x = Mathf.Max(0, x0); x <= Mathf.Min(width - 1, x1); x++)
        {
            Vector3 c = CellCentre(x, z);
            float dx = c.x - world.x, dz = c.z - world.z;
            if (dx * dx + dz * dz > radius * radius) continue;
            int i = z * width + x;
            if (cells[i] == value) continue;
            cells[i] = value; changed = true;
        }
        if (changed) fieldsDirty = true;
        return changed;
    }

    public void Fill(byte value)
    {
        EnsureCells();
        for (int i = 0; i < cells.Length; i++) cells[i] = value;
        fieldsDirty = true;
    }

    public void MarkDirty() => fieldsDirty = true;

    /// Rebuilds the biome colours and the ground mesh from the painted cells.
    [ContextMenu("Apply To The Ground")]
    public void Apply()
    {
        fieldsDirty = true;
        Ensure();
        if (ground == null) ground = FindFirstObjectByType<LowPolyGround>();
        var map = BiomeMap.Instance != null ? BiomeMap.Instance : FindFirstObjectByType<BiomeMap>();
        if (map != null && map.enabled) map.Bake();
        if (ground != null) ground.Build();
    }

    // ------------------------------------------------------------------ distance fields

    void Ensure()
    {
        EnsureCells();
        if (!fieldsDirty && sdLand != null && sdArea != null && sdArea.Length == areas.Count) return;
        fieldsDirty = false;
        int n = width * height;
        var mark = new bool[n];
        int[] offX, offZ;

        anyHole = false;
        for (int i = 0; i < n; i++) { mark[i] = cells[i] == 0; if (mark[i]) anyHole = true; }
        var toHole = Distance(mark, out offX, out offZ);
        for (int i = 0; i < n; i++) mark[i] = cells[i] != 0;
        var toLand = Distance(mark, out offX, out offZ);
        sdLand = new float[n];
        nearArea = new byte[n];
        for (int i = 0; i < n; i++)
        {
            sdLand[i] = (cells[i] != 0 ? toHole[i] - 0.5f : -(toLand[i] - 0.5f)) * cellSize;
            int j = i;
            if (cells[i] == 0 && offX[i] < Far) j = i + offX[i] + offZ[i] * width;
            nearArea[i] = j >= 0 && j < n ? cells[j] : (byte)0;
        }

        sdArea = new float[areas.Count][];
        for (int a = 0; a < areas.Count; a++)
        {
            bool any = false;
            for (int i = 0; i < n; i++) { mark[i] = cells[i] == a + 1; any |= mark[i]; }
            sdArea[a] = new float[n];
            if (!any) { for (int i = 0; i < n; i++) sdArea[a][i] = -1e4f; continue; }
            var toA = Distance(mark, out offX, out offZ);
            for (int i = 0; i < n; i++) mark[i] = !mark[i];
            var toNotA = Distance(mark, out offX, out offZ);
            for (int i = 0; i < n; i++) sdArea[a][i] = (cells[i] == a + 1 ? toNotA[i] - 0.5f : -(toA[i] - 0.5f)) * cellSize;
        }
    }

    const int Far = 1 << 13;

    /// Distance (in cells) from every cell to the nearest marked cell (8-neighbour sweep, exact enough for outlines).
    float[] Distance(bool[] target, out int[] ox, out int[] oz)
    {
        int w = width, h = height, n = w * h;
        var dx = new int[n]; var dz = new int[n];
        for (int i = 0; i < n; i++) { dx[i] = target[i] ? 0 : Far; dz[i] = target[i] ? 0 : Far; }
        System.Action<int, int, int, int> cmp = (x, z, sx, sz) =>
        {
            int nx = x + sx, nz = z + sz;
            if (nx < 0 || nz < 0 || nx >= w || nz >= h) return;
            int j = nz * w + nx, i = z * w + x;
            if (dx[j] >= Far) return;
            int cx = dx[j] + sx, cz = dz[j] + sz;
            if ((long)cx * cx + (long)cz * cz < (long)dx[i] * dx[i] + (long)dz[i] * dz[i]) { dx[i] = cx; dz[i] = cz; }
        };
        for (int z = 0; z < h; z++)
        {
            for (int x = 0; x < w; x++) { cmp(x, z, -1, 0); cmp(x, z, 0, -1); cmp(x, z, -1, -1); cmp(x, z, 1, -1); }
            for (int x = w - 1; x >= 0; x--) cmp(x, z, 1, 0);
        }
        for (int z = h - 1; z >= 0; z--)
        {
            for (int x = w - 1; x >= 0; x--) { cmp(x, z, 1, 0); cmp(x, z, 0, 1); cmp(x, z, -1, 1); cmp(x, z, 1, 1); }
            for (int x = 0; x < w; x++) cmp(x, z, -1, 0);
        }
        var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = dx[i] >= Far ? 1e3f : Mathf.Sqrt((float)dx[i] * dx[i] + (float)dz[i] * dz[i]);
        ox = dx; oz = dz;
        return d;
    }

    float Sample(float[] f, float wx, float wz)
    {
        Vector2 o = Origin;
        float fx = Mathf.Clamp((wx - o.x) / cellSize - 0.5f, 0f, width - 1.001f);
        float fz = Mathf.Clamp((wz - o.y) / cellSize - 0.5f, 0f, height - 1.001f);
        int x0 = (int)fx, z0 = (int)fz;
        float tx = fx - x0, tz = fz - z0;
        int i = z0 * width + x0;
        return Mathf.Lerp(Mathf.Lerp(f[i], f[i + 1], tx), Mathf.Lerp(f[i + width], f[i + width + 1], tx), tz);
    }

    float Wobble(float wx, float wz) => wobble <= 0f ? 0f :
        (Mathf.PerlinNoise(wx * wobbleScale + 63.1f, wz * wobbleScale + 21.7f) - 0.5f) * 2f * wobble;

    // ------------------------------------------------------------------ queries (world x, z)

    /// Metres to the edge of the painted ground: positive on ground, negative over nothing.
    public float LandSD(float wx, float wz)
    {
        Ensure();
        if (!anyHole) return 1e3f;
        return Sample(sdLand, wx, wz) + Wobble(wx, wz);
    }

    /// The area at this point (index into 'areas'), or the nearest one over nothing. -1 = no area at all.
    public int AreaNear(float wx, float wz)
    {
        Ensure();
        Vector2 o = Origin;
        int x = Mathf.Clamp(Mathf.FloorToInt((wx - o.x) / cellSize), 0, width - 1);
        int z = Mathf.Clamp(Mathf.FloorToInt((wz - o.y) / cellSize), 0, height - 1);
        return nearArea[z * width + x] - 1;
    }

    /// How far the ground is pushed down here (m): 0 on ground, Edge Depth out over nothing.
    public float EdgeDrop(float wx, float wz)
    {
        float sd = LandSD(wx, wz);
        if (sd >= 0f) return 0f;
        int a = AreaNear(wx, wz);
        float w = Mathf.Max(0.3f, a >= 0 && a < areas.Count ? areas[a].edgeWidth : 1.2f);
        float t = Mathf.Clamp01(-sd / w);
        return edgeDepth * t * t * (3f - 2f * t);
    }

    /// Do cliff edges get blocks at this point (the nearest area's Block Edge)?
    public bool BlockEdgeAt(float wx, float wz)
    {
        int a = AreaNear(wx, wz);
        return a < 0 || a >= areas.Count || areas[a].blockEdge;
    }

    /// Share of every area at this point (adds up to 1; 'w' needs areas.Count entries).
    public void AreaWeights(float wx, float wz, float[] w)
    {
        Ensure();
        int n = areas.Count;
        if (n == 0) return;
        float wob = Wobble(wx, wz), half = Mathf.Max(0.2f, areaBlend) * 0.5f, sum = 0f, best = float.MinValue;
        int bestA = 0;
        for (int a = 0; a < n; a++)
        {
            float sd = Sample(sdArea[a], wx, wz) + wob;
            if (sd > best) { best = sd; bestA = a; }
            float t = Mathf.Clamp01((sd + half) / (2f * half));
            w[a] = t * t * (3f - 2f * t);
            sum += w[a];
        }
        if (sum < 1e-3f) { for (int a = 0; a < n; a++) w[a] = a == bestA ? 1f : 0f; return; }
        for (int a = 0; a < n; a++) w[a] /= sum;
    }
}
