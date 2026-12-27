using System;
using System.Collections.Generic;
using UnityEngine;

/// LOOT DROP - "this gives 8 to 12 coins and, one time in four, a gem: some while you hit it, most when it breaks".
/// Every line of the list is one material: what, how many (from - to) and the chance that it drops at all.
/// Sits next to a Health (a rock, a chest, later an enemy). While it is being hit, pieces of loot pop out at
/// fixed HP points (with 3 stages: at 75 %, 50 % and 25 % HP), and whatever is left comes out in one big burst
/// when it is destroyed. The pieces (LootPiece) land around it and fly to the player when he is close.
///
/// A MeleeTarget with a Stone Yield adds this by itself, so every rock already works this way.
/// Put the component on by hand to give other things (coins, gems ...) or to change how it drops.
[DisallowMultipleComponent]
[RequireComponent(typeof(Health))]
public class LootDrop : MonoBehaviour
{
    [Serializable]
    public class Line
    {
        [Tooltip("Which material")]
        public ResourceKind kind = ResourceKind.Coins;
        [Tooltip("How many: from - to (the same number twice = always that many)")]
        public Vector2Int amount = new Vector2Int(3, 5);
        [Tooltip("Chance that this line drops at all (1 = always, 0.25 = one time in four)")]
        [Range(0f, 1f)] public float chance = 1f;
        [Tooltip("On = the pieces are small copies of this object's own model (rock chunks). Off = a built-in shape: coin, gem, stone chunk ...")]
        public bool ownModel;
        [Tooltip("Your own model for one piece (optional)")]
        public GameObject piecePrefab;

        /// What this life really holds (rolled from amount and chance), and how much of it is out already.
        [NonSerialized] public int rolled;
        [NonSerialized] public int given;
        [NonSerialized] public int[] perStage;
    }

    [Header("Loot")]
    [Tooltip("Everything it gives in total (a rock's Stone Yield is added to this by itself)")]
    public List<Line> loot = new List<Line>();

    [Header("When it drops")]
    [Tooltip("HP points where loot pops out while it is being hit. 3 = at 75 %, 50 % and 25 % HP. 0 = everything when it breaks")]
    [Range(0, 8)] public int stages = 3;
    [Tooltip("Share of the loot kept for the moment it breaks (0.5 = half). The rest is split over the stages")]
    [Range(0f, 1f)] public float breakShare = 0.5f;

    [Header("Pieces")]
    [Tooltip("At most this many pieces of one kind per drop (a bigger amount makes each piece worth more)")]
    [Min(1)] public int maxPieces = 8;
    [Tooltip("Size of one piece (m)")]
    public float pieceSize = 0.34f;
    [Tooltip("How far from the object's edge the pieces land (m): nearest, furthest")]
    public Vector2 scatter = new Vector2(0.5f, 1.5f);
    [Tooltip("How high they are tossed (m)")]
    public float tossHeight = 1.4f;
    [Tooltip("Seconds in the air")]
    public float tossTime = 0.42f;
    [Tooltip("The last burst flies this much further and higher")]
    public float breakBoost = 1.25f;

    [Header("Pick up")]
    [Tooltip("Seconds a piece lies on the ground before it may fly to the player")]
    public float groundTime = 0.35f;
    [Tooltip("The player pulls pieces in from this far (m). Further away they wait on the ground")]
    public float magnetRange = 8f;
    [Tooltip("Seconds a piece takes to fly into the player")]
    public float flyTime = 0.3f;
    [Tooltip("White circle on the ground under a lying piece")]
    public bool showRing = true;

    /// Loot still inside it (all kinds added up).
    public int Left
    {
        get
        {
            int n = 0;
            for (int i = 0; i < all.Count; i++) n += Mathf.Max(0, all[i].rolled - all[i].given);
            return n;
        }
    }

    readonly List<Line> runtime = new List<Line>();
    readonly List<Line> all = new List<Line>();
    readonly List<(Line line, int value)> batch = new List<(Line, int)>();
    Health hp;
    MeleeTarget melee;
    LootPiece.OwnLook own;
    float[] thresholds = new float[0];
    int next;
    bool planned, wasDead;

    void Awake()
    {
        hp = GetComponent<Health>();
        melee = GetComponent<MeleeTarget>();
        hp.OnDamaged += OnDamaged;
        hp.OnDied += OnDied;
        hp.OnHealed += OnHealed;

        // crystals: every piece is a small crystal in the colour of the rock
        var crystal = GetComponent<CrystalRock>();
        if (crystal != null) { own = new LootPiece.OwnLook { mesh = CrystalMesh.Piece(), mats = new[] { CrystalMesh.Mat(crystal.colour) }, scale = Vector3.one }; return; }

        // the object's own model, for pieces that are small copies of it (taken now, before any hit flash swaps its materials)
        Transform from = melee != null && melee.visual != null ? melee.visual : transform;
        MeshFilter best = null; float bestSize = -1f;
        foreach (var mf in from.GetComponentsInChildren<MeshFilter>(true))
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null || r == null) continue;
            float size = Vector3.Scale(mf.sharedMesh.bounds.size, mf.transform.lossyScale).sqrMagnitude;
            if (size > bestSize) { bestSize = size; best = mf; }
        }
        if (best != null)
            own = new LootPiece.OwnLook { mesh = best.sharedMesh, mats = best.GetComponent<MeshRenderer>().sharedMaterials, scale = best.transform.lossyScale };
    }

    void OnDestroy()
    {
        if (hp == null) return;
        hp.OnDamaged -= OnDamaged;
        hp.OnDied -= OnDied;
        hp.OnHealed -= OnHealed;
    }

    /// Loot added from code (MeleeTarget's stone yield). Not saved with the scene.
    public void AddRuntime(ResourceKind kind, int amount, bool ownModel)
    {
        if (amount <= 0) return;
        runtime.Add(new Line { kind = kind, amount = new Vector2Int(amount, amount), ownModel = ownModel });
        planned = false;
    }

    /// Works out what comes out at which HP point.
    void Plan()
    {
        planned = true;
        all.Clear();
        foreach (var l in loot) if (l != null) all.Add(l);
        all.AddRange(runtime);
        // roll every line for this life: does it drop, and how many
        foreach (var l in all)
        {
            int lo = Mathf.Max(0, Mathf.Min(l.amount.x, l.amount.y)), hi = Mathf.Max(0, Mathf.Max(l.amount.x, l.amount.y));
            l.rolled = l.chance >= 1f || UnityEngine.Random.value < l.chance ? UnityEngine.Random.Range(lo, hi + 1) : 0;
            l.given = 0;
        }

        // the stage part of every line, and no more stages than the biggest line has pieces for
        int most = 0;
        var part = new int[all.Count];
        for (int i = 0; i < all.Count; i++)
        {
            part[i] = stages > 0 ? Mathf.FloorToInt(all[i].rolled * (1f - breakShare) + 0.0001f) : 0;
            most = Mathf.Max(most, part[i]);
        }
        int n = Mathf.Min(stages, most);
        thresholds = new float[n];
        for (int s = 0; s < n; s++) thresholds[s] = 1f - (s + 1f) / (n + 1f);
        for (int i = 0; i < all.Count; i++)
        {
            var per = new int[n];
            for (int j = 0; j < part[i]; j++) per[Mathf.Min(n - 1, Mathf.FloorToInt((j + 0.5f) * n / part[i]))]++;
            all[i].perStage = per;
        }
    }

    void OnDamaged(float amount, GameObject source)
    {
        if (!planned) Plan();
        if (hp.IsDead) return;   // the killing blow: OnDied gives everything that is left
        batch.Clear();
        while (next < thresholds.Length && hp.Fraction <= thresholds[next] + 0.0001f)
        {
            for (int i = 0; i < all.Count; i++) Take(all[i], all[i].perStage[next]);
            next++;
        }
        Toss(false);
    }

    void OnDied()
    {
        if (!planned) Plan();
        wasDead = true;
        batch.Clear();
        for (int i = 0; i < all.Count; i++) Take(all[i], all[i].rolled - all[i].given);
        next = thresholds.Length;
        Toss(true);
    }

    void OnHealed()
    {
        // back from the dead at full HP (a rock that respawns): full of loot again
        if (!wasDead || !hp.IsFull) return;
        wasDead = false;
        next = 0;
        planned = false;   // rolled again for the new life
    }

    /// Takes `units` out of a line and queues them as pieces.
    void Take(Line l, int units)
    {
        units = Mathf.Min(units, l.rolled - l.given);
        if (units <= 0) return;
        l.given += units;
        int pieces = Mathf.Clamp(units, 1, Mathf.Max(1, maxPieces));
        int each = units / pieces, rest = units - each * pieces;
        for (int i = 0; i < pieces; i++) batch.Add((l, each + (i < rest ? 1 : 0)));
    }

    /// Throws the queued pieces out, spread in a circle around the object.
    void Toss(bool final)
    {
        int n = batch.Count;
        if (n == 0) return;
        float boost = final ? Mathf.Max(1f, breakBoost) : 1f;
        var set = new LootPiece.Settings
        {
            size = pieceSize, tossHeight = tossHeight * boost, tossTime = tossTime * Mathf.Sqrt(boost),
            groundTime = groundTime, magnetRange = magnetRange, flyTime = flyTime, ring = showRing,
        };
        float radius = melee != null ? melee.radius : 0.7f;
        Vector3 centre = hp.AimPoint;
        float start = UnityEngine.Random.Range(0f, 360f);
        for (int i = 0; i < n; i++)
        {
            var (line, value) = batch[i];
            float a = (start + (i + UnityEngine.Random.Range(-0.3f, 0.3f)) * 360f / n) * Mathf.Deg2Rad;
            float d = radius + UnityEngine.Random.Range(scatter.x, scatter.y) * boost;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 from = centre + dir * radius * 0.35f + Vector3.up * UnityEngine.Random.Range(-0.1f, 0.25f);
            Vector3 to = transform.position + dir * d;
            var look = LootPiece.MakeLook(line.kind, pieceSize, line.piecePrefab, own, line.ownModel);
            LootPiece.Spawn(line.kind, value, look, from, to, set, i * 0.025f, i * 0.045f, gameObject.scene);
        }
        batch.Clear();
    }

    void OnDrawGizmosSelected()
    {
        float radius = 0.7f;
        var m = GetComponent<MeleeTarget>();
        if (m != null) radius = m.radius;
        Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.8f);
        DrawCircle(radius + scatter.x);
        DrawCircle(radius + scatter.y);
    }

    void DrawCircle(float r)
    {
        const int n = 32;
        Vector3 prev = transform.position + Vector3.right * r;
        for (int i = 1; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
