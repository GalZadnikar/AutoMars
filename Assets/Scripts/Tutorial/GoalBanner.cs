using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The current goal, at the top of the screen between the minimap and the counters:
/// an icon, a short title and (optional) a progress bar with a number.
///
///   GoalBanner.Show("CLEAR THE SAND PILE", icon, () => field.Progress);
///   yield return GoalBanner.Complete(5);   // tick, bar turns green, 5 coins fly to the counter, the banner slides out
///
/// The tutorial uses it for every step; tasks later can use the same two calls.
/// It sits on a scene object (MobileUI/SafeArea/GoalBanner): that object's rect is the place and size of the banner,
/// the fields below are its look. The children are built at start.
public class GoalBanner : MonoBehaviour
{
    public static GoalBanner Instance { get; private set; }
    /// A goal is on screen right now.
    public static bool Visible => Instance != null && Instance.shown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Header("Look")]
    public Sprite panelSprite;
    public Color panelColor = new Color(0.16f, 0.13f, 0.24f, 0.92f);
    [Tooltip("Panel colour once the goal is done")]
    public Color doneColor = new Color(0.13f, 0.3f, 0.2f, 0.95f);
    [Tooltip("Shown when a goal has no icon of its own")]
    public Sprite defaultIcon;
    [Tooltip("Pops over the icon when the goal is done")]
    public Sprite checkSprite;
    public Color checkColor = new Color(0.5f, 1f, 0.45f);
    [Tooltip("Optional rounded sprite for the progress bar (sliced). Empty = plain rectangles")]
    public Sprite barSprite;
    public Color barBack = new Color(0f, 0f, 0f, 0.55f);
    public Color barFill = new Color(1f, 0.78f, 0.25f);
    public Color barDone = new Color(0.45f, 0.9f, 0.4f);
    public TMP_FontAsset font;
    public Material fontMaterial;
    public float titleSize = 34f;
    public float valueSize = 24f;
    public float barHeight = 34f;

    [Header("Timing")]
    public float slideTime = 0.35f;
    [Tooltip("Seconds the finished goal stays on screen before it slides out")]
    public float doneHold = 0.9f;

    struct Data
    {
        public string title;
        public Sprite icon;
        public Func<float> progress;
        public Func<string> text;
    }

    RectTransform root, fillRt, barRt, titleRt, checkRt;
    CanvasGroup group;
    Image panel, iconImg, check, fill;
    TMP_Text title, value;
    Vector2 restPos;
    bool shown, completing, hasPending;
    Data current, pending;
    float shownProgress = -1f, punch;
    string shownText;
    Coroutine routine;

    // ------------------------------------------------------------------ API

    /// Shows a goal (replaces the one on screen). progress: 0..1 each frame, null = no bar.
    /// progressText: what the bar says, null = "37%".
    public static void Show(string title, Sprite icon = null, Func<float> progress = null, Func<string> progressText = null)
    {
        if (Instance == null) return;
        Instance.Queue(new Data { title = title, icon = icon, progress = progress, text = progressText });
    }

    /// The goal on screen is done: tick, coins fly to the counter, then it slides out.
    /// Yield on the result to wait until it is gone. The coins are paid even when no banner is shown.
    public static Coroutine Complete(int coins = 0)
    {
        if (Instance == null || !Instance.isActiveAndEnabled || (!Instance.shown && Instance.routine == null))
        {
            if (coins > 0 && Economy.Instance != null) Economy.Instance.Add(ResourceKind.Coins, coins);
            return null;
        }
        return Instance.StartCoroutine(Instance.CompleteRoutine(coins));
    }

    /// Slides the banner out without the "done" part.
    public static void Hide()
    {
        var b = Instance;
        if (b == null || !b.isActiveAndEnabled) return;
        b.hasPending = false;
        if (b.completing) return;   // already on its way out
        if (b.routine != null) b.StopCoroutine(b.routine);
        b.routine = b.StartCoroutine(b.HideRoutine());
    }

    // ------------------------------------------------------------------ lifecycle

    void Awake()
    {
        Instance = this;
        Build();
        group.alpha = 0f;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Build()
    {
        root = (RectTransform)transform;
        restPos = root.anchoredPosition;
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        panel = GetComponent<Image>();
        if (panel == null) panel = gameObject.AddComponent<Image>();
        panel.sprite = panelSprite;
        panel.type = panelSprite != null ? Image.Type.Sliced : Image.Type.Simple;
        panel.color = panelColor;
        panel.raycastTarget = false;

        float h = Mathf.Max(60f, root.rect.height);
        float iconSize = h - 36f, left = 18f + iconSize + 14f;

        var iconRt = Rect("Icon", root);
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0f, 0.5f);
        iconRt.pivot = new Vector2(0f, 0.5f);
        iconRt.anchoredPosition = new Vector2(18f, 0f);
        iconRt.sizeDelta = new Vector2(iconSize, iconSize);
        iconImg = iconRt.gameObject.AddComponent<Image>();
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;

        checkRt = Rect("Check", iconRt);
        checkRt.anchorMin = Vector2.zero; checkRt.anchorMax = Vector2.one;
        checkRt.offsetMin = checkRt.offsetMax = Vector2.zero;
        check = checkRt.gameObject.AddComponent<Image>();
        check.sprite = checkSprite;
        check.color = checkColor;
        check.preserveAspect = true;
        check.raycastTarget = false;
        check.gameObject.SetActive(false);

        titleRt = Rect("Title", root);
        titleRt.anchorMin = Vector2.zero; titleRt.anchorMax = Vector2.one;
        title = Text(titleRt, titleSize);
        title.enableAutoSizing = true;
        title.fontSizeMin = 18f;
        title.fontSizeMax = titleSize;
        title.textWrappingMode = TextWrappingModes.Normal;

        barRt = Rect("Bar", root);
        barRt.anchorMin = new Vector2(0f, 0f); barRt.anchorMax = new Vector2(1f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.offsetMin = new Vector2(left, 14f);
        barRt.offsetMax = new Vector2(-16f, 14f + barHeight);
        var back = barRt.gameObject.AddComponent<Image>();
        Style(back, barBack);

        fillRt = Rect("Fill", barRt);
        fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = new Vector2(0f, 1f);
        fillRt.offsetMin = new Vector2(3f, 3f); fillRt.offsetMax = new Vector2(-3f, -3f);
        fill = fillRt.gameObject.AddComponent<Image>();
        Style(fill, barFill);

        var valueRt = Rect("Value", barRt);
        valueRt.anchorMin = Vector2.zero; valueRt.anchorMax = Vector2.one;
        valueRt.offsetMin = valueRt.offsetMax = Vector2.zero;
        value = Text(valueRt, valueSize);

        Layout(left, false);
    }

    void Style(Image img, Color c)
    {
        img.sprite = barSprite;
        img.type = barSprite != null ? Image.Type.Sliced : Image.Type.Simple;
        img.color = c;
        img.raycastTarget = false;
    }

    void Layout(float left, bool bar)
    {
        barRt.gameObject.SetActive(bar);
        titleRt.offsetMin = new Vector2(left, bar ? 14f + barHeight + 4f : 10f);
        titleRt.offsetMax = new Vector2(-16f, -8f);
    }

    TMP_Text Text(RectTransform rt, float size)
    {
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        if (fontMaterial != null) t.fontSharedMaterial = fontMaterial;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    // ------------------------------------------------------------------ showing

    void Queue(Data d)
    {
        if (!isActiveAndEnabled) return;
        if (completing) { pending = d; hasPending = true; return; }   // shown once the finished goal has left
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(SwapTo(d));
    }

    IEnumerator SwapTo(Data d)
    {
        if (shown || group.alpha > 0.01f) yield return Slide(false);
        Apply(d);
        shown = true;
        yield return Slide(true);
        routine = null;
    }

    IEnumerator HideRoutine()
    {
        yield return Slide(false);
        shown = false;
        routine = null;
    }

    void Apply(Data d)
    {
        current = d;
        title.text = d.title;
        iconImg.sprite = d.icon != null ? d.icon : defaultIcon;
        iconImg.enabled = iconImg.sprite != null;
        iconImg.color = Color.white;
        check.gameObject.SetActive(false);
        panel.color = panelColor;
        fill.color = barFill;
        shownProgress = -1f;
        shownText = null;
        float left = 18f + (root.rect.height - 36f) + 14f;
        Layout(left, d.progress != null);
        if (d.progress != null) SetProgress(Mathf.Clamp01(d.progress()), true);
    }

    IEnumerator Slide(bool on)
    {
        float from = group.alpha, to = on ? 1f : 0f;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.01f, slideTime))
        {
            float k = Mathf.Lerp(from, to, t);
            float e = on ? 1f - (1f - k) * (1f - k) : k * k;
            group.alpha = k;
            root.anchoredPosition = restPos + Vector2.up * ((1f - e) * 180f) + (on ? Vector2.down * (Mathf.Sin(t * Mathf.PI) * 10f) : Vector2.zero);
            yield return null;
        }
        group.alpha = to;
        root.anchoredPosition = on ? restPos : restPos + Vector2.up * 180f;
    }

    void SetProgress(float p, bool instant)
    {
        float shownNow = instant || shownProgress < 0f ? p : Mathf.MoveTowards(shownProgress, p, Time.unscaledDeltaTime * 1.5f);
        if (!Mathf.Approximately(shownNow, shownProgress))
        {
            if (!instant && shownNow > shownProgress + 0.0005f && punch < 0.3f) punch = 0.3f;
            shownProgress = shownNow;
            fillRt.anchorMax = new Vector2(Mathf.Clamp01(shownNow), 1f);
        }
        string s = current.text != null ? current.text() : Mathf.FloorToInt(p * 100f + 0.001f) + "%";
        if (s != shownText) { shownText = s; value.text = s; }
    }

    void Update()
    {
        if (shown && !completing && current.progress != null) SetProgress(Mathf.Clamp01(current.progress()), false);
        if (punch > 0f) punch = Mathf.MoveTowards(punch, 0f, Time.unscaledDeltaTime * 4f);
        float s = 1f + 0.08f * punch * punch;
        root.localScale = new Vector3(s, s, 1f);
    }

    IEnumerator CompleteRoutine(int coins)
    {
        while (routine != null) yield return null;   // still sliding in
        if (!shown) { Pay(coins); yield break; }
        completing = true;

        if (current.progress != null)
        {
            shownProgress = 1f;
            fillRt.anchorMax = Vector2.one;
            fill.color = barDone;
            value.text = "DONE";
            shownText = "DONE";
        }
        panel.color = doneColor;
        punch = 1f;
        if (checkSprite != null)
        {
            check.gameObject.SetActive(true);
            iconImg.color = new Color(1f, 1f, 1f, 0.35f);
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.3f)
            {
                float e = 1f - (1f - t) * (1f - t);
                checkRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1f, e + Mathf.Sin(t * Mathf.PI) * 0.35f);
                yield return null;
            }
            checkRt.localScale = Vector3.one;
        }
        Pay(coins);
        yield return new WaitForSecondsRealtime(doneHold);
        yield return Slide(false);
        shown = false;
        completing = false;
        if (hasPending)
        {
            hasPending = false;
            routine = StartCoroutine(SwapTo(pending));
        }
    }

    void Pay(int coins)
    {
        if (coins <= 0) return;
        CoinFly.Burst(root.TransformPoint(root.rect.center), coins);
    }
}
