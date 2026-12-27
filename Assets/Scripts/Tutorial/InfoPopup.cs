using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// A popup in the middle of the screen that stops the game until the player taps the button (UI kit V4, light popup):
/// title, GAME PAUSED, a picture on a soft glow, a headline, a few lines of text and one button.
///   yield return InfoPopup.ShowAndWait("DANGER!", "SCORPION AHEAD", "It is fast and it stings.", icon, InfoPopup.Danger);
/// Danger also turns on the red screen edge and the WARNING band at the top.
/// The game is paused (Time.timeScale 0) and the joystick is off while it is open (UIState.ModalOpen).
/// Sits on `UI Canvas/InfoPopup` (always active); its children Backdrop and Panel are switched on and off.
public class InfoPopup : MonoBehaviour
{
    public static InfoPopup Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.open;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    public static readonly Color Danger = new Color(0.72f, 0.2f, 0.18f);
    public static readonly Color Warning = new Color(0.85f, 0.45f, 0.12f);
    public static readonly Color Info = new Color(0.22f, 0.42f, 0.7f);

    public GameObject backdrop;
    public RectTransform panel;
    [Tooltip("Older look: a coloured header bar (tinted with the popup's colour)")]
    public Image header;
    public Image icon;
    public TMP_Text title, headline, body, buttonLabel;
    public Button button;

    [Header("UI kit V4")]
    public Image backdropImage;
    public Image panelLine;
    public Image glow;
    public TMP_Text pausedLabel;
    public Button closeButton;
    public Image buttonImage;
    public Sprite orangeButton, blueButton;
    [Tooltip("Red screen edge (danger)")]
    public Image vignette;
    [Tooltip("WARNING!! band at the top (danger)")]
    public CanvasGroup warningBand;

    bool open, paused;
    float savedScale = 1f, appear;
    Action onClose;

    /// Opens the popup. pause = the game stops until OK.
    public static void Show(string title, string headline, string body, Sprite icon, Color header, string button = "OK", bool pause = true, Action onClose = null)
    {
        var p = Instance;
        if (p == null) { onClose?.Invoke(); return; }
        p.Open(title, headline, body, icon, header, button, pause, onClose);
    }

    /// Opens the popup and waits until OK was tapped (use inside a coroutine).
    public static IEnumerator ShowAndWait(string title, string headline, string body, Sprite icon, Color header, string button = "OK", bool pause = true)
    {
        Show(title, headline, body, icon, header, button, pause);
        yield return null;
        while (IsOpen) yield return null;
    }

    public static void CloseNow() { if (Instance != null) Instance.Close(); }

    void Awake()
    {
        Instance = this;
        if (button != null) button.onClick.AddListener(Close);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        SetVisible(false, false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (open) Resume();
    }

    void SetVisible(bool on, bool danger)
    {
        if (backdrop != null) backdrop.SetActive(on);
        if (panel != null) panel.gameObject.SetActive(on);
        if (vignette != null) vignette.gameObject.SetActive(on && danger);
        if (warningBand != null) warningBand.gameObject.SetActive(on && danger);
    }

    float buttonSize;
    static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.08f;

    void Open(string t, string h, string b, Sprite ic, Color col, string btn, bool pause, Action closed)
    {
        if (open) Close();
        bool danger = Near(col, Danger);
        bool warning = Near(col, Warning);
        bool kit = pausedLabel != null;
        if (title != null)
        {
            title.text = t;
            if (kit) title.color = danger ? UIKit.Hex("ff6b7a") : warning ? UIKit.Orange : Color.white;
        }
        if (headline != null) { headline.text = h; headline.gameObject.SetActive(!string.IsNullOrEmpty(h)); }
        if (body != null)
        {
            body.text = b;
            if (kit) body.color = danger ? UIKit.Hex("e7c9ce") : UIKit.Soft;
        }
        if (icon != null) { icon.sprite = ic; icon.enabled = ic != null; icon.preserveAspect = true; }
        if (header != null) header.color = col;
        if (buttonLabel != null)
        {
            // long words on the button get smaller instead of running over its edge
            if (buttonSize <= 0f) buttonSize = buttonLabel.fontSize;
            buttonLabel.enableAutoSizing = true;
            buttonLabel.fontSizeMax = buttonSize;
            buttonLabel.fontSizeMin = buttonSize * 0.5f;
            buttonLabel.text = btn;
        }
        if (pausedLabel != null)
        {
            pausedLabel.gameObject.SetActive(pause);
            pausedLabel.color = danger ? UIKit.Hex("ff9aa6") : UIKit.Label;
        }
        if (panelLine != null) panelLine.color = danger ? UIKit.Css(new Color(1f, 0.39f, 0.47f, 0.6f)) : warning ? UIKit.Css(new Color(1f, 0.6f, 0.3f, 0.5f)) : UIKit.GlassLine;
        if (glow != null)
        {
            var g = danger ? new Color(1f, 0.29f, 0.37f) : warning ? new Color(1f, 0.56f, 0.18f) : new Color(0.31f, 0.84f, 1f);
            glow.color = UIKit.A(g, 0.55f);
            glow.enabled = ic != null;
        }
        if (backdropImage != null) backdropImage.color = UIKit.Css(danger ? new Color(40 / 255f, 0f, 8 / 255f, 0.38f) : new Color(0f, 0f, 0f, 0.42f));
        if (buttonImage != null)
        {
            var s = danger || warning ? orangeButton : blueButton;
            if (s != null) buttonImage.sprite = s;
        }

        onClose = closed;
        open = true;
        PlayerSpeech.Stop();   // an old speech bubble would hang frozen over the scene
        transform.SetAsLastSibling();   // over everything, also the toast and the tutorial hand
        SetVisible(true, danger);
        appear = 0f;
        UIState.ModalOpen = true;
        if (pause)
        {
            savedScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            paused = true;
        }
    }

    void Close()
    {
        if (!open) return;
        open = false;
        SetVisible(false, false);
        Resume();
        var c = onClose;
        onClose = null;
        c?.Invoke();
    }

    void Resume()
    {
        UIState.ModalOpen = false;
        if (paused) { Time.timeScale = savedScale; paused = false; }
    }

    void Update()
    {
        if (!open) return;
        if (warningBand != null && warningBand.gameObject.activeSelf) warningBand.alpha = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f);
        if (panel == null || appear >= 1f) return;
        appear = Mathf.Min(1f, appear + Time.unscaledDeltaTime * 5f);
        float e = 1f - (1f - appear) * (1f - appear);
        panel.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, e + Mathf.Sin(appear * Mathf.PI) * 0.08f);
    }
}
