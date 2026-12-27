using System.Collections;
using UnityEngine;

/// Keeps a base in the dark until it is found: its own sight (FogRevealer) is off, it is not on the minimap and (with
/// Hide Until Found) it is not drawn at all, so it can't be made out on the horizon during the landing either.
/// Found = Reveal() is called (the tutorial does that with a camera shot after the pump breaks), or the player
/// walks up to it. Then the light spreads out from the base: the sight grows to its full radius with a ring wave
/// and a sparkle.
public class BaseDiscovery : MonoBehaviour
{
    [Tooltip("The base's own sight. Off until the base is found")]
    public FogRevealer sight;
    [Tooltip("Sight radius once found (m)")]
    public float radius = 11f;
    [Tooltip("The player finds it by walking this close (m). 0 = only Reveal()")]
    public float discoverDistance = 8f;
    public float growTime = 1.1f;
    public Color waveColor = new Color(0.45f, 0.9f, 1f);
    public string foundToast = "BASE FOUND";
    [Tooltip("Not drawn at all until it is found (else only the dark hides it)")]
    public bool hideUntilFound = true;
    [Tooltip("Relays: stays undiscovered until the player gets there, also when no tutorial runs")]
    public bool mustBeFound;

    public bool Discovered { get; private set; }

    Transform player;

    /// Is this base on the minimap / lit? (Bases without this component always are.)
    public static bool Known(Component homeBase)
    {
        if (homeBase == null) return false;
        var d = homeBase.GetComponent<BaseDiscovery>();
        return d == null || d.Discovered;
    }

    void Awake()
    {
        if (sight == null) sight = GetComponent<FogRevealer>();
        if (sight != null) sight.enabled = false;
        if (hideUntilFound) Show(false);
    }

    // forceRenderingOff: never fights with scripts that switch renderers on and off
    void Show(bool on)
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on;
        foreach (var c in GetComponentsInChildren<Canvas>(true)) c.enabled = on;
    }

    /// The camera shows it to him from afar: from now on it is drawn, but it stays dark, off the minimap and "not found"
    /// until he walks up to it.
    public void Glimpse() { if (!Discovered && hideUntilFound) Show(true); }

    void Start()
    {
        if (!Discovered && hideUntilFound) Show(false);   // once more: parts that the others made meanwhile (the letters of its sign)
        // no tutorial running (skipped, a later start): the base is known from the beginning
        if (!TutorialFlow.Running && !Discovered && !mustBeFound)
        {
            Discovered = true;
            if (hideUntilFound) Show(true);
            if (sight != null) { sight.radius = radius; sight.enabled = true; }
        }
    }

    void Update()
    {
        if (Discovered || discoverDistance <= 0f) return;
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        if (UIState.Cinematic) return;
        Vector3 d = player.position - transform.position; d.y = 0f;
        if (d.magnitude <= discoverDistance) Reveal(true);
    }

    /// The light spreads out from the base. toast = show "BASE FOUND".
    public Coroutine Reveal(bool toast = false)
    {
        if (Discovered) return null;
        Discovered = true;
        if (hideUntilFound) Show(true);
        if (toast && !string.IsNullOrEmpty(foundToast)) GameToast.Show(foundToast, waveColor);
        return StartCoroutine(Grow());
    }

    IEnumerator Grow()
    {
        if (sight != null) { sight.radius = 0.1f; sight.enabled = true; }
        var wave = Wave();
        OutpostFX.Sparkle(transform.position + Vector3.up * 0.5f, waveColor, 2.5f, 40);
        OutpostFX.Puff(transform.position + Vector3.up * 0.4f, 2f, Color.Lerp(waveColor, Color.white, 0.5f), 14);
        CameraShake.Kick(0.15f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, growTime))
        {
            float e = 1f - (1f - t) * (1f - t);
            if (sight != null) sight.radius = Mathf.Lerp(0.1f, radius, e);
            DrawWave(wave, Mathf.Lerp(0.5f, radius + 1.5f, e), 1f - t);
            yield return null;
        }
        if (sight != null) sight.radius = radius;
        if (wave != null) Destroy(wave.gameObject);
    }

    LineRenderer Wave()
    {
        var go = new GameObject("Discovery Wave");
        go.transform.SetParent(transform, false);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = Resources.Load<Material>("FX/ParticleSolid");
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 64;
        lr.alignment = LineAlignment.TransformZ;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    void DrawWave(LineRenderer lr, float r, float alpha)
    {
        if (lr == null) return;
        Vector3 c = transform.position;
        for (int i = 0; i < 64; i++)
        {
            float a = i * Mathf.PI * 2f / 64f;
            var p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            p.y = GroundUtil.Height(p, c.y) + 0.1f;
            lr.SetPosition(i, p);
        }
        Color col = waveColor; col.a = alpha;
        lr.startColor = lr.endColor = col;
        lr.widthMultiplier = Mathf.Lerp(0.15f, 0.45f, alpha);
    }
}
