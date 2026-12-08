using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// The RIDE / GET OFF button on the HUD, bottom right above the weapon slots. It is there in every scene that has a
/// Monowheel (the first one makes it), with the same card look as the tool tiles; while riding it glows like a
/// selected tile and says GET OFF. F on the keyboard does the same. Greyed out while the player can't get in
/// (knocked out, on a pipe, held by a leech, a popup is open).
public class MonowheelButton : MonoBehaviour
{
    static MonowheelButton instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    public static MonowheelButton Instance => instance;

    const string RideText = "RIDE", OffText = "GET OFF";
    static readonly Color Gold = new Color(1f, 0.824f, 0.247f);

    RectTransform rt;
    Button button;
    Image icon, glow, ring;
    TextMeshProUGUI label;
    CanvasGroup group;
    bool built, lastRiding;
    float alpha, popT = -1f;

    /// Makes the button once (called by every Monowheel when it switches on).
    public static void Ensure()
    {
        if (instance != null) return;
        var go = new GameObject("Monowheel Button", typeof(RectTransform));
        go.layer = 5;
        instance = go.AddComponent<MonowheelButton>();
        instance.Build();
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Build()
    {
        rt = (RectTransform)transform;
        var canvas = GameObject.Find("UI Canvas");
        Transform parent = null;
        if (canvas != null)
        {
            parent = canvas.transform.Find("MobileUI/SafeArea");
            if (parent == null) parent = canvas.transform;
        }
        if (parent == null) return;   // no HUD: F on the keyboard still works

        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-40f, 300f);
        rt.sizeDelta = new Vector2(155f, 188f);
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;

        // the look of the tool tiles (UI kit V4); plain shapes when the scene has none
        var tools = parent.Find("Tools");
        glow = Part("Glow", Proto(tools, "Glow"), new Vector2(72f, 72f), Vector2.zero, new Color(Gold.r, Gold.g, Gold.b, 0.53f));
        Part("Shadow", Proto(tools, "Shadow"), Vector2.zero, new Vector2(0f, -8f), new Color(0f, 0f, 0f, 0.61f));
        ring = Part("Ring", Proto(tools, "Ring"), new Vector2(17f, 17f), Vector2.zero, Gold);
        var cardProto = Proto(tools, "Card");
        var card = Part("Card", cardProto, Vector2.zero, Vector2.zero, cardProto != null ? Color.white : new Color(0.12f, 0.16f, 0.28f));
        icon = Part("Icon", null, Vector2.zero, new Vector2(0f, 16f), Color.white);
        var irt = (RectTransform)icon.transform;
        irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
        irt.sizeDelta = new Vector2(150f, 150f);
        icon.preserveAspect = true;
        glow.gameObject.SetActive(false);
        ring.gameObject.SetActive(false);

        var lg = new GameObject("Label", typeof(RectTransform));
        lg.layer = 5;
        lg.transform.SetParent(transform, false);
        var lrt = (RectTransform)lg.transform;
        lrt.anchorMin = new Vector2(0f, 0f);
        lrt.anchorMax = new Vector2(1f, 0f);
        lrt.pivot = new Vector2(0.5f, 0f);
        lrt.anchoredPosition = new Vector2(0f, 10f);
        lrt.sizeDelta = new Vector2(0f, 44f);
        label = lg.AddComponent<TextMeshProUGUI>();
        var levelText = tools != null ? tools.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        if (levelText != null) { label.font = levelText.font; label.color = levelText.color; }
        label.fontSize = 32f;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        label.outlineWidth = 0.2f;
        label.outlineColor = new Color32(20, 20, 35, 255);
        label.text = RideText;

        button = gameObject.AddComponent<Button>();
        button.targetGraphic = card;
        button.onClick.AddListener(Monowheel.Toggle);
        built = true;
    }

    static Image Proto(Transform tools, string partName)
    {
        if (tools == null) return null;
        foreach (var img in tools.GetComponentsInChildren<Image>(true))
            if (img.name == partName && img.sprite != null) return img;
        return null;
    }

    Image Part(string partName, Image proto, Vector2 grow, Vector2 offset, Color color)
    {
        var go = new GameObject(partName, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(transform, false);
        var prt = (RectTransform)go.transform;
        prt.anchorMin = Vector2.zero;
        prt.anchorMax = Vector2.one;
        prt.offsetMin = -grow * 0.5f + offset;
        prt.offsetMax = grow * 0.5f + offset;
        var img = go.AddComponent<Image>();
        if (proto != null)
        {
            img.sprite = proto.sprite;
            img.type = proto.type;
            img.pixelsPerUnitMultiplier = proto.pixelsPerUnitMultiplier;
        }
        img.color = color;
        img.raycastTarget = partName == "Card";
        return img;
    }

    void Update()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null && kb.fKey.wasPressedThisFrame) Monowheel.Toggle();
#endif
        if (!built) return;
        float dt = Time.unscaledDeltaTime;
        bool riding = Monowheel.Riding;
        bool can = riding || Monowheel.CanBoard;
        bool show = Monowheel.All.Count > 0 && !UIState.Cinematic && !UIState.BuildMode;
        alpha = Mathf.MoveTowards(alpha, show ? (can ? 1f : 0.45f) : 0f, dt * 6f);
        group.alpha = alpha;
        group.interactable = show && can;
        group.blocksRaycasts = show;

        if (riding != lastRiding)
        {
            lastRiding = riding;
            label.text = riding ? OffText : RideText;
            glow.gameObject.SetActive(riding);
            ring.gameObject.SetActive(riding);
            popT = 0f;
        }
        if (riding)
        {
            var c = glow.color;
            c.a = 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
            glow.color = c;
        }
        if (popT >= 0f)
        {
            popT += dt / 0.25f;
            float k = Mathf.Clamp01(popT);
            rt.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(k * Mathf.PI));
            if (k >= 1f) { popT = -1f; rt.localScale = Vector3.one; }
        }

        // the picture of the one it would get in (or is in)
        var m = Monowheel.Ridden;
        if (m == null && PlayerHealth.Instance != null) m = Monowheel.Nearest(PlayerHealth.Instance.transform.position);
        var sprite = m != null ? m.icon : null;
        if (icon.sprite != sprite) { icon.sprite = sprite; icon.enabled = sprite != null; }
    }
}
