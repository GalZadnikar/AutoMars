using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The outpost panel of the mobile HUD (UI kit V4, light glass panel at the bottom of the screen, over the tools).
/// It comes up by itself (not modal) while the player stands on a plot or in front of a finished outpost:
///   ruin       - IN RUINS: what it is for, the repair cost (have / need) and REPAIR
///   repairing  - REPAIRING: a bar and the seconds left
///   outpost    - BUILT: SHOVEL LVL 1 > LVL 2, the numbers that change, the cost and UPGRADE (or NEED STONE)
///   max        - MAX: the level and MAX LEVEL
///   keeper away- EMPTY: rescue the keeper first
/// Only the button takes taps, so the joystick works through the panel.
/// Built by Tools > AutoMars > UI Kit > Apply V4 Design (also called by Outposts > Rebuild Popup Only).
public class OutpostPanel : MonoBehaviour
{
    [Tooltip("The visible part (switched on and off). This object itself stays on")]
    public RectTransform panel;
    public Image header;
    public TMP_Text titleText, headlineText, levelText;
    public Image icon;
    [Tooltip("Older look: up to three lines under the headline")]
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
    [Tooltip("Used on the first chip when a repair costs coins")]
    public Sprite coinIcon;

    [Header("UI kit V4")]
    public Image stateTag;
    public TMP_Text stateTagText;
    public Sprite tagRed, tagOrange, tagSky;
    public GameObject ruinGroup, repairGroup, offerGroup, awayGroup, actionRow;
    public TMP_Text purposeText;
    public RectTransform repairFill;
    public TMP_Text repairSeconds;
    public TMP_Text subjectText, fromLevelText, toLevelText;
    public GameObject levelArrow;
    public GameObject[] statRows;
    public TMP_Text[] statLabels, statNow, statNext;
    public GameObject[] statArrows;
    public TMP_Text awayText;

    const string Good = "#9CFF6B", Bad = "#FF6A5A", Gold = "#FFD54A";
    // panel heights per state (design px), the groups start under the header
    const float HRuin = 135f, HRepair = 103f, HOffer = 186f, HAway = 82f;

    public static OutpostPanel Instance { get; private set; }
    /// The site whose popup can be used right now (a ruin to repair, a finished outpost with its keeper), or null.
    /// The panel also shows a repair in progress and an outpost without its keeper; those don't count here.
    public OutpostSite Shown => shown;
    /// The panel is on screen (whatever it shows): the HUD fades the tool cards and weapon slots under it.
    public bool Covering => panel != null && panel.gameObject.activeSelf;
    public RectTransform ButtonRect => button != null ? (RectTransform)button.transform : null;

    readonly List<OutpostStat> stats = new List<OutpostStat>();
    Image sandChipIcon;
    Sprite sandSprite;
    OutpostSite shown, displayed;
    Transform player;
    float appear = 1f, punch;
    int signature = int.MinValue;

    bool Kit => stateTag != null;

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
        OutpostSite site = null, info = null;
        if (player != null && !UIState.ModalOpen && !UIState.BuildMode && !UIState.Cinematic && !PlayerHealth.KnockedOut)
        {
            site = OutpostSite.InZoneOf(player.position);
            info = site != null ? site : Kit ? InfoSiteAt(player.position) : null;
        }
        shown = site;

        if (info != displayed)
        {
            displayed = info;
            signature = int.MinValue;
            panel.gameObject.SetActive(info != null);
            appear = 0f;
        }
        if (displayed == null) return;

        if (Kit) RefreshKit(); else Refresh();

        if (appear < 1f || punch > 0f)
        {
            appear = Mathf.Min(1f, appear + Time.unscaledDeltaTime * 6f);
            punch = Mathf.MoveTowards(punch, 0f, Time.unscaledDeltaTime * 4f);
            float e = 1f - (1f - appear) * (1f - appear);
            panel.localScale = Vector3.one * (Mathf.LerpUnclamped(0.85f, 1f, e + Mathf.Sin(appear * Mathf.PI) * 0.06f) + Mathf.Sin(punch * Mathf.PI) * 0.06f);
        }
    }

    /// A plot being repaired, or a finished outpost whose keeper is away, that the player stands at.
    static OutpostSite InfoSiteAt(Vector3 pos)
    {
        foreach (var s in OutpostSite.All)
        {
            if (s == null || !s.isActiveAndEnabled) continue;
            if (s.state == OutpostState.Repairing)
            {
                Vector3 l = s.ToLocal(pos);
                float m = s.builtMargin + 0.6f;
                if (Mathf.Abs(l.x) <= s.padSize.x * 0.5f + m && Mathf.Abs(l.z) <= s.padSize.y * 0.5f + m) return s;
            }
            else if (s.state == OutpostState.Built && s.Offers && s.KeeperAway && s.InBuiltZone(pos)) return s;
        }
        return null;
    }

    // ------------------------------------------------------------------ UI kit V4

    enum View { Ruin, Repair, Offer, Max, Away }

    void RefreshKit()
    {
        var s = displayed;
        var eco = Economy.Instance;
        int sandHave = eco != null ? eco.Get(ResourceKind.Sand) : 0, stoneHave = eco != null ? eco.Get(ResourceKind.Stone) : 0;
        int coinHave = eco != null ? eco.Get(ResourceKind.Coins) : 0;
        var kind = s.kind;

        View v = s.state == OutpostState.Ruin ? View.Ruin
               : s.state == OutpostState.Repairing ? View.Repair
               : s.KeeperAway ? View.Away
               : OutpostOffer.IsMax(kind) ? View.Max : View.Offer;

        // the repair bar moves every frame
        if (v == View.Repair)
        {
            float p = s.RepairProgress;
            if (repairFill != null) UIKit.SetFill(repairFill, p);
            if (repairSeconds != null) repairSeconds.text = Mathf.CeilToInt((1f - p) * s.repairTime) + " s";
        }

        int sig = (((int)v * 31 + OutpostOffer.Level(kind)) * 31 + sandHave) * 31 + coinHave;
        sig = (sig * 31 + stoneHave) * 2 + (BuildMode.FreeBuild ? 1 : 0);
        sig = sig * 31 + s.GetInstanceID();
        if (sig == signature) return;
        signature = sig;

        string subject = OutpostOffer.Subject(kind);
        if (titleText != null) titleText.text = s.displayName;
        if (ruinGroup != null) ruinGroup.SetActive(v == View.Ruin);
        if (repairGroup != null) repairGroup.SetActive(v == View.Repair);
        if (offerGroup != null) offerGroup.SetActive(v == View.Offer || v == View.Max);
        if (awayGroup != null) awayGroup.SetActive(v == View.Away);
        if (actionRow != null) actionRow.SetActive(v == View.Ruin || v == View.Offer || v == View.Max);

        float h = v == View.Ruin ? HRuin : v == View.Repair ? HRepair : v == View.Away ? HAway : HOffer;
        panel.sizeDelta = new Vector2(panel.sizeDelta.x, h * UIKit.K);

        switch (v)
        {
            case View.Ruin: Tag(tagRed, "IN RUINS"); break;
            case View.Repair: Tag(tagOrange, "REPAIRING"); break;
            case View.Away: Tag(tagRed, "EMPTY"); break;
            case View.Max: Tag(tagOrange, "MAX"); break;
            default: Tag(tagSky, "BUILT"); break;
        }

        int sand = 0, stone = 0, coins = 0;
        bool can = false;
        string label = "";

        if (v == View.Ruin)
        {
            if (purposeText != null)
                purposeText.text = s.Offers ? "Repair it to upgrade your <color=" + UIKit.OrangeHex + ">" + subject + "</color>." : s.purpose;
            sand = s.sandCost; stone = s.stoneCost;
            if (s.coinCost > 0 && sand <= 0) { coins = s.coinCost; }
            can = s.CanAffordRepair;
            label = can ? "REPAIR" : NeedLabel(coins - coinHave, sand - sandHave, stone - stoneHave);
        }
        else if (v == View.Away)
        {
            if (awayText != null) awayText.text = "Rescue the keeper of the <color=" + UIKit.OrangeHex + ">" + s.displayName + "</color>";
        }
        else if (v == View.Offer || v == View.Max)
        {
            int lv = OutpostOffer.Level(kind);
            bool max = v == View.Max;
            var own = OutpostOffer.Icon(kind);
            if (own == null) own = kind == OutpostKind.Weapon ? weaponIcon : kind == OutpostKind.Player ? playerIcon : null;
            if (icon != null) { icon.sprite = own; icon.enabled = own != null; }
            if (subjectText != null) subjectText.text = max ? subject + " LVL " + lv : subject;
            if (fromLevelText != null) { fromLevelText.gameObject.SetActive(!max); fromLevelText.text = "LVL " + lv; }
            if (levelArrow != null) levelArrow.SetActive(!max);
            if (toLevelText != null) { toLevelText.gameObject.SetActive(!max); toLevelText.text = "LVL " + (lv + 1); }
            OutpostOffer.Stats(kind, stats);
            int n = statRows != null ? statRows.Length : 0;
            for (int i = 0; i < n; i++)
            {
                bool on = i < stats.Count;
                if (statRows[i] != null) statRows[i].SetActive(on);
                if (!on) continue;
                var st = stats[i];
                bool next = !max && st.next != null;
                if (statLabels != null && i < statLabels.Length && statLabels[i] != null) statLabels[i].text = st.label;
                if (statNow != null && i < statNow.Length && statNow[i] != null) statNow[i].text = st.now;
                if (statArrows != null && i < statArrows.Length && statArrows[i] != null) statArrows[i].SetActive(next);
                if (statNext != null && i < statNext.Length && statNext[i] != null) { statNext[i].gameObject.SetActive(next); statNext[i].text = next ? st.next : ""; }
                if (statRows[i] != null) RowWidth((RectTransform)statRows[i].transform);
            }
            if (!max)
            {
                OutpostOffer.NextCost(kind, out sand, out stone);
                can = OutpostOffer.CanAfford(kind);
                label = can ? "UPGRADE" : NeedLabel(0, sand - sandHave, stone - stoneHave);
            }
            else label = "MAX LEVEL";
        }

        // chips: coins (a repair paid with coins) or sand, then stone
        bool showChips = v == View.Ruin || v == View.Offer;
        if (sandChipIcon != null) sandChipIcon.sprite = coins > 0 && coinIcon != null ? coinIcon : sandSprite;
        if (coins > 0) Chip(sandChip, sandText, showChips ? coins : 0, coinHave);
        else Chip(sandChip, sandText, showChips ? sand : 0, sandHave);
        Chip(stoneChip, stoneText, showChips ? stone : 0, stoneHave);

        if (buttonImage != null && canSprite != null && cantSprite != null) buttonImage.sprite = can ? canSprite : cantSprite;
        if (buttonLabel != null)
        {
            buttonLabel.text = label;
            UIKit.Apply(buttonLabel, UIKit.Style.Button, can ? 22f : label.Length > 9 ? 16f : 17f);
            buttonLabel.color = can ? Color.white : UIKit.Soft;
        }
        if (button != null) button.interactable = v != View.Max;
        LayoutActionRow();
    }

    static string NeedLabel(int coins, int sand, int stone)
    {
        if (coins > 0) return "NEED COINS";
        if (sand > 0 && stone > 0) return "NEED MORE";
        if (sand > 0) return "NEED SAND";
        if (stone > 0) return "NEED STONE";
        return BuildMode.FreeBuild ? "UPGRADE" : "NOT ENOUGH";
    }

    void Tag(Sprite s, string text)
    {
        if (stateTag != null && s != null) stateTag.sprite = s;
        if (stateTagText != null)
        {
            stateTagText.text = text;
            stateTagText.color = s == tagSky ? UIKit.Hex("06233f") : Color.white;
        }
        if (stateTag != null && stateTagText != null)
        {
            var rt = stateTag.rectTransform;
            rt.sizeDelta = new Vector2(stateTagText.GetPreferredValues(text).x + 28f * UIKit.K, rt.sizeDelta.y);
        }
    }

    /// Right-aligned stat row: label, now, arrow, next (laid out from the right).
    static void RowWidth(RectTransform row)
    {
        var hl = row.GetComponent<HorizontalLayoutGroup>();
        if (hl != null) LayoutRebuilder.MarkLayoutForRebuild(row);
    }

    /// Chips from the left, each as wide as its text; the button takes the rest of the row.
    void LayoutActionRow()
    {
        float k = UIKit.K, x = 0f;
        foreach (var chip in new[] { sandChip, stoneChip })
        {
            if (chip == null || !chip.activeSelf) continue;
            var rt = (RectTransform)chip.transform;
            rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
            x += rt.sizeDelta.x + 8f * k;
        }
        if (x > 0f) x += 2f * k;
        if (button != null)
        {
            var b = (RectTransform)button.transform;
            b.offsetMin = new Vector2(x, b.offsetMin.y);
        }
    }

    static void Chip(GameObject chip, TMP_Text text, int need, int have)
    {
        if (chip == null) return;
        bool on = need > 0;
        if (chip.activeSelf != on) chip.SetActive(on);
        if (!on || text == null) return;
        text.text = "<color=" + (have >= need || BuildMode.FreeBuild ? UIKit.GoodHex : UIKit.BadHex) + ">" + ResourceRow.Format(have) + "</color> / " + need;
        var rt = (RectTransform)chip.transform;
        float w = text.rectTransform.offsetMin.x + text.GetPreferredValues(text.text).x - text.rectTransform.offsetMax.x;
        rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
    }

    // ------------------------------------------------------------------ older look (OutpostBuilder's popup)

    void Refresh()
    {
        var eco = Economy.Instance;
        int sandHave = eco != null ? eco.Get(ResourceKind.Sand) : 0, stoneHave = eco != null ? eco.Get(ResourceKind.Stone) : 0;
        int coinHave = eco != null ? eco.Get(ResourceKind.Coins) : 0;
        int sig = ((int)displayed.state * 31 + OutpostOffer.Level(displayed.kind)) * 31 + sandHave;
        sig = sig * 31 + coinHave;
        sig = (sig * 31 + stoneHave) * 2 + (BuildMode.FreeBuild ? 1 : 0);
        if (sig == signature) return;
        signature = sig;

        var s = displayed;
        var kind = s.kind;
        string subject = OutpostOffer.Subject(kind);
        if (titleText != null) titleText.text = s.displayName;
        if (header != null) header.color = Color.Lerp(s.color, new Color(0.2f, 0.16f, 0.26f), 0.35f);

        int sand, stone;
        bool can, max = false;
        string label;
        var own = OutpostOffer.Icon(kind);
        if (own == null) own = kind == OutpostKind.Weapon ? weaponIcon : kind == OutpostKind.Player ? playerIcon : null;

        if (s.state == OutpostState.Ruin)
        {
            sand = s.sandCost; stone = s.stoneCost;
            can = s.CanAffordRepair;
            label = "REPAIR";
            SetIcon(repairIcon != null ? repairIcon : own);
            if (levelText != null) levelText.text = "";
            if (headlineText != null) headlineText.text = "<color=#FF9A6A>IN RUINS</color>";
            Line(0, s.Offers ? "Repair it to upgrade your <color=" + Gold + ">" + subject + "</color>" : s.purpose);
            Line(1, "<color=#FFFFFF99>Takes " + Mathf.CeilToInt(s.repairTime) + " seconds</color>");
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
                var st = stats[i];
                Line(i, "<color=#FFFFFFB0>" + st.label + "</color>  " + st.now + (st.next != null ? " <color=" + Good + ">> " + st.next + "</color>" : ""));
            }
        }

        bool coins = s.state == OutpostState.Ruin && s.coinCost > 0 && sand <= 0;
        if (sandChipIcon != null) sandChipIcon.sprite = coins && coinIcon != null ? coinIcon : sandSprite;
        if (coins) OldChip(sandChip, sandText, s.coinCost, coinHave, max);
        else OldChip(sandChip, sandText, sand, sandHave, max);
        OldChip(stoneChip, stoneText, stone, stoneHave, max);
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

    static void OldChip(GameObject chip, TMP_Text text, int need, int have, bool max)
    {
        if (chip == null) return;
        bool on = !max && need > 0;
        if (chip.activeSelf != on) chip.SetActive(on);
        if (on && text != null)
            text.text = "<color=" + (have >= need || BuildMode.FreeBuild ? Good : Bad) + ">" + ResourceRow.Format(have) + "</color>/" + need;
    }

    // ------------------------------------------------------------------ taps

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
