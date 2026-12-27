using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Popup of the rover (bottom of the screen, not modal, comes up by itself next to the rover): its four parts as cards,
/// a line about what is missing, and one button: INSTALL WHEELS / OK / DRIVE!
/// The objects are plain scene objects made by Tools > AutoMars > Progression > Rover Panel (Build() makes them too when
/// they are missing), so they can be moved and restyled by hand.
public class RoverPanel : MonoBehaviour
{
    [Serializable]
    public class Card
    {
        public GameObject root;
        public Image back, ring, icon, check;
        public TMP_Text title, state;
    }

    public RectTransform panel;
    public TMP_Text titleText, tagText, hintText, buttonLabel;
    public Image statusTag;
    public Card[] cards = new Card[0];
    public Button button;
    public Image buttonImage;

    /// The player has read what the rover needs (OK, or he put something in).
    public static event Action Read;
    public static RoverPanel Instance { get; private set; }
    public bool Showing => shown;
    public RectTransform ButtonRect => button != null ? (RectTransform)button.transform : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Read = null; Instance = null; }

    Transform player;
    bool shown, dismissed;
    float appear = 1f, punch;
    int signature = int.MinValue;

    void Awake()
    {
        Instance = this;
        if (panel == null) Build();
        if (button != null) button.onClick.AddListener(Click);
        if (panel != null) panel.gameObject.SetActive(false);
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
    }

    void Update()
    {
        var r = RoverProject.Instance;
        bool inZone = r != null && player != null && r.PlayerInZone(player.position);
        if (!inZone) dismissed = false;
        bool show = inZone && !dismissed && !UIState.ModalOpen && !UIState.BuildMode && !UIState.Cinematic && !PlayerHealth.KnockedOut
                    && !TutorialFlow.Running && !AttackDirector.Attacking && !(OutpostPanel.Instance != null && OutpostPanel.Instance.Covering);
        if (show != shown)
        {
            shown = show;
            signature = int.MinValue;
            if (panel != null) panel.gameObject.SetActive(show);
            appear = 0f;
        }
        if (!shown) return;
        Refresh(r);
        if (appear < 1f || punch > 0f)
        {
            appear = Mathf.Min(1f, appear + Time.unscaledDeltaTime * 6f);
            punch = Mathf.MoveTowards(punch, 0f, Time.unscaledDeltaTime * 4f);
            float e = 1f - (1f - appear) * (1f - appear);
            panel.localScale = Vector3.one * (Mathf.LerpUnclamped(0.85f, 1f, e + Mathf.Sin(appear * Mathf.PI) * 0.06f) + Mathf.Sin(punch * Mathf.PI) * 0.06f);
        }
        if (r.Complete && button != null) button.transform.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(Time.unscaledTime * 6f));
    }

    void Refresh(RoverProject r)
    {
        int sig = 7;
        for (int i = 0; i < r.Count; i++)
        {
            var p = r.parts[i];
            sig = sig * 31 + (p.installed ? 2 : 0) + (p.carried ? 1 : 0);
            if (!p.installed && p.cost.Count > 0) sig = sig * 31 + Bill.Signature(p.cost);
        }
        if (sig == signature) return;
        signature = sig;

        var th = UIKitTheme.Get();
        if (titleText != null) titleText.text = r.displayName;
        if (tagText != null) tagText.text = r.Complete ? "READY" : r.Installed + " / " + r.Count;
        if (statusTag != null && th != null) statusTag.sprite = r.Complete ? th.tagGreen : th.tagSky;

        int next = r.NextInstallable(), firstMissing = -1;
        for (int i = 0; i < cards.Length; i++)
        {
            bool on = i < r.Count;
            if (cards[i].root != null) cards[i].root.SetActive(on);
            if (!on) continue;
            var p = r.parts[i];
            var c = cards[i];
            bool ready = r.CanInstall(i);
            if (!p.installed && !ready && firstMissing < 0) firstMissing = i;
            if (c.icon != null) { c.icon.sprite = p.icon; c.icon.enabled = p.icon != null; c.icon.color = p.installed || ready ? Color.white : new Color(1f, 1f, 1f, 0.45f); }
            if (c.title != null) c.title.text = p.name;
            if (c.check != null) c.check.enabled = p.installed;
            if (c.back != null) c.back.color = p.installed ? new Color(0.16f, 0.42f, 0.24f, 0.85f) : ready ? new Color(0.45f, 0.34f, 0.08f, 0.85f) : UIKit.TintBg;
            if (c.ring != null) c.ring.color = p.installed ? UIKit.Good : ready ? UIKit.Yellow : UIKit.GlassLine;
            if (c.state != null)
            {
                if (p.installed) c.state.text = "<color=" + UIKit.GoodHex + ">DONE</color>";
                else if (p.carried) c.state.text = "<color=#FFD23F>GOT IT</color>";
                else if (p.cost.Count > 0)
                {
                    int have = Economy.Instance != null ? Economy.Instance.Get(p.cost[0].kind) : 0;
                    c.state.text = "<color=" + (have >= p.cost[0].amount ? UIKit.GoodHex : UIKit.BadHex) + ">" + have + "</color>/" + p.cost[0].amount + " " + Economy.Name(p.cost[0].kind);
                }
                else c.state.text = "<color=" + UIKit.BadHex + ">MISSING</color>";
            }
        }

        if (hintText != null)
        {
            if (r.Complete) hintText.text = "Everything is in. Get in and drive through the gate!";
            else if (next >= 0) hintText.text = "Put the <color=" + UIKit.OrangeHex + ">" + r.parts[next].name + "</color> in.";
            else if (firstMissing >= 0) hintText.text = "<color=" + UIKit.OrangeHex + ">" + r.parts[firstMissing].name + "</color>: " + r.parts[firstMissing].hint;
            else hintText.text = "";
        }
        if (buttonLabel != null) buttonLabel.text = r.Complete ? "DRIVE!" : next >= 0 ? "INSTALL " + r.parts[next].name : "OK";
        if (buttonImage != null && th != null) buttonImage.sprite = r.Complete ? th.btnOrange : next >= 0 ? th.btnGreen : th.btnBlue;
    }

    void Click()
    {
        var r = RoverProject.Instance;
        if (!shown || r == null) return;
        if (r.Complete)
        {
            dismissed = true;
            Read?.Invoke();
            r.Drive();
            return;
        }
        int next = r.NextInstallable();
        if (next >= 0)
        {
            if (r.Install(next)) { punch = 1f; signature = int.MinValue; }
            Read?.Invoke();
            return;
        }
        dismissed = true;
        Read?.Invoke();
    }

    // ------------------------------------------------------------------ making the objects

    /// Makes the popup's objects under this one (editor menu; at runtime only when they are missing).
    public void Build()
    {
        var th = UIKitTheme.Get();
        if (th == null) return;
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var g = transform.GetChild(i).gameObject;
            if (Application.isPlaying) { g.SetActive(false); Destroy(g); } else DestroyImmediate(g);
        }
        float K = UIKit.K;
        // places something at the design's position (design pixels, like all the numbers here)
        void At(RectTransform r, float x, float y, float w, float h) => UIKit.TopLeft(r, x * K, y * K, w * K, h * K);
        var root = (RectTransform)transform;
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;

        panel = UIKit.Rect("Panel", root);
        UIKit.Place(panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f * K), new Vector2(370f, 226f) * K);
        var bg = UIKit.Img("Bg", panel, th.round16, UIKit.GlassBg, true);
        UIKit.Stretch(bg.rectTransform);
        var line = UIKit.Img("Line", panel, th.ring16, UIKit.GlassLine);
        UIKit.Stretch(line.rectTransform);

        titleText = UIKit.Txt("Title", panel, "OLD ROVER", 20f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        At(titleText.rectTransform, 14f, 9f, 230f, 24f);
        statusTag = UIKit.Img("Tag", panel, th.tagSky, Color.white);
        UIKit.Place(statusTag.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -11f) * K, new Vector2(66f, 20f) * K);
        tagText = UIKit.Txt("Text", statusTag.transform, "0 / 4", 12f, UIKit.Hex("06233f"), TextAlignmentOptions.Midline, UIKit.Style.Plain);
        UIKit.Stretch(tagText.rectTransform, 2f * K, 0f, 12f * K, 0f);

        cards = new Card[4];
        const float w = 82f, gap = 5f;
        for (int i = 0; i < cards.Length; i++)
        {
            var c = new Card();
            var r = UIKit.Rect("Part " + (i + 1), panel);
            At(r, 13f + i * (w + gap), 40f, w, 92f);
            c.root = r.gameObject;
            c.back = UIKit.Img("Bg", r, th.round10, UIKit.TintBg);
            UIKit.Stretch(c.back.rectTransform);
            c.ring = UIKit.Img("Ring", r, th.ring10, UIKit.GlassLine);
            UIKit.Stretch(c.ring.rectTransform);
            c.icon = UIKit.Icon("Icon", r, null, 1.5f);
            UIKit.Place(c.icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -5f) * K, new Vector2(48f, 48f) * K);
            c.icon.preserveAspect = true;
            c.title = UIKit.Txt("Name", r, "PART", 11.5f, Color.white, TextAlignmentOptions.Midline, UIKit.Style.Shadow);
            At(c.title.rectTransform, 2f, 55f, w - 4f, 15f);
            c.title.enableAutoSizing = true; c.title.fontSizeMin = 8f * K; c.title.fontSizeMax = 11.5f * K;
            c.title.textWrappingMode = TextWrappingModes.NoWrap;
            c.state = UIKit.Txt("State", r, "MISSING", 10f, UIKit.Soft, TextAlignmentOptions.Midline, UIKit.Style.Shadow);
            At(c.state.rectTransform, 2f, 72f, w - 4f, 14f);
            c.state.enableAutoSizing = true; c.state.fontSizeMin = 7f * K; c.state.fontSizeMax = 10f * K;
            c.state.textWrappingMode = TextWrappingModes.NoWrap;
            c.check = UIKit.Img("Check", r, CheckSprite(), UIKit.Good);
            UIKit.Place(c.check.rectTransform, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-13f, -13f) * K, new Vector2(20f, 20f) * K);
            c.check.preserveAspect = true;
            cards[i] = c;
        }

        hintText = UIKit.Txt("Hint", panel, "", 13f, UIKit.Text, TextAlignmentOptions.Midline, UIKit.Style.Body);
        At(hintText.rectTransform, 14f, 135f, 342f, 34f);

        TextMeshProUGUI label;
        button = UIKit.Btn("Button", panel, th.btnGreen, "OK", 21f, out label);
        buttonLabel = label;
        buttonImage = button.GetComponent<Image>();
        UIKit.Place((RectTransform)button.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f) * K, new Vector2(342f, 46f) * K);
    }

    static Sprite CheckSprite()
    {
        var b = GoalBanner.Instance != null ? GoalBanner.Instance : FindFirstObjectByType<GoalBanner>(FindObjectsInactive.Include);
        return b != null ? b.checkSprite : null;
    }
}
