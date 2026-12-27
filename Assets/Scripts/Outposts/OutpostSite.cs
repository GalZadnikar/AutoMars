using System.Collections.Generic;
using TMPro;
using UnityEngine;

public enum OutpostKind { Shovel, Pickaxe, Weapon, Player, Building }
public enum OutpostState { Buried, Ruin, Repairing, Built }

/// One upgrade building of the camp (shovel, pickaxe, weapon or the player himself). It goes through four states:
///   Buried    - a sand field (sandCover) lies over the plot. The ruin under it shows wherever the sand is dug away.
///   Ruin      - the whole sand patch is cleared: the roped-off plot with the broken parts. Standing on it brings up
///               the REPAIR popup (OutpostPanel) with what it costs.
///   Repairing - paid: scaffolding goes up around the plot, a bar counts down, the broken parts are cleared away.
///   Built     - the outpost with its keeper behind the counter. Standing in front of it brings up the UPGRADE popup.
/// Kind Building = a plain building (the brick maker): same buried / ruin / repair steps, but no keeper and no upgrade
/// popup once it stands; the finished `building` does its own work.
/// During the repair a blueprint (hologram) of the building assembles itself part by part, bottom to top, inside the
/// scaffolding; at the end the real building replaces it.
/// The models (outline, ruin, building ...) are plain child objects made by Tools > AutoMars > Outposts; this script
/// only switches them on and off, so they can be rearranged or replaced by hand.
public class OutpostSite : MonoBehaviour
{
    public static readonly List<OutpostSite> All = new List<OutpostSite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); white = null; Repaired = null; }

    [Header("What it is")]
    public OutpostKind kind;
    [Tooltip("Shown on the popup, the toast and the sign")]
    public string displayName = "DIG SHOP";
    public Color color = new Color(1f, 0.78f, 0.25f);

    [Header("Repair (ruin -> building)")]
    public int sandCost = 30;
    public int stoneCost;
    [Tooltip("Coins the repair costs (on top of sand / stone)")]
    public int coinCost;
    public int scrapCost;
    public int metalCost;
    [Tooltip("Kind Building: the second line of the ruin popup (what it is for)")]
    public string purpose = "Repair it to use it again";
    [Tooltip("Scaffolding fences go up around the plot during the repair")]
    public bool useScaffold = true;
    [Tooltip("A hologram of the building assembles itself during the repair")]
    public bool blueprint = true;
    public Color blueprintColor = new Color(0.4f, 0.85f, 1f);
    [Tooltip("Parts of the building left out of the blueprint (by name)")]
    public string[] blueprintSkip = { "Hopper_Sand", "Brick", "Pad Label" };
    [Tooltip("Seconds the repair takes after it is paid")]
    public float repairTime = 6f;

    [Header("Plot")]
    [Tooltip("Size of the plot along its own X and Z (m). The front (customer side) is -Z")]
    public Vector2 padSize = new Vector2(6f, 4.6f);
    [Tooltip("Ruin: the popup shows while the player stands on the plot, grown by this much on every side (m)")]
    public float ruinMargin = 0.2f;
    [Tooltip("Built: the popup shows inside the plot grown by this much (m)")]
    public float builtMargin = 1.1f;
    [Tooltip("Own Z up to which the finished building is solid: a player standing behind it when the repair ends is set in front")]
    public float solidFrontZ = -0.5f;
    [Tooltip("When the building is finished, the ground under the plot is made flat at the plot's height (soft border into the slope)")]
    public bool levelGround = true;
    [Tooltip("Flat area around the plot, on every side (m)")]
    public float levelPadding = 0.6f;
    [Tooltip("Width of the soft border from the flat area back into the slope (m)")]
    public float levelBlend = 2.5f;

    [Header("State")]
    [Tooltip("State at the start. Buried needs the Sand Cover; without sand it starts as a ruin")]
    public OutpostState state = OutpostState.Buried;

    [Header("Parts (made by Tools > AutoMars > Outposts > Build Outposts)")]
    [Tooltip("The sand lying over the plot. Cleared = the ruin is found")]
    public SandField sandCover;
    [Tooltip("Other sand fields lying over the plot (found by the builder): they have to be cleared as well")]
    public SandField[] moreSand;
    [Tooltip("Rope, posts, cones and the X: shown until the outpost stands")]
    public GameObject outline;
    [Tooltip("The broken parts: shown until the repair clears them away")]
    public GameObject ruin;
    [Tooltip("The finished outpost (off until it is repaired)")]
    public GameObject building;
    [Tooltip("Corner marks of the customer zone (only with the finished outpost)")]
    public GameObject zoneMarks;
    public OutpostKeeper keeper;
    [Tooltip("Floating marker: a hammer over a ruin (green when you can pay the repair), the tool's icon over an outpost with an upgrade you can pay")]
    public Transform badge;
    public SpriteRenderer badgeBack, badgeIcon;
    public Sprite repairSprite, upgradeSprite;
    public float badgeHeightRuin = 2.7f, badgeHeightBuilt = 4.9f;
    [Tooltip("Over the finished outpost the marker sits this far back (own Z), above the name board")]
    public float badgeBuiltBack = 1.3f;
    [Tooltip("Material of the scaffolding during the repair")]
    public Material scaffoldMaterial;

    public float LevelRadius => Mathf.Sqrt(padSize.x * padSize.x + padSize.y * padSize.y) * 0.5f + 0.5f;
    /// 0..1 while repairing.
    public float RepairProgress => state == OutpostState.Repairing ? Mathf.Clamp01(t / Mathf.Max(0.1f, repairTime)) : state == OutpostState.Built ? 1f : 0f;
    public bool PlayerInside { get; private set; }

    /// The keeper is not behind the counter (KeeperRescue: he has to be rescued first). While away, the finished
    /// outpost stands empty: no keeper, no upgrade popup, no upgrade marker.
    public bool KeeperAway { get; private set; }

    public void SetKeeperAway(bool away)
    {
        KeeperAway = away;
        if (keeper != null && keeper.gameObject.activeSelf == away) keeper.gameObject.SetActive(!away);
    }

    static readonly Color Afford = new Color(0.45f, 0.95f, 0.4f), Cant = new Color(0.62f, 0.6f, 0.66f);
    static readonly Color MarkIdle = new Color(1f, 1f, 1f, 0.75f), MarkActive = new Color(0.45f, 1f, 0.4f, 1f);

    Transform player;
    float t, puffT, badgeT, markK = -1f;
    Vector3 badgeScale = Vector3.one;
    Transform scaffold, progress, barFill;
    Transform[] fences;
    bool[] fenceUp;
    Vector3[] ruinScales;
    TMP_Text barLabel;
    int shownSeconds = -1;
    Renderer[] markRenderers;
    MaterialPropertyBlock mpb;
    const float BarWidth = 2.8f;

    static Sprite white;
    static Sprite White => white != null ? white : (white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f));

    // ------------------------------------------------------------------ lookups

    static bool IsTool(OutpostKind k) => k == OutpostKind.Shovel || k == OutpostKind.Pickaxe;
    /// Has an upgrade popup once it stands (not a plain building).
    public bool Offers => kind != OutpostKind.Building;

    /// The scene has outposts for the tools: they are upgraded there, and the base's own tool panel stays away.
    public static bool OwnsToolUpgrades
    {
        get
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i] != null && IsTool(All[i].kind)) return true;
            return false;
        }
    }

    public static OutpostSite Find(OutpostKind k)
    {
        for (int i = 0; i < All.Count; i++)
            if (All[i] != null && All[i].kind == k) return All[i];
        return null;
    }

    /// Where a tool is upgraded, for the tool info popup.
    public static string UpgradeHint(ToolKind tool)
    {
        var s = Find(tool == ToolKind.Shovel ? OutpostKind.Shovel : OutpostKind.Pickaxe);
        if (s == null) return "Upgrade at the base";
        if (s.state != OutpostState.Built) return "Find and repair the " + s.displayName;
        return s.KeeperAway ? "Rescue the keeper of the " + s.displayName : "Upgrade at the " + s.displayName;
    }

    /// The nearest outpost whose zone the point is in (a ruin to repair or a finished one), or null.
    public static OutpostSite InZoneOf(Vector3 worldPos)
    {
        OutpostSite best = null;
        float bestD = float.MaxValue;
        for (int i = 0; i < All.Count; i++)
        {
            var s = All[i];
            if (s == null || !s.InZone(worldPos)) continue;
            float d = (s.transform.position - worldPos).sqrMagnitude;
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    Quaternion Yaw => Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    /// A world point in the plot's own space (X along the counter, -Z = the front).
    public Vector3 ToLocal(Vector3 world) => Quaternion.Inverse(Yaw) * (world - transform.position);
    public Vector3 ToWorld(Vector3 local) => transform.position + Yaw * local;

    public bool InZone(Vector3 worldPos)
    {
        if (state != OutpostState.Ruin && (state != OutpostState.Built || !Offers || KeeperAway)) return false;
        float m = state == OutpostState.Built ? builtMargin : ruinMargin;
        Vector3 l = ToLocal(worldPos);
        return Mathf.Abs(l.x) <= padSize.x * 0.5f + m && Mathf.Abs(l.z) <= padSize.y * 0.5f + m;
    }

    /// Inside the customer zone of the finished outpost (whether or not anyone is behind the counter).
    public bool InBuiltZone(Vector3 worldPos, float extra = 0f)
    {
        if (state != OutpostState.Built) return false;
        Vector3 l = ToLocal(worldPos);
        float m = builtMargin + extra;
        return Mathf.Abs(l.x) <= padSize.x * 0.5f + m && Mathf.Abs(l.z) <= padSize.y * 0.5f + m;
    }

    bool SandLeft
    {
        get
        {
            if (Left(sandCover)) return true;
            if (moreSand != null)
                foreach (var f in moreSand)
                    if (Left(f)) return true;
            return false;
        }
    }

    static bool Left(SandField f) => f != null && f.isActiveAndEnabled && !f.IsCleared;

    // ------------------------------------------------------------------ lifecycle

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
        if (badge != null) badgeScale = badge.localScale;
        if (zoneMarks != null) markRenderers = zoneMarks.GetComponentsInChildren<Renderer>(true);
        if (WeaponProgress.Instance == null && kind == OutpostKind.Weapon && PlayerWeapon.Instance != null)
            PlayerWeapon.Instance.gameObject.AddComponent<WeaponProgress>();   // a scene built without it

        if (state == OutpostState.Repairing) state = OutpostState.Ruin;
        if (state == OutpostState.Buried && !SandLeft) state = OutpostState.Ruin;
        if (state != OutpostState.Buried && sandCover != null && sandCover.gameObject.activeSelf) sandCover.gameObject.SetActive(false);   // started further on (testing)
        ApplyState();
        if (state == OutpostState.Built) LevelPlot();
    }

    void ApplyState()
    {
        if (outline != null) outline.SetActive(state != OutpostState.Built);
        if (ruin != null) ruin.SetActive(state == OutpostState.Buried || state == OutpostState.Ruin || state == OutpostState.Repairing);
        if (building != null) building.SetActive(state == OutpostState.Built);
        if (zoneMarks != null) zoneMarks.SetActive(state == OutpostState.Built);
        if (keeper != null && KeeperAway && keeper.gameObject.activeSelf) keeper.gameObject.SetActive(false);
    }

    void Update()
    {
        PlayerInside = player != null && InZone(player.position);
        switch (state)
        {
            case OutpostState.Buried:
                if (!SandLeft) Reveal();
                break;
            case OutpostState.Repairing:
                UpdateRepair();
                break;
        }
        UpdateBadge();
        UpdateMarks();
    }

    // ------------------------------------------------------------------ buried -> ruin

    void Reveal()
    {
        state = OutpostState.Ruin;
        ApplyState();
        OutpostFX.Sparkle(transform.position + Vector3.up * 0.3f, color, Mathf.Min(padSize.x, padSize.y) * 0.4f, 34);
        GameToast.Show("FOUND: RUINED " + displayName, color);
    }

    // ------------------------------------------------------------------ ruin -> repairing -> built

    /// What the repair costs, material by material.
    public void RepairBill(List<MaterialCost> into)
    {
        into.Clear();
        Bill.Add(into, ResourceKind.Coins, coinCost);
        Bill.Add(into, ResourceKind.Sand, sandCost);
        Bill.Add(into, ResourceKind.Stone, stoneCost);
        Bill.Add(into, ResourceKind.Scrap, scrapCost);
        Bill.Add(into, ResourceKind.Metal, metalCost);
    }

    readonly List<MaterialCost> bill = new List<MaterialCost>();

    public bool CanAffordRepair { get { RepairBill(bill); return Bill.CanPay(bill); } }

    /// Pays the repair and starts it. False = not a ruin, or not enough materials.
    public bool TryRepair()
    {
        if (state != OutpostState.Ruin) return false;
        RepairBill(bill);
        if (!Bill.Pay(bill)) return false;
        BeginRepair();
        return true;
    }

    void BeginRepair()
    {
        state = OutpostState.Repairing;
        t = 0f;
        puffT = 0.6f;
        shownSeconds = -1;
        ApplyState();
        if (ruin != null)
        {
            int n = ruin.transform.childCount;
            ruinScales = new Vector3[n];
            for (int i = 0; i < n; i++) ruinScales[i] = ruin.transform.GetChild(i).localScale;
        }
        if (useScaffold) BuildScaffold();
        if (blueprint) BuildBlueprint();
        BuildProgress();
        OutpostFX.Puff(transform.position + Vector3.up * 0.5f, 1.3f, OutpostFX.Dust, 10);
    }

    void UpdateRepair()
    {
        t += Time.deltaTime;
        float k = Mathf.Clamp01(t / Mathf.Max(0.1f, repairTime));

        // the scaffolding goes up, one side after the other
        if (fences != null)
            for (int i = 0; i < fences.Length; i++)
            {
                if (fences[i] == null) continue;
                float a = Mathf.Clamp01((t - i * 0.16f) / 0.32f);
                if (a > 0f && !fenceUp[i])
                {
                    fenceUp[i] = true;
                    OutpostFX.Puff(fences[i].position + Vector3.up * 0.4f, 1.1f, OutpostFX.Dust, 7);
                }
                fences[i].localScale = new Vector3(1f, a <= 0f ? 0.001f : Mathf.Max(0.001f, EaseOutBack(a)), 1f);
            }

        // the broken parts are cleared away
        if (ruin != null && ruinScales != null && ruin.activeSelf)
        {
            float r = Mathf.Clamp01((t - 0.55f) / 0.9f);
            float s = 1f - r * r;
            int n = Mathf.Min(ruin.transform.childCount, ruinScales.Length);
            for (int i = 0; i < n; i++) ruin.transform.GetChild(i).localScale = ruinScales[i] * s;
            if (r >= 1f)
            {
                ruin.SetActive(false);
                for (int i = 0; i < n; i++) ruin.transform.GetChild(i).localScale = ruinScales[i];
            }
        }

        // the blueprint puts itself together, bottom to top
        if (bpParts != null)
        {
            for (int i = 0; i < bpParts.Count; i++)
            {
                var p = bpParts[i];
                if (p.t == null) continue;
                float a = Mathf.Clamp01((k - p.at) / 0.1f);
                if (a > 0f && !p.shown) { p.shown = true; bpParts[i] = p; if (Random.value < 0.35f) OutpostFX.Sparkle(p.t.position, blueprintColor, 0.3f, 4); }
                p.t.localScale = a <= 0f ? Vector3.zero : p.scale * EaseOutBack(a);
            }
            if (bpMat != null) bpMat.color = new Color(blueprintColor.r, blueprintColor.g, blueprintColor.b, 0.26f + 0.1f * Mathf.Sin(Time.time * 6f));
        }

        // dust of the work going on inside
        puffT -= Time.deltaTime;
        if (puffT <= 0f && k < 0.94f)
        {
            puffT = Random.Range(0.28f, 0.5f);
            var p = ToWorld(new Vector3(Random.Range(-0.4f, 0.4f) * padSize.x, Random.Range(0.3f, 1.7f), Random.Range(-0.4f, 0.4f) * padSize.y));
            OutpostFX.Puff(p, 0.85f, OutpostFX.Dust, 4);
        }

        // the bar over the plot is for looking on from a distance; next to it the popup counts the same seconds
        if (progress != null)
        {
            var popup = OutpostPanel.Instance;
            bool show = popup == null || popup.Displayed != this;
            if (progress.gameObject.activeSelf != show) progress.gameObject.SetActive(show);
        }
        if (barFill != null)
        {
            barFill.localScale = new Vector3(BarWidth * k, barFill.localScale.y, 1f);
            barFill.localPosition = new Vector3(-BarWidth * (1f - k) * 0.5f, 0f, -0.01f);
        }
        int sec = Mathf.CeilToInt(repairTime - t);
        if (barLabel != null && sec != shownSeconds)
        {
            shownSeconds = sec;
            barLabel.text = "REPAIRING  " + Mathf.Max(0, sec) + "s";
        }

        if (k >= 1f) CompleteRepair();
    }

    void CompleteRepair()
    {
        if (scaffold != null) Destroy(scaffold.gameObject);
        if (progress != null) Destroy(progress.gameObject);
        scaffold = progress = barFill = null;
        fences = null;
        if (bpRoot != null) Destroy(bpRoot.gameObject);
        bpRoot = null; bpParts = null;
        state = OutpostState.Built;
        ApplyState();
        LevelPlot();
        PushPlayerOut();
        if (building != null && building.GetComponent<BuildPop>() == null) building.AddComponent<BuildPop>();

        Vector3 c = transform.position + Vector3.up * 0.7f;
        OutpostFX.Puff(c, 2.3f, OutpostFX.Dust, 22);
        OutpostFX.Confetti(c + Vector3.up * 1.2f, 1.6f);
        if (keeper != null && !KeeperAway) keeper.Cheer();
        GameToast.Show(displayName + " REPAIRED", color);
        Repaired?.Invoke(this);
    }

    /// A site was repaired (its building stands now).
    public static event System.Action<OutpostSite> Repaired;

    /// Straight to the finished building (debug / skipping the tutorial). The sand on it is taken away.
    public void CompleteNow()
    {
        if (state == OutpostState.Built) return;
        if (sandCover != null) sandCover.gameObject.SetActive(false);
        if (moreSand != null) foreach (var m in moreSand) if (m != null) m.gameObject.SetActive(false);
        if (state != OutpostState.Repairing) { state = OutpostState.Repairing; t = 0f; ApplyState(); }
        CompleteRepair();
    }

    void OnDestroy() { if (bpMat != null) Destroy(bpMat); }

    // ------------------------------------------------------------------ blueprint (made on the spot)

    struct BpPart { public Transform t; public Vector3 scale; public float at; public bool shown; }
    Transform bpRoot;
    List<BpPart> bpParts;
    Material bpMat;

    void BuildBlueprint()
    {
        if (building == null) return;
        if (bpMat == null) bpMat = new Material(Shader.Find("Sprites/Default"));
        bpMat.color = new Color(blueprintColor.r, blueprintColor.g, blueprintColor.b, 0.3f);
        var g = VisualCopy.Make(building, transform);
        g.name = "Blueprint";
        g.SetActive(true);
        g.transform.SetPositionAndRotation(building.transform.position, building.transform.rotation);
        g.transform.localScale = building.transform.localScale;
        bpRoot = g.transform;
        foreach (var tr in g.GetComponentsInChildren<Transform>(true))
            if (blueprintSkip != null)
                foreach (var skip in blueprintSkip)
                    if (tr != g.transform && tr.name == skip) tr.gameObject.SetActive(false);
        var parts = new List<Renderer>();
        foreach (var r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || !r.gameObject.activeInHierarchy) { r.enabled = false; continue; }
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = bpMat;
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            parts.Add(r);
        }
        // the lowest parts come first
        parts.Sort((a, b) => a.bounds.min.y.CompareTo(b.bounds.min.y));
        bpParts = new List<BpPart>();
        for (int i = 0; i < parts.Count; i++)
        {
            var tr = parts[i].transform;
            bpParts.Add(new BpPart { t = tr, scale = tr.localScale, at = 0.12f + 0.7f * i / Mathf.Max(1, parts.Count - 1) });
            tr.localScale = Vector3.zero;
        }
    }

    // a player standing where the counter appears is set in front of it
    void PushPlayerOut()
    {
        if (player == null) return;
        Vector3 l = ToLocal(player.position);
        float hx = padSize.x * 0.5f, hz = padSize.y * 0.5f;
        if (Mathf.Abs(l.x) > hx || l.z > hz || l.z < solidFrontZ - 0.5f) return;
        Vector3 p = ToWorld(new Vector3(Mathf.Clamp(l.x, -hx + 0.6f, hx - 0.6f), 0f, solidFrontZ - 1.1f));
        p.y = GroundUtil.Height(p, player.position.y) + 0.1f;
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.position = p;
        if (cc != null) cc.enabled = true;
    }

    // ------------------------------------------------------------------ ground leveling

    bool leveled;

    /// The finished building gets flat ground: the plot (plus padding) at the plot's own height, a soft border back into the slope.
    /// Remembered by GroundLeveler, so it survives the ground mesh being rebuilt.
    void LevelPlot()
    {
        if (!levelGround || leveled) return;
        leveled = true;
        // a turned plot: its world-axis bounding box
        float yaw = transform.eulerAngles.y * Mathf.Deg2Rad;
        float c = Mathf.Abs(Mathf.Cos(yaw)), s = Mathf.Abs(Mathf.Sin(yaw));
        Vector2 h = padSize * 0.5f + Vector2.one * Mathf.Max(0f, levelPadding);
        var half = new Vector2(h.x * c + h.y * s, h.x * s + h.y * c);
        var pad = new GroundLeveler.Pad { center = transform.position, half = half, target = transform.position.y };
        GroundLeveler.FlattenMany(new List<GroundLeveler.Pad> { pad }, Mathf.Max(0.1f, levelBlend));
        foreach (var ring in GetComponentsInChildren<GroundRing>(true)) ring.Rebuild();

        // a player standing where the ground came up is lifted onto it
        if (player != null)
        {
            Vector3 p = player.position;
            float g = GroundUtil.Height(p, p.y);
            if (g > p.y - 0.02f && Flat(p - transform.position) < Mathf.Max(half.x, half.y) * 1.5f + levelBlend)
            {
                var cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.position = new Vector3(p.x, g + 0.05f, p.z);
                if (cc != null) cc.enabled = true;
            }
        }
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    /// Called by the popup after an upgrade was bought here.
    public void Upgraded()
    {
        if (keeper != null) keeper.Cheer();
        if (player != null)
        {
            OutpostFX.Sparkle(player.position + Vector3.up * 0.2f, color, 0.6f, 30);
            OutpostFX.Puff(player.position + Vector3.up * 0.4f, 0.9f, Color.Lerp(color, Color.white, 0.6f), 8);
        }
    }

    // ------------------------------------------------------------------ scaffolding + progress bar (made on the spot)

    void BuildScaffold()
    {
        scaffold = new GameObject("Scaffold").transform;
        scaffold.SetParent(transform, false);
        float hx = padSize.x * 0.5f + 0.15f, hz = padSize.y * 0.5f + 0.15f;
        fences = new[]
        {
            Fence(new Vector3(0f, 0f, -hz), 0f, hx * 2f),
            Fence(new Vector3(hx, 0f, 0f), 90f, hz * 2f),
            Fence(new Vector3(0f, 0f, hz), 0f, hx * 2f),
            Fence(new Vector3(-hx, 0f, 0f), 90f, hz * 2f),
        };
        fenceUp = new bool[fences.Length];
        foreach (var f in fences) f.localScale = new Vector3(1f, 0.001f, 1f);
    }

    Transform Fence(Vector3 pos, float yaw, float width)
    {
        var root = new GameObject("Fence").transform;
        root.SetParent(scaffold, false);
        root.localPosition = pos;
        root.localRotation = Quaternion.Euler(0f, yaw, 0f);
        const float H = 1.9f, B = 0.1f;
        int n = Mathf.Max(1, Mathf.RoundToInt(width / 1.6f));
        float w = width / n;
        Bar(root, new Vector3(0f, H, 0f), new Vector3(width + B, B, B), 0f);
        Bar(root, new Vector3(0f, 0.14f, 0f), new Vector3(width + B, B, B), 0f);
        for (int i = 0; i <= n; i++) Bar(root, new Vector3(-width * 0.5f + i * w, H * 0.5f, 0f), new Vector3(B, H, B), 0f);
        float len = Mathf.Sqrt(w * w + H * H), ang = Mathf.Atan2(H, w) * Mathf.Rad2Deg;
        for (int i = 0; i < n; i++)
            Bar(root, new Vector3(-width * 0.5f + (i + 0.5f) * w, H * 0.5f, 0f), new Vector3(len, B * 0.75f, B * 0.75f), i % 2 == 0 ? ang : -ang);

        // the cloth between the bars
        var cloth = new GameObject("Cloth");
        cloth.transform.SetParent(root, false);
        cloth.transform.localPosition = new Vector3(0f, H * 0.5f + 0.07f, 0f);
        cloth.transform.localScale = new Vector3(width, H - 0.14f, 1f);
        var sr = cloth.AddComponent<SpriteRenderer>();
        sr.sprite = White;
        sr.color = new Color(1f, 0.74f, 0.45f, 0.38f);
        return root;
    }

    void Bar(Transform parent, Vector3 pos, Vector3 size, float roll)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Bar";
        var col = go.GetComponent<Collider>();
        if (col != null) DestroyImmediate(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
        go.transform.localScale = size;
        if (scaffoldMaterial != null) go.GetComponent<Renderer>().sharedMaterial = scaffoldMaterial;
    }

    void BuildProgress()
    {
        progress = new GameObject("Progress").transform;
        progress.SetParent(transform, false);
        progress.localPosition = new Vector3(0f, 4.5f, 0f);   // clear of the bars over the player's head when he stands inside
        progress.gameObject.AddComponent<Billboard>();
        Strip("BarBg", new Color(0.1f, 0.07f, 0.08f, 0.88f), BarWidth + 0.14f, 0.36f, 0f, 20);
        barFill = Strip("BarFill", new Color(1f, 0.78f, 0.22f, 1f), BarWidth, 0.24f, -0.01f, 21);

        var lbl = new GameObject("Label");
        lbl.transform.SetParent(progress, false);
        lbl.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        var tmp = lbl.AddComponent<TextMeshPro>();
        tmp.fontSize = 6.5f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.rectTransform.sizeDelta = new Vector2(12f, 2f);
        UIKit.Outlined(tmp);
        tmp.color = new Color(1f, 0.85f, 0.4f);
        tmp.sortingOrder = 22;
        barLabel = tmp;
    }

    Transform Strip(string name, Color c, float w, float h, float z, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(progress, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        go.transform.localScale = new Vector3(w, h, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = White;
        sr.color = c;
        sr.sortingOrder = order;
        return go.transform;
    }

    // ------------------------------------------------------------------ marker + zone marks

    void UpdateBadge()
    {
        if (badge == null) return;
        bool afford = state == OutpostState.Ruin ? CanAffordRepair : state == OutpostState.Built && Offers && OutpostOffer.CanAfford(kind);
        bool show = state == OutpostState.Ruin || (state == OutpostState.Built && afford && !KeeperAway);
        if (badge.gameObject.activeSelf != show)
        {
            badge.gameObject.SetActive(show);
            badgeT = 0f;
        }
        if (!show) return;
        badgeT += Time.deltaTime;
        if (badgeIcon != null)
        {
            var sp = state == OutpostState.Ruin ? repairSprite : upgradeSprite;
            if (sp != null && badgeIcon.sprite != sp) badgeIcon.sprite = sp;
        }
        if (badgeBack != null) badgeBack.color = afford ? Afford : Cant;
        float s = badgeT < 0.3f ? EaseOutBack(badgeT / 0.3f) : 1f + (afford ? Mathf.Sin(Time.time * 5f) * 0.07f : 0f);
        float h = state == OutpostState.Ruin ? badgeHeightRuin : badgeHeightBuilt;
        badge.localPosition = new Vector3(0f, h + Mathf.Sin(Time.time * 2.4f) * 0.12f, state == OutpostState.Built ? badgeBuiltBack : 0f);
        badge.localScale = badgeScale * s;
    }

    void UpdateMarks()
    {
        if (markRenderers == null || markRenderers.Length == 0 || state != OutpostState.Built) return;
        float target = PlayerInside ? 1f : 0f;
        if (Mathf.Approximately(markK, target)) return;
        markK = markK < 0f ? target : Mathf.MoveTowards(markK, target, Time.deltaTime * 6f);
        if (mpb == null) mpb = new MaterialPropertyBlock();
        mpb.SetColor("_BaseColor", Color.Lerp(MarkIdle, MarkActive, markK));
        foreach (var r in markRenderers)
            if (r != null) r.SetPropertyBlock(mpb);
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    // ------------------------------------------------------------------ testing

    /// Debug: jumps to the next state for free (buried -> ruin -> built).
    [ContextMenu("Debug: Next State")]
    public void DevAdvance()
    {
        if (!Application.isPlaying) return;
        if (state == OutpostState.Buried)
        {
            if (sandCover != null) sandCover.gameObject.SetActive(false);
            Reveal();
        }
        else if (state == OutpostState.Ruin) { BeginRepair(); t = repairTime - 1.2f; }
        else if (state == OutpostState.Repairing) t = repairTime;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
        Gizmos.color = new Color(color.r, color.g, color.b, 0.9f);
        Gizmos.DrawWireCube(Vector3.up * 0.05f, new Vector3(padSize.x, 0.1f, padSize.y));
        Gizmos.color = new Color(0.4f, 1f, 0.4f, 0.6f);
        Gizmos.DrawWireCube(Vector3.up * 0.05f, new Vector3(padSize.x + builtMargin * 2f, 0.1f, padSize.y + builtMargin * 2f));
        Gizmos.color = Color.white;
        Gizmos.DrawLine(new Vector3(0f, 0.1f, -padSize.y * 0.5f), new Vector3(0f, 0.1f, -padSize.y * 0.5f - 1f));   // the front
    }
}
