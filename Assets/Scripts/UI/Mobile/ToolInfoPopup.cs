using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Tool card. Two uses: tap a tool (its numbers, and in green what the next level would give + its cost),
/// and right after an upgrade ("SHOVEL UPGRADED", old > new).
/// UI kit V4 layout: title, tool card + LVL n + level pips + description, a NEXT LEVEL pill, stat rows
/// (now > next), the cost (have / need), where to upgrade it, OK. The older single-text fields still work.
public class ToolInfoPopup : MonoBehaviour
{
    public RectTransform panel;
    public TMP_Text titleText, levelText, descText, nextText;
    public Image icon;
    public TMP_Text[] statLabels, statValues;
    public Button closeButton, okButton, backdrop;

    [Header("UI kit V4")]
    [Tooltip("One per level (5): filled up to the tool's level")]
    public Image[] pips;
    public Color pipOn = new Color(0.23f, 0.66f, 0.96f), pipOff = new Color(0.63f, 0.75f, 0.9f, 0.22f);
    [Tooltip("NEXT LEVEL · LVL 3")]
    public TMP_Text pillText;
    [Tooltip("Per stat row: the value now, the arrow, the next value (green)")]
    public TMP_Text[] statNow, statNext;
    public GameObject[] statArrows;
    public GameObject costRow;
    public GameObject sandChip, stoneChip;
    public TMP_Text sandText, stoneText;
    [Tooltip("Upgrade at the DIG SHOP")]
    public TMP_Text hintText;

    const string Good = "#9CFF6B";
    float t;
    bool hooked;

    public bool IsOpen => gameObject.activeSelf;

    void Hook()
    {
        if (hooked) return;
        hooked = true;
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (okButton != null) okButton.onClick.AddListener(Close);
        if (backdrop != null) backdrop.onClick.AddListener(Close);
    }

    /// fromLevel > 0: the tool was just upgraded from that level.
    public void Show(ToolKind kind, int fromLevel)
    {
        Hook();
        var tp = ToolProgress.Instance;
        if (tp == null) return;
        gameObject.SetActive(true);   // first: the chips measure their text
        int lv = tp.Level(kind);
        bool upgraded = fromLevel > 0 && fromLevel < lv;
        bool max = tp.IsMax(kind);
        bool kit = statNow != null && statNow.Length > 0;

        if (titleText != null) titleText.text = ToolProgress.Name(kind) + (upgraded ? " UPGRADED" : "");
        if (levelText != null) levelText.text = kit ? "LVL " + lv : "LVL " + lv + (max ? "  (MAX)" : "");
        if (icon != null) { icon.sprite = tp.Icon(kind); icon.enabled = icon.sprite != null; }
        if (descText != null) descText.text = ToolProgress.Description(kind);
        if (pips != null)
            for (int i = 0; i < pips.Length; i++)
                if (pips[i] != null) pips[i].color = i < lv ? pipOn : pipOff;
        if (pillText != null)
            pillText.text = upgraded ? "UPGRADED · LVL " + fromLevel + " > " + lv : max ? "MAX LEVEL" : "NEXT LEVEL · LVL " + (lv + 1);

        // upgraded: old > new.   info: now > next level (if there is one)
        var a = tp.Stats(kind, upgraded ? fromLevel : lv);
        var b = upgraded ? tp.Stats(kind, lv) : max ? null : tp.Stats(kind, lv + 1);
        for (int i = 0; i < statLabels.Length; i++)
        {
            bool on = i < a.Count;
            if (statLabels[i] != null) statLabels[i].transform.parent.gameObject.SetActive(on);
            if (!on) continue;
            statLabels[i].text = a[i].label;
            bool changes = b != null && b[i].text != a[i].text;
            if (kit)
            {
                if (statNow != null && i < statNow.Length && statNow[i] != null) statNow[i].text = a[i].text;
                if (statNext != null && i < statNext.Length && statNext[i] != null) { statNext[i].gameObject.SetActive(changes); statNext[i].text = changes ? b[i].text : ""; }
                if (statArrows != null && i < statArrows.Length && statArrows[i] != null) statArrows[i].SetActive(changes);
            }
            else if (statValues != null && i < statValues.Length && statValues[i] != null)
                statValues[i].text = changes ? a[i].text + " <color=" + Good + ">> " + b[i].text + "</color>" : (upgraded ? b[i].text : a[i].text);
        }

        // cost: have / need, green or red
        bool showCost = !upgraded && !max;
        if (costRow != null) costRow.SetActive(showCost);
        if (showCost && costRow != null)
        {
            tp.NextCost(kind, out int sand, out int stone);
            var eco = Economy.Instance;
            Chip(sandChip, sandText, sand, eco != null ? eco.Get(ResourceKind.Sand) : 0);
            Chip(stoneChip, stoneText, stone, eco != null ? eco.Get(ResourceKind.Stone) : 0);
        }

        if (hintText != null) hintText.text = upgraded ? "" : max ? "Fully upgraded" : Hint(kind);

        if (nextText != null)
        {
            if (upgraded) nextText.text = "";
            else if (max) nextText.text = "Fully upgraded";
            else
            {
                tp.NextCost(kind, out int sand, out int stone);
                string cost = sand > 0 ? sand + " SAND" : "";
                if (stone > 0) cost += (cost.Length > 0 ? " + " : "") + stone + " STONE";
                nextText.text = "Next level: <color=#FFD54A>" + cost + "</color>\n" + OutpostSite.UpgradeHint(kind);
            }
        }

        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        t = 0f;
        if (panel != null) panel.localScale = Vector3.one * 0.85f;
    }

    /// "Upgrade at the DIG SHOP" with the outpost's name in orange.
    static string Hint(ToolKind kind)
    {
        string h = OutpostSite.UpgradeHint(kind);
        var site = OutpostSite.Find(kind == ToolKind.Shovel ? OutpostKind.Shovel : OutpostKind.Pickaxe);
        if (site != null && !string.IsNullOrEmpty(site.displayName))
            h = h.Replace(site.displayName, "<color=" + UIKit.OrangeHex + "><size=115%>" + site.displayName + "</size></color>");
        return h;
    }

    static void Chip(GameObject chip, TMP_Text text, int need, int have)
    {
        if (chip == null) return;
        bool on = need > 0;
        if (chip.activeSelf != on) chip.SetActive(on);
        if (!on || text == null) return;
        text.text = "<color=" + (have >= need || BuildMode.FreeBuild ? UIKit.GoodHex : UIKit.BadHex) + ">" + ResourceRow.Format(have) + "</color> / " + need;
        // the chip is as wide as its text
        var rt = (RectTransform)chip.transform;
        float w = text.rectTransform.offsetMin.x + text.GetPreferredValues(text.text).x - text.rectTransform.offsetMax.x;
        rt.sizeDelta = new Vector2(Mathf.Max(rt.sizeDelta.y * 1.6f, w), rt.sizeDelta.y);
    }

    public void Close()
    {
        gameObject.SetActive(false);
        if (MobileHUD.Instance != null) MobileHUD.Instance.ToolInfoClosed();
    }

    void Update()
    {
        if (panel == null || t >= 1f) return;
        t = Mathf.Min(1f, t + Time.unscaledDeltaTime * 7f);
        float e = 1f - (1f - t) * (1f - t);
        panel.localScale = Vector3.one * (Mathf.Lerp(0.85f, 1f, e + Mathf.Sin(t * Mathf.PI) * 0.05f));
    }
}
