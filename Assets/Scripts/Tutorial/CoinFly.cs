using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// Coins that pop out of a point on the screen and fly into the coin counter of the HUD.
/// The amount is added to the Economy as the coins arrive (so the counter counts up with them).
///   CoinFly.BurstWorld(enemy.position, 10);    // from a place in the world
///   CoinFly.Burst(screenPoint, 5);             // from a place on the screen (a finished goal)
///   CoinFly.SpendTo(buildSpot.position);       // one coin from the counter into the world (paying; looks only)
/// Needs no setup: it uses the icon of the HUD's coin row. Without a HUD the coins are just added.
public class CoinFly : MonoBehaviour
{
    class Coin
    {
        public RectTransform rt;
        public Vector2 from, scatter;
        public float delay, t;
        public int value;
        public bool done;
        public bool spend;      // counter > world
        public Vector3 world;
    }

    const float PopTime = 0.28f, FlyTime = 0.5f;

    readonly List<Coin> coins = new List<Coin>();
    RectTransform target;
    float punch;

    public static void BurstWorld(Vector3 world, int amount, int icons = 6)
    {
        var cam = Camera.main;
        if (cam == null) { Give(amount); return; }
        Vector3 sp = cam.WorldToScreenPoint(world);
        if (sp.z < 0f) { Give(amount); return; }
        Burst(sp, amount, icons);
    }

    public static void Burst(Vector2 screen, int amount, int icons = 6)
    {
        if (amount <= 0) return;
        RectTransform target = null;
        Sprite sprite = null;
        var hud = MobileHUD.Instance;
        if (hud != null && hud.rows != null)
            foreach (var r in hud.rows)
            {
                if (r == null || r.kind != ResourceKind.Coins || !r.gameObject.activeInHierarchy) continue;
                var ic = r.transform.Find("Icon");
                target = (RectTransform)(ic != null ? ic : r.transform);
                var img = target.GetComponent<Image>();
                if (img != null) sprite = img.sprite;
                break;
            }
        var canvasGo = GameObject.Find("UI Canvas");
        var canvas = canvasGo != null ? canvasGo.GetComponent<Canvas>() : null;
        if (target == null || canvas == null) { Give(amount); return; }

        var go = new GameObject("Coin Fly", typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(canvas.transform, false);
        go.transform.SetAsLastSibling();
        var root = (RectTransform)go.transform;
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        var fly = go.AddComponent<CoinFly>();
        fly.target = target;

        float k = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        int n = Mathf.Clamp(icons, 1, amount);
        int each = amount / n, rest = amount - each * n;
        for (int i = 0; i < n; i++)
        {
            var cgo = new GameObject("Coin", typeof(RectTransform));
            cgo.layer = 5;
            cgo.transform.SetParent(root, false);
            var rt = (RectTransform)cgo.transform;
            rt.sizeDelta = new Vector2(70f, 70f);
            var img = cgo.AddComponent<Image>();
            img.sprite = sprite;
            img.color = sprite != null ? Color.white : new Color(1f, 0.82f, 0.25f);
            img.raycastTarget = false;
            rt.position = screen;
            rt.localScale = Vector3.zero;
            fly.coins.Add(new Coin
            {
                rt = rt,
                from = screen,
                scatter = screen + Random.insideUnitCircle * (110f * k) + Vector2.up * (30f * k),
                delay = i * 0.06f,
                value = each + (i == n - 1 ? rest : 0)
            });
        }
    }

    static CoinFly spender;

    /// One coin flies out of the HUD coin counter to a point in the world (paying for a building).
    /// Looks only: take the coins from the Economy yourself.
    public static void SpendTo(Vector3 world)
    {
        if (spender == null)
        {
            RectTransform target = null; Sprite sprite = null;
            var hud = MobileHUD.Instance;
            if (hud != null && hud.rows != null)
                foreach (var r in hud.rows)
                {
                    if (r == null || r.kind != ResourceKind.Coins || !r.gameObject.activeInHierarchy) continue;
                    var ic = r.transform.Find("Icon");
                    target = (RectTransform)(ic != null ? ic : r.transform);
                    var img = target.GetComponent<Image>();
                    if (img != null) sprite = img.sprite;
                    break;
                }
            var canvasGo = GameObject.Find("UI Canvas");
            if (target == null || canvasGo == null) return;
            var go = new GameObject("Coin Spend", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(canvasGo.transform, false);
            var root = (RectTransform)go.transform;
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            spender = go.AddComponent<CoinFly>();
            spender.target = target;
            spender.sprite = sprite;
            spender.persistent = true;
        }
        spender.transform.SetAsLastSibling();
        var cgo = new GameObject("Coin", typeof(RectTransform));
        cgo.layer = 5;
        cgo.transform.SetParent(spender.transform, false);
        var rt = (RectTransform)cgo.transform;
        rt.sizeDelta = new Vector2(60f, 60f);
        var im = cgo.AddComponent<Image>();
        im.sprite = spender.sprite;
        im.raycastTarget = false;
        rt.position = spender.target.position;
        spender.coins.Add(new Coin { rt = rt, from = spender.target.position, spend = true, world = world });
        spender.punch = 1f;
    }

    Sprite sprite;
    bool persistent;

    static void Give(int amount)
    {
        if (amount > 0 && Economy.Instance != null) Economy.Instance.Add(ResourceKind.Coins, amount);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool all = true;
        foreach (var c in coins)
        {
            if (c.done) continue;
            all = false;
            c.t += dt;
            if (c.spend)
            {
                // from the counter in an arc down into the world point
                float u = Mathf.Clamp01(c.t / 0.45f);
                var cam = Camera.main;
                Vector2 to = cam != null ? (Vector2)cam.WorldToScreenPoint(c.world) : c.from;
                Vector2 p = Vector2.Lerp(c.from, to, u * u) + Vector2.up * (Mathf.Sin(u * Mathf.PI) * 80f);
                c.rt.position = p;
                c.rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.55f, u);
                if (u >= 1f) { c.done = true; Destroy(c.rt.gameObject); }
                continue;
            }
            if (c.t < PopTime)
            {
                // pops out of the point
                float u = c.t / PopTime, e = 1f - (1f - u) * (1f - u);
                c.rt.position = Vector2.Lerp(c.from, c.scatter, e);
                c.rt.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, e);
                continue;
            }
            float f = (c.t - PopTime - c.delay) / FlyTime;
            if (f <= 0f) continue;
            if (f >= 1f || target == null)
            {
                c.done = true;
                Destroy(c.rt.gameObject);
                Give(c.value);
                punch = 1f;
                continue;
            }
            float ease = f * f;
            c.rt.position = Vector2.Lerp(c.scatter, target.position, ease);
            c.rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, ease);
        }

        if (punch > 0f)
        {
            punch = Mathf.MoveTowards(punch, 0f, dt * 6f);
            if (target != null) target.localScale = Vector3.one * (1f + 0.3f * punch);
        }
        if (persistent)
        {
            coins.RemoveAll(x => x.done);
            if (all && punch <= 0f && target != null) target.localScale = Vector3.one;
            return;
        }
        if (all && punch <= 0f)
        {
            if (target != null) target.localScale = Vector3.one;
            Destroy(gameObject);
        }
    }

    void OnDestroy()
    {
        // never lose coins (scene change in the middle of a flight)
        foreach (var c in coins) if (!c.done) { c.done = true; Give(c.value); }
        if (target != null) target.localScale = Vector3.one;
    }
}
