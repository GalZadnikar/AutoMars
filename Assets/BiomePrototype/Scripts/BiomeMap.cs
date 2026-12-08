using System.Collections.Generic;
using UnityEngine;

/// BIOME PROTOTYPE - bakes all BiomeZones into two small mask textures over the map and puts the biome
/// materials on LowPolyGround while this component is on. Turn it off (or delete its object) and the
/// ground gets its original materials back.
///
/// Up to 8 biomes at once: the Base Biome (everywhere no zone covers) + 7 more used by zones.
/// Zones are layered by Order: higher orders cover lower ones.
/// Zones with 'Paint Path' on are not a biome: they draw a lighter, smooth path over whatever biome is there.
[ExecuteAlways]
[DefaultExecutionOrder(-100)]
public class BiomeMap : MonoBehaviour
{
    public static BiomeMap Instance { get; private set; }
    public const int MaxBiomes = 8;

    [Tooltip("The biome everywhere no zone covers")]
    public BiomeDef baseBiome;
    [Tooltip("Optional: a Ground Look asset that redraws the whole map in another style (one colour, rough brown, colour per area...). It changes colours, smooth / rough shading, loose rocks and cliff blocks, never the height of the ground. Empty = every area and zone looks like its own biome")]
    public GroundLook look;
    public Material groundMaterial;
    public Material rockMaterial;
    [Tooltip("Material of the cliff blocks (same shader, Rock Mode = 2). Empty = they use the rock material")]
    public Material cliffMaterial;
    [Tooltip("Mask pixels per side over the whole ground. 256 on an 80 m map = ~0.3 m per pixel")]
    [Range(64, 1024)] public int resolution = 256;
    [Tooltip("How soft the biome borders look (lower = crisper)")]
    [Range(0.01f, 0.5f)] public float edgeSoftness = 0.12f;
    [Tooltip("Found automatically")]
    public LowPolyGround ground;

    [Header("Paths (zones with 'Paint Path' on)")]
    [Tooltip("Colour the ground is pulled toward on a path; alpha = how much (0 = paths look like the ground around them)")]
    public Color pathTint = new Color(1f, 0.95f, 0.85f, 0.45f);
    [Tooltip("Darkness of the thin line along the path's edge (0 = none)")]
    [Range(0f, 0.5f)] public float pathEdge = 0.12f;
    [Tooltip("How much a path flattens the hills it crosses (0 = follows them, 1 = cuts level through)")]
    [Range(0f, 1f)] public float pathFlatten = 0.7f;

    [SerializeField, HideInInspector] Material[] originalMaterials;

    Texture2D mask, mask2;
    float[] weights;   // MaxBiomes per pixel
    float[] pathW;     // 1 per pixel
    Vector2 areaOrigin;
    float areaSize;
    int res;
    bool dirty = true;
    readonly List<BiomeDef> slots = new List<BiomeDef>();

    static readonly int MaskId = Shader.PropertyToID("_BiomeMask");
    static readonly int Mask2Id = Shader.PropertyToID("_BiomeMask2");
    static readonly int AreaId = Shader.PropertyToID("_BiomeArea");
    static readonly int EdgeId = Shader.PropertyToID("_EdgeSoftness");
    static readonly int RockModeId = Shader.PropertyToID("_RockMode");
    static readonly int PathTintId = Shader.PropertyToID("_PathTint");
    static readonly int PathEdgeId = Shader.PropertyToID("_PathEdge");
    static int[,] colourIds;
    static int[,] ColourIds
    {
        get
        {
            if (colourIds == null)
            {
                colourIds = new int[MaxBiomes, 5];
                string[] suffix = { "A", "B", "R", "C", "T" };
                for (int s = 0; s < MaxBiomes; s++)
                    for (int c = 0; c < 5; c++) colourIds[s, c] = Shader.PropertyToID("_B" + s + suffix[c]);
            }
            return colourIds;
        }
    }

    // ------------------------------------------------------------------ lifecycle

    void OnEnable()
    {
        Instance = this;
        if (ground == null) ground = FindFirstObjectByType<LowPolyGround>();
        BiomeZone.Changed += MarkDirty;
        ApplyMaterials();
        dirty = true;
        Bake();
    }

    void OnDisable()
    {
        BiomeZone.Changed -= MarkDirty;
        RestoreMaterials();
        if (mask != null) { DestroyImmediate(mask); mask = null; }
        if (mask2 != null) { DestroyImmediate(mask2); mask2 = null; }
        if (Instance == this) Instance = null;
    }

    void OnValidate() => MarkDirty();

    void MarkDirty()
    {
        dirty = true;
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
    }

    void Update()
    {
        if (dirty) Bake();
    }

    // ------------------------------------------------------------------ materials

    void ApplyMaterials()
    {
        if (ground == null || groundMaterial == null) return;
        var r = ground.GetComponent<MeshRenderer>();
        var cur = r.sharedMaterials;
        if (cur.Length > 0 && cur[0] != groundMaterial)
        {
            originalMaterials = cur;
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }
        // submesh 0 ground, 1 loose rocks, 2 cliff blocks (when the ground builds them)
        var mats = new Material[Mathf.Max(cliffMaterial != null ? 3 : 1, cur.Length)];
        mats[0] = groundMaterial;
        for (int i = 1; i < mats.Length; i++)
            mats[i] = i == 2 && cliffMaterial != null ? cliffMaterial : rockMaterial != null ? rockMaterial : i < cur.Length ? cur[i] : groundMaterial;
        r.sharedMaterials = mats;
    }

    void RestoreMaterials()
    {
        if (ground == null || originalMaterials == null || originalMaterials.Length == 0) return;
        var r = ground.GetComponent<MeshRenderer>();
        if (r != null) r.sharedMaterials = originalMaterials;
    }

    // ------------------------------------------------------------------ baking

    Texture2D NewMask(string n) => new Texture2D(res, res, TextureFormat.RGBA32, false, true)
    {
        name = n, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave
    };

    [ContextMenu("Bake Now")]
    public void Bake()
    {
        dirty = false;
        if (ground == null || groundMaterial == null) return;

        // which biomes are in use (base + up to 7 more)
        slots.Clear();
        slots.Add(baseBiome);
        // (the ground can ask before the zones had their OnEnable: then look them up in the scene)
        var zones = BiomeZone.All.Count > 0 ? new List<BiomeZone>(BiomeZone.All) : new List<BiomeZone>(FindObjectsByType<BiomeZone>(FindObjectsSortMode.None));
        zones.RemoveAll(z => z == null || (z.biome == null && !z.paintPath) || !z.enabled || !z.gameObject.activeInHierarchy);
        zones.Sort((a, b) => a.order.CompareTo(b.order));
        // painted areas (GroundPaint) come first: they are the base picture, zones go on top
        var paint = GroundPaint.Find();
        if (paint != null && paint.ground != null && paint.ground != ground) paint = null;
        if (paint != null)
            foreach (var a in paint.areas)
            {
                if (a.biome == null || slots.Contains(a.biome)) continue;
                if (slots.Count < MaxBiomes) slots.Add(a.biome);
                else Debug.LogWarning("BiomeMap: more than " + MaxBiomes + " biomes in use, '" + a.biome.name + "' is skipped (painted area " + a.name + ")", paint);
            }
        foreach (var z in zones)
        {
            if (z.paintPath || slots.Contains(z.biome)) continue;
            if (slots.Count < MaxBiomes) slots.Add(z.biome);
            else Debug.LogWarning("BiomeMap: more than " + MaxBiomes + " biomes in use, '" + z.biome.name + "' is skipped (zone " + z.name + ")", z);
        }

        // area = the whole ground
        res = Mathf.Clamp(resolution, 16, 2048);
        areaSize = Mathf.Max(1f, ground.size);
        areaOrigin = new Vector2(ground.transform.position.x - areaSize * 0.5f, ground.transform.position.z - areaSize * 0.5f);
        float px = areaSize / res;

        int n = res * res;
        const int M = MaxBiomes;
        if (weights == null || weights.Length != n * M) weights = new float[n * M];
        if (pathW == null || pathW.Length != n) pathW = new float[n];
        System.Array.Clear(weights, 0, weights.Length);
        System.Array.Clear(pathW, 0, pathW.Length);
        for (int i = 0; i < n; i++) weights[i * M] = 1f;

        if (paint != null && paint.areas.Count > 0)
        {
            int na = paint.areas.Count;
            var aw = new float[na];
            var slotOf = new int[na];
            for (int a = 0; a < na; a++) slotOf[a] = Mathf.Max(0, slots.IndexOf(paint.areas[a].biome));   // no biome set = base biome
            for (int y = 0; y < res; y++)
            {
                float wz = areaOrigin.y + (y + 0.5f) * px;
                for (int x = 0; x < res; x++)
                {
                    paint.AreaWeights(areaOrigin.x + (x + 0.5f) * px, wz, aw);
                    int k = (y * res + x) * M;
                    weights[k] = 0f;
                    for (int a = 0; a < na; a++) weights[k + slotOf[a]] += aw[a];
                }
            }
        }

        foreach (var z in zones)
        {
            int slot = z.paintPath ? -1 : slots.IndexOf(z.biome);
            if (slot < 0 && !z.paintPath) continue;
            Rect b = z.WorldBounds();
            int x0 = Mathf.Max(0, Mathf.FloorToInt((b.xMin - areaOrigin.x) / px));
            int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((b.xMax - areaOrigin.x) / px));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((b.yMin - areaOrigin.y) / px));
            int y1 = Mathf.Min(res - 1, Mathf.CeilToInt((b.yMax - areaOrigin.y) / px));
            for (int y = y0; y <= y1; y++)
            {
                float wz = areaOrigin.y + (y + 0.5f) * px;
                for (int x = x0; x <= x1; x++)
                {
                    float a = z.Coverage(areaOrigin.x + (x + 0.5f) * px, wz);
                    if (a <= 0f) continue;
                    int p = y * res + x;
                    if (z.paintPath) { pathW[p] = 1f - (1f - pathW[p]) * (1f - a); continue; }
                    int k = p * M;
                    float keep = 1f - a;
                    for (int c = 0; c < M; c++) weights[k + c] *= keep;
                    weights[k + slot] += a;
                }
            }
        }

        if (mask == null || mask.width != res)
        {
            if (mask != null) DestroyImmediate(mask);
            if (mask2 != null) DestroyImmediate(mask2);
            mask = NewMask("BiomeMask");
            mask2 = NewMask("BiomeMask2");
        }
        var pixels = new Color32[n];
        var pixels2 = new Color32[n];
        for (int i = 0; i < n; i++)
        {
            int k = i * M;
            pixels[i] = new Color32(B(weights[k + 1]), B(weights[k + 2]), B(weights[k + 3]), B(pathW[i]));
            pixels2[i] = new Color32(B(weights[k + 4]), B(weights[k + 5]), B(weights[k + 6]), B(weights[k + 7]));
        }
        mask.SetPixels32(pixels); mask.Apply(false, false);
        mask2.SetPixels32(pixels2); mask2.Apply(false, false);

        Push(groundMaterial, 0f);
        if (rockMaterial != null) Push(rockMaterial, 1f);
        if (cliffMaterial != null) Push(cliffMaterial, 2f);

        // the ground's shading and hills follow the biomes: rebuild it when that picture changed
        // a look can switch the cliff blocks on or off
        bool blocksChanged = false;
        if (look != null && ground.cliffBlocks != look.cliffBlocks)
        {
            ground.cliffBlocks = look.cliffBlocks;
            blocksChanged = true;
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(ground);
#endif
        }
        float sig = pathFlatten;
        for (int i = 0; i < n; i += 97) sig += (SmoothAtIndex(i) + HillAmpAtIndex(i) * 3.1f) * (1 + i % 7);
        foreach (var d in slots) if (d != null) sig += d.hillScale * 11f + d.hillStretch * 0.7f + d.hillAngle * 0.013f + d.hillCrest * 1.9f;
        if (!Mathf.Approximately(sig, smoothSig) || blocksChanged)
        {
            bool first = smoothSig < 0f;
            smoothSig = sig;
            if ((!first || blocksChanged) && ground != null && !building) { building = true; try { ground.Build(); } finally { building = false; } }
        }
    }

    static byte B(float w) => (byte)(Mathf.Clamp01(w) * 255f + 0.5f);

    float smoothSig = -1f;
    bool building;

    BiomeDef Slot(int c) => c < slots.Count && slots[c] != null ? slots[c] : baseBiome;

    /// How the biome painted here is drawn: the Ground Look can replace it (colours, smoothness), never its hills.
    BiomeDef Drawn(BiomeDef b) => look != null ? look.Resolve(b) : b;

    float SmoothAtIndex(int pixel)
    {
        int k = pixel * MaxBiomes;
        float s = 0f;
        for (int c = 0; c < MaxBiomes; c++)
        {
            float w = weights[k + c];
            if (w <= 0f) continue;
            var def = Drawn(Slot(c));
            if (def != null) s += w * def.smoothness;
        }
        return Mathf.Clamp01(Mathf.Lerp(s, 1f, pathW[pixel]));   // paths are always smooth
    }

    float HillAmpAtIndex(int pixel)
    {
        int k = pixel * MaxBiomes;
        float s = 0f;
        for (int c = 0; c < MaxBiomes; c++)
        {
            float w = weights[k + c];
            if (w <= 0f) continue;
            var def = Slot(c);
            if (def != null) s += w * def.hills;
        }
        return s * (1f - pathW[pixel] * pathFlatten);
    }

    bool Ready()
    {
        if (weights == null || res == 0) Bake();
        return weights != null && res != 0;
    }

    /// How smooth the ground is at this world point (0 = faceted, 1 = smooth): the biomes' smoothness, blended at the borders.
    public float SmoothAt(float x, float z)
    {
        if (!Ready()) return 0f;
        int px = Mathf.Clamp((int)((x - areaOrigin.x) / areaSize * res), 0, res - 1);
        int py = Mathf.Clamp((int)((z - areaOrigin.y) / areaSize * res), 0, res - 1);
        return SmoothAtIndex(py * res + px);
    }

    /// 0..1: how much of a painted path is at this world point.
    public float PathAt(float x, float z)
    {
        if (!Ready()) return 0f;
        int px = Mathf.Clamp((int)((x - areaOrigin.x) / areaSize * res), 0, res - 1);
        int py = Mathf.Clamp((int)((z - areaOrigin.y) / areaSize * res), 0, res - 1);
        return pathW[py * res + px];
    }

    /// Extra ground height (m) from the biomes' hills at this world point. Blended between mask pixels, so the
    /// ground has no steps at biome borders.
    public float HillsAt(float x, float z)
    {
        if (!Ready()) return 0f;
        bool any = false;
        for (int c = 0; c < slots.Count; c++) if (slots[c] != null && slots[c].hills != 0f) { any = true; break; }
        if (!any) return 0f;

        float fx = Mathf.Clamp((x - areaOrigin.x) / areaSize * res - 0.5f, 0f, res - 1.001f);
        float fy = Mathf.Clamp((z - areaOrigin.y) / areaSize * res - 0.5f, 0f, res - 1.001f);
        int x0 = (int)fx, y0 = (int)fy;
        float tx = fx - x0, ty = fy - y0;
        int p00 = y0 * res + x0, p10 = p00 + 1, p01 = p00 + res, p11 = p01 + 1;
        float w00 = (1f - tx) * (1f - ty), w10 = tx * (1f - ty), w01 = (1f - tx) * ty, w11 = tx * ty;

        float total = 0f;
        const int M = MaxBiomes;
        for (int c = 0; c < slots.Count && c < M; c++)
        {
            var def = slots[c];
            if (def == null || def.hills == 0f) continue;
            float w = weights[p00 * M + c] * w00 + weights[p10 * M + c] * w10 + weights[p01 * M + c] * w01 + weights[p11 * M + c] * w11;
            if (w <= 0.001f) continue;
            total += w * def.hills * def.HillNoise(x, z);
        }
        if (total == 0f) return 0f;
        float path = pathW[p00] * w00 + pathW[p10] * w10 + pathW[p01] * w01 + pathW[p11] * w11;
        return total * (1f - path * pathFlatten);
    }

    void Push(Material m, float rockMode)
    {
        m.SetTexture(MaskId, mask);
        m.SetTexture(Mask2Id, mask2);
        m.SetVector(AreaId, new Vector4(areaOrigin.x, areaOrigin.y, 1f / areaSize, 1f / areaSize));
        m.SetFloat(EdgeId, edgeSoftness);
        m.SetFloat(RockModeId, rockMode);
        m.SetColor(PathTintId, pathTint);
        m.SetFloat(PathEdgeId, pathEdge);
        var ids = ColourIds;
        for (int s = 0; s < MaxBiomes; s++)
        {
            var def = Drawn(Slot(s));
            if (def == null) continue;
            m.SetColor(ids[s, 0], def.GroundA);
            m.SetColor(ids[s, 1], def.GroundB);
            m.SetColor(ids[s, 2], def.Rock);
            m.SetColor(ids[s, 3], def.CliffSide);
            m.SetColor(ids[s, 4], def.CliffTop);
        }
    }

    // ------------------------------------------------------------------ gameplay queries

    /// The biome that covers most of this world point (base biome outside all zones).
    public BiomeDef BiomeAt(Vector3 p)
    {
        if (weights == null || res == 0) return baseBiome;
        int x = Mathf.Clamp((int)((p.x - areaOrigin.x) / areaSize * res), 0, res - 1);
        int y = Mathf.Clamp((int)((p.z - areaOrigin.y) / areaSize * res), 0, res - 1);
        int k = (y * res + x) * MaxBiomes, best = 0;
        for (int s = 1; s < MaxBiomes; s++) if (weights[k + s] > weights[k + best]) best = s;
        return best < slots.Count ? slots[best] : baseBiome;
    }
}
