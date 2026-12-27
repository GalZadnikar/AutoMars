using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// One screen overlay shared by every cinematic part of the game flow. It lives across scene loads
/// (DontDestroyOnLoad), so the intro's white flash, the black bars and the SKIP button stay on screen
/// while the game scene loads and its crash arrival takes over.
///   Fade      - full-screen colour (white flash, black)
///   Bars      - black cinematic bars top and bottom (= "you have no control now")
///   Caption   - one line of story text above the bottom bar, typed in
///   Heat      - orange glow at the screen edges (atmosphere entry)
///   Skip      - SKIP button top right; null hides it
/// Created on first use. Call SetFont once (the scene components pass the HUD font).
public class CinematicOverlay : MonoBehaviour
{
    static CinematicOverlay instance;

    public static CinematicOverlay Get()
    {
        if (instance == null)
        {
            var go = new GameObject("Cinematic Overlay");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CinematicOverlay>();
            instance.Build();
        }
        return instance;
    }

    public static bool Exists => instance != null;

    const float BarHeight = 190f;   // reference 1080 x 1920
    const float InGameCaption = 780f;       // the story line's height while the HUD is there: over the tool cards and popups
    const float InGameCaptionWide = 400f;   // on a wide screen the tool cards are far to the side: lower, unless a popup is open

    Canvas canvas;
    RectTransform topBar, bottomBar;
    Image fade, heat;
    TMP_Text caption;
    Button skipButton;
    TMP_Text skipLabel;
    CanvasGroup skipGroup;
    Action onSkip;

    // animated values
    float fadeFrom, fadeTo, fadeT = 1f, fadeTime = 0.01f;
    float barsFrom, barsTo, barsT = 1f, barsTime = 0.01f, bars;
    float heatNow, heatTarget;
    string captionFull = "";
    float captionAge, captionLife, captionTypeSpeed = 45f;

    // ---------- public API ----------

    /// The font for the caption and SKIP. Only the font: its default material gets the outline set here
    /// (a shared preset material like 'HUD Text Outline' showed garbled glyphs while the dynamic atlas was still filling).
    /// Font for the caption and SKIP. `captionMaterial` = a material preset of that font with the outline baked in
    /// (the HUD's 'HUD Text Outline'). The outline is never set through TMP's outlineWidth here: changing it at
    /// runtime on these texts rendered garbled glyphs.
    public static void SetFont(TMP_FontAsset font, Material captionMaterial = null)
    {
        var o = Get();
        if (font == null || o.Dress()) return;   // (with the UI kit in the project all texts have the kit's letters)
        o.caption.font = font;
        o.caption.fontSharedMaterial = captionMaterial != null ? captionMaterial : font.material;
        o.skipLabel.font = font;
        o.skipLabel.fontSharedMaterial = font.material;
    }

    /// The letters of the UI kit for the caption and SKIP. False = there is no kit.
    bool Dress()
    {
        var kit = UIKitTheme.Get();
        if (kit == null || kit.lilita == null) return false;
        UIKit.Outlined(caption, true);
        UIKit.Outlined(skipLabel);
        return true;
    }

    /// Fades the full-screen colour to `alpha` over `seconds` (unscaled time).
    public static void Fade(Color color, float alpha, float seconds)
    {
        var o = Get();
        float now = o.fade.color.a;
        color.a = now;
        o.fade.color = color;
        o.fadeFrom = now; o.fadeTo = alpha; o.fadeT = 0f; o.fadeTime = Mathf.Max(0.0001f, seconds);
    }

    public static void SetFade(Color color, float alpha)
    {
        var o = Get();
        color.a = alpha;
        o.fade.color = color;
        o.fadeFrom = o.fadeTo = alpha; o.fadeT = 1f;
    }

    public static float FadeAlpha => instance != null ? instance.fade.color.a : 0f;

    public static void Bars(bool on, float seconds)
    {
        var o = Get();
        o.barsFrom = o.bars; o.barsTo = on ? 1f : 0f; o.barsT = 0f; o.barsTime = Mathf.Max(0.0001f, seconds);
    }

    public static void Caption(string text, Color color, float seconds)
    {
        var o = Get();
        o.captionFull = text ?? "";
        o.caption.color = color;
        o.captionAge = 0f;
        o.captionLife = seconds;
        o.caption.text = "";
        o.PlaceCaption();
    }

    public static void ClearCaption()
    {
        if (instance == null) return;
        instance.captionLife = 0f;
        instance.caption.text = "";
    }

    /// 0 = none, 1 = strong orange edges. Eases towards the value.
    /// 0 = none, 1 = strong orange edges. Eases towards the value (instant = jump there).
    public static void Heat(float amount, bool instant = false)
    {
        var o = Get();
        o.heatTarget = Mathf.Clamp01(amount);
        if (instant) o.heatNow = o.heatTarget;
    }

    public static void Skip(Action action, string label = "SKIP")
    {
        var o = Get();
        o.onSkip = action;
        o.skipLabel.text = label + "  <size=80%>>></size>";
        o.skipButton.gameObject.SetActive(action != null);
    }

    /// Everything off at once (after the last cinematic part).
    public static void Clear(float seconds)
    {
        if (instance == null) return;
        Bars(false, seconds);
        Heat(0f);
        ClearCaption();
        Skip(null);
    }

    // ---------- building ----------

    void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;   // above the HUD (50), the debug menu and popups
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0f;
        gameObject.AddComponent<GraphicRaycaster>();

        heat = MakeImage("Heat", transform, MakeVignette(), new Color(1f, 0.42f, 0.1f, 0f));
        Stretch(heat.rectTransform);

        topBar = MakeImage("Top Bar", transform, null, Color.black).rectTransform;
        topBar.anchorMin = new Vector2(0f, 1f); topBar.anchorMax = new Vector2(1f, 1f);
        topBar.pivot = new Vector2(0.5f, 0f);
        topBar.sizeDelta = new Vector2(0f, BarHeight);
        bottomBar = MakeImage("Bottom Bar", transform, null, Color.black).rectTransform;
        bottomBar.anchorMin = new Vector2(0f, 0f); bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 1f);
        bottomBar.sizeDelta = new Vector2(0f, BarHeight);

        var capGo = new GameObject("Caption", typeof(RectTransform));
        capGo.transform.SetParent(transform, false);
        var crt = (RectTransform)capGo.transform;
        crt.anchorMin = new Vector2(0f, 0f); crt.anchorMax = new Vector2(1f, 0f);
        crt.pivot = new Vector2(0.5f, 0f);
        crt.anchoredPosition = new Vector2(0f, BarHeight + 70f);
        crt.sizeDelta = new Vector2(-120f, 220f);
        caption = capGo.AddComponent<TextMeshProUGUI>();
        caption.fontSize = 52;
        caption.alignment = TextAlignmentOptions.Bottom;
        caption.textWrappingMode = TextWrappingModes.Normal;
        caption.raycastTarget = false;

        fade = MakeImage("Fade", transform, null, new Color(1f, 1f, 1f, 0f));
        Stretch(fade.rectTransform);
        fade.raycastTarget = false;

        // SKIP sits on top of the fade so it can be pressed during the white flash too
        var skipGo = new GameObject("Skip", typeof(RectTransform));
        skipGo.transform.SetParent(transform, false);
        var srt = (RectTransform)skipGo.transform;
        srt.anchorMin = srt.anchorMax = new Vector2(1f, 1f);
        srt.pivot = new Vector2(1f, 1f);
        srt.anchoredPosition = new Vector2(-36f, -60f);
        srt.sizeDelta = new Vector2(250f, 96f);
        var bg = skipGo.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.45f);
        skipButton = skipGo.AddComponent<Button>();
        skipButton.targetGraphic = bg;
        skipButton.onClick.AddListener(() => { var a = onSkip; onSkip = null; skipButton.gameObject.SetActive(false); a?.Invoke(); });
        skipGroup = skipGo.AddComponent<CanvasGroup>();
        var lblGo = new GameObject("Label", typeof(RectTransform));
        lblGo.transform.SetParent(skipGo.transform, false);
        Stretch((RectTransform)lblGo.transform);
        skipLabel = lblGo.AddComponent<TextMeshProUGUI>();
        skipLabel.fontSize = 40;
        skipLabel.alignment = TextAlignmentOptions.Center;
        skipLabel.color = new Color(1f, 1f, 1f, 0.9f);
        skipLabel.raycastTarget = false;
        skipLabel.text = "SKIP";
        Dress();
        skipGo.SetActive(false);

        ApplyBars(0f);
        ApplyScreenLayout();
        ScreenLayout.OnChanged += ApplyScreenLayout;
    }

    void OnDestroy() { ScreenLayout.OnChanged -= ApplyScreenLayout; }

    /// Landscape (web 16:9): the canvas is 1920 units tall on a short screen, so the texts get bigger to stay readable.
    void ApplyScreenLayout()
    {
        bool landscape = Screen.width > Screen.height;
        if (caption != null) caption.fontSize = landscape ? 80 : 52;
        if (skipLabel != null) skipLabel.fontSize = landscape ? 58 : 40;
        if (skipButton != null) ((RectTransform)skipButton.transform).sizeDelta = landscape ? new Vector2(350f, 124f) : new Vector2(250f, 96f);
    }

    static Image MakeImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // soft edge glow: transparent middle, opaque edges
    static Sprite MakeVignette()
    {
        const int w = 64, h = 112;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Sqrt(u * u * 0.8f + v * v * 0.8f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.15f, d));
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
    }

    // ---------- animation ----------

    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        if (fadeT < 1f)
        {
            fadeT = Mathf.Min(1f, fadeT + dt / fadeTime);
            var c = fade.color;
            c.a = Mathf.Lerp(fadeFrom, fadeTo, Mathf.SmoothStep(0f, 1f, fadeT));
            fade.color = c;
        }

        if (barsT < 1f)
        {
            barsT = Mathf.Min(1f, barsT + dt / barsTime);
            ApplyBars(Mathf.Lerp(barsFrom, barsTo, Mathf.SmoothStep(0f, 1f, barsT)));
        }

        heatNow = Mathf.MoveTowards(heatNow, heatTarget, dt * 1.6f);
        var hc = heat.color;
        hc.a = heatNow * (0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 23f));
        heat.color = hc;

        if (captionLife > 0f)
        {
            captionAge += dt;
            PlaceCaption();   // (a popup may open or close meanwhile)
            int n = Mathf.Min(captionFull.Length, Mathf.FloorToInt(captionAge * captionTypeSpeed));
            caption.text = captionFull.Substring(0, n);
            var cc = caption.color;
            cc.a = Mathf.Clamp01((captionLife - captionAge) / 0.35f) * Mathf.Clamp01(captionAge / 0.15f);
            caption.color = cc;
            if (captionAge >= captionLife) { captionLife = 0f; caption.text = ""; }
        }

        if (skipButton.gameObject.activeSelf)
            skipGroup.alpha = (0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f)) * Mathf.Clamp01(1f - 1.2f * fade.color.a);   // gone while the screen is white
    }

    void ApplyBars(float k)
    {
        bars = k;
        topBar.anchoredPosition = new Vector2(0f, -BarHeight * k);
        bottomBar.anchoredPosition = new Vector2(0f, BarHeight * k);
        PlaceCaption();
    }

    /// A popup lies over the lower part of the screen.
    static bool PopupOpen => (OutpostPanel.Instance != null && OutpostPanel.Instance.Covering)
        || (BaseUpgradePanel.Instance != null && BaseUpgradePanel.Instance.Covering)
        || (RoverPanel.Instance != null && RoverPanel.Instance.Showing);

    /// Above the bottom bar while it is in, above the HUD's tool bar once it has slid away. In the game (there is a
    /// player) always above the tool cards on the left and above the popups, so the line never lies on top of them.
    void PlaceCaption()
    {
        if (caption == null) return;
        float y = BarHeight * bars + 70f + (1f - bars) * 300f;
        if (PlayerHealth.Instance != null) y = Mathf.Max(y, ScreenLayout.IsLandscape && !PopupOpen ? InGameCaptionWide : InGameCaption);
        ((RectTransform)caption.transform).anchoredPosition = new Vector2(0f, y);
    }
}
