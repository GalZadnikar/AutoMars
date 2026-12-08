using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// One line of a price: "5 STONE".
[Serializable]
public class MaterialCost
{
    public ResourceKind kind = ResourceKind.Stone;
    [Min(1)] public int amount = 5;

    public MaterialCost() { }
    public MaterialCost(ResourceKind kind, int amount) { this.kind = kind; this.amount = amount; }
}

/// PAY RING - a circle on the ground that takes materials while the player stands in it (the same idea as
/// BuildSpot, but for materials, with several kinds in one price, and it can be opened again: build, then repair).
///  - the price floats over the thing it pays for (Sign Anchor) and only shows while the player is near;
///  - a number is red while the player does not own enough of that material;
///  - standing in the circle pays one unit after the other (Pay Time for the whole price), each unit flies
///    from the player to the thing; when everything is paid, Paid is raised and the ring is gone.
/// Mission parts (PipeSection, TntRock) make and open it from code; nothing to set up by hand.
public class PayRing : MonoBehaviour
{
    public float radius = 1.1f;
    [Tooltip("Seconds to pay the whole price while standing in the circle")]
    public float payTime = 1.2f;
    public Color color = new Color(0.4f, 0.85f, 1f);
    [Tooltip("The price shows while the player is this close (m)")]
    public float showDistance = 8f;
    [Tooltip("The price floats here (empty = over the circle)")]
    public Transform signAnchor;
    public float signHeight = 2.3f;
    [Tooltip("Paid units fly to this point (empty = the middle of the circle)")]
    public Transform flyTo;

    /// Everything is paid.
    public event Action Paid;

    public bool IsOpen { get; private set; }
    public int Total { get; private set; }
    public int PaidUnits { get; private set; }
    public float Paid01 => Total > 0 ? PaidUnits / (float)Total : 1f;
    /// The player stands in the circle right now.
    public bool PlayerInside { get; private set; }

    readonly List<MaterialCost> costs = new List<MaterialCost>();
    readonly List<TextMeshPro> slotText = new List<TextMeshPro>();
    int[] paid;
    string title = "";
    Transform player, view, sign;
    LineRenderer ring, fill;
    float payT, warnT, shownPaid = -1f, signK, refreshT;
    const int N = 40;

    static readonly Color Missing = new Color(1f, 0.42f, 0.36f);

    /// Opens the ring with a price (also again after it was paid: a repair).
    public void Open(string title, IList<MaterialCost> price)
    {
        Close();
        this.title = title ?? "";
        costs.Clear();
        Total = 0;
        if (price != null)
            foreach (var c in price)
                if (c != null && c.amount > 0) { costs.Add(c); Total += c.amount; }
        paid = new int[costs.Count];
        PaidUnits = 0;
        payT = 0f;
        warnT = 0f;
        shownPaid = -1f;
        signK = 0f;
        IsOpen = true;
        if (Total == 0) { Finish(); return; }   // free
        BuildView();
    }

    /// Takes the ring away without paying.
    public void Close()
    {
        IsOpen = false;
        PlayerInside = false;
        if (view != null) Destroy(view.gameObject);
        view = null;
        slotText.Clear();
    }

    /// Pays the rest for free (debug).
    public void PayNow()
    {
        if (!IsOpen) return;
        PaidUnits = Total;
        Finish();
    }

    void Finish()
    {
        Close();
        Paid?.Invoke();
    }

    void OnDisable() { PlayerInside = false; }

    // ------------------------------------------------------------------ view

    void BuildView()
    {
        view = new GameObject("Pay Ring View").transform;
        view.SetParent(transform, false);
        var mat = Resources.Load<Material>("FX/ParticleSolid");
        ring = Line("Ring", mat, N, true, 0.1f);
        fill = Line("Paid", mat, N + 1, false, 0.22f);
        Vector3 c = transform.position;
        for (int i = 0; i < N; i++) ring.SetPosition(i, RingPos(c, radius, i / (float)N));
        fill.enabled = false;

        sign = new GameObject("Price").transform;
        sign.SetParent(view, false);
        var th = UIKitTheme.Get();
        bool icons = th != null;

        var head = Text("Title", sign, 3f, new Vector3(0f, 0.62f, 0f), TextAlignmentOptions.Center, 8f);
        head.text = title;
        head.color = Color.Lerp(color, Color.white, 0.55f);

        float pitch = icons ? 1.55f : 2.6f;
        for (int i = 0; i < costs.Count; i++)
        {
            float x = (i - (costs.Count - 1) * 0.5f) * pitch;
            var slot = new GameObject("Cost " + costs[i].kind).transform;
            slot.SetParent(sign, false);
            slot.localPosition = new Vector3(x, 0f, 0f);
            Sprite sp = icons ? Icon(th, costs[i].kind) : null;
            if (sp != null)
            {
                var ig = new GameObject("Icon");
                ig.transform.SetParent(slot, false);
                ig.transform.localPosition = new Vector3(-0.36f, 0f, 0f);
                var sr = ig.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.sortingOrder = 16;
                ig.transform.localScale = Vector3.one * (0.62f / Mathf.Max(0.01f, sp.bounds.size.y));
                slotText.Add(Text("Amount", slot, 4.6f, new Vector3(0.62f, 0f, 0f), TextAlignmentOptions.Left, 1.2f));
            }
            else slotText.Add(Text("Amount", slot, 3.6f, Vector3.zero, TextAlignmentOptions.Center, 2.6f));
        }
        sign.gameObject.SetActive(false);
        RefreshSign();
    }

    TextMeshPro Text(string name, Transform parent, float size, Vector3 pos, TextAlignmentOptions align, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var t = go.AddComponent<TextMeshPro>();
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.25f;
        t.outlineColor = new Color32(20, 30, 45, 255);
        t.rectTransform.sizeDelta = new Vector2(width, 1.2f);
        t.sortingOrder = 15;
        return t;
    }

    static Sprite Icon(UIKitTheme th, ResourceKind k)
    {
        switch (k)
        {
            case ResourceKind.Coins: return th.coin;
            case ResourceKind.Gems: return th.gem;
            case ResourceKind.Sand: return th.sand;
            case ResourceKind.Bricks: return th.brick;
            default: return th.stone;
        }
    }

    void RefreshSign()
    {
        var eco = Economy.Instance;
        for (int i = 0; i < costs.Count && i < slotText.Count; i++)
        {
            int left = costs[i].amount - paid[i];
            bool enough = eco == null || eco.Get(costs[i].kind) >= left;
            bool icon = slotText[i].alignment == TextAlignmentOptions.Left;
            slotText[i].text = left <= 0 ? "<color=#8DFF8A>OK</color>" : icon ? left.ToString() : left + " " + Economy.Name(costs[i].kind);
            slotText[i].color = enough ? Color.white : Missing;
        }
    }

    LineRenderer Line(string name, Material mat, int count, bool loop, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(view, false);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.useWorldSpace = true;
        lr.loop = loop;
        lr.positionCount = count;
        lr.widthMultiplier = width;
        lr.alignment = LineAlignment.TransformZ;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    static Vector3 RingPos(Vector3 c, float r, float u)
    {
        float a = Mathf.PI * 0.5f - u * Mathf.PI * 2f;   // starts at the top, runs clockwise
        var p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        p.y = GroundUtil.Height(p, c.y) + 0.08f;
        return p;
    }

    // ------------------------------------------------------------------ paying

    void Update()
    {
        if (!IsOpen || view == null) return;
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        float dt = Time.deltaTime;
        Vector3 c = transform.position;
        Vector3 d = player.position - c; d.y = 0f;
        bool blocked = UIState.ModalOpen || UIState.Cinematic || PlayerHealth.KnockedOut || PipeRider.Riding || Monowheel.Riding;
        bool inside = !blocked && d.magnitude <= radius;
        PlayerInside = inside;

        float unit = Mathf.Max(0.1f, payTime) / Mathf.Max(1, Total);
        if (inside)
        {
            payT += dt;
            int due = Mathf.Min(Total, Mathf.CeilToInt(payT / unit));
            var eco = Economy.Instance;
            while (PaidUnits < due)
            {
                int i = NextPayable(eco);
                if (i < 0)
                {
                    if (warnT <= 0f)
                    {
                        int need = FirstUnpaid();
                        if (need >= 0) GameToast.Show("NEED " + (costs[need].amount - paid[need]) + " MORE " + Economy.Name(costs[need].kind), Missing);
                        warnT = 2.5f;
                    }
                    payT = PaidUnits * unit;
                    break;
                }
                paid[i]++;
                PaidUnits++;
                StartCoroutine(Chip(costs[i].kind));
            }
        }
        else payT = PaidUnits * unit;
        warnT -= dt;

        // the circle: brighter and thicker while he stands in it; the paid part runs round as a yellow arc
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (inside ? 8f : 3f));
        Color rc = color; rc.a = inside ? 1f : Mathf.Lerp(0.55f, 0.95f, pulse);
        ring.startColor = ring.endColor = rc;
        ring.widthMultiplier = inside ? 0.14f : 0.1f;
        if (!Mathf.Approximately(shownPaid, Paid01))
        {
            shownPaid = Paid01;
            int n = Mathf.Max(2, Mathf.CeilToInt(N * shownPaid) + 1);
            fill.positionCount = n;
            for (int i = 0; i < n; i++) fill.SetPosition(i, RingPos(c, radius, shownPaid * i / (n - 1f)));
            fill.enabled = PaidUnits > 0;
            fill.startColor = fill.endColor = new Color(1f, 0.84f, 0.29f, 1f);
            RefreshSign();
        }

        // the price: only while he is near the circle or the thing
        Vector3 signPos = signAnchor != null ? signAnchor.position : new Vector3(c.x, GroundUtil.Height(c, c.y) + signHeight, c.z);
        Vector3 ds = player.position - signPos; ds.y = 0f;
        bool near = !UIState.Cinematic && (d.magnitude <= showDistance || ds.magnitude <= showDistance);
        signK = Mathf.MoveTowards(signK, near ? 1f : 0f, dt * 5f);
        bool show = signK > 0.01f;
        if (sign.gameObject.activeSelf != show) sign.gameObject.SetActive(show);
        if (show)
        {
            refreshT -= dt;
            if (refreshT <= 0f) { refreshT = 0.25f; RefreshSign(); }
            float e = 1f - (1f - signK) * (1f - signK);
            sign.position = signPos;
            sign.localScale = Vector3.one * Mathf.Lerp(0.4f, 1f, e);
            var cam = Camera.main;
            if (cam != null) sign.rotation = cam.transform.rotation;
        }

        if (PaidUnits >= Total) Finish();
    }

    int NextPayable(Economy eco)
    {
        if (eco == null) return -1;
        for (int i = 0; i < costs.Count; i++)
            if (paid[i] < costs[i].amount && eco.TrySpend(costs[i].kind, 1)) return i;
        return -1;
    }

    int FirstUnpaid()
    {
        for (int i = 0; i < costs.Count; i++)
            if (paid[i] < costs[i].amount) return i;
        return -1;
    }

    // a small block of the material flies from the player to the thing that is being paid for
    static Material chipMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { chipMat = null; }

    IEnumerator Chip(ResourceKind kind)
    {
        if (player == null) yield break;
        if (chipMat == null) chipMat = new Material(Shader.Find("Sprites/Default")) { name = "Pay Chip" };
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Pay Chip";
        Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = chipMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var block = new MaterialPropertyBlock();
        block.SetColor("_Color", LootPiece.ColorOf(kind));
        r.SetPropertyBlock(block);
        Vector3 from = player.position + Vector3.up * 1.3f;
        Vector3 to = flyTo != null ? flyTo.position : transform.position + Vector3.up * 0.3f;
        Quaternion spin = UnityEngine.Random.rotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.3f)
        {
            Vector3 p = Vector3.Lerp(from, to, t);
            p.y += Mathf.Sin(t * Mathf.PI) * 1.1f;
            go.transform.SetPositionAndRotation(p, spin * Quaternion.Euler(t * 500f, t * 360f, 0f));
            go.transform.localScale = Vector3.one * Mathf.Lerp(0.22f, 0.12f, t);
            yield return null;
        }
        Destroy(go);
        CombatFX.Hit(to, Vector3.up, LootPiece.ColorOf(kind), 0.6f);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}

/// Shared looks of mission parts: the see-through "not built yet" copy of a model, and a dark tint for broken parts.
public static class MissionLook
{
    /// A see-through copy of `model` (same place, no scripts, no colliders). The caller destroys `mat` with it.
    public static GameObject Ghost(GameObject model, Color color, out Material mat)
    {
        mat = new Material(Shader.Find("Sprites/Default")) { name = "Mission Ghost" };
        mat.color = new Color(color.r, color.g, color.b, 0.3f);
        var g = VisualCopy.Make(model, model.transform.parent);
        g.transform.localPosition = model.transform.localPosition;
        g.transform.localRotation = model.transform.localRotation;
        g.transform.localScale = model.transform.localScale;
        g.SetActive(true);
        foreach (var r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) { r.enabled = false; continue; }
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
        }
        foreach (var l in g.GetComponentsInChildren<Light>(true)) l.enabled = false;
        return g;
    }

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    /// Multiplies the colour of every renderer under `root` (1 = as the material is).
    public static void Tint(Transform root, float brightness)
    {
        if (root == null) return;
        var block = new MaterialPropertyBlock();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r.sharedMaterial == null) continue;
            if (brightness >= 0.999f) { r.SetPropertyBlock(null); continue; }
            var m = r.sharedMaterial;
            Color c = m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : Color.white;
            r.GetPropertyBlock(block);
            block.SetColor(BaseColor, new Color(c.r * brightness, c.g * brightness, c.b * brightness, c.a));
            r.SetPropertyBlock(block);
        }
    }

    /// A lamp: colour and glow of one renderer.
    public static void Lamp(Renderer r, Color c, float glow)
    {
        if (r == null) return;
        var block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetColor(BaseColor, c);
        block.SetColor(EmissionColor, c * glow);
        r.SetPropertyBlock(block);
    }
}
