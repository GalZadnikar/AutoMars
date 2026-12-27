using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Short message across the screen ("+ RARE BATTERY", "LOW AIR · GET BACK TO THE PIPE").
/// UI kit V4: a coloured band (Frame_LIneFrame06 red / orange / blue, picked from the message colour) with outlined
/// Lilita One text. Without the kit theme: plain outlined text as before.
/// Creates itself under the UI Canvas the first time it's used.
public class GameToast : MonoBehaviour
{
    static GameToast instance;

    TMP_Text text;
    Image band, band2;
    float t;
    bool isLow;
    const float Duration = 2.2f;

    public static void Show(string message, Color color)
    {
        if (instance == null)
        {
            var canvas = GameObject.Find("UI Canvas");
            if (canvas == null) return;
            var th = UIKitTheme.Get();
            var go = new GameObject("GameToast", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(canvas.transform, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            if (th != null)
            {
                // the design puts its top a third of the way down (286 of 844 px): over the player's head on any screen
                float y = 1f - 286f / 844f;
                r.anchorMin = new Vector2(0f, y);
                r.anchorMax = new Vector2(1f, y);
            }
            instance = go.AddComponent<GameToast>();
            if (th != null)
            {
                r.anchoredPosition = Vector2.zero;
                r.sizeDelta = new Vector2(0f, 48f * UIKit.K);
                instance.band = go.AddComponent<Image>();
                instance.band.raycastTarget = false;
                // the band sprite is see-through; drawn twice it reads like the design's band in this Linear project
                var second = UIKit.Img("Band", go.transform, null, Color.white);
                UIKit.Stretch(second.rectTransform);
                instance.band2 = second;
                var tmp = UIKit.Txt("Text", go.transform, "", 18f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Outline);
                UIKit.Stretch(tmp.rectTransform, 40f, 6f, 40f, 0f);
                instance.text = tmp;
            }
            else
            {
                r.anchoredPosition = new Vector2(0f, -340f);   // under the minimap and the goal banner
                r.sizeDelta = new Vector2(0f, 80f);
                var tmp = go.AddComponent<TextMeshProUGUI>();
                tmp.fontSize = 46; tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.raycastTarget = false;
                tmp.outlineWidth = 0.25f;
                tmp.outlineColor = new Color32(20, 15, 10, 255);
                instance.text = tmp;
            }
        }
        instance.transform.SetAsLastSibling();
        message = message.Replace("  -  ", "  ·  ");
        instance.text.text = message;
        if (instance.band != null)
        {
            var th = UIKitTheme.Get();
            Color.RGBToHSV(color, out float h, out float s, out float v);
            Sprite sp = th.toastBlue;
            if (s > 0.35f && (h < 0.04f || h > 0.92f)) sp = th.toastRed;               // red
            else if (s > 0.35f && h < 0.17f) sp = th.toastOrange;                       // orange / yellow
            instance.band.sprite = sp;
            if (instance.band2 != null) instance.band2.sprite = sp;
            instance.text.color = Color.white;
        }
        else instance.text.color = color;
        instance.t = Duration;
        instance.gameObject.SetActive(true);
    }

    void Update()
    {
        bool wait = UIState.ModalOpen;   // a popup is open: it comes after that, not on top of it
        if (!wait) t = Mathf.Max(0f, t - Time.unscaledDeltaTime);
        // while he says something the band goes under him, or it would cover the speech bubble
        if (band != null)
        {
            bool low = PlayerSpeech.Speaking;
            if (low != isLow)
            {
                isLow = low;
                var r = (RectTransform)transform;
                float y = 1f - (low ? 505f : 286f) / 844f;
                r.anchorMin = new Vector2(0f, y);
                r.anchorMax = new Vector2(1f, y);
            }
        }
        float a = wait ? 0f : Mathf.Clamp01(t / 0.35f);
        var c = text.color;
        c.a = a;
        text.color = c;
        if (band != null) band.color = new Color(1f, 1f, 1f, a);
        if (band2 != null) band2.color = new Color(1f, 1f, 1f, a);
        float pop = Mathf.Clamp01((t - (Duration - 0.2f)) / 0.2f);
        if (band != null) text.transform.localScale = Vector3.one * (1f + 0.2f * pop);   // the band stays, the text pops
        else transform.localScale = Vector3.one * (1f + 0.2f * pop);
    }
}
