using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// The base upgrade popup (same look and place as the ship / outpost popups, not modal). Comes up by itself while
/// the player stands at the home base:
///   BASE / LVL n / UPGRADE BASE / pipe range 12 m > 16 m / bricks have/need / UPGRADE
/// UPGRADE pays the bricks and raises the pipe level: the range grows with the expand effect (camera pulls back,
/// the dome pulses, the ring is pushed out), so there is more room around the base.
/// Made from a copy of the ship popup; plain scene objects, restyle freely.
public class BaseUpgradePanel : MonoBehaviour
{
    public static BaseUpgradePanel Instance { get; private set; }
    /// The base was upgraded (new pipe level).
    public static event Action<int> Upgraded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Upgraded = null; WalkBonus = 0f; }

    /// Walking speed (m/s) he got from base upgrades so far. PlayerUpgrades adds it to the speed of his suit.
    public static float WalkBonus { get; private set; }

    [Tooltip("The visible part (switched on and off). This object itself stays on")]
    public RectTransform panel;
    public Image header;
    public TMP_Text titleText, headlineText, levelText;
    public Image icon;
    public TMP_Text[] lines;
    public GameObject costChip;
    public TMP_Text costText;
    public Image costIcon;
    public Button button;
    public Image buttonImage;
    public TMP_Text buttonLabel;
    public Sprite canSprite, cantSprite;
    public Sprite baseIcon, brickIcon;
    public Color headerColor = new Color(0.22f, 0.45f, 0.62f);

    [Header("UI kit look (Tools > AutoMars > UI Kit > Base Popup in the Kit Look)")]
    public Image stateTag;
    public TMP_Text stateTagText, subjectText, fromLevelText, toLevelText;
    public GameObject levelArrow;
    public GameObject[] statRows;
    public TMP_Text[] statLabels, statNow, statNext;
    public GameObject[] statArrows;

    [Header("Upgrades")]
    [Tooltip("Bricks for base level 1>2, 2>3, ... (pipe levels; each one is a longer pipe)")]
    public int[] brickCost = { 10, 25, 50, 90 };
    [Tooltip("Off = hidden (the tutorial switches it on when it is time)")]
    public bool available = true;
    [Tooltip("Move speed the player gains with every base level (m/s). 0 = none")]
    public float speedPerLevel = 0.15f;

    const string Good = "#9CFF6B", Bad = "#FF6A5A", Gold = "#FFD54A";

    PipeTether pipe;
    HomeBase home;
    Transform player;
    bool showing;
    float appear = 1f, punch;
    int signature = int.MinValue;

    public bool Showing => showing;
    bool Kit => stateTag != null;
    /// It lies over the tool cards and the weapon slots (they fade out meanwhile).
    public bool Covering => Kit && showing;
    public RectTransform ButtonRect => button != null ? (RectTransform)button.transform : null;
    /// The base this is about: the one the player stands at; when he is somewhere else, the home base.
    Transform Node
    {
        get
        {
            if (pipe == null) pipe = PipeTether.Instance;
            return home != null ? home.transform : pipe != null ? pipe.transform : null;
        }
    }
    /// Level of that base (each base has its own level).
    public int Level { get { var n = Node; return pipe != null && n != null ? pipe.LevelOf(n) : 1; } }
    bool AtHome { get { var n = Node; return pipe != null && n == pipe.transform; } }
    public bool IsMax => Node == null || Level >= pipe.rangePerLevel.Length || Level - 1 >= brickCost.Length || (AtHome && pipe.NextIsPump);
    public int NextCost => IsMax ? 0 : brickCost[Mathf.Clamp(Level - 1, 0, brickCost.Length - 1)];
    public bool CanAfford => !IsMax && (BuildMode.FreeBuild || (Economy.Instance != null && Economy.Instance.Get(ResourceKind.Bricks) >= NextCost));

    void Awake()
    {
        Instance = this;
        if (button != null) button.onClick.AddListener(Click);
        if (panel != null) panel.gameObject.SetActive(false);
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
        if (pipe == null || pipe != PipeTether.Instance) pipe = PipeTether.Instance;
        home = pipe != null && player != null ? BaseAt(player.position) : null;   // whichever base of the network the player stands at
        bool show = available && pipe != null && home != null && player != null && !UIState.ModalOpen && !UIState.BuildMode
                    && !UIState.Cinematic && !PlayerHealth.KnockedOut && !AttackDirector.Attacking && !pipe.IsPumped && !pipe.Expanding && home.InRange(player.position);
        if (show != showing)
        {
            showing = show;
            signature = int.MinValue;
            panel.gameObject.SetActive(show);
            appear = 0f;
        }
        if (!showing) return;
        Refresh();
        if (appear < 1f || punch > 0f)
        {
            appear = Mathf.Min(1f, appear + Time.unscaledDeltaTime * 6f);
            punch = Mathf.MoveTowards(punch, 0f, Time.unscaledDeltaTime * 4f);
            float e = 1f - (1f - appear) * (1f - appear);
            panel.localScale = Vector3.one * (Mathf.LerpUnclamped(0.85f, 1f, e + Mathf.Sin(appear * Mathf.PI) * 0.06f) + Mathf.Sin(punch * Mathf.PI) * 0.06f);
        }
    }

    /// The base of the pipe network whose popup range the player is in (nearest one if several).
    HomeBase BaseAt(Vector3 p)
    {
        HomeBase best = null;
        float bestD = float.MaxValue;
        foreach (var n in pipe.Network)
        {
            if (n == null) continue;
            var hb = n.GetComponent<HomeBase>();
            if (hb == null || !hb.InRange(p)) continue;
            Vector3 d = n.position - p; d.y = 0f;
            if (d.sqrMagnitude < bestD) { bestD = d.sqrMagnitude; best = hb; }
        }
        return best;
    }

    void Refresh()
    {
        int have = Economy.Instance != null ? Economy.Instance.Get(ResourceKind.Bricks) : 0;
        int sig = ((Level * 1000 + have) * 2 + (IsMax ? 1 : 0)) * 31 + home.GetInstanceID();
        if (sig == signature) return;
        signature = sig;
        if (Kit) { RefreshKit(have); return; }

        if (titleText != null) titleText.text = "BASE";
        if (header != null) header.color = headerColor;
        if (icon != null) { icon.sprite = baseIcon; icon.enabled = baseIcon != null; icon.preserveAspect = true; }
        if (costIcon != null && brickIcon != null) costIcon.sprite = brickIcon;
        if (levelText != null) levelText.text = "LVL " + Level;

        if (IsMax)
        {
            if (headlineText != null) headlineText.text = "<color=" + Good + ">MAX LEVEL</color>";
            Line(0, "Pipe range " + Mathf.RoundToInt(pipe.RangeOf(home.transform)) + " m");
            Line(1, null);
            Line(2, null);
        }
        else
        {
            int now = Mathf.RoundToInt(pipe.RangeAt(Level)), next = Mathf.RoundToInt(pipe.RangeAt(Level + 1));
            if (headlineText != null) headlineText.text = "UPGRADE BASE";
            Line(0, "Pipe range <color=" + Gold + ">" + now + " m</color> > <color=" + Good + ">" + next + " m</color>");
            var mover = player != null ? player.GetComponent<JoystickPlayerController>() : null;
            if (mover != null && speedPerLevel > 0f)
                Line(1, "Move speed <color=" + Gold + ">" + mover.moveSpeed.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "</color> > <color=" + Good + ">"
                        + (mover.moveSpeed + speedPerLevel).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "</color>");
            else Line(1, "More room to explore around the base.");
            Line(2, null);
        }

        if (costChip != null)
        {
            bool on = !IsMax;
            if (costChip.activeSelf != on) costChip.SetActive(on);
            if (on && costText != null) costText.text = "<color=" + (have >= NextCost ? Good : Bad) + ">" + have + "</color>/" + NextCost;
        }
        bool can = CanAfford;
        if (buttonImage != null && canSprite != null && cantSprite != null) buttonImage.sprite = can ? canSprite : cantSprite;
        if (buttonLabel != null) buttonLabel.text = IsMax ? "MAX" : "UPGRADE";
        if (button != null) button.interactable = !IsMax;
    }

    /// Same look as the shops: what gets better on the right, bricks and the button below.
    void RefreshKit(int have)
    {
        bool max = IsMax;
        titleText.text = "BASE";
        stateTagText.text = max ? "MAX" : "LVL " + Level;
        stateTag.rectTransform.sizeDelta = new Vector2(stateTagText.GetPreferredValues(stateTagText.text).x + 28f * UIKit.K, stateTag.rectTransform.sizeDelta.y);
        if (icon != null) { icon.sprite = baseIcon; icon.enabled = baseIcon != null; icon.preserveAspect = true; }
        subjectText.text = max ? "MAX LEVEL" : "LONGER PIPE";
        fromLevelText.text = "LVL " + Level;
        toLevelText.text = "LVL " + (Level + 1);
        toLevelText.gameObject.SetActive(!max);
        levelArrow.SetActive(!max);

        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var mover = player != null ? player.GetComponent<JoystickPlayerController>() : null;
        int now = Mathf.RoundToInt(max ? pipe.RangeOf(home.transform) : pipe.RangeAt(Level));
        Stat(0, "PIPE", now + " m", max ? null : Mathf.RoundToInt(pipe.RangeAt(Level + 1)) + " m");
        if (mover != null && speedPerLevel > 0f) Stat(1, "WALKING", mover.moveSpeed.ToString("0.0#", inv), max ? null : (mover.moveSpeed + speedPerLevel).ToString("0.0#", inv));
        else Stat(1, null, null, null);
        for (int i = 2; i < statRows.Length; i++) Stat(i, null, null, null);

        bool can = CanAfford;
        if (costChip != null) costChip.SetActive(!max);
        if (!max && costText != null)
        {
            costText.text = "<color=" + (have >= NextCost ? UIKit.GoodHex : UIKit.BadHex) + ">" + have + "</color> / " + NextCost;
            var chip = (RectTransform)costChip.transform;
            chip.sizeDelta = new Vector2(costText.GetPreferredValues(costText.text).x + 59f * UIKit.K, chip.sizeDelta.y);
            ((RectTransform)button.transform).offsetMin = new Vector2(chip.sizeDelta.x + 10f * UIKit.K, ((RectTransform)button.transform).offsetMin.y);
        }
        if (buttonImage != null) buttonImage.sprite = can ? canSprite : cantSprite;
        if (buttonLabel != null)
        {
            buttonLabel.text = max ? "MAX LEVEL" : can ? "UPGRADE" : "NEED BRICKS";
            UIKit.Apply(buttonLabel, UIKit.Style.Button, can ? 22f : 17f);
            buttonLabel.color = can ? Color.white : UIKit.Soft;
        }
        if (button != null) button.interactable = !max;
    }

    void Stat(int i, string label, string now, string next)
    {
        if (statRows == null || i >= statRows.Length || statRows[i] == null) return;
        statRows[i].SetActive(label != null);
        if (label == null) return;
        statLabels[i].text = label;
        statNow[i].text = now;
        statArrows[i].SetActive(next != null);
        statNext[i].gameObject.SetActive(next != null);
        statNext[i].text = next ?? "";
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
        if (pipe == null || home == null || IsMax) return;
        int cost = NextCost;
        if (!BuildMode.FreeBuild && (Economy.Instance == null || !Economy.Instance.TrySpend(ResourceKind.Bricks, cost)))
        {
            int have = Economy.Instance != null ? Economy.Instance.Get(ResourceKind.Bricks) : 0;
            GameToast.Show("NEED " + (cost - have) + " MORE BRICKS", new Color(1f, 0.45f, 0.4f));
            return;
        }
        punch = 1f;
        var upgraded = home.transform;
        pipe.SetLevelOf(upgraded, Level + 1);   // only this base's ring grows (PipeTether plays the expand effect)
        var walker = player != null ? player.GetComponent<JoystickPlayerController>() : null;
        if (walker != null && speedPerLevel > 0f) { walker.moveSpeed += speedPerLevel; WalkBonus += speedPerLevel; }
        GameToast.Show("BASE UPGRADED!", new Color(0.5f, 1f, 0.45f));
        signature = int.MinValue;
        Upgraded?.Invoke(pipe.LevelOf(upgraded));
    }
}
