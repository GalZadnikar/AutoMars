using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// A popup in the middle of the screen that stops the game until the player taps OK:
/// coloured header with a title, a picture on the left, a headline and a few lines of text.
///   yield return InfoPopup.ShowAndWait("SCORPION!", "A scorpion is coming!", "Stand still ...", icon, InfoPopup.Danger);
/// The game is paused (Time.timeScale 0) and the joystick is off while it is open (UIState.ModalOpen).
/// Sits on `UI Canvas/InfoPopup` (always active); its children Backdrop and Panel are switched on and off.
/// Same look as the ship / outpost popups (it was made from a copy of the ship popup).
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
    public Image header, icon;
    public TMP_Text title, headline, body, buttonLabel;
    public Button button;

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
        SetVisible(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (open) Resume();
    }

    void SetVisible(bool on)
    {
        if (backdrop != null) backdrop.SetActive(on);
        if (panel != null) panel.gameObject.SetActive(on);
    }

    void Open(string t, string h, string b, Sprite ic, Color col, string btn, bool pause, Action closed)
    {
        if (open) Close();
        if (title != null) title.text = t;
        if (headline != null) { headline.text = h; headline.gameObject.SetActive(!string.IsNullOrEmpty(h)); }
        if (body != null) body.text = b;
        if (icon != null) { icon.sprite = ic; icon.enabled = ic != null; icon.preserveAspect = true; }
        if (header != null) header.color = col;
        if (buttonLabel != null) buttonLabel.text = btn;
        onClose = closed;
        open = true;
        PlayerSpeech.Stop();   // an old speech bubble would hang frozen over the scene
        transform.SetAsLastSibling();   // over everything, also the toast and the tutorial hand
        SetVisible(true);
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
        SetVisible(false);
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
        if (!open || panel == null || appear >= 1f) return;
        appear = Mathf.Min(1f, appear + Time.unscaledDeltaTime * 5f);
        float e = 1f - (1f - appear) * (1f - appear);
        panel.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, e + Mathf.Sin(appear * Mathf.PI) * 0.08f);
    }
}
