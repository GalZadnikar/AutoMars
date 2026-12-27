using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// One piece of loot that popped out of a rock, a chest ... (LootDrop makes them).
/// It is tossed out in an arc, bounces once, lies on the ground with a white circle under it, and when the
/// player is near enough it flies into him. Only then is it added to the Economy, so nothing is lost
/// when he walks away: the pieces wait.
public class LootPiece : MonoBehaviour
{
    /// How a piece moves (copied from the LootDrop that made it, which may be gone by the time it lands).
    public struct Settings
    {
        public float size, tossHeight, tossTime, groundTime, magnetRange, flyTime;
        public bool ring;
    }

    /// Mesh and materials of the object the loot comes from: stone pieces are small copies of it.
    public struct OwnLook
    {
        public Mesh mesh;
        public Material[] mats;
        public Vector3 scale;
        public bool Valid => mesh != null && mats != null && mats.Length > 0;
    }

    public static readonly List<LootPiece> All = new List<LootPiece>();
    /// More than this lying on the map: the oldest ones fly to the player wherever he is (nothing is lost).
    public static int MaxOnMap = 160;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        All.Clear(); roots.Clear(); mats.Clear();
        ringMat = null; quad = null; chunkMesh = null; gemMesh = null; cylinder = null; cube = null; ingotMesh = null;
    }

    public ResourceKind kind;
    public int value = 1;

    enum State { Wait, Toss, Bounce, Rest, Fly }

    State state;
    Settings s;
    Transform visual, ring;
    Vector3 from, to, bounceTo, flyFrom, spinAxis, visualScale;
    float t, delay, pickDelay, readyAt, spinSpeed, tossDur, tossH, flyDur, restAge, phase, hover;
    bool forced, done;

    public static Color ColorOf(ResourceKind k)
    {
        switch (k)
        {
            case ResourceKind.Coins: return new Color(1f, 0.8f, 0.22f);
            case ResourceKind.Gems: return new Color(0.4f, 0.78f, 1f);
            case ResourceKind.Sand: return new Color(0.93f, 0.76f, 0.47f);
            case ResourceKind.Bricks: return new Color(0.85f, 0.45f, 0.32f);
            case ResourceKind.Scrap: return new Color(0.63f, 0.68f, 0.72f);
            case ResourceKind.Metal: return new Color(0.78f, 0.88f, 0.97f);
            default: return new Color(0.25f, 0.95f, 0.88f);   // crystals
        }
    }

    // ------------------------------------------------------------------ spawn

    /// from = where it pops out, to = where it lands (x, z; the height is taken from the ground).
    /// delay = seconds before it shows (pieces of one drop come out one after another),
    /// pickDelay = extra seconds on the ground before it may fly to the player (so they stream in one by one).
    public static LootPiece Spawn(ResourceKind kind, int value, GameObject look, Vector3 from, Vector3 to, Settings s, float delay, float pickDelay, Scene scene)
    {
        var go = new GameObject("Loot (" + kind + ")");
        go.transform.SetParent(Root(scene), false);
        go.transform.position = from;
        var p = go.AddComponent<LootPiece>();
        p.kind = kind;
        p.value = Mathf.Max(1, value);
        p.s = s;
        p.hover = kind == ResourceKind.Coins || kind == ResourceKind.Gems || kind == ResourceKind.Metal || kind == ResourceKind.Stone ? 0.28f : 0f;

        look.transform.SetParent(go.transform, false);
        look.transform.localPosition = Vector3.zero;
        p.visual = look.transform;
        p.visualScale = look.transform.localScale;
        look.transform.rotation = Random.rotation;
        look.SetActive(false);

        float ground = GroundUtil.Height(to, from.y);
        to.y = ground + s.size * 0.42f + p.hover;
        p.from = from;
        p.to = to;
        Vector3 dir = to - from; dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
        Vector3 b = to + dir * Random.Range(0.22f, 0.4f);
        b.y = GroundUtil.Height(b, ground) + s.size * 0.42f + p.hover;
        p.bounceTo = b;

        p.delay = delay;
        p.pickDelay = pickDelay;
        p.tossDur = Mathf.Max(0.05f, s.tossTime * Random.Range(0.88f, 1.15f));
        p.tossH = s.tossHeight * Random.Range(0.8f, 1.2f);
        p.spinAxis = Random.onUnitSphere;
        p.spinSpeed = Random.Range(420f, 820f);
        p.phase = Random.value * 6f;
        p.state = State.Wait;

        // too many on the map: the oldest fly in from wherever they lie
        int over = All.Count - MaxOnMap;
        for (int i = 0; i < All.Count && over > 0; i++)
            if (All[i] != null && !All[i].forced) { All[i].forced = true; over--; }
        return p;
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    // ------------------------------------------------------------------ life

    void Update()
    {
        float dt = Time.deltaTime;
        switch (state)
        {
            case State.Wait:
                delay -= dt;
                if (delay > 0f) return;
                visual.gameObject.SetActive(true);
                visual.localScale = visualScale * 0.35f;
                state = State.Toss;
                t = 0f;
                break;

            case State.Toss:
            {
                t += dt / tossDur;
                float k = Mathf.Clamp01(t);
                Vector3 p = Vector3.Lerp(from, to, k);
                p.y += tossH * 4f * k * (1f - k);
                transform.position = p;
                visual.Rotate(spinAxis, spinSpeed * dt, Space.World);
                visual.localScale = visualScale * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(k * 4f));
                if (k >= 1f) { state = State.Bounce; t = 0f; }
                break;
            }

            case State.Bounce:
            {
                t += dt / 0.2f;
                float k = Mathf.Clamp01(t);
                Vector3 p = Vector3.Lerp(to, bounceTo, k);
                p.y += 0.26f * 4f * k * (1f - k);
                transform.position = p;
                visual.Rotate(spinAxis, spinSpeed * 0.45f * dt, Space.World);
                if (k >= 1f) Land();
                break;
            }

            case State.Rest:
            {
                restAge += dt;
                // a little pop when it lands, then it lies there (coins and gems float and turn)
                float pop = restAge < 0.14f ? Mathf.Lerp(1.3f, 1f, restAge / 0.14f) : 1f;
                visual.localScale = visualScale * pop;
                if (hover > 0f)
                {
                    visual.localPosition = Vector3.up * Mathf.Sin(Time.time * 3f + phase) * 0.06f;
                    visual.Rotate(0f, 170f * dt, 0f, Space.World);
                }
                if (ring != null)
                {
                    float a = Mathf.Clamp01(restAge / 0.15f);
                    float pulse = 1f + 0.07f * Mathf.Sin(Time.time * 4f + phase);
                    ring.localScale = Vector3.one * (s.size * 2.3f * pulse * Mathf.Lerp(0.5f, 1f, a));
                }

                if (Time.time < readyAt) break;
                var ph = PlayerHealth.Instance;
                if (ph == null || PlayerHealth.KnockedOut) break;
                Vector3 d = ph.transform.position - transform.position; d.y = 0f;
                float dist = d.magnitude;
                if (!forced && dist > s.magnetRange) break;
                state = State.Fly;
                t = 0f;
                flyFrom = transform.position;
                flyDur = Mathf.Max(0.08f, s.flyTime) * Mathf.Clamp(dist / 3f, 0.8f, 3f);
                if (ring != null) ring.gameObject.SetActive(false);
                break;
            }

            case State.Fly:
            {
                var ph = PlayerHealth.Instance;
                if (ph == null) { Collect(); break; }
                t += dt / flyDur;
                float k = Mathf.Clamp01(t);
                float e = k * k;   // slow start, then it is pulled in fast
                Vector3 target = ph.transform.position + Vector3.up * 1f;
                Vector3 p = Vector3.LerpUnclamped(flyFrom, target, e);
                p.y += Mathf.Sin(k * Mathf.PI) * 0.6f;
                transform.position = p;
                visual.Rotate(spinAxis, spinSpeed * dt, Space.World);
                visual.localScale = visualScale * Mathf.Lerp(1f, 0.5f, e);
                if (k >= 1f) Collect();
                break;
            }
        }
    }

    void Land()
    {
        state = State.Rest;
        restAge = 0f;
        transform.position = bounceTo;
        readyAt = Time.time + Mathf.Max(0f, s.groundTime) + pickDelay;
        if (hover > 0f) visual.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        if (!s.ring) return;

        // the white circle lies on the slope of the ground under the piece
        Vector3 c = bounceTo;
        float g = GroundUtil.Height(c, c.y - hover);
        const float e = 0.3f;
        float hl = GroundUtil.Height(c + Vector3.left * e, g), hr = GroundUtil.Height(c + Vector3.right * e, g);
        float hb = GroundUtil.Height(c + Vector3.back * e, g), hf = GroundUtil.Height(c + Vector3.forward * e, g);
        Vector3 n = new Vector3(hl - hr, 2f * e, hb - hf).normalized;
        var go = new GameObject("Ring");
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(c.x, g + 0.05f, c.z);
        go.transform.rotation = Quaternion.FromToRotation(Vector3.up, n);
        go.AddComponent<MeshFilter>().sharedMesh = Quad();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = RingMat();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ring = go.transform;
        ring.localScale = Vector3.one * s.size * 1.2f;
    }

    void Collect()
    {
        if (done) return;
        done = true;
        if (kind == ResourceKind.Coins) CoinFly.BurstWorld(transform.position, value, 1);   // on into the HUD counter
        else
        {
            if (Economy.Instance != null) Economy.Instance.Add(kind, value);
            LootGainText.Add(kind, value);
        }
        Destroy(gameObject);
    }

    // ------------------------------------------------------------------ looks

    static readonly Dictionary<int, Transform> roots = new Dictionary<int, Transform>();
    static readonly Dictionary<ResourceKind, Material> mats = new Dictionary<ResourceKind, Material>();
    static Material ringMat;
    static Mesh quad, chunkMesh, gemMesh, cylinder, cube, ingotMesh;

    /// The pieces live under one "Loot Pieces" object in the scene of the thing that dropped them
    /// (so loot dropped in the cave leaves with the cave).
    static Transform Root(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) scene = SceneManager.GetActiveScene();
        if (roots.TryGetValue(scene.handle, out var tr) && tr != null) return tr;
        var go = new GameObject("Loot Pieces");
        if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
        roots[scene.handle] = go.transform;
        return go.transform;
    }

    /// What a piece looks like. prefab = your own model; own = a small copy of the object it came out of
    /// (rock chunks); otherwise a built-in shape per kind: gold coin, blue gem, stone chunk, sand lump, brick.
    public static GameObject MakeLook(ResourceKind kind, float size, GameObject prefab, OwnLook own, bool useOwn)
    {
        var root = new GameObject("Visual");
        if (prefab != null)
        {
            var g = Instantiate(prefab, root.transform);
            g.transform.localPosition = Vector3.zero;
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) Destroy(c);
            return root;
        }

        var m = new GameObject("Mesh");
        m.transform.SetParent(root.transform, false);
        var mf = m.AddComponent<MeshFilter>();
        var mr = m.AddComponent<MeshRenderer>();

        if (useOwn && own.Valid)
        {
            mf.sharedMesh = own.mesh;
            mr.sharedMaterials = own.mats;
            Vector3 ls = new Vector3(Mathf.Abs(own.scale.x), Mathf.Abs(own.scale.y), Mathf.Abs(own.scale.z));
            Vector3 world = Vector3.Scale(own.mesh.bounds.size, ls);
            float max = Mathf.Max(0.0001f, Mathf.Max(world.x, Mathf.Max(world.y, world.z)));
            // every chunk a little different
            Vector3 f = ls * (size * Random.Range(0.8f, 1.25f) / max);
            f = Vector3.Scale(f, new Vector3(Random.Range(0.85f, 1.15f), Random.Range(0.85f, 1.15f), Random.Range(0.85f, 1.15f)));
            m.transform.localScale = f;
            m.transform.localPosition = -Vector3.Scale(own.mesh.bounds.center, f);
            return root;
        }

        mr.sharedMaterial = Mat(kind);
        switch (kind)
        {
            case ResourceKind.Coins:
                if (cylinder == null) cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
                mf.sharedMesh = cylinder;
                m.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // standing on its edge
                m.transform.localScale = new Vector3(size * 0.8f, size * 0.06f, size * 0.8f);
                break;
            case ResourceKind.Gems:
                mf.sharedMesh = GemMesh();
                m.transform.localScale = new Vector3(size * 0.8f, size * 1.15f, size * 0.8f);
                break;
            case ResourceKind.Bricks:
                if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                mf.sharedMesh = cube;
                m.transform.localScale = new Vector3(size, size * 0.5f, size * 0.6f);
                break;
            case ResourceKind.Scrap:
                // a bent plate or a bit of pipe
                if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                if (cylinder == null) cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
                bool pipe = Random.value < 0.4f;
                mf.sharedMesh = pipe ? cylinder : cube;
                m.transform.localScale = pipe ? new Vector3(size * 0.34f, size * 0.5f, size * 0.34f)
                                              : new Vector3(size * Random.Range(0.7f, 1f), size * 0.16f, size * Random.Range(0.5f, 0.8f));
                if (!pipe && Random.value < 0.6f)
                {
                    var flap = new GameObject("Flap");
                    flap.transform.SetParent(root.transform, false);
                    flap.AddComponent<MeshFilter>().sharedMesh = cube;
                    flap.AddComponent<MeshRenderer>().sharedMaterial = Mat(kind);
                    flap.transform.localPosition = new Vector3(m.transform.localScale.x * 0.45f, size * 0.18f, 0f);
                    flap.transform.localRotation = Quaternion.Euler(0f, 0f, 62f);
                    flap.transform.localScale = new Vector3(size * 0.42f, size * 0.14f, m.transform.localScale.z);
                }
                break;
            case ResourceKind.Metal:
                mf.sharedMesh = IngotMesh();
                m.transform.localScale = new Vector3(size * 1.15f, size * 0.55f, size * 0.7f);
                break;
            case ResourceKind.Stone:
                mf.sharedMesh = CrystalMesh.Piece();
                mr.sharedMaterial = CrystalMesh.Mat("Teal");
                m.transform.localScale = Vector3.one * size * Random.Range(0.95f, 1.3f);
                m.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(8f, 26f));
                break;
            default:
                mf.sharedMesh = ChunkMesh();
                m.transform.localScale = Vector3.Scale(Vector3.one * size * Random.Range(0.85f, 1.2f),
                    new Vector3(Random.Range(0.85f, 1.15f), Random.Range(0.7f, 1f), Random.Range(0.85f, 1.15f)));
                break;
        }
        return root;
    }

    static Material Mat(ResourceKind kind)
    {
        if (mats.TryGetValue(kind, out var mat) && mat != null) return mat;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        mat = new Material(sh) { name = "Loot " + kind };
        Color c = ColorOf(kind);
        mat.color = c;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", kind == ResourceKind.Gems ? 0.85f : kind == ResourceKind.Coins ? 0.6f : kind == ResourceKind.Metal ? 0.7f : kind == ResourceKind.Scrap ? 0.45f : 0.1f);
        mat.enableInstancing = true;
        mats[kind] = mat;
        return mat;
    }

    static Material RingMat()
    {
        if (ringMat != null) return ringMat;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Loot Ring", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                float line = Mathf.Clamp01(1f - Mathf.Abs(d - 0.84f) / 0.09f);           // the circle
                float fill = d < 0.84f ? 0.12f : 0f;                                     // faint disc inside it
                float a = Mathf.Max(Mathf.SmoothStep(0f, 1f, line) * 0.85f, fill);
                px[y * n + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        ringMat = new Material(Shader.Find("Sprites/Default")) { name = "Loot Ring", mainTexture = tex };
        return ringMat;
    }

    static Mesh Quad()
    {
        if (quad != null) return quad;
        quad = new Mesh { name = "Loot Ring Quad" };
        quad.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
        quad.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        quad.RecalculateNormals();
        quad.RecalculateBounds();
        return quad;
    }

    /// A rough low-poly lump (20 faces), about 1 m across.
    static Mesh ChunkMesh()
    {
        if (chunkMesh != null) return chunkMesh;
        float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var v = new[]
        {
            new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
            new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
            new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
        };
        var rnd = new System.Random(7);
        for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized * 0.5f * (0.72f + (float)rnd.NextDouble() * 0.45f);
        int[] f =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        return chunkMesh = Flat("Loot Chunk", v, f);
    }

    /// A cut gem: two pyramids base to base.
    static Mesh GemMesh()
    {
        if (gemMesh != null) return gemMesh;
        var v = new[]
        {
            new Vector3(0, 0.5f, 0), new Vector3(0, -0.5f, 0),
            new Vector3(0.5f, 0.12f, 0), new Vector3(-0.5f, 0.12f, 0), new Vector3(0, 0.12f, 0.5f), new Vector3(0, 0.12f, -0.5f),
        };
        int[] f = { 0, 2, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2, 1, 4, 2, 1, 3, 4, 1, 5, 3, 1, 2, 5 };
        return gemMesh = Flat("Loot Gem", v, f);
    }

    /// A metal bar: a box that gets narrower to the top.
    public static Mesh IngotMesh()
    {
        if (ingotMesh != null) return ingotMesh;
        const float t = 0.33f, u = 0.3f;
        var v = new[]
        {
            new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, -0.5f, -0.5f), new Vector3(0.5f, -0.5f, 0.5f), new Vector3(-0.5f, -0.5f, 0.5f),
            new Vector3(-t, 0.5f, -u), new Vector3(t, 0.5f, -u), new Vector3(t, 0.5f, u), new Vector3(-t, 0.5f, u),
        };
        int[] f = { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7 };
        return ingotMesh = Flat("Loot Ingot", v, f);
    }

    /// Flat-shaded mesh from a convex shape around the origin (every face gets its own corners, facing out).
    static Mesh Flat(string name, Vector3[] v, int[] f)
    {
        var verts = new Vector3[f.Length];
        var tris = new int[f.Length];
        for (int i = 0; i < f.Length; i += 3)
        {
            Vector3 a = v[f[i]], b = v[f[i + 1]], c = v[f[i + 2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) { var x = b; b = c; c = x; }
            verts[i] = a; verts[i + 1] = b; verts[i + 2] = c;
            tris[i] = i; tris[i + 1] = i + 1; tris[i + 2] = i + 2;
        }
        var mesh = new Mesh { name = name, vertices = verts, triangles = tris };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}

/// "+3 CRYSTALS" over the player's head when loot pieces arrive. Pieces that arrive close together add up in
/// one text instead of a text each.
public class LootGainText : MonoBehaviour
{
    static readonly Dictionary<ResourceKind, LootGainText> live = new Dictionary<ResourceKind, LootGainText>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live.Clear(); }

    /// Off = no text, only the HUD counter counts up.
    public static bool Show = true;
    const float Hold = 0.9f, FadeTime = 0.3f, Height = 2.55f;

    ResourceKind kind;
    TextMeshPro text;
    int total;
    float age, pop, lift;

    public static void Add(ResourceKind kind, int amount)
    {
        if (!Show || amount <= 0 || PlayerHealth.Instance == null) return;
        if (!live.TryGetValue(kind, out var g) || g == null)
        {
            var go = new GameObject("Loot Gain (" + kind + ")");
            var t = go.AddComponent<TextMeshPro>();
            t.fontSize = 5.5f;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.color = Color.Lerp(LootPiece.ColorOf(kind), Color.white, 0.35f);
            UIKit.Outlined(t);
            t.rectTransform.sizeDelta = new Vector2(6f, 2f);
            t.sortingOrder = 21;
            g = go.AddComponent<LootGainText>();
            g.kind = kind;
            g.text = t;
            live[kind] = g;
            g.Place();
        }
        g.total += amount;
        g.age = 0f;
        g.pop = 1f;
        g.text.alpha = 1f;
        g.text.text = "+" + g.total + " " + Economy.Name(kind);
    }

    void LateUpdate()
    {
        age += Time.deltaTime;
        if (age >= Hold + FadeTime || PlayerHealth.Instance == null)
        {
            if (live.TryGetValue(kind, out var g) && g == this) live.Remove(kind);
            Destroy(gameObject);
            return;
        }
        pop = Mathf.MoveTowards(pop, 0f, Time.deltaTime * 7f);
        transform.localScale = Vector3.one * (1f + 0.3f * pop);
        if (age > Hold) text.alpha = 1f - (age - Hold) / FadeTime;
        Place();
    }

    void Place()
    {
        // one line per kind, stacked over the player's head
        int row = 0;
        foreach (var kv in live) if (kv.Value != null && kv.Value != this && (int)kv.Key < (int)kind) row++;
        // over the bars for air and sand, if they are there
        float bars = 0f;
        if (AirSupply.Instance != null && AirSupply.Instance.BarShown) bars += 0.5f;
        if (SandHUD.BarShown) bars += 0.55f;
        lift = Mathf.MoveTowards(lift, bars, Time.deltaTime * 3f);
        if (age <= Time.deltaTime) lift = bars;
        transform.position = PlayerHealth.Instance.transform.position + Vector3.up * (Height + lift + row * 0.5f + Mathf.Min(age, Hold) * 0.25f);
        var cam = Camera.main;
        if (cam != null) transform.rotation = cam.transform.rotation;
    }
}
