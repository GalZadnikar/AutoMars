using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// One of the two weapon slots at the bottom right of the HUD (UI kit V4).
///  - Dark see-through slot with the weapon's picture and an ammo bar along the bottom that empties shot by shot,
///    with the bullet glyph and the count on top.
///  - Selected (this weapon is in the hands): lifted, yellow frame, yellow ammo bar (dark text while it is mostly full).
///  - Empty slot: fainter, a faint gun and EMPTY.
///  - Reloading: the slot darkens, a cyan ring fills around the seconds left, the ammo bar is empty.
///  - Pulses green while its weapon would do much better against the enemy he is shooting at (armour, drones ...).
/// Tap: take this slot's weapon (PlayerWeapon.SelectSlot); tap the slot that is already selected = reload now.
public class KitWeaponSlot : MonoBehaviour
{
    [Tooltip("0 = first weapon slot, 1 = second")]
    public int slot;
    [Tooltip("The part that is lifted while this weapon is in the hands")]
    public RectTransform body;
    public Image background, border, glow, icon;
    [Header("Ammo band")]
    public RectTransform ammoFill;
    public Image ammoFillImage, bullet;
    public TMP_Text ammoText;
    [Header("Empty")]
    public GameObject emptyGroup;
    [Header("Reload")]
    public GameObject reloadGroup;
    public Image reloadRing;
    public TMP_Text reloadText;
    public Button button;
    public CanvasGroup group;

    [Header("Look")]
    public float lift = 33f;
    public Sprite borderNormal, borderSelected;
    public Color bgNormal = new Color(0.063f, 0.10f, 0.18f, 0.70f);
    public Color bgEmpty = new Color(6 / 255f, 12 / 255f, 24 / 255f, 0.34f);
    public Color lineNormal = new Color(1f, 1f, 1f, 0.22f);
    public Color lineEmpty = new Color(1f, 1f, 1f, 0.14f);
    public Color fillNormal = new Color(210 / 255f, 225 / 255f, 245 / 255f, 0.42f);

    PlayerWeapon pw;
    PlayerTools tools;
    WeaponDef shown;
    int shownAmmo = -1, shownMag = -1, state = -1;
    float sel, kick, pop, call, reloadShown = -1f;
    bool wasReloading, darkText;
    Vector2 bodyPos, iconPos;

    void Awake()
    {
        if (button != null) button.onClick.AddListener(Tap);
        if (body != null) bodyPos = body.anchoredPosition;
        if (icon != null) iconPos = icon.rectTransform.anchoredPosition;
        if (reloadGroup != null) reloadGroup.SetActive(false);
    }

    void Tap()
    {
        if (pw == null || UIState.ModalOpen || UIState.BuildMode) return;
        if (pw.SlotWeapon(slot) == null) return;
        if (pw.Slot != slot) pw.SelectSlot(slot);
        else pw.Reload();
        pop = 0.6f;
    }

    void Update()
    {
        if (pw == null)
        {
            pw = PlayerWeapon.Instance;
            if (pw != null) tools = pw.GetComponent<PlayerTools>();
        }
        if (group != null)
        {
            bool on = pw != null;
            group.alpha = on ? 1f : 0f;
            group.blocksRaycasts = on;
            if (!on) return;
        }
        if (pw == null) return;

        float dt = Time.unscaledDeltaTime;
        var def = pw.SlotWeapon(slot);
        bool active = pw.Slot == slot;
        bool inHands = tools != null ? tools.tool == PlayerTool.Weapon : pw.InHands;
        bool selected = def != null && active && inHands;
        bool reloading = def != null && active && pw.Reloading;

        // --- empty / filled
        int st = def == null ? 0 : 1;
        if (st != state)
        {
            state = st;
            if (emptyGroup != null) emptyGroup.SetActive(def == null);
            if (icon != null) icon.gameObject.SetActive(def != null);
            if (ammoFill != null) ammoFill.parent.gameObject.SetActive(def != null);
            if (background != null) background.color = def == null ? bgEmpty : bgNormal;
        }

        if (def != shown)
        {
            bool first = shown == null;
            shown = def;
            shownAmmo = -1;
            if (icon != null && def != null) { icon.sprite = def.icon; icon.enabled = def.icon != null; }
            if (!first && def != null) pop = 1f;
        }

        // --- ammo
        if (def != null)
        {
            int ammo = reloading ? 0 : pw.SlotAmmo(slot);
            int mag = Mathf.Max(1, def.magazine);
            if (ammo != shownAmmo || mag != shownMag)
            {
                if (shownAmmo >= 0 && ammo < shownAmmo && !reloading && active) kick = 1f;
                shownAmmo = ammo;
                shownMag = mag;
                if (ammoText != null) ammoText.text = ammo.ToString();
                if (ammoFill != null) UIKit.SetFill(ammoFill, ammo / (float)mag);
            }
            bool dark = selected && ammo / (float)mag > 0.5f;
            if (dark != darkText || ammoFillImage != null && ammoFillImage.color != (selected ? UIKit.Yellow : fillNormal))
            {
                darkText = dark;
                if (ammoText != null) ammoText.color = dark ? UIKit.Ink : Color.white;
                if (bullet != null) bullet.color = dark ? UIKit.Ink : Color.white;
                if (ammoText != null) UIKit.Apply(ammoText, dark ? UIKit.Style.Plain : UIKit.Style.Shadow, 13f);
                if (ammoFillImage != null) ammoFillImage.color = selected ? UIKit.Yellow : fillNormal;
            }
        }

        // --- reload ring
        if (reloadGroup != null && reloadGroup.activeSelf != reloading) reloadGroup.SetActive(reloading);
        if (reloading)
        {
            float p = pw.ReloadProgress;
            if (reloadRing != null) reloadRing.fillAmount = p;
            float left = (1f - p) * def.reloadTime * PlayerWeapon.ReloadTimeScale;
            float r = Mathf.Ceil(left * 10f) / 10f;
            if (reloadText != null && !Mathf.Approximately(r, reloadShown))
            {
                reloadShown = r;
                reloadText.text = r.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        if (wasReloading && !reloading && def != null) pop = 1f;   // reload done
        wasReloading = reloading;

        // --- selected: lifted, yellow frame and glow
        sel = Mathf.MoveTowards(sel, selected ? 1f : 0f, dt * 8f);
        float e = sel * sel * (3f - 2f * sel);
        if (border != null)
        {
            var want = selected ? borderSelected : borderNormal;
            if (want != null && border.sprite != want) border.sprite = want;
            border.color = selected ? UIKit.Yellow : def == null ? lineEmpty : lineNormal;
        }
        // the other weapon is the right one for this enemy: its slot pulses green until he takes it
        bool better = def != null && !active && inHands && pw.OtherFitsBetter;
        call = Mathf.MoveTowards(call, better ? 1f : 0f, dt * 5f);
        float beat = call > 0f ? call * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f)) : 0f;
        if (glow != null)
        {
            glow.color = call > 0f ? UIKit.A(UIKit.Good, 0.25f * call + 0.65f * beat) : UIKit.A(UIKit.Yellow, 0.55f * e);
            glow.enabled = e > 0.01f || call > 0.01f;
        }
        if (call > 0f && border != null) border.color = Color.Lerp(lineNormal, UIKit.Good, call);

        pop = Mathf.MoveTowards(pop, 0f, dt * 4f);
        kick = Mathf.MoveTowards(kick, 0f, dt * 9f);
        if (body != null)
        {
            body.anchoredPosition = bodyPos + Vector2.up * (lift * e + 10f * beat);
            float s = 1f + 0.08f * pop * pop + 0.06f * beat;
            body.localScale = new Vector3(s, s, 1f);
        }
        if (icon != null)
        {
            float k = kick * kick;
            icon.rectTransform.anchoredPosition = iconPos + new Vector2(8f, 5f) * k;
            icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -12f * k);
        }
    }
}
