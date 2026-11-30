using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// "LVL 3 NEEDED" tag over something the player's tool is too weak for (a rock, tough sand).
/// One tag per thing: every failed hit pops the same tag again, and it goes away by itself a moment after the last hit.
/// Built in code, always faces the camera.
///   LevelNeededPopup.Show(rock, positionAboveIt, toolIcon, 3);
public class LevelNeededPopup : MonoBehaviour
{
    /// Seconds the tag stays after the last failed hit.
    public static float Hold = 1.6f;
    /// Overall size (1 = about 2.4 m wide in the world).
    public static float Size = 1f;

    static readonly Dictionary<int, LevelNeededPopup> live = new Dictionary<int, LevelNeededPopup>();
    static Sprite pill;
    static TMP_FontAsset font;
    static bool fontLooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live.Clear(); pill = null; font = null; fontLooked = false; Hold = 1.6f; Size = 1f; }   // Reload Domain is off: statics survive between plays

    /// The tag also closes once the player is this far from it (m).
    public static float CloseDistance = 7f;

    int key;
    Vector3 anchor;
    float age, since, punch, closing = -1f;
    Transform cam;

    /// owner = the thing that is too hard (one tag per owner). pos = where the tag floats. icon may be null.
    public static void Show(Object owner, Vector3 pos, Sprite icon, int level)
    {
        int k = owner != null ? owner.GetInstanceID() : 0;
        if (live.TryGetValue(k, out var p) && p != null && p.closing < 0f)
        {
            p.anchor = pos;
            p.since = 0f;
            p.punch = 1f;
            return;
        }
        var go = new GameObject("Level Needed Popup");
        p = go.AddComponent<LevelNeededPopup>();
        p.key = k;
        p.anchor = pos;
        p.Build(icon, level);
        live[k] = p;
        p.Place(true);
    }

    void Build(Sprite icon, int level)
    {
        var th = UIKitTheme.Get();
        if (th != null && th.lilita != null) { BuildKit(th, icon, level); return; }

        bool hasIcon = icon != null;
        float w = hasIcon ? 2.4f : 1.9f, h = 0.92f;

        var back = new GameObject("Back").AddComponent<SpriteRenderer>();
        back.transform.SetParent(transform, false);
        back.sprite = Pill();
        back.drawMode = SpriteDrawMode.Sliced;
        back.size = new Vector2(w, h);
        back.color = new Color(0.1f, 0.09f, 0.13f, 0.82f);
        back.sortingOrder = 18;

        float textX = 0f;
        if (hasIcon)
        {
            var ic = new GameObject("Icon").AddComponent<SpriteRenderer>();
            ic.transform.SetParent(transform, false);
            ic.sprite = icon;
            float iconH = 1.25f;   // a bit taller than the pill, sticking out like a badge
            float s = iconH / Mathf.Max(0.01f, icon.bounds.size.y);
            ic.transform.localScale = new Vector3(s, s, 1f);
            ic.transform.localPosition = new Vector3(-w * 0.5f + 0.42f, 0.04f, -0.01f);
            ic.sortingOrder = 19;
            textX = 0.42f;
        }

        var t = new GameObject("Text").AddComponent<TextMeshPro>();
        t.transform.SetParent(transform, false);
        t.transform.localPosition = new Vector3(textX, 0.01f, -0.02f);
        var f = Font();
        if (f != null) t.font = f;
        t.text = "LVL <color=#FF3B30>" + level + "</color>\n<size=88%>NEEDED</size>";
        t.fontSize = 3.1f;
        t.fontStyle = FontStyles.Bold;
        t.lineSpacing = -28f;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = Color.white;
        t.outlineWidth = 0.22f;
        t.outlineColor = new Color32(20, 16, 26, 255);
        t.rectTransform.sizeDelta = new Vector2(2.2f, 1f);
        t.sortingOrder = 20;
    }

    /// UI kit V4 world label: dark see-through box, the tool's icon, "LVL 2 NEEDED" in outlined Lilita One
    /// with the level in red, and a small tail pointing down at the thing.
    void BuildKit(UIKitTheme th, Sprite icon, int level)
    {
        bool hasIcon = icon != null;
        // design: 44 px tall box, 38 px icon, 14 px text (1 design px = 0.021 m here)
        const float px = 0.021f;
        float h = 44f * px, iconW = hasIcon ? 38f * px : 0f;
        var box = UIKit.Css(new Color(6 / 255f, 12 / 255f, 24 / 255f, 0.72f));

        var t = new GameObject("Text").AddComponent<TextMeshPro>();
        t.transform.SetParent(transform, false);
        t.font = th.lilita;
        if (th.lilitaOutline != null) { t.fontSharedMaterial = th.lilitaOutline; t.gameObject.AddComponent<KitTextFace>(); }
        t.text = "LVL <color=" + UIKit.RedHex + ">" + level + "</color>\nNEEDED";
        t.fontSize = 14f * px * 10f;
        t.lineSpacing = -22f;
        t.alignment = TextAlignmentOptions.MidlineLeft;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = Color.white;
        t.sortingOrder = 20;
        var size = t.GetPreferredValues(t.text);
        float textW = size.x;
        float w = 4f * px + iconW + 4f * px + textW + 12f * px;
        t.rectTransform.sizeDelta = new Vector2(textW + 0.05f, h);
        t.rectTransform.pivot = new Vector2(0f, 0.5f);
        t.transform.localPosition = new Vector3(-w * 0.5f + 4f * px + iconW + 4f * px, 0.01f, -0.02f);

        var back = new GameObject("Back").AddComponent<SpriteRenderer>();
        back.transform.SetParent(transform, false);
        back.sprite = th.round8 != null ? th.round8 : Pill();
        back.drawMode = SpriteDrawMode.Sliced;
        // the 9-sliced sprite's corners are 22 px at 100 px per unit = 0.22 m; scale the renderer so they come out ~8 design px
        float k = 8f * px / 0.22f;
        back.transform.localScale = new Vector3(k, k, 1f);
        back.size = new Vector2(w, h) / k;
        back.color = box;
        back.sortingOrder = 18;

        if (th.triangleDown != null)
        {
            var tail = new GameObject("Tail").AddComponent<SpriteRenderer>();
            tail.transform.SetParent(transform, false);
            tail.sprite = th.triangleDown;
            float tw = 14f * px, thh = 8f * px;
            tail.transform.localScale = new Vector3(tw / Mathf.Max(0.001f, tail.sprite.bounds.size.x), thh / Mathf.Max(0.001f, tail.sprite.bounds.size.y), 1f);
            tail.transform.localPosition = new Vector3(-w * 0.5f + 42f * px, -h * 0.5f - thh * 0.5f, 0f);
            tail.color = box;
            tail.sortingOrder = 18;
        }

        if (hasIcon)
        {
            var ic = new GameObject("Icon").AddComponent<SpriteRenderer>();
            ic.transform.SetParent(transform, false);
            ic.sprite = icon;
            float s = iconW / Mathf.Max(0.01f, Mathf.Max(icon.bounds.size.x, icon.bounds.size.y));
            ic.transform.localScale = new Vector3(s, s, 1f);
            ic.transform.localPosition = new Vector3(-w * 0.5f + 4f * px + iconW * 0.5f, 0f, -0.01f);
            ic.sortingOrder = 19;
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        age += dt;
        since += dt;
        punch = Mathf.MoveTowards(punch, 0f, dt * 7f);
        if (closing < 0f && (since >= Hold || PlayerFar())) closing = 0f;
        if (closing >= 0f)
        {
            closing += dt;
            if (closing >= 0.15f) { Destroy(gameObject); return; }
        }
        Place(false);
    }


    static Transform player;

    bool PlayerFar()
    {
        if (player == null) { var p = GameObject.FindWithTag("Player"); if (p == null) return false; player = p.transform; }
        Vector3 d = player.position - anchor; d.y = 0f;
        return d.magnitude > CloseDistance;
    }


    void Place(bool snap)
    {
        // pop in: 0.2 -> 1.25 in 0.1 s, settle to 1 in the next 0.12 s; every new failed hit gives it a small punch
        float s = age < 0.1f ? Mathf.Lerp(0.2f, 1.25f, age / 0.1f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((age - 0.1f) / 0.12f));
        s *= 1f + 0.2f * punch;
        if (closing >= 0f) s *= 1f - Mathf.Clamp01(closing / 0.15f);
        transform.localScale = Vector3.one * (s * Size);

        if (cam == null && Camera.main != null) cam = Camera.main.transform;
        // a little towards the camera, so the thing it belongs to doesn't cut through it
        Vector3 want = anchor - (cam != null ? cam.forward * 0.6f : Vector3.zero);
        transform.position = snap ? want : Vector3.Lerp(transform.position, want, 1f - Mathf.Exp(-12f * Time.deltaTime));
        if (cam != null) transform.rotation = cam.rotation;
    }

    void OnDestroy()
    {
        if (live.TryGetValue(key, out var p) && p == this) live.Remove(key);
    }

    /// The HUD's font if it is loaded (so the tag matches the rest of the UI), else TextMeshPro's default.
    static TMP_FontAsset Font()
    {
        if (fontLooked) return font;
        fontLooked = true;
        foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (f != null && f.name == "Alata-Regular SDF") { font = f; break; }
        return font;
    }

    /// Rounded rectangle, 9-sliced, made once.
    static Sprite Pill()
    {
        if (pill != null) return pill;
        const int N = 64, R = 20;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "LevelPopupPill" };
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float dx = Mathf.Max(0f, Mathf.Max(R - (x + 0.5f), (x + 0.5f) - (N - R)));
            float dy = Mathf.Max(0f, Mathf.Max(R - (y + 0.5f), (y + 0.5f) - (N - R)));
            float a = Mathf.Clamp01(R - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        pill = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
        pill.name = "LevelPopupPill";
        return pill;
    }
}
