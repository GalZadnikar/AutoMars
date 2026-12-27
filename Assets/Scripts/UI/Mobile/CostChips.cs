using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The "have / need" chips of a price in a popup. The popup has two chip objects in the scene (they used to be the sand
/// and the stone chip); this shows any bill on them: icon and numbers follow the materials. A third material gets a
/// copy of the second chip.
public class CostChips
{
    class View { public GameObject go; public Image icon; public TMP_Text text; public float height; }

    readonly List<View> views = new List<View>();
    readonly string good, bad, divider;

    public CostChips(GameObject first, TMP_Text firstText, GameObject second, TMP_Text secondText, string good, string bad, string divider)
    {
        this.good = good; this.bad = bad; this.divider = divider;
        Add(first, firstText);
        Add(second, secondText);
    }

    void Add(GameObject go, TMP_Text text)
    {
        if (go == null) return;
        Image icon = null;
        var named = go.transform.Find("Icon");
        if (named != null) icon = named.GetComponent<Image>();
        if (icon == null)
            foreach (var im in go.GetComponentsInChildren<Image>(true)) if (im.gameObject != go) { icon = im; break; }
        views.Add(new View { go = go, icon = icon, text = text, height = ((RectTransform)go.transform).sizeDelta.y });
    }

    /// Shows the bill (null or empty = no chips). fit = every chip gets as wide as its text.
    public void Show(List<MaterialCost> bill, bool fit)
    {
        int n = bill != null ? bill.Count : 0;
        while (views.Count > 0 && views.Count < n)
        {
            var last = views[views.Count - 1];
            var copy = Object.Instantiate(last.go, last.go.transform.parent);
            copy.name = "Cost " + (views.Count + 1);
            copy.transform.SetSiblingIndex(last.go.transform.GetSiblingIndex() + 1);
            string path = last.text != null ? last.text.name : "Value";
            TMP_Text t = null;
            foreach (var c in copy.GetComponentsInChildren<TMP_Text>(true)) if (c.name == path) { t = c; break; }
            Add(copy, t);
        }
        var eco = Economy.Instance;
        var th = UIKitTheme.Get();
        for (int i = 0; i < views.Count; i++)
        {
            var v = views[i];
            bool on = i < n;
            if (v.go.activeSelf != on) v.go.SetActive(on);
            if (!on) continue;
            var c = bill[i];
            int have = eco != null ? eco.Get(c.kind) : 0;
            if (v.icon != null && th != null)
            {
                var sp = th.Of(c.kind);
                if (sp != null) { v.icon.sprite = sp; v.icon.preserveAspect = true; }
            }
            if (v.text == null) continue;
            v.text.text = "<color=" + (have >= c.amount || BuildMode.FreeBuild ? good : bad) + ">" + ResourceRow.Format(have) + "</color>" + divider + c.amount;
            if (!fit) continue;
            var rt = (RectTransform)v.go.transform;
            float w = v.text.rectTransform.offsetMin.x + v.text.GetPreferredValues(v.text.text).x - v.text.rectTransform.offsetMax.x;
            rt.sizeDelta = new Vector2(Mathf.Max(v.height * 1.6f, w), rt.sizeDelta.y);
        }
    }

    /// Lines the visible chips up from the left. Returns the width they take (gap included).
    public float Row(float gap)
    {
        float x = 0f;
        foreach (var v in views)
        {
            if (v.go == null || !v.go.activeSelf) continue;
            var rt = (RectTransform)v.go.transform;
            rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
            x += rt.sizeDelta.x + gap;
        }
        return x;
    }
}
