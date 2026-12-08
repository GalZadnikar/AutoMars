using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// SPAWN PAD - a circle on the ground: stand in it for a moment and something happens.
/// Mostly it spawns a prefab a few metres away (an enemy to test a weapon on, a drone, a rock ...), but it can
/// also just call something (On Triggered: refill a sand field, heal the player ...).
/// Step out and in again for the next one. The label shows how many are alive.
public class SpawnPad : MonoBehaviour
{
    [Tooltip("Text over the pad")]
    public string title = "SPAWN";
    [Tooltip("What appears (empty = nothing is spawned, only On Triggered runs)")]
    public GameObject prefab;
    [Min(1)] public int count = 1;
    [Tooltip("No more than this many alive at once (0 = no limit)")]
    public int maxAlive = 4;
    [Tooltip("On = the ones from before are removed first")]
    public bool replaceOld;

    [Header("Pad")]
    public float radius = 1.3f;
    [Tooltip("Seconds the player has to stand in the circle")]
    public float holdSeconds = 0.8f;
    public Color color = new Color(1f, 0.55f, 0.25f);

    [Header("Where it appears")]
    [Tooltip("Along the pad's blue arrow (m)")]
    public float distance = 7f;
    [Tooltip("Scattered inside this circle around that point (m)")]
    public float spread = 1.5f;
    public float heightOffset = 0.05f;

    public UnityEvent onTriggered = new UnityEvent();

    readonly List<GameObject> alive = new List<GameObject>();
    LineRenderer ring, fill;
    TextMeshPro label;
    float held;
    bool armed = true;

    public int Alive => alive.Count;
    public Vector3 SpawnPoint => transform.position + transform.forward * distance;

    void Start()
    {
        ring = Circle("Ring", radius, 0.09f);
        fill = Circle("Fill", radius * 0.8f, 0.3f);
        var go = new GameObject("Label");
        go.transform.SetParent(transform, false);
        label = go.AddComponent<TextMeshPro>();
        label.fontSize = 4.2f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.sizeDelta = new Vector2(8f, 2f);
        label.outlineWidth = 0.22f;
        label.outlineColor = new Color32(30, 22, 20, 255);
    }

    LineRenderer Circle(string name, float r, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true; lr.loop = true;
        lr.widthMultiplier = width;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        const int n = 40;
        lr.positionCount = n;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            p.y = GroundUtil.Height(p, p.y) + 0.1f;
            lr.SetPosition(i, p);
        }
        return lr;
    }

    void Update()
    {
        for (int i = alive.Count - 1; i >= 0; i--)
        {
            var g = alive[i];
            bool dead = g == null || !g.activeInHierarchy;
            if (!dead) { var h = g.GetComponentInChildren<Health>(); if (h != null && h.IsDead) dead = true; }
            if (!dead) { var m = g.GetComponent<MeleeTarget>(); if (m != null && m.breakOnDeath && !m.Alive) { dead = true; Destroy(g); } }
            if (dead) alive.RemoveAt(i);
        }

        var ph = PlayerHealth.Instance;
        bool inside = false;
        if (ph != null && !PlayerHealth.KnockedOut)
        {
            Vector3 d = ph.transform.position - transform.position; d.y = 0f;
            inside = d.magnitude <= radius;
        }
        bool full = prefab != null && maxAlive > 0 && !replaceOld && alive.Count >= maxAlive;
        if (!inside) { armed = true; held = 0f; }
        else if (armed && !full)
        {
            held += Time.deltaTime;
            if (held >= holdSeconds) { armed = false; held = 0f; Trigger(); }
        }

        float k = holdSeconds > 0f ? Mathf.Clamp01(held / holdSeconds) : 0f;
        Color c = full ? Color.Lerp(color, Color.grey, 0.7f) : color;
        c.a = 0.9f; ring.startColor = ring.endColor = c;
        c.a = armed ? 0.15f + 0.75f * k : 0.1f; fill.startColor = fill.endColor = c;
        label.text = title + (prefab != null && maxAlive > 0 ? "\n<size=70%>" + alive.Count + " / " + maxAlive + "</size>" : "");
        label.color = Color.Lerp(color, Color.white, 0.5f);
        Vector3 lp = transform.position; lp.y = GroundUtil.Height(lp, lp.y) + 2.3f;
        label.transform.position = lp;
        var cam = Camera.main;
        if (cam != null) label.transform.rotation = cam.transform.rotation;
    }

    /// Does what the pad does, right now.
    public void Trigger()
    {
        onTriggered.Invoke();
        if (prefab == null) return;
        if (replaceOld) { foreach (var g in alive) if (g != null) Destroy(g); alive.Clear(); }
        for (int i = 0; i < count; i++)
        {
            if (maxAlive > 0 && alive.Count >= maxAlive) break;
            Vector2 r = Random.insideUnitCircle * spread;
            Vector3 pos = SpawnPoint + new Vector3(r.x, 0f, r.y);
            pos.y = GroundUtil.Height(pos, transform.position.y) + heightOffset;
            var go = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.name = prefab.name;
            go.SetActive(true);
            var spider = go.GetComponent<EnemySpider>();
            if (spider != null) spider.respawnDelay = 0f;
            var drone = go.GetComponent<EnemyDrone>();
            if (drone != null) { drone.home = pos; drone.homeRadius = Mathf.Max(2f, spread + 2f); }
            var melee = go.GetComponent<MeleeTarget>();
            if (melee != null && spider == null) melee.respawnDelay = 0f;
            alive.Add(go);
            CombatFX.Hit(pos + Vector3.up * 0.6f, Vector3.up, color, 1.4f);
        }
    }

    /// Removes everything this pad made.
    public void Clear()
    {
        foreach (var g in alive) if (g != null) Destroy(g);
        alive.Clear();
    }

    void OnDrawGizmos()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, radius);
        if (prefab == null) return;
        Gizmos.DrawLine(transform.position, SpawnPoint);
        Gizmos.DrawWireSphere(SpawnPoint, Mathf.Max(0.3f, spread));
    }
}
