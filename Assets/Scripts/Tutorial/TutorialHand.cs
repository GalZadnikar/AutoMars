using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The tutorial hand:
///  - ShowDrag(): the "drag to move" gesture over the joystick area (press, drag, let go, again) until the player
///    has really moved;
///  - ShowTap(button): taps on a button again and again (the ship's OK, the base's UPGRADE) until Hide().
///   TutorialHand.ShowDrag();   TutorialHand.ShowTap(rect);   TutorialHand.Hide();
/// Sits on a stretched object under the UI Canvas; `hand` is the sprite of the imported hand cursor
/// (DawnOfPlay/Creative/HandCursor). The pack's own HandController follows the mouse with the old Input class
/// (made for recording ads), so only its sprite is used here.
public class TutorialHand : MonoBehaviour
{
    public static TutorialHand Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    public Sprite hand;
    public float handSize = 230f;
    [Tooltip("Where the finger presses, from the bottom centre of the screen (canvas units)")]
    public Vector2 pressPoint = new Vector2(-40f, 400f);
    [Tooltip("How far it drags from there")]
    public Vector2 drag = new Vector2(150f, 170f);
    public float loopTime = 1.9f;
    public string label = "DRAG TO MOVE";
    public TMP_FontAsset font;
    public Material fontMaterial;
    [Tooltip("Size of the DRAG TO MOVE label (canvas units)")]
    public float labelSize = 46f;
    [Tooltip("Where the finger touches. Empty = a soft white dot")]
    public Sprite touchSprite;
    public float touchSize = 120f;
    [Tooltip("Hides itself once the player has moved for this long (s)")]
    public float movedTime = 0.7f;

    RectTransform handRt, ringRt;
    Image handImg, ringImg;
    CanvasGroup group;
    TMP_Text text;
    JoystickPlayerController pc;
    bool on;
    RectTransform tapTarget;
    float alpha, t, moved;

    public static void ShowDrag()
    {
        if (Instance == null) return;
        Instance.on = true;
        Instance.tapTarget = null;
        Instance.t = 0f;
        Instance.moved = 0f;
        Instance.text.gameObject.SetActive(true);
    }

    /// Taps on this UI element (a button) until Hide() or until the element is hidden.
    public static void ShowTap(RectTransform target)
    {
        if (Instance == null || target == null) return;
        if (Instance.on && Instance.tapTarget == target) return;
        Instance.on = true;
        Instance.tapTarget = target;
        Instance.t = 0f;
        Instance.text.gameObject.SetActive(false);
        Instance.transform.SetAsLastSibling();   // over the popups it points at
    }

    public static bool Tapping => Instance != null && Instance.on && Instance.tapTarget != null;

    public static void Hide() { if (Instance != null) Instance.on = false; }

    void Awake()
    {
        Instance = this;
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        // where the finger touches: a soft dot that the hand drags along
        var ring = new GameObject("Touch", typeof(RectTransform));
        ring.layer = 5;
        ring.transform.SetParent(transform, false);
        ringRt = (RectTransform)ring.transform;
        ringRt.anchorMin = ringRt.anchorMax = new Vector2(0.5f, 0f);
        ringRt.sizeDelta = new Vector2(touchSize, touchSize);
        ringImg = ring.AddComponent<Image>();
        if (touchSprite != null) { ringImg.sprite = touchSprite; ringImg.preserveAspect = true; }
        else
        {
            var dot = Resources.Load<Texture2D>("FX/SoftDot");
            if (dot != null) ringImg.sprite = Sprite.Create(dot, new Rect(0, 0, dot.width, dot.height), new Vector2(0.5f, 0.5f));
        }
        ringImg.color = new Color(1f, 1f, 1f, 0.55f);
        ringImg.raycastTarget = false;

        var h = new GameObject("Hand", typeof(RectTransform));
        h.layer = 5;
        h.transform.SetParent(transform, false);
        handRt = (RectTransform)h.transform;
        handRt.anchorMin = handRt.anchorMax = new Vector2(0.5f, 0f);
        // the finger tip of the sprite sits on the point
        handRt.pivot = hand != null ? new Vector2(hand.pivot.x / hand.rect.width, hand.pivot.y / hand.rect.height) : new Vector2(0.15f, 0.85f);
        float aspect = hand != null ? hand.rect.height / hand.rect.width : 1f;
        handRt.sizeDelta = new Vector2(handSize, handSize * aspect);
        handImg = h.AddComponent<Image>();
        handImg.sprite = hand;
        handImg.raycastTarget = false;

        var l = new GameObject("Label", typeof(RectTransform));
        l.layer = 5;
        l.transform.SetParent(transform, false);
        var lrt = (RectTransform)l.transform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0f);
        lrt.anchoredPosition = new Vector2(0f, pressPoint.y + drag.y + 150f);
        lrt.sizeDelta = new Vector2(900f, 70f);
        text = l.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        if (fontMaterial != null) text.fontSharedMaterial = fontMaterial;
        if (fontMaterial != null && fontMaterial.HasProperty("_OutlineWidth") && fontMaterial.GetFloat("_OutlineWidth") > 0f)
            text.gameObject.AddComponent<KitTextFace>();   // letters over all the outlines
        text.fontSize = labelSize;
        text.fontStyle = font != null && font.name.StartsWith("Lilita") ? FontStyles.Normal : FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        // desktop web (landscape, keyboard): the keys work too, see JoystickPlayerController
        text.text = !Application.isMobilePlatform && Screen.width > Screen.height ? "WASD OR DRAG TO MOVE" : label;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool show = on && !UIState.Cinematic && !UIState.ModalOpen && (tapTarget == null || tapTarget.gameObject.activeInHierarchy);
        alpha = Mathf.MoveTowards(alpha, show ? 1f : 0f, dt * 4f);
        group.alpha = alpha;
        if (!on && alpha <= 0f) return;

        if (tapTarget != null) { Tap(dt); return; }

        if (on)
        {
            if (pc == null) pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc != null && !UIState.Cinematic && pc.RawInput.magnitude > 0.3f) moved += Time.deltaTime;
            if (moved >= movedTime) on = false;
        }

        // press - drag - hold - let go
        t += dt / Mathf.Max(0.3f, loopTime);
        float u = Mathf.Repeat(t, 1f);
        float press = Mathf.Clamp01(u / 0.12f) * (1f - Mathf.Clamp01((u - 0.78f) / 0.1f));   // 1 while the finger is down
        float d = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.14f) / 0.4f));
        float back = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.88f) / 0.12f));
        Vector2 p = pressPoint + drag * (d * (1f - back));
        handRt.anchoredPosition = p + new Vector2(18f, -18f) * (1f - press);
        float s = Mathf.Lerp(1.08f, 0.94f, press);
        handRt.localScale = new Vector3(s, s, 1f);
        ringRt.anchoredPosition = p;
        ringRt.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, press);
        var rc = ringImg.color; rc.a = 0.55f * press; ringImg.color = rc;
        text.transform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(Time.unscaledTime * 4f));
    }

    // the finger comes down on the middle of the button, presses, lifts a little, again
    void Tap(float dt)
    {
        t += dt / 1.1f;
        float u = Mathf.Repeat(t, 1f);
        float press = Mathf.Clamp01((u - 0.25f) / 0.12f) * (1f - Mathf.Clamp01((u - 0.55f) / 0.15f));
        Rect r = tapTarget.rect;
        Vector3 c = tapTarget.TransformPoint(new Vector3(r.center.x, r.center.y - r.height * 0.1f, 0f));
        float cs = handRt.parent != null ? handRt.parent.lossyScale.x : 1f;   // canvas units > screen pixels
        handRt.position = c + new Vector3(30f, -30f, 0f) * (cs * (1f - press));
        float s = Mathf.Lerp(1.05f, 0.92f, press);
        handRt.localScale = new Vector3(s, s, 1f);
        ringRt.position = c;
        ringRt.localScale = Vector3.one * Mathf.Lerp(0.7f, 1.3f, press);
        var rc = ringImg.color; rc.a = 0.6f * press; ringImg.color = rc;
    }
}
