using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// A screen-space button that floats above a world object (e.g. "BUILD BOTS" over the factory).
/// Lives in the overlay canvas so it stays crisp and clickable on mobile.
[DefaultExecutionOrder(10000)] // after Cinemachine has moved the camera
public class WorldButton : MonoBehaviour
{
    public Button button;

    Transform target;
    Vector3 offset;
    Vector2 screenOffset;
    Action onClick;
    RectTransform rt;
    Camera cam;
    float appear;
    bool inited;

    /// A floating button in the look of the UI kit: green for the one thing to do here, blue for something extra.
    /// Null when the scene has no UI kit (the callers then make their old one).
    public static WorldButton MakeKit(string name, string text, out TMP_Text label, bool green = true)
    {
        label = null;
        var kit = UIKitTheme.Get();
        var canvas = GameObject.Find("UI Canvas");
        if (kit == null || canvas == null || (green ? kit.btnGreen : kit.btnBlue) == null) return null;
        var prompts = canvas.transform.Find("Prompts");
        var b = UIKit.Btn(name, prompts != null ? prompts : canvas.transform, green ? kit.btnGreen : kit.btnBlue, text, 20f, out var t);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        var rt = (RectTransform)b.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(Mathf.Max(96f * UIKit.K, t.GetPreferredValues(text).x + 40f * UIKit.K), 46f * UIKit.K);
        var face = b.GetComponent<Image>();
        if (face.sprite.border.x > 0f) { face.type = Image.Type.Sliced; face.pixelsPerUnitMultiplier = face.sprite.border.x * 100f / (face.sprite.pixelsPerUnit * 18f * UIKit.K); }
        b.gameObject.layer = 5;
        b.gameObject.SetActive(false);
        var w = b.gameObject.AddComponent<WorldButton>();
        w.button = b;
        label = t;
        return w;
    }

    void Init()
    {
        if (inited) return;
        inited = true;
        rt = (RectTransform)transform;
        if (button == null) button = GetComponent<Button>();
        button.onClick.AddListener(() => onClick?.Invoke());
    }

    /// screenOffset (canvas units) lets two buttons sit side by side over the same building.
    public void Show(Transform worldTarget, Vector3 worldOffset, Action click, Vector2 screenOffset = default)
    {
        Init();
        target = worldTarget;
        offset = worldOffset;
        this.screenOffset = screenOffset;
        onClick = click;
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            appear = 0f;
        }
        UpdatePosition();
    }

    public void Hide()
    {
        target = null;
        onClick = null;
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    void LateUpdate() => UpdatePosition();

    void UpdatePosition()
    {
        if (target == null) { Hide(); return; }
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        Vector3 sp = cam.WorldToScreenPoint(target.position + offset);
        var parent = (RectTransform)rt.parent;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, sp, null, out var lp))
            rt.localPosition = lp + screenOffset;

        appear = Mathf.MoveTowards(appear, 1f, Time.unscaledDeltaTime * 5f);
        float s = appear < 1f ? EaseOutBack(appear) : 1f + Mathf.Sin(Time.unscaledTime * 4f) * 0.04f;
        rt.localScale = Vector3.one * s;
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }
}
