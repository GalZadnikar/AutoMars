using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// One row of the base panel: a tool, what the next level gives, what it costs (have / need) and UPGRADE.
public class ToolUpgradeRow : MonoBehaviour
{
    public ToolKind kind;
    public Image icon;
    public TMP_Text titleText, statText, slotLevelText;
    public GameObject sandChip, stoneChip;
    public TMP_Text sandText, stoneText;
    public Button button;
    public Image buttonImage;
    public TMP_Text buttonLabel;
    public Sprite canSprite, cantSprite;

    const string Good = "#9CFF6B", Bad = "#FF6A5A";
    readonly System.Collections.Generic.List<MaterialCost> bill = new System.Collections.Generic.List<MaterialCost>();
    CostChips chips;

    void Awake()
    {
        if (button != null) button.onClick.AddListener(Click);
    }

    void Click()
    {
        var tp = ToolProgress.Instance;
        if (tp == null || tp.IsMax(kind)) return;
        int from = tp.Level(kind);
        if (tp.TryUpgrade(kind))
        {
            if (MobileHUD.Instance != null) MobileHUD.Instance.ShowUpgraded(kind, from);
        }
        else GameToast.Show("NOT ENOUGH MATERIALS", new Color(1f, 0.45f, 0.4f));
    }

    void Update()
    {
        var tp = ToolProgress.Instance;
        if (tp == null) return;
        int lv = tp.Level(kind);
        bool max = tp.IsMax(kind);
        if (icon != null && tp.Icon(kind) != null) icon.sprite = tp.Icon(kind);
        if (slotLevelText != null) slotLevelText.text = "LVL " + lv;
        if (titleText != null)
            titleText.text = ToolProgress.Name(kind) + (max ? "  <color=#FFD54A>MAX</color>" : "  <size=80%><color=#FFFFFFAA>LVL " + lv + "</color> <color=" + Good + ">> " + (lv + 1) + "</color></size>");

        if (statText != null)
        {
            if (max) statText.text = "FULLY UPGRADED";
            else
            {
                var a = tp.Stats(kind, lv);
                var b = tp.Stats(kind, lv + 1);
                string line = "";
                for (int i = 0; i < a.Count; i++)
                    if (a[i].text != b[i].text) { line = a[i].label + "  " + a[i].text + " <color=" + Good + ">> " + b[i].text + "</color>"; break; }
                statText.text = line;
            }
        }

        tp.NextBill(kind, bill);
        if (chips == null) chips = new CostChips(sandChip, sandText, stoneChip, stoneText, Good, Bad, "/");
        chips.Show(bill, false);

        bool can = tp.CanAfford(kind);
        if (buttonImage != null && canSprite != null && cantSprite != null) buttonImage.sprite = can ? canSprite : cantSprite;
        if (buttonLabel != null) buttonLabel.text = max ? "MAX" : "UPGRADE";
        if (button != null) button.interactable = !max;
    }
}
