using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Colours, sizes and small builders of the game UI kit (design V4). Shared by the editor builder (UIKitBuilder)
/// and by UI that builds itself at runtime (GoalBanner, GameToast, AirSupply bar ...).
/// The design was drawn on a 390 x 844 phone; the canvas is 1080 wide, so 1 design px = K canvas units.
public static class UIKit
{
    public const float K = 1080f / 390f;
    public static float D(float designPx) => designPx * K;

    // ------------------------------------------------------------------ colours (from the design's stylesheet)
    public static readonly Color Ink = Hex("0b1426");            // outlines, dark text
    public static readonly Color Navy = Hex("17233d");           // coin / gem pills
    public static readonly Color TintBg = Css(new Color(6 / 255f, 12 / 255f, 24 / 255f, 0.55f));
    public static readonly Color TintDark = Css(new Color(6 / 255f, 12 / 255f, 24 / 255f, 0.72f));
    public static readonly Color ChipBg = Css(new Color(6 / 255f, 12 / 255f, 24 / 255f, 0.60f));
    public static readonly Color GoalBg = Css(new Color(8 / 255f, 14 / 255f, 28 / 255f, 0.90f));
    public static readonly Color GlassBg = Css(new Color(7 / 255f, 14 / 255f, 28 / 255f, 0.80f));
    public static readonly Color GlassLine = Css(new Color(170 / 255f, 205 / 255f, 1f, 0.22f));
    public static readonly Color Label = Hex("8fb6e0");
    public static readonly Color Muted = Hex("9fb3cf");
    public static readonly Color Soft = Hex("c7d4e6");
    public static readonly Color Good = Hex("5ff08f");
    public static readonly Color Bad = Hex("ff6b6b");
    public static readonly Color Red = Hex("ff5a5a");
    public static readonly Color RedSoft = Hex("ff8a8a");
    public static readonly Color Yellow = Hex("ffd23f");
    public static readonly Color Orange = Hex("ffad5c");
    public static readonly Color Cyan = Hex("4fd6ff");
    public static readonly Color BarTrack = Css(new Color(1f, 1f, 1f, 0.16f));
    public static readonly Color BarBlue = Hex("4fc3ff");
    public static readonly Color HpGreen = Hex("5fdc7a");
    public static readonly Color AirBlue = Hex("7fdcff");
    public static readonly Color PipOn = Hex("3aa8f5");
    public static readonly Color PipOff = Css(new Color(160 / 255f, 190 / 255f, 230 / 255f, 0.22f));
    public static readonly Color Text = Hex("eaf6ff");

    public const string GoodHex = "#5FF08F", BadHex = "#FF6B6B", OrangeHex = "#FFAD5C", RedHex = "#FF5A5A";

    public static Color Hex(string h)
    {
        ColorUtility.TryParseHtmlString("#" + h, out var c);
        return c;
    }

    /// The colour with the design's alpha `a` (converted with Css).
    public static Color A(Color c, float a) { c.a = a; return Css(c); }

    // 0 = not looked yet, 1 = linear, 2 = gamma. No initializer: the colour fields above use it while the class
    // is being set up, before any initializer written below them would have run.
    static int linear;
    static bool Linear
    {
        get
        {
            if (linear == 0)
            {
                try { linear = QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 2; }
                catch { return true; }
            }
            return linear == 1;
        }
    }

    /// A see-through colour from the design (CSS rgba) for this project's UI. The project renders in Linear colour
    /// space, where Unity blends the UI in linear light: a dark see-through panel looks much lighter and a light
    /// see-through line much stronger than in the browser. This picks the alpha that gives about the design's look
    /// (dark colours over the world, light colours over dark panels).
    public static Color Css(Color c)
    {
        if (c.a >= 0.999f || c.a <= 0.001f || !Linear) return c;
        float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
        c.a = lum < 0.5f ? 1f - Mathf.Pow(1f - c.a, 2.2f) : Mathf.Pow(c.a, 2.2f);
        return c;
    }

    public static UIKitTheme Theme => UIKitTheme.Get();

    // ------------------------------------------------------------------ text

    public enum Style
    {
        /// Lilita One with the thick dark outline (tools, weapons, popups). Picks the thinner one for big sizes.
        Outline,
        /// Lilita One with a soft shadow (the flat top bar).
        Shadow,
        /// Lilita One for the coloured pack buttons.
        Button,
        /// Lilita One, no effect (dark text on light / yellow).
        Plain,
        /// Rubik, body text.
        Body,
    }

    public static void Apply(TMP_Text t, Style style, float designPx)
    {
        var th = Theme;
        t.fontSize = designPx * K;
        t.fontStyle = FontStyles.Normal;
        if (th == null) { t.fontStyle = FontStyles.Bold; return; }
        if (style == Style.Body)
        {
            if (th.rubik != null) { t.font = th.rubik; t.fontSharedMaterial = th.rubik.material; }
            t.characterSpacing = 0f;
            return;
        }
        if (th.lilita == null) return;
        t.font = th.lilita;
        Material m = th.lilita.material;
        if (style == Style.Outline) m = designPx >= 18f && th.lilitaOutlineBig != null ? th.lilitaOutlineBig : th.lilitaOutline;
        else if (style == Style.Shadow) m = th.lilitaShadow;
        else if (style == Style.Button) m = th.lilitaButton;
        if (m != null) t.fontSharedMaterial = m;
        t.characterSpacing = 2f;   // .02em
        // outlined text: the letters are drawn again over all the outlines (TMP's own outlines cut the letter before)
        bool outlined = style == Style.Outline || style == Style.Button;
        var face = t.GetComponent<KitTextFace>();
        if (outlined && face == null) t.gameObject.AddComponent<KitTextFace>();
        else if (face != null) face.enabled = outlined;
    }

    /// The kit's outlined letters on a text that a script made (labels in the world, small HUD lines): Lilita One, one
    /// outline behind all the letters. Size, colour and place stay as they are. They all share the kit's material, so
    /// many labels cost less to draw than with an outline of their own.
    /// thin = for very big signs (a "!" over a thing): the outline grows with the letters and would swallow them.
    public static void Outlined(TMP_Text t, bool thin = false)
    {
        if (t == null) return;
        var th = Theme;
        if (th == null || th.lilita == null || th.lilitaOutline == null)
        {
            t.fontStyle = FontStyles.Bold;
            t.outlineWidth = 0.25f;
            t.outlineColor = new Color32(20, 18, 30, 255);
            return;
        }
        t.fontStyle = FontStyles.Normal;
        t.font = th.lilita;
        t.fontSharedMaterial = thin && th.lilitaOutlineBig != null ? th.lilitaOutlineBig : th.lilitaOutline;
        t.characterSpacing = 2f;
        if (t.GetComponent<KitTextFace>() == null) t.gameObject.AddComponent<KitTextFace>();
    }

    /// One line that has to stay inside its box: it is `designPx` big and gets smaller, down to `minPx`, when the words
    /// need more room. `side` = empty space left and right (all in design pixels).
    public static void Fit(TMP_Text t, float designPx, float minPx, float side = 0f)
    {
        if (t == null) return;
        t.fontSizeMax = designPx * K;
        t.fontSizeMin = minPx * K;
        t.enableAutoSizing = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.margin = new Vector4(side * K, 0f, side * K, 0f);
    }

    public static TextMeshProUGUI Txt(string name, Transform parent, string text, float designPx, Color c, TextAlignmentOptions align, Style style)
    {
        var t = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        Apply(t, style, designPx);
        t.text = text;
        t.color = c;
        t.alignment = align;
        t.raycastTarget = false;
        t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.margin = Vector4.zero;
        return t;
    }

    // ------------------------------------------------------------------ rects and images

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    public static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    /// Top-left anchored, like the design's absolute positions (y grows downwards: pass the design's top as a positive number).
    public static void TopLeft(RectTransform r, float x, float y, float w, float h)
        => Place(r, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h));

    public static void Stretch(RectTransform r, float inset = 0f) => Stretch(r, inset, inset, inset, inset);

    public static void Stretch(RectTransform r, float left, float bottom, float right, float top)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = new Vector2(left, bottom);
        r.offsetMax = new Vector2(-right, -top);
    }

    public static Image Img(string name, Transform parent, Sprite s, Color c, bool raycast = false)
    {
        var img = Rect(name, parent).gameObject.AddComponent<Image>();
        img.sprite = s;
        img.color = c;
        img.raycastTarget = raycast;
        if (s != null && s.border != Vector4.zero) img.type = Image.Type.Sliced;
        return img;
    }

    /// An icon with the V4 black outline (outlinePx in design px; 0 = none).
    public static Image Icon(string name, Transform parent, Sprite s, float outlinePx = 0f, Color? outline = null)
    {
        var img = Img(name, parent, s, Color.white);
        img.preserveAspect = true;
        if (outlinePx > 0f) AddOutline(img.gameObject, outlinePx, outline ?? Color.black);
        return img;
    }

    public static IconOutline AddOutline(GameObject go, float outlinePx, Color c)
    {
        var o = go.GetComponent<IconOutline>();
        if (o == null) o = go.AddComponent<IconOutline>();
        o.distance = outlinePx * K;
        o.color = c;
        return o;
    }

    /// V4 rule: 1.5 px under 36 px, 2 px from 36 px, 2.5 px from 56 px (design sizes).
    public static float OutlineFor(float iconDesignPx) => iconDesignPx >= 56f ? 2.5f : iconDesignPx >= 36f ? 2f : 1.5f;

    /// A rounded panel: fill + hairline border (both 9-sliced).
    public static Image Panel(string name, Transform parent, Sprite fill, Color fillColor, Sprite ring, Color ringColor, bool raycast = false)
    {
        var bg = Img(name, parent, fill, fillColor, raycast);
        if (ring != null)
        {
            var r = Img("Line", bg.transform, ring, ringColor);
            Stretch(r.rectTransform);
        }
        return bg;
    }

    /// A pack button (Btn_TextButton_Square01_*) with a Lilita label.
    public static Button Btn(string name, Transform parent, Sprite s, string label, float designPx, out TextMeshProUGUI text)
    {
        var img = Img(name, parent, s, Color.white, true);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        text = null;
        if (label != null)
        {
            text = Txt("Label", img.transform, label, designPx, Color.white, TextAlignmentOptions.Center, Style.Button);
            // the pack's button art has its face a little above the middle (a darker lip at the bottom)
            Stretch(text.rectTransform, 12f, 14f, 12f, 4f);
        }
        return b;
    }

    /// Sets a fill bar: the rect stretches from the left edge to `f` of its parent.
    public static void SetFill(RectTransform fill, float f)
    {
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(Mathf.Clamp01(f), 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
    }
}
