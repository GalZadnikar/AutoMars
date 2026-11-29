using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// In-game debug panel (Editor + development builds only). Creates itself on scene load:
/// a small DEBUG button top-left that opens one compact page of test shortcuts.
/// Add a button with one Btn(...) line in BuildPage(). (The old tabbed version is in git history.)
public class DebugMenu : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!Application.isEditor && !Debug.isDebugBuild) return;
        if (FindFirstObjectByType<DebugMenu>() != null) return;
        if (PlayerLabDebug.IsLabScene) return;   // the PlayerLab scene has its own panel (PlayerLabDebug)
        var canvas = GameObject.Find("UI Canvas");
        if (canvas == null) return;
        var go = new GameObject("DebugMenu", typeof(RectTransform));
        go.transform.SetParent(canvas.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        go.AddComponent<DebugMenu>();
    }

    static readonly Color PanelCol = new Color32(26, 22, 17, 240);
    static readonly Color BtnCol = new Color32(70, 62, 50, 255);
    static readonly Color Accent = new Color32(240, 160, 46, 255);
    static readonly Color Good = new Color32(70, 130, 60, 255);
    static readonly Color Danger = new Color32(170, 70, 55, 255);
    static readonly Color Dark = new Color32(34, 27, 19, 255);

    GameObject openButton, panel;
    TMP_Text info;
    readonly float[] speeds = { 1f, 2f, 4f, 8f };
    int speedIndex, outpostTp = -1;
    float infoT;

    // buttons whose text (and colour) follow a state; refreshed while the panel is open
    readonly List<Action> live = new List<Action>();

    void Start()
    {
        BuildOpenButton();
        BuildPanel();
        panel.SetActive(false);
    }

    // ------------------------------------------------------------------ the page

    void BuildPage(RectTransform p)
    {
        var g = Section(p, "TUTORIAL");
        Btn("NEXT STEP", g, () => TutorialFlow.SkipStep(), Accent, Dark);
        Btn("SKIP ALL", g, () => TutorialFlow.SkipAll());
        Toggle("SKIP ON PLAY", g, () => DevStart.SkipTutorial, v => DevStart.SkipTutorial = v);
        Btn("PLAY INTRO", g, () => { Time.timeScale = 1f; GameFlow.RestartIntro(); });

        g = Section(p, "RESOURCES");
        Btn("+50 COINS", g, () => Add(ResourceKind.Coins, 50));
        Btn("+100 SAND", g, () => Add(ResourceKind.Sand, 100));
        Btn("+20 BRICKS", g, () => Add(ResourceKind.Bricks, 20));
        Btn("+50 STONE", g, () => Add(ResourceKind.Stone, 50));
        Btn("+1 CRYSTAL", g, () => { KeyItems.AddCrystals(1); GameToast.Show("+1 CRYSTAL (" + KeyItems.Crystals + ")", new Color(0.8f, 0.6f, 1f)); });
        Btn("TOOLS MAX", g, MaxLevels);

        g = Section(p, "PLAYER");
        Btn("HEAL", g, () => { var ph = PlayerHealth.Instance; if (ph != null) ph.Health.HealFull(); });
        Btn("REFILL AIR", g, () => { if (AirSupply.Instance != null) AirSupply.Instance.Refill(); });
        Toggle("GOD MODE", g, () => PlayerHealth.GodMode, v => PlayerHealth.GodMode = v);
        Toggle("PIPE", g, () => !PipeTether.Disabled, v => PipeTether.Disabled = !v);
        Toggle("FREE BUILD", g, () => BuildMode.FreeBuild, v => BuildMode.FreeBuild = v);
        var speed = Btn("SPEED x1", g, null);
        speed.onClick.AddListener(() =>
        {
            speedIndex = (speedIndex + 1) % speeds.Length;
            Time.timeScale = speeds[speedIndex];
            speed.GetComponentInChildren<TMP_Text>().text = "SPEED x" + speeds[speedIndex];
        });

        g = Section(p, "WORLD");
        Btn("TP BASE", g, () => Teleport(HomeBase.All.Count > 0 ? HomeBase.All[0].transform.position + new Vector3(0f, 0f, -4.5f) : (Vector3?)null));
        Btn("TP OUTPOST", g, TeleportNextOutpost);
        Btn("BUILD OUTPOSTS", g, () => { foreach (var o in OutpostSite.All.ToArray()) if (o != null) o.CompleteNow(); });
        Toggle("REVEAL MAP", g, () => FogOfWar.Instance != null && FogOfWar.Instance.revealAll, v =>
        {
            var fog = FogOfWar.Instance;
            if (fog == null) return;
            fog.revealAll = v;
            fog.Refresh();
        });
        Btn("SPAWN SPIDER", g, SpawnSpider);
        Btn("KILL ENEMIES", g, KillEnemies, Danger);
    }

    // ------------------------------------------------------------------ actions

    static Transform PlayerT()
    {
        var p = GameObject.FindWithTag("Player");
        return p != null ? p.transform : null;
    }

    static void Add(ResourceKind kind, int n)
    {
        if (Economy.Instance == null) return;
        Economy.Instance.Add(kind, n);
        GameToast.Show("+" + n + " " + Economy.Name(kind), Color.white);
    }

    static void MaxLevels()
    {
        var tp = ToolProgress.Instance;
        if (tp != null)
        {
            tp.SetLevel(ToolKind.Shovel, tp.MaxLevel(ToolKind.Shovel));
            tp.SetLevel(ToolKind.Pickaxe, tp.MaxLevel(ToolKind.Pickaxe));
        }
        var wp = WeaponProgress.Instance;
        if (wp == null && PlayerWeapon.Instance != null) wp = PlayerWeapon.Instance.gameObject.AddComponent<WeaponProgress>();
        if (wp != null) wp.SetLevel(wp.MaxLevel);
        GameToast.Show("SHOVEL, PICKAXE, WEAPON MAX", new Color(0.61f, 1f, 0.42f));
    }

    void TeleportNextOutpost()
    {
        if (OutpostSite.All.Count == 0) return;
        outpostTp = (outpostTp + 1) % OutpostSite.All.Count;
        var o = OutpostSite.All[outpostTp];
        if (o == null) return;
        Teleport(o.ToWorld(new Vector3(0f, 0.3f, -o.padSize.y * 0.5f - 0.6f)));
        GameToast.Show(o.displayName, o.color);
    }

    static void Teleport(Vector3? to)
    {
        if (to == null) return;
        var pos = to.Value;
        pos.y = GroundUtil.Height(pos, pos.y) + 0.1f;
        if (PlayerHealth.Instance != null) { PlayerHealth.Instance.Teleport(pos); return; }
        var p = PlayerT();
        if (p == null) return;
        var cc = p.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        p.position = pos;
        if (cc != null) cc.enabled = true;
    }

    // a spider 8 m ahead: it notices the player at 9 m, so it comes straight in
    static void SpawnSpider()
    {
        var p = PlayerT();
        if (p == null) return;
        Vector3 fwd = p.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        var s = EnemySpider.Spawn(p.position + fwd.normalized * 8f);
        GameToast.Show(s != null ? "SPIDER SPAWNED" : "NO SPIDER PREFAB", new Color(1f, 0.4f, 0.3f));
    }

    static void KillEnemies()
    {
        var list = new List<Health>(Health.All(Team.Enemy));
        foreach (var h in list) if (h != null && !h.IsDead) h.Kill();
        foreach (var l in new List<EnemyLeech>(EnemyLeech.All)) l.Kill();   // also the ones hiding in their hole
    }

    // ------------------------------------------------------------------ UI

    void BuildOpenButton()
    {
        var b = Btn("DEBUG", transform, () => Show(true), Accent, Dark);
        openButton = b.gameObject;
        var rt = (RectTransform)b.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(24f, -326f);   // under the minimap
        rt.sizeDelta = new Vector2(150f, 62f);
    }

    void BuildPanel()
    {
        var p = NewRect("DebugPanel", transform);
        p.anchorMin = p.anchorMax = p.pivot = new Vector2(0f, 1f);
        p.anchoredPosition = new Vector2(16f, -100f);
        p.sizeDelta = new Vector2(560f, 0f);
        p.gameObject.AddComponent<Image>().color = PanelCol;
        var vl = p.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.padding = new RectOffset(16, 16, 12, 16);
        vl.spacing = 6;
        vl.childControlWidth = true; vl.childControlHeight = true;
        vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        p.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        panel = p.gameObject;

        var title = NewRect("Title", p);
        title.gameObject.AddComponent<LayoutElement>().preferredHeight = 50;
        Label(title, "DEBUG", 34, Accent, TextAlignmentOptions.Left);
        var close = Btn("X", title, () => Show(false), Danger, Color.white);
        var crt = (RectTransform)close.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 0.5f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(56f, 50f);

        var infoRt = NewRect("Info", p);
        infoRt.gameObject.AddComponent<LayoutElement>().preferredHeight = 56;
        info = Label(infoRt, "", 20, new Color(0.9f, 0.88f, 0.82f), TextAlignmentOptions.TopLeft);
        info.fontStyle = FontStyles.Normal;

        BuildPage(p);
    }

    Transform Section(RectTransform parent, string name)
    {
        var h = NewRect(name, parent);
        h.gameObject.AddComponent<LayoutElement>().preferredHeight = 32;
        Label(h, name, 22, Accent, TextAlignmentOptions.BottomLeft);

        var grid = NewRect(name + " Buttons", parent);
        var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
        gl.cellSize = new Vector2(164f, 52f);
        gl.spacing = new Vector2(8f, 8f);
        gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gl.constraintCount = 3;
        return grid;
    }

    /// On/off button: "NAME: ON" (green) / "NAME: OFF".
    void Toggle(string name, Transform parent, Func<bool> get, Action<bool> set)
    {
        var b = Btn(name, parent, null);
        var img = (Image)b.targetGraphic;
        var label = b.GetComponentInChildren<TMP_Text>();
        Action refresh = () =>
        {
            bool on = get();
            label.text = name + ": " + (on ? "ON" : "OFF");
            img.color = on ? Good : BtnCol;
        };
        b.onClick.AddListener(() => { set(!get()); refresh(); });
        live.Add(refresh);
        refresh();
    }

    Button Btn(string text, Transform parent, Action onClick, Color? bg = null, Color? fg = null)
    {
        var rt = NewRect(text, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = bg ?? BtnCol;
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        if (onClick != null) b.onClick.AddListener(() => onClick());
        var l = NewRect("Label", rt);
        l.anchorMin = Vector2.zero; l.anchorMax = Vector2.one; l.offsetMin = new Vector2(4, 2); l.offsetMax = new Vector2(-4, -2);
        var t = Label(l, text, 22, fg ?? Color.white, TextAlignmentOptions.Center);
        t.enableAutoSizing = true; t.fontSizeMin = 14; t.fontSizeMax = 22;
        return b;
    }

    static TMP_Text Label(RectTransform rt, string text, float size, Color c, TextAlignmentOptions align)
    {
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.color = c; t.alignment = align;
        t.fontStyle = FontStyles.Bold; t.raycastTarget = false;
        return t;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    void Show(bool on)
    {
        panel.SetActive(on);
        openButton.SetActive(!on);
        transform.SetAsLastSibling();   // above popups / Workshop
        infoT = 0f;
    }

    void OnDestroy()
    {
        Time.timeScale = 1f;
    }

    // ------------------------------------------------------------------ info line

    void Update()
    {
        if (panel == null || !panel.activeSelf) return;
        infoT -= Time.unscaledDeltaTime;
        if (infoT > 0f) return;
        infoT = 0.4f;
        foreach (var r in live) r();

        string step = TutorialFlow.Running ? "Tutorial: " + TutorialFlow.Current : "Tutorial: done";
        var ph = PlayerHealth.Instance;
        string hp = ph != null ? "HP " + Mathf.CeilToInt(ph.Health.Current) + "/" + Mathf.RoundToInt(ph.Health.maxHP) : "";
        var air = AirSupply.Instance;
        string airText = air != null ? "  ·  air tank " + Mathf.RoundToInt(air.airSeconds) + "s" : "";
        info.text = step + "  ·  enemies " + Health.All(Team.Enemy).Count +
                    "\n" + hp + airText + "  ·  " + Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime)) + " fps";
    }
}
