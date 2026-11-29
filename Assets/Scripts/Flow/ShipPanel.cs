using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Popup of the crashed ship (same look and place as the outpost popup, not modal).
/// Comes up by itself while the player stands next to the wreck:
///   YOUR SHIP / [diamond] You need a DIAMOND to fix your ship. / OK
/// OK closes it (until the player walks away and comes back) and shows where the diamond is (GoalReveal; the
/// first time the tutorial does that). With the diamond in the bag the button is REPAIR.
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

    /// OK was tapped (the player has read that a diamond is needed).
    public static event System.Action Acknowledged;
    public static ShipPanel Instance { get; private set; }
    public RectTransform ButtonRect => button != null ? (RectTransform)button.transform : null;
    public bool Showing => shown != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Acknowledged = null; Instance = null; }

    bool dismissed;
    CrashedShip shown;
    Transform player;
    float appear = 1f, punch;
    int signature = int.MinValue;

    void Awake()
    {
        Instance = this;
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
        if (s != null && player != null && !s.PlayerInZone(player.position)) dismissed = false;   // walked away: it comes up again next time
        if (dismissed) ship = null;
        if (TutorialFlow.Running && TutorialFlow.Current != TutorialFlow.Step.Ship) ship = null;   // no popup in the middle of the fight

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
        else if (shown.CanRepair)
        {
            if (headlineText != null) headlineText.text = "You have the <color=" + Gold + ">" + shown.crystalName + "</color>!";
            Line(0, "Fix your ship now.");
            Line(1, null);
            Line(2, null);
        }
        else
        {
            // short and simple: what is needed, with its picture in the slot
            if (headlineText != null) headlineText.text = "You need " + item;
            Line(0, "to fix your ship.");
            Line(1, null);
            Line(2, null);
        }
        if (levelText != null) levelText.text = "";

        if (crystalChip != null)
        {
            bool on = false;
            if (crystalChip.activeSelf != on) crystalChip.SetActive(on);
            if (on && crystalText != null)
                crystalText.text = "<color=" + (have >= need ? Good : Bad) + ">" + have + "</color>/" + need;
        }

        if (buttonImage != null && canSprite != null) buttonImage.sprite = canSprite;
        if (buttonLabel != null) buttonLabel.text = shown.repaired ? "DONE" : shown.CanRepair ? "REPAIR" : "OK";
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
        if (s.CanRepair)
        {
            if (s.TryRepair())
            {
                punch = 1f;
                signature = int.MinValue;
                GameToast.Show("SHIP REPAIRED", new Color(0.61f, 1f, 0.42f));
            }
            return;
        }
        // OK: close it and show where the diamond is
        dismissed = true;
        shown = null;
        panel.gameObject.SetActive(false);
        Acknowledged?.Invoke();
        if (!TutorialFlow.Running) GoalReveal.Play();
    }
}
