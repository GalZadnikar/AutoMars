using System.Collections.Generic;
using UnityEngine;

/// What all harmless creatures share: a home they stay around, a sense for the player and for monsters, and a rest
/// mode - an animal far away from the player stands still and costs nothing.
/// They never attack, can't be shot and don't stop bullets; they only make the world feel alive.
public abstract class Critter : MonoBehaviour
{
    [Tooltip("It stays this close to where it starts (m)")]
    public float homeRadius = 5f;
    [Tooltip("Colour tint of this one (white = as painted)")]
    public Color tint = Color.white;

    protected Vector3 home;
    protected Transform visual;
    const float AwakeRange = 34f;
    float lookT;
    protected bool Awakened { get; private set; }

    protected virtual void Start()
    {
        home = transform.position;
        lookT = Random.value * 0.5f;
        visual = new GameObject("Visual").transform;
        visual.SetParent(transform, false);
        Make();
        if (tint != Color.white)
        {
            var b = new MaterialPropertyBlock();
            b.SetColor("_BaseColor", tint);
            foreach (var r in visual.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(b);
        }
    }

    void Update()
    {
        lookT -= Time.deltaTime;
        if (lookT <= 0f)
        {
            lookT = 0.5f;
            var p = PlayerHealth.Instance;
            bool now = p != null && (p.transform.position - transform.position).sqrMagnitude < AwakeRange * AwakeRange;
            if (now != Awakened) { Awakened = now; visual.gameObject.SetActive(now); }
        }
        if (Awakened) Live(Time.deltaTime);
    }

    /// Builds the animal under `visual`.
    protected abstract void Make();
    protected abstract void Live(float dt);

    /// The nearest thing to be afraid of within `range`: the player (when he comes close) or a monster.
    protected bool Threat(float range, out Vector3 from)
    {
        from = Vector3.zero;
        float best = range * range;
        bool any = false;
        var p = PlayerHealth.Instance;
        if (p != null)
        {
            float d = Flat(p.transform.position - transform.position).sqrMagnitude;
            if (d < best) { best = d; from = p.transform.position; any = true; }
        }
        var all = EnemySpider.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == null || all[i].Health == null || all[i].Health.IsDead) continue;
            float d = Flat(all[i].transform.position - transform.position).sqrMagnitude;
            if (d < best) { best = d; from = all[i].transform.position; any = true; }
        }
        return any;
    }

    /// A spot around home it can walk to in a straight line.
    protected bool PickSpot(float min, float max, out Vector3 spot)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(min, max);
            spot = transform.position + new Vector3(r.x, 0f, r.y);
            if (Flat(spot - home).magnitude > homeRadius) spot = home + Flat(spot - home).normalized * homeRadius * Random.Range(0.3f, 0.9f);
            if (Clear(spot)) return true;
        }
        spot = home;
        return false;
    }

    protected static bool Clear(Vector3 p) => WalkMap.IsFree(p);
    protected static Vector3 Ground(Vector3 p) { p.y = GroundUtil.Height(p, p.y); return p; }
    protected static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    /// A little heart over its head.
    protected static void Heart(Vector3 at)
    {
        var th = UIKitTheme.Get();
        if (th == null || th.heart == null) return;
        var go = new GameObject("Heart");
        go.transform.position = at;
        var s = go.AddComponent<SpriteRenderer>();
        s.sprite = th.heart;
        s.color = new Color(1f, 0.45f, 0.6f);
        s.sortingOrder = 18;
        go.AddComponent<FloatingHeart>().size = 0.45f / Mathf.Max(0.01f, th.heart.bounds.size.y);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.5f, 1f, 0.6f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, homeRadius);
    }
}

/// Floats up, grows, fades.
public class FloatingHeart : MonoBehaviour
{
    public float size = 1f;
    float t;
    SpriteRenderer s;

    void Awake() { s = GetComponent<SpriteRenderer>(); transform.localScale = Vector3.zero; }

    void Update()
    {
        t += Time.deltaTime / 1.3f;
        if (t >= 1f) { Destroy(gameObject); return; }
        transform.position += Vector3.up * Time.deltaTime * 0.8f;
        transform.localScale = Vector3.one * size * Mathf.Sin(Mathf.Min(1f, t * 3f) * Mathf.PI * 0.5f);
        if (s != null) { var c = s.color; c.a = t > 0.6f ? 1f - (t - 0.6f) / 0.4f : 1f; s.color = c; }
        var cam = Camera.main;
        if (cam != null) transform.rotation = cam.transform.rotation;
    }
}
