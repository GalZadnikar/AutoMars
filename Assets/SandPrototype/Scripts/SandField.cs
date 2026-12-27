using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// SAND PROTOTYPE - a patch of sand that the SuctionGun eats away.
///
/// Keeps a grid of points, each with a sand amount 0..1. The mesh is that grid lifted above the ground:
/// full sand = a puffy layer `sandHeight` tall, sucked-out points drop under the ground and the shader
/// cuts them away, which leaves soft walls along every cleared path.
/// The player can't walk where there is more than `blockAmount` sand (SandBlocker).
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SandField : MonoBehaviour
{
    public static readonly List<SandField> All = new List<SandField>();

    [Header("Shape")]
    public Vector2 size = new Vector2(18f, 18f);
    [Tooltip("Distance between grid points in metres. Smaller = smoother cuts, more vertices (keep under ~150 points per side)")]
    public float cellSize = 0.2f;
    public float sandHeight = 1.2f;
    [Tooltip("Height of the soft lumps on top")]
    public float bumpHeight = 0.3f;
    public float bumpScale = 0.2f;
    [Tooltip("Radius of the rounded corners (m)")]
    public float cornerRadius = 3f;
    [Tooltip("How wobbly the outer border is (m)")]
    public float edgeWobble = 1.5f;
    public int seed = 3;

    [Header("Painted shape (Level Kit > Paint sand)")]
    [Tooltip("On = the sand lies only where it was painted with the Level Kit sand brush, and Size follows the painting by itself. Off = the whole Size rectangle is sand")]
    public bool painted;
    [Tooltip("Size of one painted cell (m)")]
    public float paintCell = 1f;
    [Tooltip("Painted fields: materials per square metre of sand. Above 0 = Materials Total is worked out from the painted area. 0 = Materials Total is used as typed")]
    public float rewardPerSquareMetre = 0f;
    [SerializeField, HideInInspector] int paintW, paintH;
    [SerializeField, HideInInspector] float paintCellBuilt;
    [SerializeField, HideInInspector] byte[] paintCells;   // 1 = sand here; row by row, from the field's -x, -z corner
    float[] paintSD;                                        // per cell: metres to the painted outline (positive inside)
    Vector2 paintCentre;                                    // the thickest spot of the painting (the label goes there)
    /// The sand brush sets this during a stroke: the mesh is rebuilt once, when the mouse is released.
    [System.NonSerialized] public bool holdBuild;
    public const int MaxPaintCells = 80;

    [Header("Walking")]
    [Tooltip("The player can't walk where there is more sand than this (0-1)")]
    [Range(0.05f, 1f)] public float blockAmount = 0.3f;

    [Header("Reward")]
    [Tooltip("Materials you get for sucking up this whole field (paid out when the tank is emptied at the base)")]
    public int materialsTotal = 60;

    [Header("Tough sand (crust)")]
    [Tooltip("Sand level. 0 = normal sand. Higher = baked sand with a cracked crust: the tool needs at least this level (shovel level / gun level). A weaker tool takes nothing: it bounces off and a 'LVL n NEEDED' tag pops up")]
    public int hardness = 0;
    // (a too-weak tool takes nothing at all: see Suck and LastBlocked)
    [Tooltip("How fast a strong-enough tool gets through the crust itself (the top layer), before the soft sand under it goes at full speed")]
    [Range(0.05f, 1f)] public float crustRate = 0.45f;
    [Tooltip("How much the crusted top stands above the soft sand around it (m)")]
    public float crustThickness = 0.14f;

    /// Power level of the sand tool the player holds right now (set by PlayerTools). Fields harder than this show their lock label.
    public static int ToolPower = 99;
    /// How many points lost their crust in the last Suck call, and where one of them was (for the chip effect).
    public int LastCrustBreaks { get; private set; }
    public Vector3 LastCrustPos { get; private set; }
    /// How many points in the last Suck call refused a too-weak tool, and where the nearest of them was (for the bounce effect and the level tag).
    public int LastBlocked { get; private set; }
    public Vector3 LastBlockedPos { get; private set; }

    public bool Locked => hardness > ToolPower;
    const float CrustLevel = 0.85f;   // sand amount above this still has its crust

    [Header("Finishing")]
    [Tooltip("When this little sand is left (0.12 = 12%), the rest is cleared automatically with a puff")]
    [Range(0f, 0.5f)] public float autoClearLeft = 0.12f;
    [Tooltip("...or when less than this much sand is left (cubic metres), whichever comes first")]
    public float autoClearVolume = 1.5f;
    [Tooltip("Sand under rocks or other objects stays (smooth edges) but doesn't count: clearing all the reachable sand = 100%, and the hidden rest goes with it")]
    public bool ignoreHiddenSand = true;

    [Header("Label")]
    public TMP_Text label;
    [Tooltip("Height of the % label above the top of the sand (m)")]
    public float labelHeight = 1.8f;
    [Tooltip("On = the % is only there while he digs here (and a moment after), and near sand that is too hard for him. Off = always")]
    public bool labelOnlyWhileDug = true;
    [Tooltip("No % on dunes bigger than this (square metres): nobody clears them completely. 0 = always")]
    public float labelMaxArea = 110f;

    [Header("Colour Shift (on top of the Sand material)")]
    [Range(-180f, 180f)] public float hueShift = 0f;
    [Range(0f, 2f)] public float saturation = 1f;
    [Range(0f, 2f)] public float brightness = 1f;

    int nx, nz;
    float sx, sz;
    Vector3 builtAt;
    float[] amount, groundY, bump, heights;
    Vector3[] verts, normals;
    Color[] colors;
    Mesh mesh;
    bool dirty;
    float initialTotal, total;

    /// 0 = untouched, 1 = everything sucked up.
    public float Progress => initialTotal > 0f ? Mathf.Clamp01(1f - total / initialTotal) : 1f;
    /// Grid corner in the field's own space. The grid turns with the object's Y rotation.
    Vector2 Origin => new Vector2(-size.x * 0.5f, -size.y * 0.5f);
    Quaternion builtRot = Quaternion.identity;
    Vector3 ToWorld(float lx, float ly, float lz) => builtAt + builtRot * new Vector3(lx, ly, lz);
    Vector3 ToLocal(Vector3 p) => Quaternion.Inverse(builtRot) * (p - builtAt);
    static Quaternion YawOf(Transform t) => Quaternion.Euler(0f, t.eulerAngles.y, 0f);

    // ------------------------------------------------------------------ lifecycle

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        LowPolyGround.Rebuilt += OnGroundRebuilt;
        Build();
        ApplyColour();
    }

    void OnDisable()
    {
        All.Remove(this);
        LowPolyGround.Rebuilt -= OnGroundRebuilt;
    }

    // the ground may build after us when the game starts: sample it again once it's there
    void Start() { if (amount != null) { SampleGround(); dirty = true; } }

#if UNITY_EDITOR
    void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this == null || !isActiveAndEnabled) return;
            if (!Application.isPlaying) Build();
            ApplyColour();
        };
    }
#endif

    void OnGroundRebuilt()
    {
        if (amount == null) return;
        SampleGround();
        dirty = true;
    }

    void Update()
    {
        // moved or turned in the editor: rebuild at the new spot
        if (!Application.isPlaying && !holdBuild && (transform.position != builtAt || Quaternion.Angle(YawOf(transform), builtRot) > 0.01f)) Build();
    }

void LateUpdate()
    {
        // auto-clear: the last bits shrink away
        if (fadeFrom != null)
        {
            fadeT = Mathf.Min(1f, fadeT + Time.deltaTime / 0.45f);
            float k = 1f - fadeT * fadeT;
            for (int i = 0; i < amount.Length; i++) amount[i] = fadeFrom[i] * k;
            if (fadeT >= 1f) { System.Array.Clear(amount, 0, amount.Length); fadeFrom = null; }
            dirty = true;
        }
        UpdateLabel(false);
        if (!dirty) return;
        dirty = false;
        UpdateMesh();
    }

    // ------------------------------------------------------------------ finishing, hidden sand, label

    bool cleared;
    float clearedTime;
    float[] fadeFrom;
    float fadeT = 1f;
    int shownPct = -1;
    bool shownLocked;
    float labelPunch;
    Vector3 labelBaseScale;

    public bool IsCleared => cleared;

    /// Removes the last bits at once (with puffs). Returns the amount that was left.
    float AutoClear()
    {
        float left = Mathf.Max(0f, total);
        total = 0f;
        cleared = true;
        clearedTime = Time.time;
        fadeFrom = (float[])amount.Clone();
        fadeT = 0f;
        if (Application.isPlaying)
        {
            Vector2 o = Origin;
            int puffs = 0;
            for (int tries = 0; tries < 600 && puffs < 4; tries++)
            {
                int i = Random.Range(0, amount.Length);
                if (amount[i] < 0.15f) continue;
                int x = i % nx, z = i / nx;
                PileClearFX.Play(ToWorld(o.x + x * sx, groundY[i], o.y + z * sz), 1.3f);
                puffs++;
            }
            if (puffs == 0) PileClearFX.Play(transform.position, Mathf.Max(size.x, size.y) * 0.3f);
        }
        return left;
    }

    bool[] hidden;   // under a rock: stays visible, but isn't sucked and doesn't count

    /// Sand inside / under rocks and other objects can't be reached: mark it so it doesn't count.
void MarkHiddenSand()
    {
        Physics.SyncTransforms();
        var g = FindFirstObjectByType<LowPolyGround>();
        hiddenGround = g != null ? g.GetComponent<Collider>() : null;
        bool backfaces = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;   // a ray from inside a mesh hits its inner faces
        Vector2 o = Origin;
        const float margin = 0.5f;              // must be this deep in the rock: the cut edge stays hidden inside it
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
        {
            int i = z * nx + x;
            if (amount[i] <= 0f) continue;
            // tested at the top of the sand: rocks that lean / get narrower upwards would otherwise show the cut edge
            var p = ToWorld(o.x + x * sx, groundY[i] + Mathf.Max(0.4f, sandHeight + bump[i] - 0.1f), o.y + z * sz);
            if (InsideSolid(p) && InsideSolid(p + new Vector3(margin, 0f, 0f)) && InsideSolid(p - new Vector3(margin, 0f, 0f))
                && InsideSolid(p + new Vector3(0f, 0f, margin)) && InsideSolid(p - new Vector3(0f, 0f, margin)))
            {
                total -= amount[i];
                hidden[i] = true;
            }
        }
        Physics.queriesHitBackfaces = backfaces;
        total = Mathf.Max(0f, total);
    }

    Collider hiddenGround;
    static readonly RaycastHit[] hitBuf = new RaycastHit[16];
    static readonly Collider[] overlapBuf = new Collider[16];

    bool Ignore(Collider c) =>
        c == null || c == hiddenGround || c is CharacterController || (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) || c.transform.IsChildOf(transform);

    /// Is this point inside a solid object (rock, building...)?
    bool InsideSolid(Vector3 p)
    {
        // simple shapes (box, sphere, convex mesh): overlap test works from inside
        int n = Physics.OverlapSphereNonAlloc(p, 0.02f, overlapBuf, ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++)
        {
            var c = overlapBuf[k];
            if (Ignore(c)) continue;
            if (!(c is MeshCollider mc) || mc.convex) return true;
        }
        // concave meshes: cast up, if the nearest face we hit faces up too we started inside
        n = Physics.RaycastNonAlloc(p, Vector3.up, hitBuf, 80f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool inside = false;
        for (int k = 0; k < n; k++)
        {
            if (Ignore(hitBuf[k].collider) || !(hitBuf[k].collider is MeshCollider m) || m.convex) continue;
            if (hitBuf[k].distance < best) { best = hitBuf[k].distance; inside = hitBuf[k].normal.y > 0f; }
        }
        return inside;
    }

    void PlaceLabel()
    {
        if (label == null || groundY == null) return;
        float gMax = float.MinValue;
        foreach (var gy in groundY) gMax = Mathf.Max(gMax, gy);
        Vector2 at = painted ? paintCentre : Vector2.zero;
        labelHome = new Vector3(at.x, gMax + sandHeight + bumpHeight + labelHeight, at.y);
        labelLift = 0f;
        label.transform.localPosition = labelHome;
        if (labelBaseScale == Vector3.zero) labelBaseScale = label.transform.localScale;
    }

    Vector3 labelHome;
    float labelLift;

    /// He digs right under the label: it moves up a little, so that it doesn't lie on the bag bar over his head.
    void KeepOffHisBar()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 home = transform.TransformPoint(labelHome);
        float want = 0f;
        if (SandHUD.BarShown)
        {
            const float room = 0.064f;   // between the two, as a share of the screen's height
            Vector3 a = cam.WorldToScreenPoint(home);
            float side = Mathf.Abs(a.x - SandHUD.BarAt.x) / Screen.height, up = (a.y - SandHUD.BarAt.y) / Screen.height;
            float perMetre = (cam.WorldToScreenPoint(home + Vector3.forward).y - a.y) / Screen.height;
            if (side < 0.11f && up > -0.05f && up < room && perMetre > 0.001f) want = Mathf.Min((room - up) / perMetre, 4.5f);
        }
        labelLift = Mathf.MoveTowards(labelLift, want, Time.deltaTime * 9f);
        label.transform.position = home + Vector3.forward * labelLift;
    }

    bool labelDressed;
    float labelSeen = -99f, labelTotal = -1f, labelAlpha = 1f, nearCheck;

    void UpdateLabel(bool instant)
    {
        if (label == null) return;
        int pct = cleared ? 100 : Mathf.Clamp(Mathf.FloorToInt(Progress * 100f + 0.0001f), 0, 99);
        bool locked = Locked && !cleared;
        if (pct != shownPct || locked != shownLocked)
        {
            if (shownPct >= 0 && !instant) labelPunch = 1f;
            shownPct = pct;
            shownLocked = locked;
            label.text = locked ? pct + "%\n<size=55%><color=#FF4A2E>LVL " + hardness + " NEEDED</color></size>" : pct + "%";
        }
        bool show = !(cleared && Application.isPlaying && Time.time > clearedTime + 1.5f);
        if (Application.isPlaying)
        {
            if (!labelDressed) { labelDressed = true; UIKit.Outlined(label); labelAlpha = labelOnlyWhileDug ? 0f : 1f; }
            if (labelOnlyWhileDug)
            {
                if (labelTotal >= 0f && total < labelTotal - 0.001f) labelSeen = Time.time;
                labelTotal = total;
                if (locked && Time.time > nearCheck)
                {
                    nearCheck = Time.time + 0.25f;
                    var ph = PlayerHealth.Instance;
                    if (ph != null && DistanceTo(ph.transform.position) < 3.5f) labelSeen = Time.time;
                }
                bool wild = labelMaxArea > 0f && size.x * size.y > labelMaxArea && !locked;
                labelAlpha = Mathf.MoveTowards(labelAlpha, !wild && (Time.time < labelSeen + 1.6f || cleared) ? 1f : 0f, Time.deltaTime * 4f);
                show &= labelAlpha > 0.01f;
                if (show && !Mathf.Approximately(label.alpha, labelAlpha)) label.alpha = labelAlpha;
            }
        }
        if (label.gameObject.activeSelf != show) label.gameObject.SetActive(show);
        if (show && Application.isPlaying) KeepOffHisBar();
        if (labelBaseScale == Vector3.zero) labelBaseScale = label.transform.localScale;
        if (labelPunch > 0f && Application.isPlaying)
        {
            labelPunch = Mathf.MoveTowards(labelPunch, 0f, Time.deltaTime * 6f);
            label.transform.localScale = labelBaseScale * (1f + 0.25f * labelPunch);
        }
    }

    
// ------------------------------------------------------------------ colour & reward

    static readonly int TopId = Shader.PropertyToID("_ColorTop"), ShadeId = Shader.PropertyToID("_ColorShade"),
                        DeepId = Shader.PropertyToID("_ColorDeep"), RimId = Shader.PropertyToID("_RimColor");
    MaterialPropertyBlock mpb;

    /// Re-tints this field (hue / saturation / brightness on top of the Sand material's colours).
    public void ApplyColour()
    {
        var r = GetComponent<MeshRenderer>();
        if (r == null || r.sharedMaterial == null) return;
        var m = r.sharedMaterial;
        if (Mathf.Approximately(hueShift, 0f) && Mathf.Approximately(saturation, 1f) && Mathf.Approximately(brightness, 1f) && hardness <= 0)
        {
            r.SetPropertyBlock(null);
            return;
        }
        if (mpb == null) mpb = new MaterialPropertyBlock();
        mpb.Clear();
        if (m.HasProperty(TopId)) mpb.SetColor(TopId, Shift(m.GetColor(TopId)));
        if (m.HasProperty(ShadeId)) mpb.SetColor(ShadeId, Shift(m.GetColor(ShadeId)));
        if (m.HasProperty(DeepId)) mpb.SetColor(DeepId, Shift(m.GetColor(DeepId)));
        if (m.HasProperty(RimId)) mpb.SetColor(RimId, Shift(m.GetColor(RimId)));
        mpb.SetFloat("_CrustStrength", hardness > 0 ? 1f : 0f);
        r.SetPropertyBlock(mpb);
    }

    Color Shift(Color c) => ColorShift.Apply(c, hueShift, saturation, brightness);

    /// Colour for the suction particles (the field's lit sand colour).
    public Color ParticleColor
    {
        get
        {
            var r = GetComponent<MeshRenderer>();
            var m = r != null ? r.sharedMaterial : null;
            return Shift(m != null && m.HasProperty(TopId) ? m.GetColor(TopId) : new Color(1f, 0.83f, 0.42f));
        }
    }

    /// Sand volume of the full field in cubic metres.
    public float FullVolume => initialTotal * sx * sz * sandHeight;
    /// Sand volume still left.
    public float VolumeLeft => Mathf.Max(0f, total) * sx * sz * sandHeight;
    float MaterialsPerAmount => initialTotal > 0f ? materialsTotal / initialTotal : 0f;

// ------------------------------------------------------------------ building

    [ContextMenu("Rebuild Sand")]
    public void Build()
    {
        cellSize = Mathf.Max(0.05f, cellSize);
        if (painted) { EnsurePaint(); ComputePaintSD(); }
        nx = Mathf.Clamp(Mathf.RoundToInt(size.x / cellSize) + 1, 2, 250);
        nz = Mathf.Clamp(Mathf.RoundToInt(size.y / cellSize) + 1, 2, 250);
        sx = size.x / (nx - 1);
        sz = size.y / (nz - 1);
        builtAt = transform.position;
        builtRot = YawOf(transform);
        int n = nx * nz;
        amount = new float[n]; groundY = new float[n]; bump = new float[n]; heights = new float[n];
        verts = new Vector3[n]; normals = new Vector3[n]; colors = new Color[n];

        var rnd = new System.Random(seed);
        float o1 = (float)rnd.NextDouble() * 100f, o2 = (float)rnd.NextDouble() * 100f;
        float o3 = (float)rnd.NextDouble() * 100f, o4 = (float)rnd.NextDouble() * 100f;
        Vector2 o = Origin;
        float R = Mathf.Max(0f, cornerRadius);
        total = 0f;
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
        {
            int i = z * nx + x;
            Vector3 w = ToWorld(o.x + x * sx, 0f, o.y + z * sz);
            float wx = w.x, wz = w.z;
            bump[i] = ((Mathf.PerlinNoise(wx * bumpScale + o1, wz * bumpScale + o2) - 0.5f) * 2f
                     + (Mathf.PerlinNoise(wx * bumpScale * 2.6f + o3, wz * bumpScale * 2.6f + o4) - 0.5f) * 0.6f) * bumpHeight;

            // distance to the (rounded, wobbly) border
            float ex = Mathf.Min(x * sx, (nx - 1 - x) * sx);
            float ez = Mathf.Min(z * sz, (nz - 1 - z) * sz);
            float edge = (ex < R && ez < R) ? R - new Vector2(R - ex, R - ez).magnitude : Mathf.Min(ex, ez);
            float wob = Mathf.PerlinNoise(wx * 0.18f + o2, wz * 0.18f + o3) * edgeWobble;
            float a = Mathf.Clamp01((edge - wob - cellSize) / 0.6f);
            // painted: the outline is the painting (wobbling in and out a little), not the rectangle
            if (painted) a = Mathf.Clamp01((PaintSD(o.x + x * sx, o.y + z * sz) + 0.15f + (wob / Mathf.Max(0.001f, edgeWobble) - 0.5f) * Mathf.Min(edgeWobble, 0.6f)) / 0.6f);
            if (SandHole.All.Count > 0) a *= SandHole.Keep(wx, wz);   // no sand inside a Sand Hole circle
            amount[i] = a;
            total += a;
        }
        SampleGround();
        hidden = new bool[amount.Length];
        if (ignoreHiddenSand) MarkHiddenSand();
        initialTotal = total;
        if (painted && rewardPerSquareMetre > 0f) materialsTotal = Mathf.Max(1, Mathf.RoundToInt(initialTotal * sx * sz * rewardPerSquareMetre));
        cleared = false;
        fadeFrom = null;
        BuildMesh();
        PlaceLabel();
        shownPct = -1;
        UpdateLabel(true);
    }

    // ------------------------------------------------------------------ painted shape

    Vector3 LocalNow(Vector3 world) => Quaternion.Inverse(YawOf(transform)) * (world - transform.position);

    public int PaintW => paintW;
    public int PaintH => paintH;
    public bool PaintAt(int x, int z) => paintCells != null && x >= 0 && z >= 0 && x < paintW && z < paintH && paintCells[z * paintW + x] != 0;
    /// World position of a point of the paint grid (in cells from the -x, -z corner), at the object's height.
    public Vector3 PaintPoint(float cx, float cz) =>
        transform.position + YawOf(transform) * new Vector3(-paintW * paintCell * 0.5f + cx * paintCell, 0f, -paintH * paintCell * 0.5f + cz * paintCell);

    /// Makes sure the paint grid is there and fits Size. A field that was a plain rectangle becomes a fully painted one.
    public void EnsurePaint()
    {
        paintCell = Mathf.Max(0.25f, paintCell);
        if (paintCells != null && paintW > 0 && paintH > 0 && paintCells.Length == paintW * paintH)
        {
            if (Mathf.Approximately(paintCellBuilt, paintCell) && Mathf.Abs(size.x - paintW * paintCell) < 0.01f && Mathf.Abs(size.y - paintH * paintCell) < 0.01f) return;
            // Size or the cell size was changed by hand: keep the painting where it is, on a grid that fits the new numbers
            int ow = paintW, oh = paintH; float oc = paintCellBuilt > 0f ? paintCellBuilt : paintCell; var old = paintCells;
            paintW = Mathf.Clamp(Mathf.RoundToInt(size.x / paintCell), 1, MaxPaintCells);
            paintH = Mathf.Clamp(Mathf.RoundToInt(size.y / paintCell), 1, MaxPaintCells);
            paintCells = new byte[paintW * paintH];
            for (int z = 0; z < paintH; z++)
            for (int x = 0; x < paintW; x++)
            {
                float lx = (x + 0.5f - paintW * 0.5f) * paintCell, lz = (z + 0.5f - paintH * 0.5f) * paintCell;
                int ox = Mathf.FloorToInt(lx / oc + ow * 0.5f), oz = Mathf.FloorToInt(lz / oc + oh * 0.5f);
                if (ox >= 0 && oz >= 0 && ox < ow && oz < oh) paintCells[z * paintW + x] = old[oz * ow + ox];
            }
        }
        else
        {
            // first time: the whole rectangle is sand, with one empty cell around it for the soft edge
            paintW = Mathf.Clamp(Mathf.RoundToInt(size.x / paintCell), 1, MaxPaintCells - 2);
            paintH = Mathf.Clamp(Mathf.RoundToInt(size.y / paintCell), 1, MaxPaintCells - 2);
            paintCells = new byte[paintW * paintH];
            for (int i = 0; i < paintCells.Length; i++) paintCells[i] = 1;
            paintCellBuilt = paintCell;
            size = new Vector2(paintW, paintH) * paintCell;
            ResizePaint(1, 1, 1, 1);
        }
        paintCellBuilt = paintCell;
        size = new Vector2(paintW, paintH) * paintCell;
    }

    /// Starts an empty painting (the sand brush calls this on a field it has just made).
    public void StartEmptyPaint(int cellsX, int cellsZ)
    {
        painted = true;
        paintCell = Mathf.Max(0.25f, paintCell);
        paintW = Mathf.Clamp(cellsX, 1, MaxPaintCells); paintH = Mathf.Clamp(cellsZ, 1, MaxPaintCells);
        paintCells = new byte[paintW * paintH];
        paintCellBuilt = paintCell;
        size = new Vector2(paintW, paintH) * paintCell;
    }

    /// Adds (or with negative numbers removes) rows of cells on each side. The painting stays where it is in the world.
    void ResizePaint(int left, int right, int down, int up)
    {
        int nw = paintW + left + right, nh = paintH + down + up;
        if (nw < 1 || nh < 1) return;
        var nc = new byte[nw * nh];
        for (int z = 0; z < nh; z++)
        for (int x = 0; x < nw; x++)
        {
            int ox = x - left, oz = z - down;
            if (ox >= 0 && oz >= 0 && ox < paintW && oz < paintH) nc[z * nw + x] = paintCells[oz * paintW + ox];
        }
        paintCells = nc; paintW = nw; paintH = nh;
        size = new Vector2(nw, nh) * paintCell;
        transform.position += YawOf(transform) * new Vector3((right - left) * paintCell * 0.5f, 0f, (up - down) * paintCell * 0.5f);
    }

    /// Is there painted sand within 'reach' metres of this point? (A plain rectangle field: the rectangle.)
    public bool PaintNear(Vector3 world, float reach)
    {
        Vector3 l = LocalNow(world);
        if (!painted || paintCells == null || paintCells.Length != paintW * paintH)
            return Mathf.Abs(l.x) <= size.x * 0.5f + reach && Mathf.Abs(l.z) <= size.y * 0.5f + reach;
        float pc = paintCell, hx = paintW * pc * 0.5f, hz = paintH * pc * 0.5f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((l.x - reach + hx) / pc)), x1 = Mathf.Min(paintW - 1, Mathf.FloorToInt((l.x + reach + hx) / pc));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((l.z - reach + hz) / pc)), z1 = Mathf.Min(paintH - 1, Mathf.FloorToInt((l.z + reach + hz) / pc));
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            if (paintCells[z * paintW + x] == 0) continue;
            float dx = Mathf.Max(0f, Mathf.Abs(l.x - (-hx + (x + 0.5f) * pc)) - pc * 0.5f), dz = Mathf.Max(0f, Mathf.Abs(l.z - (-hz + (z + 0.5f) * pc)) - pc * 0.5f);
            if (dx * dx + dz * dz <= reach * reach) return true;
        }
        return false;
    }

    /// The sand brush: adds or removes sand in a circle. The field grows by itself when the brush goes past its border.
    /// True when a cell changed. Call Build() when the stroke is done (and TrimPaint() to cut off the empty rest).
    public bool PaintCircle(Vector3 world, float radius, bool add)
    {
        painted = true;
        EnsurePaint();
        float pc = paintCell;
        Vector3 l = LocalNow(world);
        if (add)
        {
            float hx0 = paintW * pc * 0.5f, hz0 = paintH * pc * 0.5f;
            int gl = Mathf.Max(0, Mathf.CeilToInt((-hx0 - (l.x - radius - pc)) / pc)), gr = Mathf.Max(0, Mathf.CeilToInt((l.x + radius + pc - hx0) / pc));
            int gd = Mathf.Max(0, Mathf.CeilToInt((-hz0 - (l.z - radius - pc)) / pc)), gu = Mathf.Max(0, Mathf.CeilToInt((l.z + radius + pc - hz0) / pc));
            while (paintW + gl + gr > MaxPaintCells && gl + gr > 0) { if (gl >= gr) gl--; else gr--; }   // as big as a field gets
            while (paintH + gd + gu > MaxPaintCells && gd + gu > 0) { if (gd >= gu) gd--; else gu--; }
            if (gl + gr + gd + gu > 0) { ResizePaint(gl, gr, gd, gu); l = LocalNow(world); }
        }
        float hx = paintW * pc * 0.5f, hz = paintH * pc * 0.5f;
        int edge = add ? 1 : 0;   // the outer ring stays empty: room for the soft edge of the sand
        int x0 = Mathf.Max(edge, Mathf.FloorToInt((l.x - radius + hx) / pc)), x1 = Mathf.Min(paintW - 1 - edge, Mathf.FloorToInt((l.x + radius + hx) / pc));
        int z0 = Mathf.Max(edge, Mathf.FloorToInt((l.z - radius + hz) / pc)), z1 = Mathf.Min(paintH - 1 - edge, Mathf.FloorToInt((l.z + radius + hz) / pc));
        int ownX = Mathf.FloorToInt((l.x + hx) / pc), ownZ = Mathf.FloorToInt((l.z + hz) / pc);   // the cell under the brush always counts
        byte value = add ? (byte)1 : (byte)0;
        bool changed = false;
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            float dx = -hx + (x + 0.5f) * pc - l.x, dz = -hz + (z + 0.5f) * pc - l.z;
            if (dx * dx + dz * dz > radius * radius && !(x == ownX && z == ownZ)) continue;
            int i = z * paintW + x;
            if (paintCells[i] == value) continue;
            paintCells[i] = value; changed = true;
        }
        return changed;
    }

    /// Cuts the empty rows off the painting (one empty cell stays all round). False = nothing is painted any more.
    public bool TrimPaint()
    {
        if (!painted || paintCells == null) return true;
        int minX = int.MaxValue, maxX = -1, minZ = int.MaxValue, maxZ = -1;
        for (int z = 0; z < paintH; z++)
        for (int x = 0; x < paintW; x++)
        {
            if (paintCells[z * paintW + x] == 0) continue;
            minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
        }
        if (maxX < 0) return false;
        int l = 1 - minX, r = 1 - (paintW - 1 - maxX), d = 1 - minZ, u = 1 - (paintH - 1 - maxZ);
        if (l != 0 || r != 0 || d != 0 || u != 0) ResizePaint(l, r, d, u);
        return true;
    }

    void ComputePaintSD()
    {
        int w = paintW, h = paintH, n = w * h;
        var din = new float[n]; var dout = new float[n];
        for (int i = 0; i < n; i++) { bool p = paintCells[i] != 0; din[i] = p ? 1e4f : 0f; dout[i] = p ? 0f : 1e4f; }
        Sweep(din, w, h, 0f);      // painted cells: how far to the nearest empty one (outside the grid is empty)
        Sweep(dout, w, h, 1e4f);   // empty cells: how far to the nearest painted one
        paintSD = new float[n];
        float best = float.MinValue;
        paintCentre = Vector2.zero;
        for (int i = 0; i < n; i++)
        {
            paintSD[i] = (paintCells[i] != 0 ? din[i] - 0.5f : -(dout[i] - 0.5f)) * paintCell;
            if (paintSD[i] > best) { best = paintSD[i]; paintCentre = new Vector2((i % w + 0.5f - w * 0.5f) * paintCell, (i / w + 0.5f - h * 0.5f) * paintCell); }
        }
    }

    /// Two-pass distance (in cells) to the nearest cell that holds 0. 'outside' = the value of cells beyond the grid.
    static void Sweep(float[] d, int w, int h, float outside)
    {
        const float D = 1.41421f;
        float At(int x, int z) => x < 0 || z < 0 || x >= w || z >= h ? outside : d[z * w + x];
        for (int z = 0; z < h; z++)
        for (int x = 0; x < w; x++)
        {
            float v = d[z * w + x];
            if (v <= 0f) continue;
            v = Mathf.Min(v, At(x - 1, z) + 1f); v = Mathf.Min(v, At(x, z - 1) + 1f);
            v = Mathf.Min(v, At(x - 1, z - 1) + D); v = Mathf.Min(v, At(x + 1, z - 1) + D);
            d[z * w + x] = v;
        }
        for (int z = h - 1; z >= 0; z--)
        for (int x = w - 1; x >= 0; x--)
        {
            float v = d[z * w + x];
            if (v <= 0f) continue;
            v = Mathf.Min(v, At(x + 1, z) + 1f); v = Mathf.Min(v, At(x, z + 1) + 1f);
            v = Mathf.Min(v, At(x + 1, z + 1) + D); v = Mathf.Min(v, At(x - 1, z + 1) + D);
            d[z * w + x] = v;
        }
    }

    /// Metres to the painted outline at a point in the field's own space (positive inside the painting).
    float PaintSD(float lx, float lz)
    {
        int w = paintW, h = paintH;
        float fx = Mathf.Clamp(lx / paintCell + w * 0.5f - 0.5f, 0f, w - 1), fz = Mathf.Clamp(lz / paintCell + h * 0.5f - 0.5f, 0f, h - 1);
        int x0 = Mathf.Min((int)fx, w - 1), z0 = Mathf.Min((int)fz, h - 1), x1 = Mathf.Min(x0 + 1, w - 1), z1 = Mathf.Min(z0 + 1, h - 1);
        float tx = fx - x0, tz = fz - z0;
        return Mathf.Lerp(Mathf.Lerp(paintSD[z0 * w + x0], paintSD[z0 * w + x1], tx), Mathf.Lerp(paintSD[z1 * w + x0], paintSD[z1 * w + x1], tx), tz);
    }

    void SampleGround()
    {
        Vector2 o = Origin;
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
        {
            var p = ToWorld(o.x + x * sx, 0f, o.y + z * sz);
            p.y = 0f;
            groundY[z * nx + x] = GroundUtil.Height(p, builtAt.y) - builtAt.y;
        }
    }

    void BuildMesh()
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "SandField", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
        }
        mesh.Clear();
        mesh.indexFormat = nx * nz > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        UpdateMesh(false);
        mesh.vertices = verts;
        var tris = new int[(nx - 1) * (nz - 1) * 6];
        int t = 0;
        for (int z = 0; z < nz - 1; z++)
        for (int x = 0; x < nx - 1; x++)
        {
            int a = z * nx + x, b = a + nx, c = b + 1, d = a + 1;
            tris[t++] = a; tris[t++] = b; tris[t++] = c;
            tris[t++] = a; tris[t++] = c; tris[t++] = d;
        }
        mesh.triangles = tris;
        mesh.normals = normals;
        mesh.colors = colors;
        float gMin = float.MaxValue, gMax = float.MinValue;
        foreach (var g in groundY) { gMin = Mathf.Min(gMin, g); gMax = Mathf.Max(gMax, g); }
        float top = gMax + sandHeight + bumpHeight * 2f + 0.5f, bottom = gMin - 1f;
        mesh.bounds = new Bounds(new Vector3(0f, (top + bottom) * 0.5f, 0f), new Vector3(size.x, top - bottom, size.y));
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    void UpdateMesh(bool upload = true)
    {
        Vector2 o = Origin;
        float ox = o.x, oz = o.y;
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
        {
            int i = z * nx + x;
            float a = amount[i];
            float h = a > 0.001f ? Mathf.Max(0.2f, sandHeight + bump[i]) * a * (2f - a) : -0.25f;
            // G: crust still on. Linear around CrustLevel; the shader cuts it hard, plate by plate (a broken edge).
            float crust = hardness > 0 ? Mathf.InverseLerp(CrustLevel - 0.12f, CrustLevel + 0.08f, a) : 0f;
            // the crusted top swells up a little over the same band (smooth, so no blocks can stick out of a missing plate)
            if (hardness > 0) h += crustThickness * Mathf.SmoothStep(0f, 1f, crust);
            heights[i] = groundY[i] + h;
            verts[i] = new Vector3(ox + x * sx, heights[i], oz + z * sz);
            float depth = Mathf.Clamp01(h / (sandHeight * 0.7f));
            colors[i] = new Color(0.2f + 0.8f * depth, crust, 0f, a);
        }
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
        {
            int i = z * nx + x;
            float hl = heights[z * nx + Mathf.Max(0, x - 1)], hr = heights[z * nx + Mathf.Min(nx - 1, x + 1)];
            float hd = heights[Mathf.Max(0, z - 1) * nx + x], hu = heights[Mathf.Min(nz - 1, z + 1) * nx + x];
            normals[i] = new Vector3(-(hr - hl) / (2f * sx), 1f, -(hu - hd) / (2f * sz)).normalized;
        }
        if (!upload || mesh == null) return;
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.colors = colors;
    }

    // ------------------------------------------------------------------ queries

    bool Cell(Vector3 p, out int i, out float fx, out float fz)
    {
        i = 0; fx = fz = 0f;
        if (amount == null) return false;
        Vector2 o = Origin;
        Vector3 l = ToLocal(p);
        float gx = (l.x - o.x) / sx, gz = (l.z - o.y) / sz;
        if (gx < 0f || gz < 0f || gx > nx - 1 || gz > nz - 1) return false;
        int x0 = Mathf.Min((int)gx, nx - 2), z0 = Mathf.Min((int)gz, nz - 2);
        fx = gx - x0; fz = gz - z0;
        i = z0 * nx + x0;
        return true;
    }

    float Bilinear(float[] f, int i, float fx, float fz)
    {
        float a = Mathf.Lerp(f[i], f[i + 1], fx);
        float b = Mathf.Lerp(f[i + nx], f[i + nx + 1], fx);
        return Mathf.Lerp(a, b, fz);
    }

    /// Sand amount 0..1 at a world position (0 outside the field).
    public float AmountAt(Vector3 p) => !cleared && Cell(p, out int i, out float fx, out float fz) ? Bilinear(amount, i, fx, fz) : 0f;

    /// World height of the sand surface (only meaningful where AmountAt > 0).
    public float SurfaceY(Vector3 p) => Cell(p, out int i, out float fx, out float fz) ? Bilinear(heights, i, fx, fz) + builtAt.y : p.y;

    /// Horizontal distance from a point to the field's rectangle (0 inside).
    public float DistanceTo(Vector3 p)
    {
        Vector2 o = Origin;
        p = ToLocal(p);
        float dx = Mathf.Max(0f, Mathf.Max(o.x - p.x, p.x - (o.x + size.x)));
        float dz = Mathf.Max(0f, Mathf.Max(o.y - p.z, p.z - (o.y + size.y)));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// Removes sand in a cone (apex `from`, pointing along `dir`). Points near the apex and on the centre line go fastest.
    /// Returns the removed volume in cubic metres.
    public float Suck(Vector3 from, Vector3 dir, float range, float halfAngle, float rate, float dt, out float materials, int power = 99)
    {
        materials = 0f;
        LastCrustBreaks = 0;
        LastBlocked = 0;
        float blockedD = float.MaxValue;
        if (amount == null || cleared || rate <= 0f || dt <= 0f) return 0f;
        bool weak = power < hardness;
        Vector2 o = Origin;
        from = ToLocal(from);
        dir = Quaternion.Inverse(builtRot) * dir;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((from.x - range - o.x) / sx));
        int x1 = Mathf.Min(nx - 1, Mathf.CeilToInt((from.x + range - o.x) / sx));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((from.z - range - o.y) / sz));
        int z1 = Mathf.Min(nz - 1, Mathf.CeilToInt((from.z + range - o.y) / sz));
        if (x0 > x1 || z0 > z1) return 0f;

        var f = new Vector2(dir.x, dir.z).normalized;
        float cosHalf = Mathf.Cos(halfAngle * Mathf.Deg2Rad);
        float r2 = range * range;
        float removed = 0f;
        for (int z = z0; z <= z1; z++)
        {
            float dz = o.y + z * sz - from.z;
            for (int x = x0; x <= x1; x++)
            {
                int i = z * nx + x;
                if (amount[i] <= 0f || hidden[i]) continue;
                float dx = o.x + x * sx - from.x;
                float d2 = dx * dx + dz * dz;
                if (d2 > r2) continue;
                float d = Mathf.Sqrt(d2);
                float cos = d > 0.001f ? (dx * f.x + dz * f.y) / d : 1f;
                if (cos < cosHalf) continue;
                float side = Mathf.InverseLerp(1f, cosHalf, cos);              // 0 on the centre line, 1 at the cone edge
                // strongest near the nozzle and on the centre line, fading to 0 at the cone's sides and far end -> round, smooth bites
                float far = d / range;
                float k = Mathf.Lerp(1f, 0.3f, far) * Mathf.Clamp01((1f - far) * 5f) * (1f - side * side);
                float before = amount[i];
                if (hardness > 0)
                {
                    if (weak)
                    {
                        // too weak a tool: nothing comes off (the tool bounces; whoever called shows that)
                        if (k > 0.02f)
                        {
                            LastBlocked++;
                            if (d < blockedD) { blockedD = d; LastBlockedPos = ToWorld(o.x + x * sx, heights[i], o.y + z * sz); }
                        }
                        continue;
                    }
                    else if (before > CrustLevel) k *= crustRate;    // the crust first, then the soft sand under it
                }
                float take = Mathf.Min(amount[i], rate * dt * k);
                amount[i] -= take;
                if (hardness > 0 && before > CrustLevel && amount[i] <= CrustLevel)
                {
                    LastCrustBreaks++;
                    if (Random.value < 1f / LastCrustBreaks) LastCrustPos = ToWorld(o.x + x * sx, heights[i], o.y + z * sz);
                }
                if (amount[i] < 0.02f) { take += amount[i]; amount[i] = 0f; }
                removed += take;
            }
        }
        if (removed <= 0f) return 0f;
        total -= removed;
        if (total > 0f && (total <= initialTotal * autoClearLeft || total * sx * sz * sandHeight <= autoClearVolume)) removed += AutoClear();
        materials = removed * MaterialsPerAmount;
        dirty = true;
        return removed * sx * sz * sandHeight;
    }

    /// For auto-aim: adds the reachable sand around `from` into angle bins (bin 0 starts at world +Z, clockwise),
    /// weighted by distance like Suck. Nothing is removed. Values are roughly square metres of full sand.
    public void AddToAimBins(Vector3 from, float range, float[] bins)
    {
        if (Locked) return;   // sand above the tool's level: the gun's auto-aim doesn't turn the player to it

        if (amount == null || hidden == null || cleared || bins == null || bins.Length == 0 || DistanceTo(from) > range) return;
        Vector2 o = Origin;
        Vector3 lf = ToLocal(from);
        int x0 = Mathf.Max(0, Mathf.FloorToInt((lf.x - range - o.x) / sx));
        int x1 = Mathf.Min(nx - 1, Mathf.CeilToInt((lf.x + range - o.x) / sx));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((lf.z - range - o.y) / sz));
        int z1 = Mathf.Min(nz - 1, Mathf.CeilToInt((lf.z + range - o.y) / sz));
        if (x0 > x1 || z0 > z1) return;
        float r2 = range * range, cell = sx * sz, yaw = builtRot.eulerAngles.y, binSize = 360f / bins.Length;
        for (int z = z0; z <= z1; z++)
        {
            float dz = o.y + z * sz - lf.z;
            for (int x = x0; x <= x1; x++)
            {
                int i = z * nx + x;
                if (amount[i] <= 0f || hidden[i]) continue;
                float dx = o.x + x * sx - lf.x;
                float d2 = dx * dx + dz * dz;
                if (d2 > r2 || d2 < 0.04f) continue;
                float far = Mathf.Sqrt(d2) / range;
                float k = Mathf.Lerp(1f, 0.3f, far) * Mathf.Clamp01((1f - far) * 5f);
                float ang = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg + yaw;
                int b = Mathf.FloorToInt(Mathf.Repeat(ang, 360f) / binSize) % bins.Length;
                bins[b] += amount[i] * k * cell;
            }
        }
    }

    // ------------------------------------------------------------------ static helpers

    /// True if any sand field is too deep to walk through at this point.
    public static bool BlockedAt(Vector3 p)
    {
        for (int i = 0; i < All.Count; i++)
        {
            var f = All[i];
            if (f.AmountAt(p) > f.blockAmount) return true;
        }
        return false;
    }

    /// Highest sand amount at this point and the sand surface height there.
/// The field with the most sand at this point, its amount and the sand surface height there.
    public static bool TryGetSurface(Vector3 p, out float y, out float amt, out SandField field)
    {
        y = p.y; amt = 0f; field = null;
        for (int i = 0; i < All.Count; i++)
        {
            float a = All[i].AmountAt(p);
            if (a > amt) { amt = a; y = All[i].SurfaceY(p); field = All[i]; }
        }
        return amt > 0f;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.8f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, YawOf(transform), Vector3.one);
        Gizmos.DrawWireCube(Vector3.up * sandHeight * 0.5f, new Vector3(size.x, sandHeight, size.y));
    }
}
