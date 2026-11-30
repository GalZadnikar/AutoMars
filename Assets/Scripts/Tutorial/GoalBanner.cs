using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The current goal, centred at the top of the screen (UI kit V5):
///                 STEP 4 OF 10
///   ┌──────────────────────────────────┐ (coin) +5
///   │ [icon]      RUN TO THE BASE      │
///   │        [=======  18 m  ------]   │
///   └──────────────────────────────────┘
/// The step (or GOAL) sits over a navy card with a steel-blue rim; the icon on the left, the outlined title,
/// a thick bar with the value inside it, the coin reward on the top-right corner.
///
///   GoalBanner.Show("CLEAR THE SAND PILE", icon, () => field.Progress);
///   yield return GoalBanner.Complete(5);   // tick, bar turns green, 5 coins fly to the counter, the card slides out
///
/// The label and the reward come from LabelFor / RewardFor (the tutorial sets them: "STEP 4 OF 10", +5);
/// without them the label says GOAL and there is no reward.
/// It sits on a scene object (MobileUI/SafeArea/GoalBanner): that object's top edge and width are the card's place
/// and width (the label goes over it); its height follows the content. The children are built at start.
public class GoalBanner : MonoBehaviour
{
    public static GoalBanner Instance { get; private set; }
    /// A goal is on screen right now.
    public static bool Visible => Instance != null && Instance.shown;

    /// The small label over the card ("STEP 4 OF 10"). Null or none = "GOAL".
    public static Func<string> LabelFor;
    /// Coins shown on the card's corner (what finishing pays). 0 or none = not shown.
    public static Func<int> RewardFor;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; LabelFor = null; RewardFor = null; }

    [Header("Look")]
    [Tooltip("Shown when a goal has no icon of its own")]
    public Sprite defaultIcon;
    [Tooltip("Pops over the icon when the goal is done")]
    public Sprite checkSprite;
    public Color checkColor = new Color(0.5f, 1f, 0.45f);
    [Tooltip("Card colour once the goal is done")]
    public Color doneColor = new Color(0.07f, 0.24f, 0.15f, 0.96f);
    public string defaultLabel = "GOAL";

    [Header("Older look fields (used when the UI kit theme is missing)")]
    public Sprite panelSprite;
    public Color panelColor = new Color(0.16f, 0.13f, 0.24f, 0.92f);
    public Sprite barSprite;
    public TMP_FontAsset font;
    public Material fontMaterial;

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

    // layout in design px (x UIKit.K); the card's border box, its 3 px rim inside it
    const float Rim = 3f, CardH = 58f, CardHNoBar = 46f;
    const float IconX = 7f, IconSize = 40f, TitleL = 51f, TitleR = 9f, TitleH = 18f;
    const float BarL = 57f, BarR = 13f, BarB = 10f, BarH = 14f;
    static readonly Color FillColor = new Color(14 / 255f, 26 / 255f, 50 / 255f, 0.94f);

    RectTransform root, fillRt, barRt, titleRt, checkRt, iconRt, rewardRt, coinRt;
    CanvasGroup group;
    Image card, iconImg, check, fill;
    TMP_Text title, value, label, rewardText;
    Sprite barSpriteBlue, barSpriteGreen;
    Vector2 restPos;
    bool shown, completing, hasPending;
    Data current, pending;
    float shownProgress = -1f, punch;
    string shownText;
    Coroutine routine;

    static float K => UIKit.K;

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
        var th = UIKit.Theme;
        root = (RectTransform)transform;
        // the card hangs from its top edge and grows downwards
        if (!Mathf.Approximately(root.pivot.y, 1f))
        {
            var top = root.TransformPoint(new Vector3(root.rect.center.x, root.rect.yMax, 0f));
            root.pivot = new Vector2(root.pivot.x, 1f);
            root.position = top;
        }
        restPos = root.anchoredPosition;

        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        var oldImg = GetComponent<Image>();
        if (oldImg != null) oldImg.enabled = false;

        // drop shadow, fill (tinted, turns green when done), rim (dark outline + steel blue)
        var shadow = UIKit.Img("Shadow", root, th != null ? th.round9 : panelSprite, UIKit.Css(new Color(0f, 0f, 0f, 0.3f)));
        UIKit.Stretch(shadow.rectTransform, -2f * K, -6f * K, -2f * K, 2f * K);
        card = UIKit.Img("Fill", root, th != null ? th.rbar : panelSprite, th != null ? UIKit.Css(FillColor) : panelColor);
        UIKit.Stretch(card.rectTransform, Rim * K * 0.5f);
        if (th != null && th.goalRim != null)
        {
            var rim = UIKit.Img("Rim", root, th.goalRim, Color.white);
            UIKit.Stretch(rim.rectTransform, -2f * K);
        }

        // the step / GOAL over the card
        label = UIKit.Txt("Label", root, defaultLabel, 11.5f, Color.white, TextAlignmentOptions.Bottom, UIKit.Style.Shadow);
        label.characterSpacing = 5f;
        var lr = label.rectTransform;
        lr.anchorMin = new Vector2(0f, 1f);
        lr.anchorMax = new Vector2(1f, 1f);
        lr.pivot = new Vector2(0.5f, 0f);
        lr.offsetMin = new Vector2(-60f * K, 4f * K);
        lr.offsetMax = new Vector2(60f * K, (4f + 14f) * K);

        iconRt = UIKit.Rect("Icon", root);
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0f, 0.5f);
        iconRt.pivot = new Vector2(0f, 0.5f);
        iconRt.anchoredPosition = new Vector2(IconX * K, 0f);
        iconRt.sizeDelta = Vector2.one * IconSize * K;
        iconImg = iconRt.gameObject.AddComponent<Image>();
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;

        checkRt = UIKit.Rect("Check", iconRt);
        UIKit.Stretch(checkRt, -6f);
        check = checkRt.gameObject.AddComponent<Image>();
        check.sprite = checkSprite;
        check.color = checkColor;
        check.preserveAspect = true;
        check.raycastTarget = false;
        UIKit.AddOutline(check.gameObject, 1.5f, UIKit.Ink);
        check.gameObject.SetActive(false);

        titleRt = UIKit.Rect("Title", root);
        title = titleRt.gameObject.AddComponent<TextMeshProUGUI>();
        UIKit.Apply(title, UIKit.Style.Outline, 13f);
        // the thinner (big-text) outline: 1.5 px on 13 px letters; the small-text one closes up the letters here
        if (th != null && th.lilitaOutlineBig != null) title.fontSharedMaterial = th.lilitaOutlineBig;
        if (th == null && font != null) title.font = font;
        title.color = Color.white;
        title.alignment = TextAlignmentOptions.Center;
        title.textWrappingMode = TextWrappingModes.NoWrap;
        title.enableAutoSizing = true;
        title.fontSizeMax = 13f * K;
        title.fontSizeMin = 9f * K;
        title.raycastTarget = false;

        // thick bar with the value inside it
        barRt = UIKit.Rect("Bar", root);
        barRt.anchorMin = new Vector2(0f, 0f);
        barRt.anchorMax = new Vector2(1f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.offsetMin = new Vector2(BarL * K, BarB * K);
        barRt.offsetMax = new Vector2(-BarR * K, (BarB + BarH) * K);
        var track = barRt.gameObject.AddComponent<Image>();
        track.sprite = th != null ? th.round3 : barSprite;
        track.type = track.sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        track.color = UIKit.Ink;
        track.raycastTarget = false;
        var inner = UIKit.Rect("Inner", barRt);
        UIKit.Stretch(inner, 2f * K);
        barSpriteBlue = th != null && th.barBlue != null ? th.barBlue : barSprite;
        barSpriteGreen = th != null && th.barGreen != null ? th.barGreen : barSpriteBlue;
        fillRt = UIKit.Rect("Fill", inner);
        fill = fillRt.gameObject.AddComponent<Image>();
        fill.sprite = barSpriteBlue;
        fill.type = fill.sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        fill.color = th != null && th.barBlue != null ? Color.white : UIKit.BarBlue;
        fill.raycastTarget = false;
        UIKit.SetFill(fillRt, 0f);
        value = UIKit.Txt("Value", barRt, "0%", 11f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Outline);
        if (th != null && th.lilitaOutlineBig != null) value.fontSharedMaterial = th.lilitaOutlineBig;
        UIKit.Stretch(value.rectTransform, 0f, -2f * K, 0f, -2f * K);

        // coin reward on the top-right corner
        rewardRt = UIKit.Rect("Reward", root);
        rewardRt.anchorMin = rewardRt.anchorMax = new Vector2(1f, 1f);
        rewardRt.pivot = new Vector2(1f, 1f);
        rewardRt.anchoredPosition = new Vector2(9f * K, 11f * K);
        rewardRt.sizeDelta = new Vector2(40f * K, 18f * K);
        var rb = UIKit.Img("Bg", rewardRt, th != null ? th.round9 : panelSprite, UIKit.Navy);
        UIKit.Stretch(rb.rectTransform);
        if (th != null && th.ring9 != null)
        {
            var rl = UIKit.Img("Line", rewardRt, th.ring9, UIKit.Ink);
            UIKit.Stretch(rl.rectTransform, -1.5f * K);
        }
        var coin = UIKit.Icon("Coin", rewardRt, th != null ? th.coin : null, 1f);
        coinRt = coin.rectTransform;
        UIKit.Place(coinRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1f * K, 0f), Vector2.one * 18f * K);
        rewardText = UIKit.Txt("Amount", rewardRt, "+5", 11f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Shadow);
        UIKit.Stretch(rewardText.rectTransform, 20f * K, 0f, 0f, 0f);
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
        string lab = LabelFor != null ? LabelFor() : null;
        label.text = string.IsNullOrEmpty(lab) ? defaultLabel : lab;
        int reward = RewardFor != null ? RewardFor() : 0;
        rewardRt.gameObject.SetActive(reward > 0);
        if (reward > 0)
        {
            rewardText.text = "+" + reward;
            float w = 20f * K + rewardText.GetPreferredValues("+" + reward).x + 6f * K;
            rewardRt.sizeDelta = new Vector2(w, rewardRt.sizeDelta.y);
        }

        title.text = d.title;
        iconImg.sprite = d.icon != null ? d.icon : defaultIcon;
        iconImg.enabled = iconImg.sprite != null;
        iconImg.color = Color.white;
        check.gameObject.SetActive(false);
        card.color = UIKit.Theme != null ? UIKit.Css(FillColor) : panelColor;
        fill.sprite = barSpriteBlue;
        shownProgress = -1f;
        shownText = null;

        bool bar = d.progress != null;
        barRt.gameObject.SetActive(bar);
        float h = (bar ? CardH : CardHNoBar) * K;
        root.sizeDelta = new Vector2(root.sizeDelta.x, h);
        // the title: over the bar, or in the middle of the card without one
        float top = bar ? (Rim + 5f) * K : (h - TitleH * K) * 0.5f;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.offsetMin = new Vector2(TitleL * K, -(top + TitleH * K));
        titleRt.offsetMax = new Vector2(-TitleR * K, -top);
        if (bar) SetProgress(Mathf.Clamp01(d.progress()), true);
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
            UIKit.SetFill(fillRt, shownNow);
            fill.enabled = shownNow > 0.001f;
        }
        string s = current.text != null ? current.text() : Mathf.FloorToInt(p * 100f + 0.001f) + "%";
        if (s != shownText) { shownText = s; value.text = s; }
    }

    void Update()
    {
        if (shown && !completing && current.progress != null) SetProgress(Mathf.Clamp01(current.progress()), false);
        if (punch > 0f) punch = Mathf.MoveTowards(punch, 0f, Time.unscaledDeltaTime * 4f);
        float s = 1f + 0.06f * punch * punch;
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
            UIKit.SetFill(fillRt, 1f);
            fill.enabled = true;
            fill.sprite = barSpriteGreen;
            value.text = "DONE";
            shownText = "DONE";
        }
        card.color = doneColor;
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
