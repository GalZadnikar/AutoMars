using System.Collections;
using LivelyChatBubbles;
using UnityEngine;
using UnityEngine.UI;

/// The player says something: a chat bubble over the head (Lively Chat Bubbles), typed in letter by letter.
///   PlayerSpeech.Say("Thank god... our oxygen is refilled!");
///   PlayerSpeech.Say("RED ALERT! The H2O pump is broken!", 3f, true);   // alert = red bubble
/// A new line replaces the one that is on screen. Sits on the Player; `bubblePrefab` is one of the pack's
/// ChatBubble prefabs (Assets/LivelyChatBubbles/Assets/Prefabs).
public class PlayerSpeech : MonoBehaviour
{
    public static PlayerSpeech Instance { get; private set; }
    public static bool Speaking => Instance != null && Instance.bubble != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    public ChatBubble bubblePrefab;
    [Tooltip("Height of the bubble's tail above the player's feet (m)")]
    public float height = 2.35f;
    [Tooltip("How far above that point the bubble floats (m)")]
    public float lift = 0.35f;
    public int charactersPerSecond = 45;
    [Tooltip("Extra height while the air bar over the head is showing (m)")]
    public float airBarLift = 0.5f;
    [Tooltip("Widest the bubble gets before the text wraps (canvas units)")]
    public float wrapWidth = 520f;

    [Header("Alert look")]
    public Color alertBubble = new Color(1f, 0.36f, 0.3f);
    public Color alertText = Color.white;

    Canvas canvas;
    ChatAnchor anchor;
    ChatBubble bubble;
    ChatOutputProfile profile;
    Coroutine routine;

    /// hold = seconds the finished line stays on screen.
    public static void Say(string message, float hold = 2.5f, bool alert = false)
    {
        if (Instance != null && Instance.isActiveAndEnabled) Instance.Speak(message, hold, alert);
    }

    public static void Stop()
    {
        if (Instance != null) Instance.Close();
    }

    /// The same bubble over someone else (a keeper): add the component to him, copy bubblePrefab, call this.
    /// Only the one on the player is `Instance` (what the static Say talks to).
    public void SayHere(string message, float hold = 2.5f, bool alert = false)
    {
        if (isActiveAndEnabled) Speak(message, hold, alert);
    }

    void Awake()
    {
        if (Instance == null || GetComponent<JoystickPlayerController>() != null) Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (bubble != null) Destroy(bubble.gameObject);
        if (profile != null) Destroy(profile);
    }

    void OnDisable() { Close(); }

    void Close()
    {
        if (routine != null) { StopCoroutine(routine); routine = null; }
        if (bubble != null) Destroy(bubble.gameObject);
        bubble = null;
        if (anchor != null) anchor.AttachedBubble = null;
    }

    void Speak(string message, float hold, bool alert)
    {
        if (bubblePrefab == null || string.IsNullOrEmpty(message) || Camera.main == null) return;
        if (canvas == null)
        {
            var go = GameObject.Find("UI Canvas");
            if (go != null) canvas = go.GetComponent<Canvas>();
            if (canvas == null) return;
        }
        Close();

        if (anchor == null)
        {
            var a = new GameObject("Speech Anchor");
            a.transform.SetParent(transform, false);
            anchor = a.AddComponent<ChatAnchor>();
            anchor.AttachedAngle = 90f;
            anchor.KeepInView = true;
        }
        // over the air bar while it shows (it sits just over the head)
        var air = GetComponent<AirSupply>();
        anchor.transform.localPosition = Vector3.up * (height + (air != null && (air.Outside || air.BarShown) ? airBarLift : 0f));
        anchor.AttachedRadius = lift;

        if (profile == null) profile = ScriptableObject.CreateInstance<ChatOutputProfile>();
        profile.InitialDelay = 0.05f;
        profile.CharactersPerSecond = Mathf.Max(5, charactersPerSecond);
        profile.CompletionClick = false;   // (the pack's click check uses the old Input class, which this project has off)
        profile.CompletionDelay = Mathf.Max(0.2f, hold);
        profile.CharactersForLongDelay = new[] { '!', '?' };
        profile.LongCharacterDelay = 0.12f;
        profile.CharactersForShortDelay = new[] { ',' };
        profile.ShortCharacterDelay = 0.08f;

        bubble = Instantiate(bubblePrefab, new Vector3(-100000f, -10000f, 0f), Quaternion.identity, canvas.transform);
        bubble.name = "Player Speech";
        // above the world and the joystick, under the HUD and the popups
        var hud = canvas.transform.Find("MobileUI");
        if (hud != null) bubble.transform.SetSiblingIndex(hud.GetSiblingIndex());
        bubble.MessageWrapWidth = wrapWidth;
        foreach (var g in bubble.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        // UI kit V4: white bubble with a dark outline and dark bold text
        var th = UIKitTheme.Get();
        if (th != null && th.bubble != null)
        {
            var bg = bubble.GetComponent<Image>();
            if (bg != null) { bg.sprite = th.bubble; bg.type = Image.Type.Sliced; }
            if (bubble.ExtenderComponent != null && th.bubbleTail != null) bubble.ExtenderComponent.sprite = th.bubbleTail;
            if (bubble.MessageComponent != null)
            {
                bubble.MessageComponent.color = UIKit.Ink;
                bubble.MessageComponent.fontStyle = FontStyle.Bold;
            }
        }
        if (alert)
        {
            var bg = bubble.GetComponent<Image>();
            if (bg != null) bg.color = alertBubble;
            if (bubble.ExtenderComponent != null) bubble.ExtenderComponent.color = alertBubble;
            if (bubble.MessageComponent != null) bubble.MessageComponent.color = alertText;
        }
        anchor.BindAttachedBubble(bubble);
        bubble.BindNameValue("");
        var proc = bubble.gameObject.AddComponent<ChatOutputProcesser>();
        proc.enabled = false;
        proc.Profile = profile;
        proc.Value = message;
        proc.enabled = true;
        bubble.gameObject.SetActive(true);
        routine = StartCoroutine(Wait(proc));
    }

    IEnumerator Wait(ChatOutputProcesser proc)
    {
        yield return null;
        while (proc != null && proc.enabled) yield return null;
        routine = null;
        Close();
    }
}
