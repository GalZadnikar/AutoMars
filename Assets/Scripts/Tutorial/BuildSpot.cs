using System;
using System.Collections;
using TMPro;
using UnityEngine;

/// A place where a building can be built by standing in it and paying (idle-game style):
///  - a hologram of the building, a ring on the ground and a sign with the name and the price;
///  - while the player stands in the ring, coins fly from the HUD counter into it and the ring fills up;
///  - when it is paid, the building rises out of the ground with a puff of dust and the spot is gone.
/// The building is a child object kept inactive until then. The spot can start hidden (the tutorial shows it).
public class BuildSpot : MonoBehaviour
{
    public string displayName = "BRICK MAKER";
    [Tooltip("Inactive until built")]
    public GameObject building;
    public ResourceKind payWith = ResourceKind.Coins;
    public int cost = 30;
    [Tooltip("Seconds to pay the whole price while standing in the ring")]
    public float payTime = 1.4f;
    [Tooltip("Where the ring is (empty = this object)")]
    public Transform ringCenter;
    public float radius = 1.3f;
    public Color color = new Color(0.4f, 0.85f, 1f);
    [Tooltip("Hidden until Show() (the tutorial shows it when it is time)")]
    public bool startHidden = true;
    [Tooltip("Parts of the building left out of the hologram (by name)")]
    public string[] ghostSkip = { "Hopper_Sand", "Brick", "Bricks", "Sand Ring", "Pad Ring", "Sand Ring Label" };
    public GameObject buildFx;
    public TMP_FontAsset font;
    public Sprite coinSprite;

    public static event Action<BuildSpot> Built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Built = null; }

    public bool IsBuilt { get; private set; }
    public bool Shown { get; private set; }
    public int Paid { get; private set; }
    public float Paid01 => cost > 0 ? Paid / (float)cost : 1f;
    public Vector3 RingPoint => ringCenter != null ? ringCenter.position : transform.position;

    Transform player, ghost, view;
    LineRenderer ring, fill;
    TextMeshPro sign;
    SpriteRenderer coinIcon;
    Material holo;
    float payT, appear, warnT, shownPaid = -1f;
    const int N = 48;

    void Awake()
    {
        if (building != null) building.SetActive(false);
        if (!startHidden) Show();
    }

    void OnDestroy() { if (holo != null) Destroy(holo); }

    /// Makes the spot appear (hologram pops in).
    public void Show()
    {
        if (Shown || IsBuilt) return;
        Shown = true;
        appear = 0f;
        Build();
    }

    void Build()
    {
        view = new GameObject("Build Spot View").transform;
        view.SetParent(transform, false);

        // hologram of the building
        if (building != null)
        {
            var sh = Shader.Find("Sprites/Default");
            holo = new Material(sh);
            holo.color = new Color(color.r, color.g, color.b, 0.32f);
            var g = VisualCopy.Make(building, view);
            g.SetActive(true);
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
                foreach (var skip in ghostSkip)
                    if (t != null && t != g.transform && t.name == skip) t.gameObject.SetActive(false);
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) { r.enabled = false; continue; }
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = holo;
                r.sharedMaterials = mats;
            }
            g.transform.SetPositionAndRotation(building.transform.position, building.transform.rotation);
            g.transform.localScale = building.transform.lossyScale;
            ghost = g.transform;
        }

        var mat = Resources.Load<Material>("FX/ParticleSolid");
        ring = Line("Ring", mat, N, true, 0.1f);
        fill = Line("Paid", mat, N + 1, false, 0.22f);

        var sgo = new GameObject("Sign");
        sgo.transform.SetParent(view, false);
        sign = sgo.AddComponent<TextMeshPro>();
        if (font != null) sign.font = font;
        sign.fontSize = 3.4f;
        sign.fontStyle = FontStyles.Bold;
        sign.alignment = TextAlignmentOptions.Center;
        sign.textWrappingMode = TextWrappingModes.NoWrap;
        sign.outlineWidth = 0.25f;
        sign.outlineColor = new Color32(20, 30, 45, 255);
        sign.rectTransform.sizeDelta = new Vector2(6f, 2f);
        sign.sortingOrder = 15;

        if (coinSprite != null)
        {
            var cgo = new GameObject("Coin");
            cgo.transform.SetParent(sgo.transform, false);
            coinIcon = cgo.AddComponent<SpriteRenderer>();
            coinIcon.sprite = coinSprite;
            coinIcon.sortingOrder = 16;
            float sz = 0.55f / Mathf.Max(0.01f, coinSprite.bounds.size.y);
            cgo.transform.localScale = Vector3.one * sz;
        }
        PlaceRing();
        UpdateSign();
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

    void PlaceRing()
    {
        Vector3 c = RingPoint;
        for (int i = 0; i < N; i++) ring.SetPosition(i, RingPos(c, radius, i / (float)N));
        sign.transform.position = new Vector3(c.x, GroundUtil.Height(c, c.y) + 2.4f, c.z);
    }

    static Vector3 RingPos(Vector3 c, float r, float u)
    {
        float a = Mathf.PI * 0.5f - u * Mathf.PI * 2f;   // starts at the top, runs clockwise
        var p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        p.y = GroundUtil.Height(p, c.y) + 0.08f;
        return p;
    }

    void UpdateSign()
    {
        int left = Mathf.Max(0, cost - Paid);
        sign.text = displayName + "\n<size=150%><color=#FFD54A>" + left + "</color></size>";
        if (coinIcon != null)
        {
            // left of the number (second line)
            float w = sign.GetPreferredValues(left.ToString(), 6f, 2f).x * 1.5f;
            coinIcon.transform.localPosition = new Vector3(-w * 0.5f - 0.4f, -0.45f, -0.01f);
        }
    }

    void Update()
    {
        if (!Shown || IsBuilt) return;
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        float dt = Time.deltaTime;
        var cam = Camera.main;
        if (cam != null) sign.transform.rotation = cam.transform.rotation;

        // pop in
        if (appear < 1f)
        {
            appear = Mathf.Min(1f, appear + dt / 0.5f);
            float e = 1f - (1f - appear) * (1f - appear);
            float s = Mathf.LerpUnclamped(0.3f, 1f, e + Mathf.Sin(appear * Mathf.PI) * 0.15f);
            view.localScale = new Vector3(1f, 1f, 1f) * 1f;
            if (ghost != null) ghost.localScale = building.transform.lossyScale * s;
            sign.transform.localScale = Vector3.one * s;
        }

        // hologram shimmer
        if (holo != null) holo.color = new Color(color.r, color.g, color.b, 0.22f + 0.1f * Mathf.Sin(Time.time * 3f));

        Vector3 d = player.position - RingPoint; d.y = 0f;
        bool inside = d.magnitude <= radius && !UIState.ModalOpen && !UIState.Cinematic && !PlayerHealth.KnockedOut;
        if (inside)
        {
            payT += dt;
            int due = Mathf.Min(cost, Mathf.CeilToInt(cost * payT / Mathf.Max(0.1f, payTime)));
            var eco = Economy.Instance;
            while (Paid < due)
            {
                if (eco == null || !eco.TrySpend(payWith, 1))
                {
                    if (warnT <= 0f) { GameToast.Show("NEED " + (cost - Paid) + " MORE " + Economy.Name(payWith), new Color(1f, 0.45f, 0.4f)); warnT = 2.5f; }
                    payT = Paid * Mathf.Max(0.1f, payTime) / Mathf.Max(1, cost);
                    break;
                }
                Paid++;
                if (payWith == ResourceKind.Coins && (Paid % 2 == 1 || Paid == cost)) CoinFly.SpendTo(RingPoint + Vector3.up * 0.3f);
            }
        }
        else payT = Paid * Mathf.Max(0.1f, payTime) / Mathf.Max(1, cost);
        warnT -= dt;

        // ring: white-blue, thicker while standing in it; the paid part runs round as a yellow arc
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (inside ? 8f : 3f));
        Color rc = color; rc.a = inside ? 1f : Mathf.Lerp(0.55f, 0.95f, pulse);
        ring.startColor = ring.endColor = rc;
        ring.widthMultiplier = inside ? 0.14f : 0.1f;
        if (!Mathf.Approximately(shownPaid, Paid01))
        {
            shownPaid = Paid01;
            int n = Mathf.Max(2, Mathf.CeilToInt(N * shownPaid) + 1);
            fill.positionCount = n;
            for (int i = 0; i < n; i++) fill.SetPosition(i, RingPos(RingPoint, radius, shownPaid * i / (n - 1f)));
            fill.enabled = Paid > 0;
            UpdateSign();
        }
        Color fc = new Color(1f, 0.84f, 0.29f, 1f);
        fill.startColor = fill.endColor = fc;

        if (Paid >= cost) StartCoroutine(Construct(false));
    }

    /// Builds it now without paying (debug, skipping the tutorial).
    public void BuildNow(bool instant = true)
    {
        if (IsBuilt) return;
        if (!Shown) { Shown = true; }
        StartCoroutine(Construct(instant));
    }

    IEnumerator Construct(bool instant)
    {
        if (IsBuilt) yield break;
        IsBuilt = true;
        if (view != null) Destroy(view.gameObject);
        if (building == null) yield break;
        building.SetActive(true);
        Built?.Invoke(this);
        if (instant) yield break;

        Transform b = building.transform;
        Vector3 scale = b.localScale;
        if (buildFx != null)
        {
            var fx = Instantiate(buildFx, b.position, Quaternion.identity);
            fx.transform.localScale *= 2f;
            Destroy(fx, 5f);
        }
        CombatFX.Hit(b.position + Vector3.up * 0.8f, Vector3.up, color, 2f);
        CameraShake.Kick(0.35f, Vector3.up, 0.2f);
        GameToast.Show(displayName + " BUILT!", new Color(0.5f, 1f, 0.45f));
        // rises out of the ground, a bit too tall, settles with a squash
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
        {
            float e = 1f - (1f - t) * (1f - t);
            float y = Mathf.LerpUnclamped(0.05f, 1f, e + Mathf.Sin(t * Mathf.PI) * 0.25f);
            float xz = Mathf.Lerp(1.15f, 1f, e) - Mathf.Sin(t * Mathf.PI) * 0.08f;
            b.localScale = new Vector3(scale.x * xz, scale.y * y, scale.z * xz);
            yield return null;
        }
        b.localScale = scale;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(RingPoint, radius);
    }
}
