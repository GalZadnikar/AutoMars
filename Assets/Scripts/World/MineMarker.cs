using UnityEngine;

/// The small pickaxe that hops over the nearest crystal rock: "you can break this one". Only once he owns the pickaxe.
/// It goes away as soon as he works on the rock (rocks that need a better pickaxe have their own sign, LevelGateSign).
/// ToolProgress puts it on the player by itself.
public class MineMarker : MonoBehaviour
{
    [Tooltip("It shows from this far (m)")]
    public float distance = 6.5f;
    public float size = 0.95f;
    [Tooltip("Metres over the top of the rock")]
    public float above = 0.75f;

    PlayerTools tools;
    Transform badge;
    SpriteRenderer disc, icon;
    CrystalRock on;
    float lookT, shown;
    Texture2D tex;
    Sprite round;

    void Start() { tools = GetComponent<PlayerTools>(); }
    void OnDestroy() { if (badge != null) Destroy(badge.gameObject); if (round != null) Destroy(round); if (tex != null) Destroy(tex); }

    void Find()
    {
        CrystalRock best = null;
        float bd = distance * distance;
        Vector3 me = transform.position;
        int level = LevelGateSign.PickaxeLevel(tools);
        foreach (var r in CrystalRock.All)
        {
            if (r == null || !r.Alive || !r.Whole) continue;
            if (level > 0 && r.Target.TooHardFor(level)) continue;
            Vector3 d = r.transform.position - me; d.y = 0f;
            // the one it sits on already keeps it a little longer
            float q = d.sqrMagnitude - (r == on ? 1.5f : 0f);
            if (q < bd) { bd = q; best = r; }
        }
        if (best != on) { shown = 0f; on = best; }
    }

    void LateUpdate()
    {
        lookT -= Time.deltaTime;
        if (lookT <= 0f) { lookT = 0.2f; Find(); }
        bool has = tools == null || tools.hasPickaxe;
        bool want = has && on != null && on.Alive && on.Whole && !UIState.Cinematic && !AttackDirector.Attacking;
        shown = Mathf.MoveTowards(shown, want ? 1f : 0f, Time.deltaTime * 5f);
        if (badge == null) { if (!want) return; Build(); }
        bool vis = shown > 0.01f && on != null;
        if (badge.gameObject.activeSelf != vis) badge.gameObject.SetActive(vis);
        if (!vis) return;
        icon.sprite = ToolProgress.Instance != null ? ToolProgress.Instance.Icon(ToolKind.Pickaxe) : icon.sprite;
        // a hop every second
        float t = Mathf.Repeat(Time.time * 1.15f, 1f), hop = t < 0.45f ? Mathf.Sin(t / 0.45f * Mathf.PI) : 0f;
        badge.position = on.transform.position + Vector3.up * (on.Height + above + hop * 0.22f);
        var cam = Camera.main;
        if (cam != null) badge.rotation = cam.transform.rotation;
        icon.transform.localRotation = Quaternion.Euler(0f, 0f, -14f * hop);
        float s = Mathf.SmoothStep(0f, 1f, shown) * size;
        badge.localScale = new Vector3(s * (1f + 0.06f * hop), s * (1f - 0.06f * hop), s);
        if (icon.sprite != null) icon.transform.localScale = Vector3.one * (0.74f / Mathf.Max(0.01f, icon.sprite.bounds.size.y));
    }

    void Build()
    {
        badge = new GameObject("Mine Marker").transform;
        const int n = 96;
        tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Mine Marker", hideFlags = HideFlags.DontSave };
        var px = new Color32[n * n];
        Color dark = new Color(0.10f, 0.12f, 0.20f, 0.92f), rim = new Color(0.42f, 0.95f, 0.90f, 1f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.54f)) / (n * 0.44f);
                // a drop: the round badge has a small point below
                float px0 = Mathf.Abs(x + 0.5f - n * 0.5f) / (n * 0.44f), py0 = (y + 0.5f) / n;
                float drop = py0 < 0.2f ? px0 - (py0 - 0.02f) * 1.6f : 1f;
                float edge = Mathf.Min(d - 1f, drop) * n * 0.44f;
                float a = Mathf.Clamp01(0.5f - edge), inner = Mathf.Clamp01(0.5f - (edge + 5f));
                Color c = Color.Lerp(rim, dark, inner);
                c.a *= a;
                px[y * n + x] = c;
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        round = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.54f), n);
        disc = badge.gameObject.AddComponent<SpriteRenderer>();
        disc.sprite = round;
        disc.sortingOrder = 18;
        var go = new GameObject("Icon");
        go.transform.SetParent(badge, false);
        icon = go.AddComponent<SpriteRenderer>();
        icon.sortingOrder = 19;
    }
}
