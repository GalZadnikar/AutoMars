using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// HP and air under the minimap (UI kit V4): two flat 8 px bars in a small dark box.
///  - HP: hidden while PlayerHealthHUD.BarHidden (the tutorial's start). Green, yellow under half, red under a quarter.
///  - Air: shown with the HP, and always while the pipe is off. Plugged in = "100" (percent); outside = the seconds
///    left ("8 s"), red once the air is low.
/// While this panel is in the scene, PlayerHealthHUD hides its own bar at the top (its red edge and knock-out screen stay).
public class VitalsPanel : MonoBehaviour
{
    /// A VitalsPanel is on screen (PlayerHealthHUD then keeps its top bar off).
    public static bool Present { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Present = false; }

    public Image background;
    public RectTransform hpRow, airRow;
    public RectTransform hpFill, airFill;
    public Image hpFillImage, airFillImage;
    public TMP_Text hpText, airText;

    [Header("Layout (canvas units)")]
    public float padding = 17f;
    public float rowHeight = 47f;
    public float gap = 17f;

    RectTransform rt;
    PlayerHealth ph;
    float punch, shownHp = -1f, hpLag = 1f;
    int shownAir = int.MinValue;
    bool airWasLow;

    void OnEnable() { Present = true; }
    void OnDisable() { Present = false; if (ph != null) ph.Health.OnDamaged -= OnHit; ph = null; }

    void Awake() { rt = (RectTransform)transform; }

    void OnHit(float amount, GameObject src) { punch = 1f; }

    void Update()
    {
        if (ph == null)
        {
            ph = PlayerHealth.Instance;
            if (ph != null) ph.Health.OnDamaged += OnHit;
        }
        var air = AirSupply.Instance;
        bool hpOn = ph != null && !PlayerHealthHUD.BarHidden;
        bool outside = air != null && air.Outside;
        bool airOn = air != null && air.isActiveAndEnabled && (hpOn || outside);

        if (hpRow != null && hpRow.gameObject.activeSelf != hpOn) hpRow.gameObject.SetActive(hpOn);
        if (airRow != null && airRow.gameObject.activeSelf != airOn) airRow.gameObject.SetActive(airOn);
        int rows = (hpOn ? 1 : 0) + (airOn ? 1 : 0);
        if (background != null && background.enabled != rows > 0) background.enabled = rows > 0;

        // rows from the top
        float y = padding;
        if (hpOn) { Row(hpRow, y); y += rowHeight + gap; }
        if (airOn) { Row(airRow, y); y += rowHeight + gap; }
        float h = rows > 0 ? y - gap + padding : 0f;
        if (!Mathf.Approximately(rt.sizeDelta.y, h)) rt.sizeDelta = new Vector2(rt.sizeDelta.x, h);

        float dt = Time.unscaledDeltaTime;
        if (hpOn)
        {
            var hh = ph.Health;
            float v = hh.Fraction;
            hpLag = v > hpLag ? v : Mathf.MoveTowards(hpLag, v, dt * 0.8f);
            if (hpFill != null) UIKit.SetFill(hpFill, v);
            if (!Mathf.Approximately(hh.Current, shownHp))
            {
                shownHp = hh.Current;
                if (hpText != null) hpText.text = Mathf.CeilToInt(hh.Current).ToString();
            }
            Color c = v > 0.5f ? UIKit.HpGreen : v > 0.25f ? UIKit.Yellow : UIKit.Red;
            if (ph.IsHealing) c = Color.Lerp(c, Color.white, Mathf.PingPong(Time.time * 2f, 1f) * 0.35f);
            if (PlayerHealth.GodMode) c = UIKit.Cyan;
            if (hpFillImage != null) hpFillImage.color = c;
            if (hpText != null) hpText.color = v <= 0.25f ? UIKit.RedSoft : Color.white;
        }

        if (airOn)
        {
            float a = air.Air01;
            bool low = outside && a <= air.lowAir;
            if (airFill != null) UIKit.SetFill(airFill, a);
            int show = outside ? -Mathf.CeilToInt(air.SecondsLeft) - 1 : Mathf.RoundToInt(a * 100f);
            if (show != shownAir || low != airWasLow)
            {
                shownAir = show;
                airWasLow = low;
                if (airText != null)
                {
                    airText.text = outside ? Mathf.CeilToInt(air.SecondsLeft) + " s" : show.ToString();
                    airText.color = low ? UIKit.RedSoft : Color.white;
                }
                if (airFillImage != null) airFillImage.color = low ? UIKit.Red : UIKit.AirBlue;
            }
        }

        punch = Mathf.MoveTowards(punch, 0f, dt * 5f);
        float s = 1f + 0.06f * punch;
        rt.localScale = new Vector3(s, s, 1f);
    }

    void Row(RectTransform r, float top)
    {
        if (r == null) return;
        var p = r.anchoredPosition;
        if (!Mathf.Approximately(p.y, -top)) r.anchoredPosition = new Vector2(p.x, -top);
    }
}
