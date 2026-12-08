using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The boss's HP bar at the top of the screen (under the goal banner, between the minimap and the top-right
/// buttons). Name + phase, the HP bar with a tick at every phase change, and the current move with what to do
/// (EnemyBoss.showMoveNames). The bar turns cyan while the boss is exposed and grey while it can't be hurt.
/// Built in code on its own canvas, copies the HUD's scaling; hidden while a popup is open.
public class BossBar : MonoBehaviour
{
    static BossBar instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    // between the minimap column (ends at x 315 of 1080) and the counters on the right (start at x 893)
    const float Width = 520f, BarHeight = 26f, Top = -250f, CentreX = 65f;
    static readonly Color FillColor = new Color(1f, 0.34f, 0.2f);
    static readonly Color ShieldColor = new Color(0.55f, 0.55f, 0.6f);

    EnemyBoss boss;
    CanvasGroup group;
    CanvasScaler scaler, hudScaler;
    RectTransform panel, back, fill, lag;
    TextMeshProUGUI title, move;
    Image fillImage;
    readonly List<RectTransform> ticks = new List<RectTransform>();
    float lagValue = 1f, lagWait, defeatedT = -1f, alpha;
    bool visible;
    int phaseShown = -1;
    EnemyBoss titleBoss;
    string moveShown;
    const string DefeatedText = "<color=#FFD36B>DEFEATED</color>";

    public static bool Showing => instance != null && instance.visible;
    public static EnemyBoss Boss => instance != null ? instance.boss : null;

    public static void Show(EnemyBoss b)
    {
        if (b == null) return;
        Make();
        instance.boss = b;
        instance.visible = true;
        instance.defeatedT = -1f;
        instance.lagValue = b.Health != null ? b.Health.Fraction : 1f;
        instance.Ticks();
    }

    public static void Hide(EnemyBoss b)
    {
        if (instance == null || instance.boss != b || instance.defeatedT >= 0f) return;
        instance.visible = false;
    }

    /// Shows DEFEATED for a moment, then hides.
    public static void Defeated(EnemyBoss b)
    {
        if (instance == null || instance.boss != b) return;
        instance.defeatedT = 2.8f;
    }

    static void Make()
    {
        if (instance != null) return;
        var go = new GameObject("Boss Bar");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 51;   // over the HUD's top shade, under nothing that matters (hidden while a popup is open)
        instance = go.AddComponent<BossBar>();
        instance.scaler = go.AddComponent<CanvasScaler>();
        instance.scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        instance.scaler.referenceResolution = new Vector2(1080f, 1920f);
        instance.scaler.matchWidthOrHeight = 0f;
        instance.Build();
    }

    void Build()
    {
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        var font = FindFont("LilitaOne SDF");

        panel = Rect("Panel", transform, new Vector2(0.5f, 1f), new Vector2(CentreX, Top), new Vector2(Width, 130f));
        title = Text("Name", panel, font, 32f, new Vector2(0f, 0f), new Vector2(Width, 44f));
        back = Rect("Bar", panel, new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(Width, BarHeight));
        back.gameObject.AddComponent<Image>().color = new Color(0.06f, 0.04f, 0.05f, 0.88f);
        lag = Fill("Lag", new Color(1f, 0.92f, 0.75f, 0.9f));
        fill = Fill("Fill", FillColor);
        fillImage = fill.GetComponent<Image>();
        move = Text("Move", panel, font, 26f, new Vector2(0f, -78f), new Vector2(Width + 60f, 40f));
    }

    RectTransform Fill(string n, Color c)
    {
        var rt = new GameObject(n, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(back, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(3f, 3f);
        rt.offsetMax = new Vector2(-3f, -3f);
        rt.gameObject.AddComponent<Image>().color = c;
        return rt;
    }

    static RectTransform Rect(string n, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject(n, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    static TextMeshProUGUI Text(string n, RectTransform parent, TMP_FontAsset font, float size, Vector2 pos, Vector2 box)
    {
        var rt = Rect(n, parent, new Vector2(0.5f, 1f), pos, box);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.raycastTarget = false;
        t.color = new Color(1f, 0.95f, 0.88f);
        t.outlineWidth = 0.22f;
        t.outlineColor = new Color32(25, 15, 15, 255);
        return t;
    }

    static TMP_FontAsset FindFont(string fontName)
    {
        foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (f != null && f.name == fontName) return f;
        return TMP_Settings.defaultFontAsset;
    }

    /// A thin mark on the bar where each next phase starts.
    void Ticks()
    {
        foreach (var t in ticks) if (t != null) Destroy(t.gameObject);
        ticks.Clear();
        if (boss == null || boss.phases == null) return;
        foreach (var p in boss.phases)
        {
            if (p.startsAt >= 0.999f || p.startsAt <= 0.001f) continue;
            var rt = new GameObject("Phase Tick", typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(back, false);
            rt.anchorMin = new Vector2(p.startsAt, 0f);
            rt.anchorMax = new Vector2(p.startsAt, 1f);
            rt.sizeDelta = new Vector2(4f, 8f);
            rt.anchoredPosition = Vector2.zero;
            rt.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.85f);
            ticks.Add(rt);
        }
    }

    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        // the same scaling as the HUD (the 16:9 web build changes it)
        if (hudScaler == null)
            foreach (var s in FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None))
                if (s != scaler && s.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize) { hudScaler = s; break; }
        if (hudScaler != null)
        {
            scaler.referenceResolution = hudScaler.referenceResolution;
            scaler.matchWidthOrHeight = hudScaler.matchWidthOrHeight;
            scaler.screenMatchMode = hudScaler.screenMatchMode;
        }

        if (defeatedT >= 0f)
        {
            defeatedT -= dt;
            if (defeatedT <= 0f) { defeatedT = -1f; visible = false; boss = null; }
        }
        else if (boss == null) visible = false;

        bool show = visible && !UIState.ModalOpen && !UIState.Cinematic;
        alpha = Mathf.MoveTowards(alpha, show ? 1f : 0f, dt * 4f);
        group.alpha = alpha;
        if (alpha <= 0f || boss == null) return;

        var hp = boss.Health;
        float f = hp != null ? hp.Fraction : 0f;
        fill.anchorMax = new Vector2(f, 1f);
        // the white part trails behind the red one after a hit
        if (f < lagValue) { lagWait -= dt; if (lagWait <= 0f) lagValue = Mathf.MoveTowards(lagValue, f, dt * 0.6f); }
        else { lagValue = f; lagWait = 0.45f; }
        if (hp != null && hp.SinceDamaged < 0.05f) lagWait = 0.45f;
        lag.anchorMax = new Vector2(lagValue, 1f);

        Color c = boss.IsShielded ? ShieldColor : boss.IsExposed ? EnemyBoss.TellExposed : FillColor;
        if (boss.IsExposed) c = Color.Lerp(c, Color.white, 0.25f + 0.25f * Mathf.Sin(Time.time * 10f));
        fillImage.color = c;

        if (titleBoss != boss || phaseShown != boss.PhaseIndex)
        {
            titleBoss = boss;
            phaseShown = boss.PhaseIndex;
            string phase = boss.phases != null && boss.phases.Length > 1 ? "  <size=62%><color=#FFB347>" + boss.PhaseName + "</color></size>" : "";
            title.text = boss.bossName + phase;
        }
        string m = defeatedT >= 0f ? DefeatedText : boss.BarText;
        if (!ReferenceEquals(m, moveShown)) { moveShown = m; move.text = m; }
    }
}
