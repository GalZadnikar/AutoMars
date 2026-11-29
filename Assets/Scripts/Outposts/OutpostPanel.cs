using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The outpost popup of the mobile HUD. It comes up by itself (not modal, like the old base panel) while the player
/// stands on a ruin or in front of a finished outpost:
///   ruin     - what it is, what the repair costs (have / need) and REPAIR
///   outpost  - SHOVEL LVL 1 > 2, the numbers that change, the cost and UPGRADE
/// Built by Tools > AutoMars > Outposts > Build Outposts; plain scene objects, restyle them freely.
public class OutpostPanel : MonoBehaviour
{
    [Tooltip("The visible part (switched on and off). This object itself stays on")]
    public RectTransform panel;
    public Image header;
    public TMP_Text titleText, headlineText, levelText;
    public Image icon;
    [Tooltip("Up to three lines under the headline")]
    public TMP_Text[] lines;
    public GameObject sandChip, stoneChip;
    public TMP_Text sandText, stoneText;
    public Button button;
    public Image buttonImage;
    public TMP_Text buttonLabel;
    public Sprite canSprite, cantSprite;
    [Header("Icons")]
    public Sprite repairIcon;
    [Tooltip("Used when the kind has no icon of its own (the player; the weapon while he has none)")]
    public Sprite playerIcon, weaponIcon;

    const string Good = "#9CFF6B", Bad = "#FF6A5A", Gold = "#FFD54A";

    [Tooltip("Used on the sand chip when a repair costs coins")]
    public Sprite coinIcon;

    public static OutpostPanel Instance { get; private set; }
    /// The site whose popup is on screen (null = none).
    public OutpostSite Shown => shown;
    public RectTransform ButtonRect => button != null ? (RectTransform)button.transform : null;

    readonly List<OutpostStat> stats = new List<OutpostStat>();
    Image sandChipIcon;
    Sprite sandSprite;
    OutpostSite shown;
    Transform player;
    float appear = 1f, punch;
    int signature = int.MinValue;

    void Awake()
    {
        Instance = this;
        if (button != null) button.onClick.AddListener(Click);
        if (panel != null) panel.gameObject.SetActive(false);
        if (sandChip != null)
        {
            var ic = sandChip.transform.Find("Icon");
            if (ic != null) { sandChipIcon = ic.GetComponent<Image>(); if (sandChipIcon != null) sandSprite = sandChipIcon.sprite; }
        }
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
    }

    void Update()
    {
        if (panel == null) return;
        OutpostSite site = null;
        if (player != null && !UIState.ModalOpen && !UIState.BuildMode && !UIState.Cinematic && !PlayerHealth.KnockedOut)
            site = OutpostSite.InZoneOf(player.position);

        if (site != shown)
        {
            shown = site;
            signature = int.MinValue;
            panel.gameObject.SetActive(site != null);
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

    // rebuilt only when something it shows has changed
    void Refresh()
    {
        var eco = Economy.Instance;
        int sandHave = eco != null ? eco.Get(ResourceKind.Sand) : 0, stoneHave = eco != null ? eco.Get(ResourceKind.Stone) : 0;
        int coinHave = eco != null ? eco.Get(ResourceKind.Coins) : 0;
        int sig = ((int)shown.state * 31 + OutpostOffer.Level(shown.kind)) * 31 + sandHave;
        sig = sig * 31 + coinHave;
        sig = (sig * 31 + stoneHave) * 2 + (BuildMode.FreeBuild ? 1 : 0);
        if (sig == signature) return;
        signature = sig;

        var kind = shown.kind;
        string subject = OutpostOffer.Subject(kind);
        if (titleText != null) titleText.text = shown.displayName;
        if (header != null) header.color = Color.Lerp(shown.color, new Color(0.2f, 0.16f, 0.26f), 0.35f);

        int sand, stone;
        bool can, max = false;
        string label;
        var own = OutpostOffer.Icon(kind);
        if (own == null) own = kind == OutpostKind.Weapon ? weaponIcon : kind == OutpostKind.Player ? playerIcon : null;

        if (shown.state == OutpostState.Ruin)
        {
            sand = shown.sandCost; stone = shown.stoneCost;
            can = shown.CanAffordRepair;
            label = "REPAIR";
            SetIcon(repairIcon != null ? repairIcon : own);
            if (levelText != null) levelText.text = "";
            if (headlineText != null) headlineText.text = "<color=#FF9A6A>IN RUINS</color>";
            Line(0, shown.Offers ? "Repair it to upgrade your <color=" + Gold + ">" + subject + "</color>" : shown.purpose);
            Line(1, "<color=#FFFFFF99>Takes " + Mathf.CeilToInt(shown.repairTime) + " seconds</color>");
            Line(2, null);
        }
        else
        {
            int lv = OutpostOffer.Level(kind);
            max = OutpostOffer.IsMax(kind);
            OutpostOffer.NextCost(kind, out sand, out stone);
            can = OutpostOffer.CanAfford(kind);
            label = max ? "MAX" : "UPGRADE";
            SetIcon(own);
            if (levelText != null) levelText.text = "LVL " + lv;
            if (headlineText != null)
                headlineText.text = subject + (max ? "  <color=" + Gold + ">MAX</color>"
                    : "  <size=80%><color=#FFFFFFAA>LVL " + lv + "</color> <color=" + Good + ">> " + (lv + 1) + "</color></size>");
            OutpostOffer.Stats(kind, stats);
            int n = lines != null ? lines.Length : 0;
            for (int i = 0; i < n; i++)
            {
                if (i >= stats.Count) { Line(i, i == 0 ? (max ? "FULLY UPGRADED" : "") : null); continue; }
                var s = stats[i];
                Line(i, "<color=#FFFFFFB0>" + s.label + "</color>  " + s.now + (s.next != null ? " <color=" + Good + ">> " + s.next + "</color>" : ""));
            }
        }

        // a repair paid with coins shows the coins on the first chip
        bool coins = shown.state == OutpostState.Ruin && shown.coinCost > 0 && sand <= 0;
        if (sandChipIcon != null) sandChipIcon.sprite = coins && coinIcon != null ? coinIcon : sandSprite;
        if (coins) Chip(sandChip, sandText, shown.coinCost, coinHave, max);
        else Chip(sandChip, sandText, sand, sandHave, max);
        Chip(stoneChip, stoneText, stone, stoneHave, max);
        if (buttonImage != null && canSprite != null && cantSprite != null) buttonImage.sprite = can ? canSprite : cantSprite;
        if (buttonLabel != null) buttonLabel.text = label;
        if (button != null) button.interactable = !max;
    }

    void SetIcon(Sprite s)
    {
        if (icon == null) return;
        icon.sprite = s;
        icon.enabled = s != null;
    }

    void Line(int i, string text)
    {
        if (lines == null || i >= lines.Length || lines[i] == null) return;
        bool on = text != null;
        if (lines[i].gameObject.activeSelf != on) lines[i].gameObject.SetActive(on);
        if (on) lines[i].text = text;
    }

    static void Chip(GameObject chip, TMP_Text text, int need, int have, bool max)
    {
        if (chip == null) return;
        bool on = !max && need > 0;
        if (chip.activeSelf != on) chip.SetActive(on);
        if (on && text != null)
            text.text = "<color=" + (have >= need || BuildMode.FreeBuild ? Good : Bad) + ">" + ResourceRow.Format(have) + "</color>/" + need;
    }

    void Click()
    {
        var s = shown;
        if (s == null) return;
        if (s.state == OutpostState.Ruin)
        {
            if (!s.TryRepair())
            {
                int coinsMissing = s.coinCost - (Economy.Instance != null ? Economy.Instance.Get(ResourceKind.Coins) : 0);
                if (coinsMissing > 0 && s.sandCost <= 0 && s.stoneCost <= 0) GameToast.Show("NEED " + coinsMissing + " MORE COINS", new Color(1f, 0.45f, 0.4f));
                else Need(s.sandCost, s.stoneCost);
            }
            return;
        }
        if (s.state != OutpostState.Built || OutpostOffer.IsMax(s.kind)) return;
        OutpostOffer.NextCost(s.kind, out int sand, out int stone);
        if (OutpostOffer.TryUpgrade(s.kind))
        {
            punch = 1f;
            signature = int.MinValue;
            s.Upgraded();
            GameToast.Show(OutpostOffer.Subject(s.kind) + " LVL " + OutpostOffer.Level(s.kind), new Color(0.61f, 1f, 0.42f));
        }
        else Need(sand, stone);
    }

    // "NEED 12 MORE SAND" / "NEED 12 SAND + 4 STONE MORE"
    static void Need(int sand, int stone)
    {
        var eco = Economy.Instance;
        int ms = Mathf.Max(0, sand - (eco != null ? eco.Get(ResourceKind.Sand) : 0));
        int mt = Mathf.Max(0, stone - (eco != null ? eco.Get(ResourceKind.Stone) : 0));
        string msg = ms > 0 && mt > 0 ? "NEED " + ms + " SAND + " + mt + " STONE MORE"
                   : ms > 0 ? "NEED " + ms + " MORE SAND"
                   : mt > 0 ? "NEED " + mt + " MORE STONE" : "NOT ENOUGH MATERIALS";
        GameToast.Show(msg, new Color(1f, 0.45f, 0.4f));
    }
}
