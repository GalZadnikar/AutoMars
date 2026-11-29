using UnityEngine;

/// The cave on the minimap. On load it samples the cave ground into a small picture:
///   floor (dim until explored, light once you've been near it), wall edges (bright outline of the tunnels),
///   sand (olive), walls / rock (dark).
/// The minimap shows that picture instead of the surface (Minimap.AreaTexture) and two pins:
///   the EXIT (green "E", always shown, stuck to the edge of the map when it's off it),
///   the DIAMOND (pink, once you've seen it, until it's taken).
/// Explored = within `revealRadius` of the player at some point (like the fog of war outside).
[DefaultExecutionOrder(100)]   // after the sand fields have built (their Start)
public class CaveMap : MonoBehaviour
{
    [Header("Picture")]
    [Tooltip("Square area covered (m), centred on the cave root")]
    public float areaSize = 72f;
    [Tooltip("Pixels per side")]
    public int resolution = 144;
    [Tooltip("Ground higher than the arrival floor + this is a wall / pillar / cliff")]
    public float wallHeight = 1.6f;

    [Header("Exploring")]
    public float revealRadius = 11f;
    [Tooltip("Show not-yet-explored tunnels faintly (off = black until explored)")]
    public bool showUnexplored = true;
    [Range(0f, 1f)] public float unexploredBrightness = 0.38f;

    [Header("Colours")]
    public Color floorColor = new Color(0.52f, 0.46f, 0.43f, 0.95f);
    public Color edgeColor = new Color(0.95f, 0.84f, 0.66f, 1f);
    public Color sandColor = new Color(0.66f, 0.6f, 0.36f, 0.95f);
    public Color wallColor = new Color(0.05f, 0.04f, 0.05f, 0.9f);

    [Header("Pins")]
    public Color exitColor = new Color(0.45f, 1f, 0.55f);
    public Color diamondColor = new Color(1f, 0.45f, 0.95f);

    const byte Wall = 0, Floor = 1, Edge = 2, Sand = 3;
    Texture2D tex;
    Color32[] px;
    byte[] kind;
    bool[] explored;
    Rect rect;
    float cell, nextReveal;
    Transform exitT, diamondT;
    bool diamondSeen;
    Minimap.Pin exitPin, diamondPin;

    void Start()
    {
        Bake();
        foreach (var p in CavePortal.All)
            if (p != null && p.kind == CavePortal.Kind.Exit && p.gameObject.scene == gameObject.scene) { exitT = p.transform; break; }
        var d = FindFirstObjectByType<CaveDiamond>();
        if (d != null && d.gameObject.scene == gameObject.scene) diamondT = d.transform;

        Minimap.AreaTexture = tex;
        Minimap.AreaRect = rect;
        if (exitT != null)
        {
            exitPin = new Minimap.Pin { target = exitT, color = exitColor, letter = "E", size = 34f, pinToEdge = true };
            Minimap.Pins.Add(exitPin);
        }
        if (diamondT != null)
        {
            diamondPin = new Minimap.Pin { target = diamondT, color = diamondColor, size = 30f, pinToEdge = false, pulse = true, visible = () => diamondSeen };
            Minimap.Pins.Add(diamondPin);
        }
    }

    void OnDestroy()
    {
        if (Minimap.AreaTexture == tex) Minimap.AreaTexture = null;
        if (exitPin != null) Minimap.Pins.Remove(exitPin);
        if (diamondPin != null) Minimap.Pins.Remove(diamondPin);
        if (tex != null) Destroy(tex);
    }

    void Update()
    {
        if (Time.time < nextReveal || PlayerHealth.Instance == null) return;
        nextReveal = Time.time + 0.15f;
        Vector3 p = PlayerHealth.Instance.transform.position;
        if (diamondT != null && !diamondSeen)
        {
            Vector3 d = diamondT.position - p; d.y = 0f;
            diamondSeen = d.magnitude <= revealRadius + 2f;
        }
        if (exitPin != null) exitPin.pulse = CaveWaves.Instance != null && CaveWaves.Instance.Current == CaveWaves.Phase.Escape;
        Reveal(p);
    }

    // ------------------------------------------------------------------ bake

    void Bake()
    {
        int n = Mathf.Clamp(resolution, 16, 512);
        Vector3 c = transform.position;
        rect = new Rect(c.x - areaSize * 0.5f, c.z - areaSize * 0.5f, areaSize, areaSize);
        cell = areaSize / n;
        var level = GetComponent<CaveLevel>();
        float floorY = level != null ? level.SpawnPosition.y : GroundUtil.Height(c, c.y);

        kind = new byte[n * n];
        explored = new bool[n * n];
        px = new Color32[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                Vector3 w = new Vector3(rect.xMin + (i + 0.5f) * cell, 0f, rect.yMin + (j + 0.5f) * cell);
                float h = GroundUtil.Height(w, float.MaxValue);
                bool floor = h < floorY + wallHeight;
                byte k = floor ? Floor : Wall;
                if (floor && SandField.TryGetSurface(new Vector3(w.x, h + 2f, w.z), out _, out float amt, out _) && amt > 0.05f) k = Sand;
                kind[j * n + i] = k;
            }
        // floor next to a wall = edge (the outline of the tunnels)
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int idx = j * n + i;
                if (kind[idx] == Wall) continue;
                bool edge = (i > 0 && kind[idx - 1] == Wall) || (i < n - 1 && kind[idx + 1] == Wall)
                         || (j > 0 && kind[idx - n] == Wall) || (j < n - 1 && kind[idx + n] == Wall);
                if (edge) kind[idx] = Edge;
            }
        for (int i = 0; i < px.Length; i++) px[i] = ColourOf(i);

        tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Cave Minimap", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(px);
        tex.Apply();
    }

    Color32 ColourOf(int i)
    {
        Color c;
        switch (kind[i])
        {
            case Edge: c = edgeColor; break;
            case Sand: c = sandColor; break;
            case Floor: c = floorColor; break;
            default: return wallColor;
        }
        if (!explored[i])
        {
            if (!showUnexplored) return wallColor;
            c = Color.Lerp(wallColor, c, unexploredBrightness);
        }
        return c;
    }

    void Reveal(Vector3 p)
    {
        int n = Mathf.RoundToInt(Mathf.Sqrt(kind.Length));
        int ci = Mathf.FloorToInt((p.x - rect.xMin) / cell), cj = Mathf.FloorToInt((p.z - rect.yMin) / cell);
        int r = Mathf.CeilToInt(revealRadius / cell);
        float r2 = (revealRadius / cell) * (revealRadius / cell);
        bool changed = false;
        for (int j = Mathf.Max(0, cj - r); j <= Mathf.Min(n - 1, cj + r); j++)
            for (int i = Mathf.Max(0, ci - r); i <= Mathf.Min(n - 1, ci + r); i++)
            {
                int idx = j * n + i;
                if (explored[idx]) continue;
                float di = i - ci, dj = j - cj;
                if (di * di + dj * dj > r2) continue;
                explored[idx] = true;
                px[idx] = ColourOf(idx);
                changed = true;
            }
        if (changed) { tex.SetPixels32(px); tex.Apply(); }
    }
}
