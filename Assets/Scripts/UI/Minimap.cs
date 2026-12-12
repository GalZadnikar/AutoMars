using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Simple UI minimap. Shows the whole level from above with the player and the main
/// objects (home, factory, trash piles, disks, bots). Everything inside is built at runtime,
/// so you only need this component on an empty RectTransform under the canvas.
[RequireComponent(typeof(RectTransform))]
public class Minimap : MonoBehaviour
{
    [Header("World area shown on the map (X/Z)")]
    public Vector2 worldCenter = Vector2.zero;
    public Vector2 worldSize = new Vector2(80f, 80f);
    [Tooltip("Keep the player in the middle and scroll the map around them.")]
    public bool followPlayer = true;
    [Tooltip("How many world units fit across the map when following the player.")]
    public float viewSize = 50f;
    [Tooltip("Home / Factory icons stick to the map edge when they are out of view.")]
    public bool pinBuildingsToEdge = true;
    public bool showLevelBorder = true;
    [Tooltip("Darken unexplored areas and hide undiscovered trash/disks (needs a FogOfWar in the scene).")]
    public bool showFogOfWar = true;
    [Tooltip("Rotate the map so that 'up' on the map matches the direction the camera looks.")]
    public bool rotateWithCamera = true;

    [Header("Look")]
    public float padding = 10f;
    public Color backgroundColor = new Color(0.13f, 0.09f, 0.08f, 0.9f);
    [Tooltip("Multiplies the fog of war layer (alpha < 1 lets the frame and ground show through the unexplored part)")]
    public Color fogTint = Color.white;
    [Tooltip("Tint of the level's ground under the fog (the explored part shows it). Alpha 0 = none (the background shows).")]
    public Color groundColor = new Color(0f, 0f, 0f, 0f);
    public Color borderColor = new Color(1f, 1f, 1f, 0.45f);
    public Color levelBorderColor = new Color(1f, 0.85f, 0.7f, 0.35f);
    public Color playerColor = Color.white;
    public Color homeColor = new Color(0.40f, 0.92f, 0.50f);
    public Color factoryColor = new Color(1f, 0.62f, 0.22f);
    public Color trashColor = new Color(0.86f, 0.72f, 0.38f);
    public Color diskColor = new Color(0.35f, 0.85f, 1f);
    public Color botColor = new Color(0.70f, 0.70f, 0.75f);
    public Color chargerColor = new Color(0.45f, 0.90f, 1f);
    public Color deadBotColor = new Color(1f, 0.3f, 0.25f);
    [Tooltip("Circle around the base = how far the pipe lets you walk (hidden once the portable pump replaces the pipe)")]
    public bool showPipeRange = true;
    public Color pipeRangeColor = new Color(1f, 0.6f, 0.2f, 0.9f);
    public Color pipeRangeFill = new Color(1f, 0.6f, 0.2f, 0.07f);

    [Header("Icon sizes (canvas units)")]
    public float playerSize = 36f;
    public float buildingSize = 34f;
    public float trashSize = 26f;
    public float diskSize = 18f;
    public float botSize = 14f;

    enum Kind { Home, Factory, Trash, Disk, Bot, Charger, Battery, Enemy }

    class Marker
    {
        public Kind kind;
        public Component source;
        public RectTransform icon;
        public Image image;
        public bool upright;
    }

    RectTransform viewport, content, playerIcon, levelBorder;
    RawImage fogOverlay;
    Image ground;
    RectTransform rangeRing, rangeFill;
    // one ring + fill per base of the pipe network ([0] = rangeRing / rangeFill)
    readonly System.Collections.Generic.List<RectTransform> netRings = new System.Collections.Generic.List<RectTransform>();
    readonly System.Collections.Generic.List<RectTransform> netFills = new System.Collections.Generic.List<RectTransform>();
    Transform player;
    readonly Dictionary<Component, Marker> markers = new Dictionary<Component, Marker>();
    readonly List<Component> toRemove = new List<Component>();
    float nextSync;

    static Sprite sCircle, sRoundFill, sRoundFrame, sArrow, sDiamond, sRing;

    /// A point to walk to (the GuideArrow sets it): a pulsing diamond, pinned to the edge of the map while it is outside.
    public static Vector3? Goal;
    public Color goalColor = new Color(1f, 0.84f, 0.29f);
    public float goalSize = 30f;
    RectTransform goalIcon;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetGoal() { Goal = null; AreaTexture = null; Pins.Clear(); }

    // ---------------- area mode (a cave) ----------------
    // While AreaTexture is set the map shows that picture (the cave's tunnels, baked by CaveMap) at AreaRect
    // (world x/z), the level border follows AreaRect, and markers outside AreaRect (the surface) are hidden.
    // Pins are extra icons (the cave exit, the diamond), optionally pinned to the edge of the map.

    /// One extra icon on the map.
    public class Pin
    {
        public Transform target;
        public Color color = Color.white;
        /// A letter on a round tile (like the base's H); empty = a plain diamond.
        public string letter;
        public float size = 32f;
        public bool pinToEdge = true;
        public bool pulse;
        /// null = always shown
        public System.Func<bool> visible;
    }

    public static Texture AreaTexture;
    public static Rect AreaRect;
    public static readonly List<Pin> Pins = new List<Pin>();

    RawImage areaImage;
    readonly Dictionary<Pin, RectTransform> pinIcons = new Dictionary<Pin, RectTransform>();
    readonly List<Pin> pinsGone = new List<Pin>();

    void Awake()
    {
        BuildSprites();
        Build();
    }

    void Start()
    {
        var p = GameObject.FindWithTag("Player");
        if (p != null) player = p.transform;
        Sync();
    }

    // ---------------- building ----------------

    void Build()
    {
        var bg = GetComponent<Image>();
        if (bg == null) bg = gameObject.AddComponent<Image>();
        bg.sprite = sRoundFill; bg.type = Image.Type.Sliced; bg.color = backgroundColor; bg.raycastTarget = false;

        viewport = NewRect("Viewport", transform);
        Stretch(viewport, padding);
        viewport.gameObject.AddComponent<RectMask2D>();

        content = NewRect("Content", viewport);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
        content.sizeDelta = Vector2.zero;

        var areaGo = new GameObject("AreaLayout", typeof(RectTransform));
        areaGo.transform.SetParent(content, false);
        areaImage = areaGo.AddComponent<RawImage>();
        areaImage.raycastTarget = false;
        areaImage.enabled = false;

        var frame = NewImage("Frame", transform, sRoundFrame, borderColor);
        frame.type = Image.Type.Sliced;
        Stretch(frame.rectTransform, 0f);

        if (showLevelBorder)
        {
            var lb = NewImage("LevelBorder", content, sRoundFrame, levelBorderColor);
            lb.type = Image.Type.Sliced;
            lb.pixelsPerUnitMultiplier = 2f;
            levelBorder = lb.rectTransform;
        }

        if (showFogOfWar)
        {
            if (groundColor.a > 0f)
            {
                ground = NewRect("Ground", content).gameObject.AddComponent<Image>();
                ground.color = groundColor;
                ground.raycastTarget = false;
                ground.enabled = false;
            }
            var fogGo = new GameObject("FogOfWar", typeof(RectTransform));
            fogGo.transform.SetParent(content, false);
            fogOverlay = fogGo.AddComponent<RawImage>();
            fogOverlay.raycastTarget = false;
            fogOverlay.color = fogTint;
            fogOverlay.enabled = false;
        }

        if (showPipeRange)
        {
            rangeFill = NewImage("PipeRangeFill", content, sCircle, pipeRangeFill).rectTransform;
            rangeRing = NewImage("PipeRange", content, sRing, pipeRangeColor).rectTransform;
            rangeFill.gameObject.SetActive(false);
            rangeRing.gameObject.SetActive(false);
        }

        var gi = NewImage("GoalIcon", content, sDiamond, goalColor);
        goalIcon = gi.rectTransform;
        goalIcon.sizeDelta = Vector2.one * goalSize;
        AddOutline(gi);
        goalIcon.gameObject.SetActive(false);

        var pi = NewImage("PlayerIcon", content, sArrow, playerColor);
        playerIcon = pi.rectTransform;
        playerIcon.sizeDelta = Vector2.one * playerSize;
        AddOutline(pi);
    }

    Marker CreateMarker(Kind kind, Component source)
    {
        Sprite sprite; Color color; float size; string letter = null;
        switch (kind)
        {
            case Kind.Home: sprite = sRoundFill; color = homeColor; size = buildingSize; letter = "H"; break;
            case Kind.Factory: sprite = sRoundFill; color = factoryColor; size = buildingSize; letter = "F"; break;
            case Kind.Charger: sprite = sRoundFill; color = chargerColor; size = buildingSize; letter = "C"; break;
            case Kind.Battery:
                sprite = sDiamond; size = diskSize + 6f;
                var bp = source as BatteryPickup;
                color = bp != null && bp.battery != null ? bp.battery.Color : Color.white;
                break;
            case Kind.Trash: sprite = sCircle; color = trashColor; size = trashSize; break;
            case Kind.Disk: sprite = sDiamond; color = diskColor; size = diskSize; break;
            case Kind.Enemy: sprite = sCircle; color = new Color(1f, 0.2f, 0.18f); size = botSize; break;
            default: sprite = sCircle; color = botColor; size = botSize; break;
        }

        var img = NewImage(kind + "Icon", content, sprite, color);
        if (kind == Kind.Home || kind == Kind.Factory || kind == Kind.Charger) img.type = Image.Type.Sliced;
        img.rectTransform.sizeDelta = Vector2.one * size;
        AddOutline(img);

        if (letter != null)
        {
            var go = new GameObject("Letter", typeof(RectTransform));
            go.transform.SetParent(img.transform, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = letter;
            t.fontSize = size * 0.62f;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(0.08f, 0.08f, 0.08f);
            t.raycastTarget = false;
            Stretch((RectTransform)go.transform, 0f);
        }

        var m = new Marker { kind = kind, source = source, icon = img.rectTransform, image = img, upright = letter != null };
        markers[source] = m;
        playerIcon.SetAsLastSibling(); // player always on top
        return m;
    }

    // ---------------- runtime ----------------

    /// Picks up objects that appeared (spawned bots, new piles...) every half second.
    void Sync()
    {
        foreach (var h in FindObjectsByType<HomeBase>(FindObjectsSortMode.None)) Ensure(Kind.Home, h);
        foreach (var f in FindObjectsByType<BotFactory>(FindObjectsSortMode.None)) Ensure(Kind.Factory, f);
        foreach (var d in FindObjectsByType<DiskPickup>(FindObjectsSortMode.None)) Ensure(Kind.Disk, d);
        foreach (var p in TrashPile.All) Ensure(Kind.Trash, p);
        foreach (var b in ScoutBot.All) Ensure(Kind.Bot, b);
        foreach (var c in ChargingStation.All) Ensure(Kind.Charger, c);
        foreach (var e in EnemyScout.All) Ensure(Kind.Enemy, e);
        foreach (var e in EnemyDrone.All) Ensure(Kind.Enemy, e);
        foreach (var e in EnemySpider.All) Ensure(Kind.Enemy, e);
        foreach (var e in EnemyLeech.All) if (e.Health != null) Ensure(Kind.Enemy, e.Health);   // the head: only while out of the hole
        foreach (var e in EnemyBoss.All) if (e.Health != null) Ensure(Kind.Enemy, e.Health);
        foreach (var bp in FindObjectsByType<BatteryPickup>(FindObjectsSortMode.None)) Ensure(Kind.Battery, bp);
    }

    void Ensure(Kind kind, Component c)
    {
        if (c != null && !markers.ContainsKey(c)) CreateMarker(kind, c);
    }

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextSync)
        {
            nextSync = Time.unscaledTime + 0.5f;
            Sync();
        }

        float yaw = 0f;
        if (rotateWithCamera && Camera.main != null) yaw = Camera.main.transform.eulerAngles.y;
        content.localRotation = Quaternion.Euler(0f, 0f, yaw);
        Quaternion upright = Quaternion.Euler(0f, 0f, -yaw);

        bool area = AreaTexture != null;
        if (areaImage != null)
        {
            if (areaImage.enabled != area) areaImage.enabled = area;
            if (area)
            {
                if (areaImage.texture != AreaTexture) areaImage.texture = AreaTexture;
                areaImage.rectTransform.anchoredPosition = (AreaRect.center - MapCenter) * Scale;
                areaImage.rectTransform.sizeDelta = AreaRect.size * Scale;
            }
        }
        UpdatePins(yaw, upright);

        toRemove.Clear();
        foreach (var kv in markers)
        {
            var m = kv.Value;
            if (m.source == null) { toRemove.Add(kv.Key); continue; }

            bool visible = m.source.gameObject.activeInHierarchy;
            float scale = 1f;
            if (m.kind == Kind.Trash)
            {
                var pile = (TrashPile)m.source;
                visible &= !pile.IsEmpty;
                scale = Mathf.Lerp(0.55f, 1f, pile.maxAmount > 0 ? (float)pile.amount / pile.maxAmount : 0f);
            }
            else if (m.kind == Kind.Bot)
            {
                var bot = (ScoutBot)m.source;
                m.image.color = bot.IsDown ? deadBotColor : bot.Program != null ? bot.Program.color : botColor;
            }

            if (m.kind == Kind.Home) visible &= BaseDiscovery.Known(m.source);   // not found yet
            if (area) { var wp = m.source.transform.position; visible &= AreaRect.Contains(new Vector2(wp.x, wp.z)); }   // in a cave: no surface things

            if (m.kind == Kind.Enemy && FogOfWar.Instance != null)
                visible &= FogOfWar.Instance.IsVisible(m.source.transform.position);   // red dot only while in sight

            if (showFogOfWar && (m.kind == Kind.Trash || m.kind == Kind.Disk || m.kind == Kind.Battery) && FogOfWar.Instance != null)
                visible &= FogOfWar.Instance.IsExplored(m.source.transform.position);

            if (m.icon.gameObject.activeSelf != visible) m.icon.gameObject.SetActive(visible);
            if (!visible) continue;

            Vector2 pos = WorldToMap(m.source.transform.position);
            if (pinBuildingsToEdge && m.upright)
            {
                // clamp to the visible square (done in viewport space so it works when rotated)
                Vector2 v = Rotate(pos, yaw);
                float hx = viewport.rect.width * 0.5f - buildingSize * 0.55f;
                float hy = viewport.rect.height * 0.5f - buildingSize * 0.55f;
                float k = Mathf.Max(Mathf.Abs(v.x) / hx, Mathf.Abs(v.y) / hy);
                if (k > 1f) pos = Rotate(v / k, -yaw);
            }
            m.icon.anchoredPosition = pos;
            m.icon.localScale = Vector3.one * scale;
            if (m.upright) m.icon.localRotation = upright;
        }
        foreach (var k in toRemove)
        {
            if (markers[k].icon != null) Destroy(markers[k].icon.gameObject);
            markers.Remove(k);
        }

        if (fogOverlay != null)
        {
            var fog = FogOfWar.Instance;
            bool on = fog != null && fog.isActiveAndEnabled && fog.MinimapTexture != null;
            if (fogOverlay.enabled != on) fogOverlay.enabled = on;
            if (on)
            {
                if (fogOverlay.texture != fog.MinimapTexture) fogOverlay.texture = fog.MinimapTexture;
                var rt = fogOverlay.rectTransform;
                rt.anchoredPosition = (fog.worldCenter - MapCenter) * Scale;
                rt.sizeDelta = fog.worldSize * Scale;
            }
            if (ground != null)
            {
                bool g = on && AreaTexture == null;
                if (ground.enabled != g) ground.enabled = g;
                if (g)
                {
                    var gr = ground.rectTransform;
                    gr.anchoredPosition = (fog.worldCenter - MapCenter) * Scale;
                    gr.sizeDelta = fog.worldSize * Scale;
                }
            }
        }

        if (rangeRing != null)
        {
            var pt = PipeTether.Instance;
            bool on = pt != null && pt.Active;
            if (rangeRing.gameObject.activeSelf != on) { rangeRing.gameObject.SetActive(on); rangeFill.gameObject.SetActive(on); }
            int used = 0;
            if (on)
            {
                foreach (var node in pt.Network)
                {
                    if (node == null) continue;
                    if (netRings.Count == 0) { netRings.Add(rangeRing); netFills.Add(rangeFill); }
                    if (used >= netRings.Count)
                    {
                        var f = Instantiate(rangeFill.gameObject, rangeFill.parent).GetComponent<RectTransform>();
                        f.SetSiblingIndex(rangeFill.GetSiblingIndex() + 1);   // fills under the rings
                        var r = Instantiate(rangeRing.gameObject, rangeRing.parent).GetComponent<RectTransform>();
                        r.SetSiblingIndex(rangeRing.GetSiblingIndex() + 1);
                        netFills.Add(f); netRings.Add(r);
                    }
                    var ring = netRings[used]; var fill = netFills[used];
                    if (!ring.gameObject.activeSelf) { ring.gameObject.SetActive(true); fill.gameObject.SetActive(true); }
                    Vector2 c = WorldToMap(node.position);
                    ring.anchoredPosition = fill.anchoredPosition = c;
                    ring.sizeDelta = fill.sizeDelta = Vector2.one * pt.RangeOf(node) * 2f * Scale;   // each base its own ring size
                    used++;
                }
            }
            for (int i = Mathf.Max(1, used); i < netRings.Count; i++)
                if (netRings[i].gameObject.activeSelf) { netRings[i].gameObject.SetActive(false); netFills[i].gameObject.SetActive(false); }
        }

        if (goalIcon != null)
        {
            bool on = Goal.HasValue;
            if (goalIcon.gameObject.activeSelf != on) goalIcon.gameObject.SetActive(on);
            if (on)
            {
                Vector2 pos = WorldToMap(Goal.Value);
                Vector2 v = Rotate(pos, yaw);
                float hx = viewport.rect.width * 0.5f - goalSize * 0.55f;
                float hy = viewport.rect.height * 0.5f - goalSize * 0.55f;
                float k = Mathf.Max(Mathf.Abs(v.x) / hx, Mathf.Abs(v.y) / hy);
                if (k > 1f) pos = Rotate(v / k, -yaw);
                goalIcon.anchoredPosition = pos;
                goalIcon.localRotation = upright;
                goalIcon.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(Time.unscaledTime * 5f));
            }
        }

        if (levelBorder != null)
        {
            if (levelBorder.gameObject.activeSelf == area) levelBorder.gameObject.SetActive(!area);   // the cave picture has its own walls
            levelBorder.anchoredPosition = (worldCenter - MapCenter) * Scale;
            levelBorder.sizeDelta = worldSize * Scale;
        }

        if (player != null)
        {
            playerIcon.anchoredPosition = WorldToMap(player.position);
            playerIcon.localRotation = Quaternion.Euler(0f, 0f, -player.eulerAngles.y);
        }
    }

    void UpdatePins(float yaw, Quaternion upright)
    {
        pinsGone.Clear();
        foreach (var kv in pinIcons) if (!Pins.Contains(kv.Key)) pinsGone.Add(kv.Key);
        foreach (var p in pinsGone) { if (pinIcons[p] != null) Destroy(pinIcons[p].gameObject); pinIcons.Remove(p); }

        foreach (var p in Pins)
        {
            if (!pinIcons.TryGetValue(p, out var icon) || icon == null) { icon = MakePinIcon(p); pinIcons[p] = icon; }
            bool on = p.target != null && (p.visible == null || p.visible());
            if (icon.gameObject.activeSelf != on) icon.gameObject.SetActive(on);
            if (!on) continue;
            Vector2 pos = WorldToMap(p.target.position);
            if (p.pinToEdge)
            {
                Vector2 v = Rotate(pos, yaw);
                float hx = viewport.rect.width * 0.5f - p.size * 0.55f;
                float hy = viewport.rect.height * 0.5f - p.size * 0.55f;
                float k = Mathf.Max(Mathf.Abs(v.x) / hx, Mathf.Abs(v.y) / hy);
                if (k > 1f) pos = Rotate(v / k, -yaw);
            }
            icon.anchoredPosition = pos;
            icon.localRotation = upright;
            icon.localScale = Vector3.one * (p.pulse ? 1f + 0.15f * Mathf.Sin(Time.unscaledTime * 5f) : 1f);
        }
        if (playerIcon != null) playerIcon.SetAsLastSibling();
    }

    RectTransform MakePinIcon(Pin p)
    {
        bool tile = !string.IsNullOrEmpty(p.letter);
        var img = NewImage("Pin", content, tile ? sRoundFill : sDiamond, p.color);
        if (tile) img.type = Image.Type.Sliced;
        img.rectTransform.sizeDelta = Vector2.one * p.size;
        AddOutline(img);
        if (tile)
        {
            var go = new GameObject("Letter", typeof(RectTransform));
            go.transform.SetParent(img.transform, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = p.letter;
            t.fontSize = p.size * 0.62f;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(0.08f, 0.08f, 0.08f);
            t.raycastTarget = false;
            Stretch((RectTransform)go.transform, 0f);
        }
        return img.rectTransform;
    }

    float Scale => viewport.rect.width / Mathf.Max(1f, followPlayer ? viewSize : Mathf.Max(worldSize.x, worldSize.y));

    Vector2 MapCenter => followPlayer && player != null ? new Vector2(player.position.x, player.position.z) : worldCenter;

    Vector2 WorldToMap(Vector3 world)
    {
        return (new Vector2(world.x, world.z) - MapCenter) * Scale;
    }

    // ---------------- helpers ----------------

    static Vector2 Rotate(Vector2 p, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), sn = Mathf.Sin(r);
        return new Vector2(p.x * c - p.y * sn, p.x * sn + p.y * c);
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var rt = NewRect(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite; img.color = color; img.raycastTarget = false;
        return img;
    }

    static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
    }

    static void AddOutline(Graphic g)
    {
        var o = g.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.65f);
        o.effectDistance = new Vector2(1.5f, -1.5f);
    }

    // ---------------- procedural sprites ----------------

    static void BuildSprites()
    {
        if (sCircle != null) return;
        const float r = 0.45f; // corner radius in -1..1 space
        sCircle = MakeSprite(64, (u, v) => u * u + v * v <= 1f, Vector4.zero);
        sRing = MakeSprite(256, (u, v) => { float d = u * u + v * v; return d <= 1f && d >= 0.955f; }, Vector4.zero);
        sDiamond = MakeSprite(64, (u, v) => Mathf.Abs(u) + Mathf.Abs(v) <= 1f, Vector4.zero);
        sRoundFill = MakeSprite(64, (u, v) => RoundRectSdf(u, v, r) <= 0f, Vector4.one * 16f);
        sRoundFrame = MakeSprite(64, (u, v) => { float d = RoundRectSdf(u, v, r); return d <= 0f && d >= -0.09f; }, Vector4.one * 16f);
        var arrow = new[] { new Vector2(0f, 0.95f), new Vector2(0.78f, -0.8f), new Vector2(0f, -0.38f), new Vector2(-0.78f, -0.8f) };
        sArrow = MakeSprite(64, (u, v) => InPolygon(new Vector2(u, v), arrow), Vector4.zero);
    }

    static float RoundRectSdf(float u, float v, float radius)
    {
        float qx = Mathf.Abs(u) - (1f - radius), qy = Mathf.Abs(v) - (1f - radius);
        float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
        return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
    }

    static bool InPolygon(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        }
        return inside;
    }

    static Sprite MakeSprite(int size, System.Func<float, float, bool> inside, Vector4 border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        };
        var px = new Color32[size * size];
        const int ss = 4; // supersampling for smooth edges
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int hits = 0;
            for (int sy = 0; sy < ss; sy++)
            for (int sx = 0; sx < ss; sx++)
            {
                float u = (x + (sx + 0.5f) / ss) / size * 2f - 1f;
                float v = (y + (sy + 0.5f) / ss) / size * 2f - 1f;
                if (inside(u, v)) hits++;
            }
            px[y * size + x] = new Color32(255, 255, 255, (byte)(255 * hits / (ss * ss)));
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }
}
