using System;
using System.Collections.Generic;
using UnityEngine;

/// A ROCK FULL OF CRYSTALS - what the pickaxe is for. Glowing cracks in the stone, crystals growing out of it, light on the
/// ground around it and now and then a glint, so nobody takes it for one of the rocks that only stand around.
/// The outer crystals break off first, then the middle ones, the big ones last; what falls out is picked up as pieces.
/// Sits next to a MeleeTarget (HP, the hit, the level it needs) on the prefabs "Stone" (teal) and "Stone Lv 2" (pink,
/// pickaxe level 2). Made by Tools > AutoMars > Progression > Rebuild Crystal Rocks.
[DefaultExecutionOrder(-40)]   // the shape has to be there before MeleeTarget and LootDrop look at it
[RequireComponent(typeof(MeleeTarget))]
public class CrystalRock : MonoBehaviour
{
    public static readonly List<CrystalRock> All = new List<CrystalRock>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    [Serializable]
    public class Look
    {
        [Tooltip("The stone, the crystals that break off first, second, and the ones that stay to the end")]
        public Mesh rock, first, second, core;
        [Tooltip("Ends of the crystals: the stars twinkle there")]
        public Vector3[] tips;
        public Vector3 firstAt, secondAt, coreAt;
        [Tooltip("How high it is (m)")]
        public float height = 1.5f;
    }

    [Header("Colour")]
    [Tooltip("Material Resources/World/Crystal <this>")]
    public string colour = "Teal";
    public new Color light = new Color(0.35f, 1f, 0.92f);

    [Header("Shapes (one of them is picked for every rock)")]
    public Look[] looks;
    public MeshFilter rock, first, second, core;

    [Header("When it is hit")]
    [Tooltip("HP left (share) when the outer / the middle crystals break off")]
    [Range(0f, 1f)] public float firstAt = 0.7f, secondAt = 0.36f;

    [Header("Light on the ground")]
    [Tooltip("How far the light reaches (m, 0 = none)")]
    public float glowRadius = 1.9f;
    public Material glowMaterial;

    public MeleeTarget Target => melee;
    public bool Alive => melee != null && melee.Alive;
    /// Nobody has hit it yet.
    public bool Whole => hp != null && hp.IsFull;
    /// Top of the crystals (world metres above its foot).
    public float Height => (look != null ? look.height : 1.5f) * transform.lossyScale.y;

    Health hp;
    MeleeTarget melee;
    Look look;
    GameObject glow;
    Mesh glowMesh;
    int broken;
    float grow = 1f, starT;

    void Awake()
    {
        hp = GetComponent<Health>();
        melee = GetComponent<MeleeTarget>();
        if (looks != null && looks.Length > 0)
        {
            look = looks[UnityEngine.Random.Range(0, looks.Length)];
            Set(rock, look.rock); Set(first, look.first); Set(second, look.second); Set(core, look.core);
        }
        hp.OnDamaged += OnDamaged;
        hp.OnDied += OnDied;
        hp.OnHealed += OnHealed;
        starT = UnityEngine.Random.Range(0.3f, 3f);
    }

    static void Set(MeshFilter f, Mesh m)
    {
        if (f == null) return;
        f.sharedMesh = m;
        f.gameObject.SetActive(m != null);
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        if (glowRadius > 0.1f && glowMaterial != null) MakeGlow();
        // one that grows back while he is playing comes out of the ground
        if (Time.timeSinceLevelLoad > 4f) { grow = 0f; Grow(0f); }
    }

    void OnDestroy()
    {
        if (glowMesh != null) Destroy(glowMesh);
        if (hp == null) return;
        hp.OnDamaged -= OnDamaged;
        hp.OnDied -= OnDied;
        hp.OnHealed -= OnHealed;
    }

    void Update()
    {
        if (grow < 1f) { grow = Mathf.Min(1f, grow + Time.deltaTime / 0.9f); Grow(grow); }
        starT -= Time.deltaTime;
        if (starT > 0f) return;
        starT = UnityEngine.Random.Range(1.3f, 3.2f);
        var ph = PlayerHealth.Instance;
        if (ph == null || !Alive || look == null || look.tips == null || look.tips.Length == 0 || rock == null) return;
        if ((ph.transform.position - transform.position).sqrMagnitude > 15f * 15f) return;
        // (the tips are listed from the core outwards: the ones that broke off are at the end)
        int n = broken == 0 ? look.tips.Length : broken == 1 ? Mathf.Max(1, look.tips.Length * 2 / 3) : 1;
        CrystalFX.Twinkle(rock.transform.TransformPoint(look.tips[UnityEngine.Random.Range(0, n)]), light, UnityEngine.Random.Range(0.55f, 0.95f));
    }

    /// The crystals shoot up one group after the other, a little too far, and settle.
    void Grow(float k)
    {
        Scale(core, k * 1.5f);
        Scale(second, k * 1.5f - 0.25f);
        Scale(first, k * 1.5f - 0.5f);
        if (rock != null)
        {
            float r = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 2.4f));
            rock.transform.localScale = new Vector3(Mathf.Lerp(0.7f, 1f, r), r, Mathf.Lerp(0.7f, 1f, r));
        }
        if (glow != null) glow.SetActive(k > 0.4f);
    }

    static void Scale(MeshFilter f, float k)
    {
        if (f == null) return;
        k = Mathf.Clamp01(k);
        float s = k >= 1f ? 1f : 1f + 2.4f * Mathf.Pow(k - 1f, 3f) + 1.4f * Mathf.Pow(k - 1f, 2f);
        f.transform.localScale = Vector3.one * Mathf.Max(0.001f, s);
    }

    // ------------------------------------------------------------------ hits

    void OnDamaged(float amount, GameObject source)
    {
        if (look == null || hp.IsDead) return;
        float f = hp.Fraction;
        if (broken == 0 && f <= firstAt) { broken = 1; Off(first, look.firstAt, 9); }
        if (broken == 1 && f <= secondAt) { broken = 2; Off(second, look.secondAt, 12); }
        else CrystalFX.Burst(World(look.coreAt), Vector3.up, colour, light, 0.6f, 4);
    }

    void OnDied()
    {
        if (look != null) CrystalFX.Burst(World(look.coreAt), Vector3.up, colour, light, 1.15f, 22);
        if (glow != null) glow.SetActive(false);
    }

    void OnHealed()
    {
        if (!hp.IsFull || look == null) return;
        broken = 0;
        Set(first, look.first); Set(second, look.second);
        if (glow != null) glow.SetActive(true);
        grow = 0f;
        Grow(0f);
    }

    void Off(MeshFilter part, Vector3 at, int n)
    {
        if (part == null || !part.gameObject.activeSelf) return;
        part.gameObject.SetActive(false);
        CrystalFX.Burst(World(at), Vector3.up, colour, light, 0.85f, n);
    }

    Vector3 World(Vector3 local) => rock != null ? rock.transform.TransformPoint(local) : transform.position + Vector3.up;

    // ------------------------------------------------------------------ light on the ground

    /// A round patch that follows the ground, bright in the middle and gone at the edge.
    void MakeGlow()
    {
        const int sides = 14;
        float[] rings = { 0.4f, 0.75f, 1f };
        var v = new Vector3[1 + sides * rings.Length];
        var c = new Color[v.Length];
        var t = new List<int>();
        Vector3 at = transform.position;
        Vector3 On(float x, float z)
        {
            var p = new Vector3(at.x + x, at.y, at.z + z);
            p.y = GroundUtil.Height(p, at.y) + 0.05f;
            return transform.InverseTransformPoint(p);
        }
        v[0] = On(0f, 0f); c[0] = Color.white;
        for (int r = 0; r < rings.Length; r++)
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, d = rings[r] * glowRadius;
                v[1 + r * sides + i] = On(Mathf.Cos(a) * d, Mathf.Sin(a) * d);
                c[1 + r * sides + i] = new Color(1f, 1f, 1f, r == 0 ? 0.8f : r == 1 ? 0.36f : 0f);
            }
        for (int i = 0; i < sides; i++)
        {
            int k = (i + 1) % sides;
            t.Add(0); t.Add(1 + k); t.Add(1 + i);
            for (int r = 0; r < rings.Length - 1; r++)
            {
                int a = 1 + r * sides + i, b = 1 + r * sides + k, e = a + sides, f = b + sides;
                t.Add(a); t.Add(b); t.Add(e); t.Add(b); t.Add(f); t.Add(e);
            }
        }
        glowMesh = new Mesh { name = "Crystal Glow", hideFlags = HideFlags.DontSave };
        glowMesh.vertices = v; glowMesh.colors = c; glowMesh.SetTriangles(t, 0);
        glowMesh.RecalculateBounds();
        glow = new GameObject("Glow");
        glow.transform.SetParent(transform, false);
        glow.AddComponent<MeshFilter>().sharedMesh = glowMesh;
        var mr = glow.AddComponent<MeshRenderer>();
        mr.sharedMaterial = glowMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }
}
