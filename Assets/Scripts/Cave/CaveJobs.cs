using System.Collections.Generic;
using UnityEngine;

/// The job in the cave: the power core lies under an energy shield that hangs on a few POWER NODES (big crystals spread
/// over the cave). Smash them with the pickaxe; every node that breaks lets monsters out of the burrows. With the last
/// one the shield goes down and the core can be taken; then it is CaveWaves' turn (the escape).
/// While a node is left, the trail points at the nearest one and they are marked on the map.
public class CaveJobs : MonoBehaviour
{
    public static CaveJobs Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; before.Clear(); }

    // nodes that he broke on an earlier visit (knocked out in the cave: he does not have to start all over)
    static readonly HashSet<string> before = new HashSet<string>();

    public CaveDiamond core;
    [Tooltip("The crystals to smash")]
    public List<MeleeTarget> nodes = new List<MeleeTarget>();
    [Tooltip("The bubble over the core (gone with the last node)")]
    public Transform shield;
    public Color beamColor = new Color(0.45f, 0.85f, 1f);
    [Tooltip("What comes out when a node breaks")]
    public GameObject guard;
    public int guardsPerNode = 3;
    [Tooltip("The energy of a broken node heals him by this share of his health")]
    [Range(0f, 1f)] public float healPerNode = 0.25f;
    public string nodeGoal = "SMASH THE POWER NODES";
    public string coreGoal = "TAKE THE POWER CORE";
    public string emptyGoal = "MINE CRYSTALS AND LEAVE";
    [Tooltip("The rover's part this cave holds: once the player has it, the core is not here again")]
    public string roverPart = "POWER CORE";

    public int Total { get; private set; }
    public int Broken { get; private set; }
    bool taken;

    readonly List<LineRenderer> beams = new List<LineRenderer>();
    readonly List<Minimap.Pin> pins = new List<Minimap.Pin>();
    Vector3 shieldScale;
    Transform pointed;
    float down = -1f;

    /// The line for the goal on the cave's HUD.
    public string Goal => taken ? emptyGoal : Broken < Total ? nodeGoal : coreGoal;
    /// He is still at the nodes (the goal card counts them).
    public bool Counting => !taken && Broken < Total;

    void Awake()
    {
        Instance = this;
        var r = RoverProject.Instance;
        taken = r != null && r.Has(r.IndexOf(roverPart));
        if (shield != null) shieldScale = shield.localScale;
    }

    void Start()
    {
        nodes.RemoveAll(n => n == null);
        if (taken)
        {
            // he was here before: no core, the nodes are dark and only give what is in them
            if (core != null) core.gameObject.SetActive(false);
            if (shield != null) shield.gameObject.SetActive(false);
            return;
        }
        Total = nodes.Count;
        foreach (var n in nodes.ToArray())
            if (before.Contains(n.name)) { n.gameObject.SetActive(false); nodes.Remove(n); Broken++; }
        if (core != null) core.locked = Broken < Total;
        if (Broken >= Total && shield != null) shield.gameObject.SetActive(false);
        MeleeTarget.Smashed += OnSmashed;
        foreach (var n in nodes)
        {
            beams.Add(Beam(n.transform));
            var pin = new Minimap.Pin { target = n.transform, color = beamColor, size = 26f, pinToEdge = true };
            pins.Add(pin);
            Minimap.Pins.Add(pin);
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        MeleeTarget.Smashed -= OnSmashed;
        foreach (var p in pins) Minimap.Pins.Remove(p);
    }

    void OnSmashed(MeleeTarget t)
    {
        int i = nodes.IndexOf(t);
        if (i < 0) return;
        Broken++;
        before.Add(t.name);
        if (i < beams.Count && beams[i] != null) Destroy(beams[i].gameObject);
        if (i < pins.Count) Minimap.Pins.Remove(pins[i]);
        CombatFX.Explode(t.transform.position + Vector3.up * 0.8f, 1.8f, beamColor);
        CameraShake.Kick(0.6f, null, 0.5f);
        GameToast.Show("NODE " + Broken + "/" + Total + " DOWN", beamColor);
        var ph = PlayerHealth.Instance;
        if (ph != null && healPerNode > 0f && !PlayerHealth.KnockedOut)
        {
            ph.Health.Heal(ph.Health.maxHP * healPerNode);
            OutpostFX.Sparkle(ph.transform.position + Vector3.up * 0.4f, beamColor, 0.9f, 26);
        }
        for (int k = 0; k < guardsPerNode; k++)
        {
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(4f, 7f);
            Vector3 p = t.transform.position + new Vector3(r.x, 0f, r.y);
            for (int tries = 0; tries < 8 && !WalkMap.IsFree(p); tries++) { r = Random.insideUnitCircle.normalized * Random.Range(3f, 7f); p = t.transform.position + new Vector3(r.x, 0f, r.y); }
            var h = AttackDirector.SpawnHunter(guard, p);
            if (h != null && h.gameObject.scene != gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(h.gameObject, gameObject.scene);
        }
        if (Broken < Total) return;
        down = 0f;
        if (core != null) core.locked = false;
        CinematicOverlay.Caption("THE SHIELD IS DOWN!", beamColor, 2f);
    }

    void Update()
    {
        if (taken || !CaveTrip.InCave) return;
        float t = Time.time;
        // beams from the nodes to the shield
        for (int i = 0; i < beams.Count; i++)
        {
            var b = beams[i];
            if (b == null || i >= nodes.Count || nodes[i] == null) continue;
            Vector3 a = nodes[i].transform.position + Vector3.up * 1.4f, c = (core != null ? core.transform.position : transform.position) + Vector3.up * 1.6f;
            for (int k = 0; k < b.positionCount; k++)
            {
                float u = k / (b.positionCount - 1f);
                Vector3 p = Vector3.Lerp(a, c, u);
                float w = Mathf.Sin(u * Mathf.PI);
                p += new Vector3(Mathf.PerlinNoise(t * 3f + i * 7f, u * 6f) - 0.5f, Mathf.PerlinNoise(u * 6f, t * 3f + i * 3f) - 0.5f, Mathf.PerlinNoise(t * 2f, u * 5f + i) - 0.5f) * (0.9f * w);
                b.SetPosition(k, p);
            }
            b.widthMultiplier = 0.1f + 0.05f * Mathf.Sin(t * 9f + i);
        }
        if (shield != null)
        {
            if (down >= 0f)
            {
                down += Time.deltaTime / 0.5f;
                shield.localScale = shieldScale * Mathf.Lerp(1f, 1.6f, down);
                if (down >= 1f) shield.gameObject.SetActive(false);
            }
            else shield.localScale = shieldScale * (1f + 0.03f * Mathf.Sin(t * 2.5f));
        }

        // the trail: to the nearest node, then to the core
        if (CaveWaves.Instance != null && CaveWaves.Instance.Current == CaveWaves.Phase.Escape) return;
        Transform want = null;
        var ph = PlayerHealth.Instance;
        if (Broken < Total && ph != null)
        {
            float best = float.MaxValue;
            foreach (var n in nodes)
            {
                if (n == null || !n.Alive) continue;
                float d = (n.transform.position - ph.transform.position).sqrMagnitude;
                if (d < best) { best = d; want = n.transform; }
            }
        }
        else if (core != null && !CaveTrip.HasDiamond) want = core.transform;
        if (want != pointed) { pointed = want; if (want != null) GuideArrow.Override(want, 2f); }
    }

    /// Debug: every node breaks.
    public void BreakAll()
    {
        foreach (var n in nodes.ToArray()) if (n != null && n.Alive) n.HP.Kill();
    }

    LineRenderer Beam(Transform node)
    {
        var go = new GameObject("Power Beam");
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = Resources.Load<Material>("FX/ParticleSoft");
        lr.useWorldSpace = true;
        lr.positionCount = 18;
        lr.widthMultiplier = 0.12f;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Color a = beamColor; a.a = 0.95f;
        lr.startColor = a; lr.endColor = Color.Lerp(a, Color.white, 0.5f);
        return lr;
    }
}
