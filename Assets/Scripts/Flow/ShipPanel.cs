using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Popup of the crashed ship (same look and place as the outpost popup, not modal).
/// Comes up by itself while the player stands next to the wreck:
///   YOUR SHIP / BROKEN / what is wrong / crystal have/need / REPAIR
/// Built by Tools > AutoMars > Flow > Setup Crash Site (a copy of the outpost popup); plain scene objects, restyle freely.
public class ShipPanel : MonoBehaviour
{
    [Tooltip("The visible part (switched on and off). This object itself stays on")]
    public RectTransform panel;
    public Image header;
    public TMP_Text titleText, headlineText, levelText;
    public Image icon;
    [Tooltip("Up to three lines under the headline")]
    public TMP_Text[] lines;
    public GameObject crystalChip;
    public TMP_Text crystalText;
    public Image crystalChipIcon;
    public Button button;
    public Image buttonImage;
    public TMP_Text buttonLabel;
    public Sprite canSprite, cantSprite;
    public Sprite crystalIcon;
    public Color headerColor = new Color(0.62f, 0.24f, 0.22f);

    [Header("Text")]
    public string problemLine = "The crash cracked the power core.";

    const string Good = "#9CFF6B", Bad = "#FF6A5A", Gold = "#FFD54A";

    CrashedShip shown;
    Transform player;
    float appear = 1f, punch;
    int signature = int.MinValue;

    void Awake()
    {
        if (button != null) button.onClick.AddListener(Click);
        if (panel != null) panel.gameObject.SetActive(false);
    }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
    }

    void Update()
    {
        if (panel == null) return;
        CrashedShip ship = null;
        var s = CrashedShip.Instance;
        if (s != null && player != null && !UIState.ModalOpen && !UIState.BuildMode && !UIState.Cinematic
            && !PlayerHealth.KnockedOut && s.PlayerInZone(player.position))
            ship = s;

        if (ship != shown)
        {
            shown = ship;
            signature = int.MinValue;
            panel.gameObject.SetActive(ship != null);
            appear = 0f;
        }
        if (shown == null) return;

        Refresh();

        if (appear < 1f || punch > 0f)
        {
            appear = Mathf.Min(1f, appear + Time.unscaledDeltaTime * 6f);
            punch = Mathf.MoveTowards(punch, 0f, Time.unscaledDeltaTime * 4f);
            float e = 1f - (1f - appear) * (1f - appear);
            panel.localScale = Vector3.one * (Mathf.LerpUnclamped(0.85f, 1f, e + Mathf.Sin(appear * Mathf.PI) * 0.06f) + Mathf.Sin(punch * Mathf.PI) * 0.06f);
        }
    }

    void Refresh()
    {
        int have = KeyItems.Crystals, need = shown.crystalsNeeded;
        int sig = (have * 31 + need) * 2 + (shown.repaired ? 1 : 0);
        if (sig == signature) return;
        signature = sig;

        if (titleText != null) titleText.text = shown.displayName;
        if (header != null) header.color = headerColor;
        if (icon != null) { icon.sprite = crystalIcon; icon.enabled = crystalIcon != null; }
        if (crystalChipIcon != null && crystalIcon != null) crystalChipIcon.sprite = crystalIcon;
        if (levelText != null) levelText.text = shown.repaired ? "" : have + "/" + need;

        string item = need == 1 ? "a <color=" + Gold + ">" + shown.crystalName + "</color>"
                                : need + " <color=" + Gold + ">" + shown.crystalName + "S</color>";
        if (shown.repaired)
        {
            if (headlineText != null) headlineText.text = "<color=" + Good + ">REPAIRED</color>";
            Line(0, "The power core is running again.");
            Line(1, null);
            Line(2, null);
        }
        else
        {
            if (headlineText != null) headlineText.text = "<color=#FF9A6A>BROKEN</color>";
            Line(0, problemLine);
            Line(1, "Find " + item + " to fix it.");
            Line(2, null);
        }

        if (crystalChip != null)
        {
            bool on = !shown.repaired;
            if (crystalChip.activeSelf != on) crystalChip.SetActive(on);
            if (on && crystalText != null)
                crystalText.text = "<color=" + (have >= need ? Good : Bad) + ">" + have + "</color>/" + need;
        }

        bool can = shown.CanRepair;
        if (buttonImage != null && canSprite != null && cantSprite != null) buttonImage.sprite = can ? canSprite : cantSprite;
        if (buttonLabel != null) buttonLabel.text = shown.repaired ? "DONE" : "REPAIR";
        if (button != null) button.interactable = !shown.repaired;
    }

    void Line(int i, string text)
    {
        if (lines == null || i >= lines.Length || lines[i] == null) return;
        bool on = text != null;
        if (lines[i].gameObject.activeSelf != on) lines[i].gameObject.SetActive(on);
        if (on) lines[i].text = text;
    }

    void Click()
    {
        var s = shown;
        if (s == null || s.repaired) return;
        if (s.TryRepair())
        {
            punch = 1f;
            signature = int.MinValue;
            GameToast.Show("SHIP REPAIRED", new Color(0.61f, 1f, 0.42f));
        }
        else
        {
            int missing = Mathf.Max(1, s.crystalsNeeded - KeyItems.Crystals);
            GameToast.Show(missing == 1 ? "FIND A " + s.crystalName + " FIRST" : "FIND " + missing + " MORE " + s.crystalName + "S", new Color(1f, 0.45f, 0.4f));
        }
    }
}
