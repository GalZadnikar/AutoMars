using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// THE SMELTER - melts scrap into metal, the material the better tools, weapons and the rover are made of.
/// Stand in the ring next to the hopper: the scrap from your bag flies in, piece by piece. The furnace works through it
/// by itself (Scrap Per Metal, Seconds Per Metal), so you can go on farming meanwhile; the bars wait on the pad until
/// you walk over it. It is a building of its own: OutpostSite (kind Building) buries and repairs it.
/// Model and parts: Tools > AutoMars > Progression > Build Smelter Prefab.
public class Smelter : MonoBehaviour
{
    public static Smelter Instance { get; private set; }
    /// Bars picked up by the player.
    public static event Action<int> Taken;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Taken = null; }

    [Header("Recipe")]
    public int scrapPerMetal = 3;
    public float secondsPerMetal = 1.8f;
    [Tooltip("Scrap it can hold")]
    public int capacity = 60;
    [Tooltip("Bars that fit on the pad; the furnace waits when it is full")]
    public int padRows = 3, padColumns = 3, padLayers = 3;

    [Header("Places")]
    [Tooltip("The player stands here to hand over scrap")]
    public Transform input;
    public float inputRadius = 1.15f;
    [Tooltip("Pieces per second that fly from the bag into the hopper")]
    public float scrapPerSecond = 13f;
    public Transform hopper;
    [Tooltip("Bars come out here ...")]
    public Transform mouth;
    [Tooltip("... and land on the pad")]
    public Transform pad;
    public float collectRadius = 1.55f;
    public Vector3 barSize = new Vector3(0.52f, 0.2f, 0.28f);
    public Vector3 barSpacing = new Vector3(0.6f, 0.2f, 0.36f);
    public Transform smokePoint;

    [Header("Look")]
    [Tooltip("Glow with the fire")]
    public Renderer[] glows;
    [Tooltip("Shakes while it works")]
    public Transform body;
    public Color inputColor = new Color(0.72f, 0.8f, 0.88f);
    public Color padColor = new Color(0.55f, 1f, 0.5f);
    public Color glowIdle = new Color(0.3f, 0.12f, 0.05f), glowWork = new Color(1f, 0.55f, 0.12f);

    /// Scrap waiting in the hopper.
    public int Held { get; private set; }
    /// Bars made since the start.
    public int Made { get; private set; }
    public int OnPad => bars.Count;
    public bool Working { get; private set; }
    /// Metal that will come out of what is in it now (pad included).
    public int Coming => bars.Count + flying.Count + Held / Mathf.Max(1, scrapPerMetal);

    class Bar { public Transform t; public Vector3 from, to; public float k; public bool toPlayer; }
    readonly List<Bar> bars = new List<Bar>(), flying = new List<Bar>();
    readonly Stack<Transform> pool = new Stack<Transform>();
    Transform player;
    TextMeshPro sign, word;
    LineRenderer inRing, inFill, padRing;
    ParticleSystem smoke;
    float workT, payT, takeT, heat, warnT;
    Vector3 bodyScale = Vector3.one;
    static Material barMat;
    int shown = int.MinValue;

    int PadRoom => padRows * padColumns * padLayers;

    void Awake() { if (body != null) bodyScale = body.localScale; }
    void OnEnable() { Instance = this; }
    void OnDisable() { if (Instance == this) Instance = null; if (body != null) body.localScale = bodyScale; }

    void Start()
    {
        inRing = Ring("Input Ring", input, inputRadius, inputColor, 0.09f);
        inFill = Ring("Input Fill", input, inputRadius, new Color(1f, 0.84f, 0.29f), 0.2f);
        inFill.loop = false;
        padRing = Ring("Pad Ring", pad, collectRadius, padColor, 0.09f);
        sign = Text("Sign", input, 3.4f, Vector3.up * 2.25f, true);
        word = Text("Word", input, 3.6f, Vector3.up * 0.09f, false);
        word.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        word.text = "SCRAP";
        word.color = new Color(inputColor.r, inputColor.g, inputColor.b, 0.75f);
        MakeSmoke();
        Heat(0f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        bool free = !UIState.Cinematic && !UIState.ModalOpen && !PlayerHealth.KnockedOut && !Monowheel.Riding && !PipeRider.Riding;

        TakeScrap(dt, free);
        Work(dt);
        MoveBars(dt);
        GiveMetal(dt, free);
        Look(dt);
    }

    // ------------------------------------------------------------------ scrap in

    void TakeScrap(float dt, bool free)
    {
        warnT -= dt;
        bool inside = free && input != null && Flat(player.position - input.position) <= inputRadius;
        inRing.widthMultiplier = inside ? 0.13f : 0.09f;
        if (!inside) { payT = 0f; return; }
        var eco = Economy.Instance;
        if (eco == null) return;
        if (eco.scrap <= 0 || Held >= capacity)
        {
            if (warnT <= 0f && Held == 0 && !Working && OnPad == 0) GameToast.Show("SMASH SCRAP WITH THE PICKAXE FIRST", inputColor);
            warnT = 4f;
            return;
        }
        payT += dt * scrapPerSecond;
        while (payT >= 1f && Held < capacity && eco.TrySpend(ResourceKind.Scrap, 1))
        {
            payT -= 1f;
            Held++;
            warnT = 4f;
            ThrowIn();
        }
    }

    // a bit of scrap flies from the bag into the hopper
    void ThrowIn()
    {
        var look = LootPiece.MakeLook(ResourceKind.Scrap, 0.26f, null, default, false);
        look.name = "Scrap";
        look.transform.position = player.position + Vector3.up * 1.2f;
        var f = look.AddComponent<TossedBit>();
        f.Go(hopper != null ? hopper.position : transform.position + Vector3.up * 2f, 0.38f, 1.1f, inputColor);
    }

    // ------------------------------------------------------------------ the furnace

    void Work(float dt)
    {
        Working = Held >= scrapPerMetal && bars.Count + flying.Count < PadRoom;
        heat = Mathf.MoveTowards(heat, Working ? 1f : 0f, dt * (Working ? 1.6f : 0.5f));
        if (!Working) { workT = 0f; return; }
        workT += dt;
        if (workT < secondsPerMetal) return;
        workT -= secondsPerMetal;
        Held -= scrapPerMetal;
        Made++;
        var b = new Bar { t = NewBar(), from = mouth != null ? mouth.position : transform.position + Vector3.up, k = 0f };
        b.to = Slot(bars.Count + flying.Count);
        b.t.position = b.from;
        flying.Add(b);
        CombatFX.Hit(b.from, (pad != null ? pad.position - b.from : Vector3.back).normalized + Vector3.up, new Color(1f, 0.7f, 0.25f), 0.9f);
    }

    Vector3 Slot(int i)
    {
        int per = padRows * padColumns, layer = i / per, n = i % per;
        int c = n % padColumns, r = n / padColumns;
        var local = new Vector3((c - (padColumns - 1) * 0.5f) * barSpacing.x, 0.12f + (layer + 0.5f) * barSpacing.y, (r - (padRows - 1) * 0.5f) * barSpacing.z);
        return pad != null ? pad.TransformPoint(local) : transform.position + local;
    }

    void MoveBars(float dt)
    {
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            var b = flying[i];
            b.k += dt / (b.toPlayer ? 0.28f : 0.55f);
            float k = Mathf.Clamp01(b.k);
            Vector3 to = b.toPlayer ? player.position + Vector3.up : b.to;
            Vector3 p = Vector3.Lerp(b.from, to, b.toPlayer ? k * k : k);
            p.y += Mathf.Sin(k * Mathf.PI) * (b.toPlayer ? 0.5f : 0.8f);
            b.t.position = p;
            b.t.Rotate(dt * 420f * (1f - k), dt * 260f * (1f - k), 0f, Space.Self);
            if (b.toPlayer) b.t.localScale = barSize * Mathf.Lerp(1f, 0.5f, k);
            if (k < 1f) continue;
            flying.RemoveAt(i);
            if (b.toPlayer)
            {
                b.t.gameObject.SetActive(false);
                pool.Push(b.t);
                if (Economy.Instance != null) Economy.Instance.Add(ResourceKind.Metal, 1);
                LootGainText.Add(ResourceKind.Metal, 1);
                Taken?.Invoke(1);
            }
            else
            {
                b.t.position = b.to;
                b.t.rotation = pad != null ? pad.rotation : Quaternion.identity;
                bars.Add(b);
                OutpostFX.Puff(b.to, 0.35f, new Color(1f, 1f, 1f, 0.6f), 3);
            }
        }
    }

    void GiveMetal(float dt, bool free)
    {
        takeT -= dt;
        if (!free || pad == null || bars.Count == 0 || takeT > 0f || Flat(player.position - pad.position) > collectRadius) return;
        takeT = 0.07f;
        var b = bars[bars.Count - 1];
        bars.RemoveAt(bars.Count - 1);
        b.toPlayer = true;
        b.from = b.t.position;
        b.k = 0f;
        flying.Add(b);
    }

    Transform NewBar()
    {
        Transform t;
        if (pool.Count > 0) t = pool.Pop();
        else
        {
            var go = new GameObject("Metal Bar");
            go.transform.SetParent(transform, true);
            go.AddComponent<MeshFilter>().sharedMesh = LootPiece.IngotMesh();
            if (barMat == null)
            {
                barMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Metal Bar" };
                barMat.SetColor("_BaseColor", LootPiece.ColorOf(ResourceKind.Metal));
                barMat.SetFloat("_Smoothness", 0.65f);
                barMat.enableInstancing = true;
            }
            go.AddComponent<MeshRenderer>().sharedMaterial = barMat;
            t = go.transform;
        }
        t.gameObject.SetActive(true);
        t.localScale = barSize;
        t.rotation = pad != null ? pad.rotation : Quaternion.identity;
        return t;
    }

    // ------------------------------------------------------------------ looks

    void Look(float dt)
    {
        Heat(heat);
        if (body != null)
        {
            float s = heat * 0.02f * Mathf.Sin(Time.time * 31f);
            body.localScale = new Vector3(bodyScale.x * (1f + s), bodyScale.y * (1f - s), bodyScale.z * (1f + s));
        }
        if (smoke != null) { var em = smoke.emission; em.rateOverTime = 9f * heat; }

        float done = Working ? Mathf.Clamp01(workT / secondsPerMetal) : 0f;
        Arc(inFill, input, inputRadius, done);
        bool near = Flat(player.position - transform.position) < 13f && !UIState.Cinematic;
        if (sign.gameObject.activeSelf != near) sign.gameObject.SetActive(near);
        if (near)
        {
            int sig = Held * 1000 + bars.Count;
            if (sig != shown)
            {
                shown = sig;
                sign.text = Held > 0 ? Held + " SCRAP" + "\n<size=75%><color=#C7E0F7>" + (Held / scrapPerMetal) + " METAL</color></size>"
                                     : "<size=80%>" + scrapPerMetal + " SCRAP = 1 METAL</size>";
            }
            var cam = Camera.main;
            if (cam != null) sign.transform.rotation = cam.transform.rotation;
        }
        float pulse = 0.55f + 0.35f * Mathf.Sin(Time.time * 4f);
        padRing.enabled = bars.Count > 0;
        Color c = padColor; c.a = pulse;
        padRing.startColor = padRing.endColor = c;
    }

    void Heat(float k)
    {
        if (glows == null) return;
        float flick = 1f + 0.12f * Mathf.Sin(Time.time * 17f) * k;
        foreach (var g in glows) MissionLook.Lamp(g, Color.Lerp(glowIdle, glowWork, k) * flick, 2.2f * k);
    }

    LineRenderer Ring(string ringName, Transform at, float r, Color c, float width)
    {
        const int N = 40;
        var go = new GameObject(ringName);
        go.transform.SetParent(transform, false);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = Resources.Load<Material>("FX/ParticleSolid");
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = N;
        lr.widthMultiplier = width;
        lr.alignment = LineAlignment.TransformZ;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        c.a = 0.85f;
        lr.startColor = lr.endColor = c;
        if (at != null) for (int i = 0; i < N; i++) lr.SetPosition(i, OnRing(at.position, r, i / (float)N));
        return lr;
    }

    static Vector3 OnRing(Vector3 c, float r, float u)
    {
        float a = Mathf.PI * 0.5f - u * Mathf.PI * 2f;
        var p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        p.y = Mathf.Max(GroundUtil.Height(p, c.y), c.y - 0.1f) + 0.08f;
        return p;
    }

    void Arc(LineRenderer lr, Transform at, float r, float k)
    {
        lr.enabled = k > 0.02f && at != null;
        if (!lr.enabled) return;
        int n = Mathf.Max(2, Mathf.CeilToInt(40 * k) + 1);
        lr.positionCount = n;
        for (int i = 0; i < n; i++) lr.SetPosition(i, OnRing(at.position, r, k * i / (n - 1f)));
    }

    TextMeshPro Text(string textName, Transform at, float size, Vector3 up, bool outline)
    {
        var go = new GameObject(textName);
        go.transform.SetParent(transform, false);
        go.transform.position = (at != null ? at.position : transform.position) + up;
        var t = go.AddComponent<TextMeshPro>();
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.rectTransform.sizeDelta = new Vector2(8f, 2f);
        if (outline) { UIKit.Outlined(t); t.sortingOrder = 15; }
        return t;
    }

    void MakeSmoke()
    {
        if (smokePoint == null) return;
        var go = new GameObject("Smoke");
        go.transform.SetParent(smokePoint, false);
        smoke = go.AddComponent<ParticleSystem>();
        smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = smoke.main;
        m.loop = true;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        m.startColor = new Color(0.42f, 0.4f, 0.42f, 0.55f);
        m.gravityModifier = -0.05f;
        m.maxParticles = 40;
        var em = smoke.emission; em.rateOverTime = 0f;
        var sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 9f; sh.radius = 0.12f;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        var sz = smoke.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.7f)));
        var col = smoke.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = Resources.Load<Material>("FX/ParticleSoft");
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        smoke.Play();
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = inputColor;
        if (input != null) Gizmos.DrawWireSphere(input.position, inputRadius);
        Gizmos.color = padColor;
        if (pad != null) Gizmos.DrawWireSphere(pad.position, collectRadius);
    }
}

/// A small thing that flies in an arc to a place and is gone.
public class TossedBit : MonoBehaviour
{
    Vector3 from, to, axis;
    float t, time, height;
    Color spark;

    public void Go(Vector3 target, float seconds, float arc, Color sparkColor)
    {
        from = transform.position;
        to = target;
        time = Mathf.Max(0.05f, seconds);
        height = arc;
        spark = sparkColor;
        axis = UnityEngine.Random.onUnitSphere;
    }

    void Update()
    {
        t += Time.deltaTime / time;
        float k = Mathf.Clamp01(t);
        transform.position = Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * height;
        transform.Rotate(axis, 600f * Time.deltaTime, Space.World);
        if (k < 1f) return;
        CombatFX.Hit(to, Vector3.up, spark, 0.4f);
        Destroy(gameObject);
    }
}
