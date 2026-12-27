using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// In-game debug panel (Editor + development builds only). Creates itself on scene load:
/// a small DEBUG button top-left that opens a panel of test shortcuts.
/// Tabs (TUTORIAL / JOURNEY / GAME / BOTS / DISKS / COMBAT / WORLD); add a button with one Btn(...) line in that tab's Build...Tab().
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

    static DebugMenu instance;
    /// The HUD has its own way in (the settings gear, SettingsButton): the DEBUG button stays hidden.
    public static bool HideOpenButton;
    /// Where the DEBUG button sits: a spot in the HUD (DebugButtonSpot, placed by the UI kit builder).
    /// Null = its own place under the minimap.
    public static RectTransform OpenButtonSpot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; HideOpenButton = false; OpenButtonSpot = null; ShadowsOn = true; savedShadows.Clear(); }

    /// Opens / closes the panel. False when there is no debug menu (release build).
    public static bool Toggle()
    {
        if (instance == null || instance.panel == null) return false;
        instance.Show(!instance.panel.activeSelf);
        return true;
    }

    GameObject openButton, panel;
    TMP_Text info, speedLabel;
    readonly float[] speeds = { 1f, 2f, 4f, 8f };
    int speedIndex;
    float infoT;

    void Start()
    {
        instance = this;
        BuildOpenButton();
        BuildPanel();
        panel.SetActive(false);
        var kit = FindFirstObjectByType<LevelKit>();
        if (kit != null && !kit.showDebugButtons) HideOpenButton = true;   // clean screen for play-testing: the settings gear still opens this menu
        if (HideOpenButton) openButton.SetActive(false);
        if (kit != null && kit.showDebugButtons) BuildQuickBar();   // level design scenes only
    }

    // ------------------------------------------------------------------ quick bar (scenes with a Level Kit)

    RectTransform quickBar;
    Image pipeImg, fogImg;
    TMP_Text pipeText, fogText;
    float quickT;

    /// Two always-visible buttons under DEBUG: the pipe (connect / disconnect at the nearest base) and the fog.
    void BuildQuickBar()
    {
        quickBar = NewRect("Quick Bar", transform);
        quickBar.anchorMin = quickBar.anchorMax = quickBar.pivot = new Vector2(0f, 1f);
        quickBar.anchoredPosition = new Vector2(24f, -400f);
        quickBar.sizeDelta = new Vector2(150f, 134f);
        var pb = Btn("PIPE", quickBar, () =>
        {
            if (PipeConnected) DisconnectPipe(); else ConnectPipe();
            RefreshQuickBar();
        });
        var fb = Btn("FOG", quickBar, () =>
        {
            var fog = FogOfWar.Instance;
            if (fog == null) { GameToast.Show("NO FOG IN THE SCENE", Color.white); return; }
            fog.revealAll = !fog.revealAll;
            fog.Refresh();
            RefreshQuickBar();
        });
        Place(pb, 0f); Place(fb, -72f);
        pipeImg = (Image)pb.targetGraphic; pipeText = pb.GetComponentInChildren<TMP_Text>();
        fogImg = (Image)fb.targetGraphic; fogText = fb.GetComponentInChildren<TMP_Text>();
        RefreshQuickBar();
    }

    /// Keeps the quick bar just under the DEBUG button, same width (the button moves into the HUD on some layouts).
    void FollowOpenButton()
    {
        if (quickBar == null || openButton == null) return;
        var ob = (RectTransform)openButton.transform;
        var c = new Vector3[4];
        ob.GetWorldCorners(c);   // 0 = bottom left
        quickBar.pivot = new Vector2(0f, 1f);
        quickBar.position = c[0] + (c[1] - c[0]).normalized * -(c[1] - c[0]).magnitude * 0.12f;
        float scale = quickBar.lossyScale.x > 0.0001f ? 1f / quickBar.lossyScale.x : 1f;
        float w = (c[3] - c[0]).magnitude * scale, h = (c[1] - c[0]).magnitude * scale;
        quickBar.sizeDelta = new Vector2(w, h * 2f + h * 0.12f);
        for (int i = 0; i < quickBar.childCount; i++)
        {
            var rt = (RectTransform)quickBar.GetChild(i);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(0f, -i * h * 1.12f);
        }
    }

    static void Place(Button b, float y)
    {
        var rt = (RectTransform)b.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = new Vector2(150f, 62f);
    }

    static bool PipeConnected
    {
        get { var pt = PipeTether.Instance; return pt != null && !PipeTether.Disabled && pt.isActiveAndEnabled && !pt.Detached; }
    }

    static void DisconnectPipe()
    {
        var pt = PipeTether.Instance;
        if (pt == null || PipeTether.Disabled) { GameToast.Show("NO PIPE", Color.white); return; }
        pt.DebugUnplug();
    }

    void RefreshQuickBar()
    {
        if (quickBar == null) return;
        bool pipe = PipeConnected;
        pipeText.text = pipe ? "PIPE: ON" : "PIPE: OFF";
        pipeImg.color = pipe ? Good : BtnCol;
        var fog = FogOfWar.Instance;
        bool fogOn = fog != null && !fog.revealAll;
        fogText.text = fog == null ? "FOG: NONE" : fogOn ? "FOG: ON" : "FOG: OFF";
        fogImg.color = fogOn ? Good : BtnCol;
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

    void LateUpdate()
    {
        FollowOpenButton();
        var spot = OpenButtonSpot;
        if (spot == null || openButton == null || !spot.gameObject.activeInHierarchy) return;
        var rt = (RectTransform)openButton.transform;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.position = spot.TransformPoint(spot.rect.center);
        float s = rt.lossyScale.x > 0.0001f ? spot.lossyScale.x / rt.lossyScale.x : 1f;
        rt.sizeDelta = spot.rect.size * s;
    }

    // tabs: one page of buttons visible at a time (the last tab stays selected between openings)
    static readonly string[] TabNames = { "TUTORIAL", "JOURNEY", "GAME", "BOTS", "DISKS", "COMBAT", "WORLD" };
    static int currentTab;
    readonly List<RectTransform> pages = new List<RectTransform>();
    readonly List<Image> tabBgs = new List<Image>();
    readonly List<TMP_Text> tabLabels = new List<TMP_Text>();
    RectTransform disksPage;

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

        // title row
        var title = NewRect("Title", p);
        title.gameObject.AddComponent<LayoutElement>().preferredHeight = 50;
        Label(title, "DEBUG", 34, Accent, TextAlignmentOptions.Left);
        var close = Btn("X", title, () => Show(false), Danger, Color.white);
        var crt = (RectTransform)close.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 0.5f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(56f, 50f);

        var infoRt = NewRect("Info", p);
        infoRt.gameObject.AddComponent<LayoutElement>().preferredHeight = 64;
        info = Label(infoRt, "", 20, new Color(0.9f, 0.88f, 0.82f), TextAlignmentOptions.TopLeft);
        info.fontStyle = FontStyles.Normal;

        // tab bar
        var bar = NewRect("Tabs", p);
        bar.gameObject.AddComponent<LayoutElement>().preferredHeight = 54;
        var hl = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 6;
        hl.childControlWidth = true; hl.childControlHeight = true;
        hl.childForceExpandWidth = true; hl.childForceExpandHeight = true;
        for (int i = 0; i < TabNames.Length; i++)
        {
            int ii = i;
            var tb = Btn(TabNames[i], bar, () => SelectTab(ii));
            tabBgs.Add((Image)tb.targetGraphic);
            var tl = tb.GetComponentInChildren<TMP_Text>();
            tl.textWrappingMode = TextWrappingModes.NoWrap;   // shrink to fit instead of breaking TUTORIAL in two
            tabLabels.Add(tl);
        }

        BuildTutorialTab(Page(p, "TUTORIAL"));
        BuildJourneyTab(Page(p, "JOURNEY"));
        BuildGameTab(Page(p, "GAME"));
        BuildBotsTab(Page(p, "BOTS"));
        disksPage = Page(p, "DISKS");
        BuildCombatTab(Page(p, "COMBAT"));
        BuildWorldTab(Page(p, "WORLD"));
        SelectTab(currentTab);
    }

    RectTransform Page(RectTransform parent, string name)
    {
        var pg = NewRect("Page " + name, parent);
        var vl = pg.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.padding = new RectOffset(0, 0, 4, 0);
        vl.spacing = 6;
        vl.childControlWidth = true; vl.childControlHeight = true;
        vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        pages.Add(pg);
        return pg;
    }

    void SelectTab(int i)
    {
        currentTab = Mathf.Clamp(i, 0, pages.Count - 1);
        for (int k = 0; k < pages.Count; k++)
        {
            bool on = k == currentTab;
            pages[k].gameObject.SetActive(on);
            tabBgs[k].color = on ? Accent : BtnCol;
            tabLabels[k].color = on ? (Color)Dark : Color.white;
        }
        if (pages[currentTab] == disksPage) BuildDisksTab();   // the disk list is read fresh each time
        RefreshLive();
    }

    // ------------------------------------------------------------------ tabs

    void BuildTutorialTab(RectTransform p)
    {
        var g = Section(p, "TUTORIAL");
        Btn("SKIP TUTORIAL", g, () => TutorialFlow.SkipAll(), Accent, Dark);
        Btn("NEXT STEP", g, () => TutorialFlow.SkipStep());
        Toggle("SKIP ON PLAY", g, () => DevStart.SkipTutorial, v => DevStart.SkipTutorial = v);

        // game flow (Intro scene -> crash arrival): replay it, and what the wrecked ship needs
        g = Section(p, "GAME FLOW");
        Btn("PLAY INTRO", g, () => { Time.timeScale = 1f; GameFlow.RestartIntro(); });
        Btn("+1 CRYSTAL", g, () => { KeyItems.AddCrystals(1); GameToast.Show("+1 CRYSTAL (" + KeyItems.Crystals + ")", new Color(0.8f, 0.6f, 1f)); });
        Btn("BUILD OUTPOSTS", g, () => { foreach (var o in OutpostSite.All.ToArray()) if (o != null) o.CompleteNow(); });

        // caves (CaveTrip): go down / come up without walking to the entrance, skip the calm
        g = Section(p, "CAVE");
        Btn("ENTER CAVE", g, () => { Time.timeScale = 1f; CaveTrip.Enter(CavePortal.All.Find(c => c != null && c.kind == CavePortal.Kind.Entrance)); });
        Btn("EXIT CAVE", g, () => { Time.timeScale = 1f; CaveTrip.Exit(); });
        Btn("NEXT WAVE NOW", g, () => CaveWaves.StartNextNow());
        Btn("TAKE THE POWER CORE", g, () => { if (CaveWaves.Instance != null) { CaveTrip.HasDiamond = true; CaveWaves.Instance.StartEscape(); } });
    }

    // the goal chain after the tutorial, the attacks, the rover and the monster family
    void BuildJourneyTab(RectTransform p)
    {
        var g = Section(p, "GOALS");
        Live(Btn("NEXT GOAL", g, () => Journey.SkipGoal(), Accent, Dark), () =>
        {
            var j = Journey.Instance;
            return "NEXT GOAL\n<size=70%>" + (j == null || j.Index < 0 ? "-" : j.Finished ? "ALL DONE" : j.Index + ": " + j.Current.name) + "</size>";
        });

        g = Section(p, "ATTACKS");
        if (AttackDirector.Instance != null)
            foreach (var a in AttackDirector.Instance.attacks)
            {
                string n = a.name;
                Btn(n.ToUpperInvariant(), g, () => { Show(false); AttackDirector.StartAttack(n); });
            }
        Btn("SURPRISE NOW", g, () => { Show(false); AttackDirector.SurpriseNow(); });
        Btn("END ATTACK", g, () => AttackDirector.EndNow(), Danger);

        g = Section(p, "SPAWN MONSTERS");
        foreach (var m in new[] { "Swarmling", "Brute", "Spitter", "Bomber" })
        {
            string n = m;
            Btn(n == "Swarmling" ? "5 SWARMLINGS" : n.ToUpperInvariant(), g, () => SpawnMonsters(n, n == "Swarmling" ? 5 : 1));
        }

        g = Section(p, "ROVER");
        Btn("GIVE ALL PARTS", g, () => { var r = RoverProject.Instance; if (r != null) for (int i = 0; i < r.Count; i++) r.Give(i); });
        Btn("INSTALL NEXT", g, () => { var r = RoverProject.Instance; if (r != null) for (int i = 0; i < r.Count; i++) if (!r.parts[i].installed) { r.Install(i, true); break; } });
        Btn("DRIVE", g, () => { var r = RoverProject.Instance; if (r != null) { Show(false); r.Drive(); } });

        g = Section(p, "WEAPONS (INTO THE SELECTED SLOT)");
        foreach (var d in WeaponDef.LoadAll())
        {
            var def = d;
            if (def.displayName.EndsWith(" H")) continue;
            Btn(def.name.ToUpperInvariant(), g, () => { if (PlayerWeapon.Instance != null) PlayerWeapon.Instance.Equip(def); });
        }
    }

    static void SpawnMonsters(string monster, int n)
    {
        var p = PlayerT();
        if (p == null) return;
        var prefab = Resources.Load<GameObject>("Enemies/" + monster);
        if (prefab == null) { GameToast.Show("NO PREFAB (Tools > AutoMars > Enemies > Build Monster Family)", new Color(1f, 0.6f, 0.25f)); return; }
        for (int i = 0; i < n; i++)
        {
            Vector2 r = UnityEngine.Random.insideUnitCircle * (n > 1 ? 2.5f : 0f);
            EnemySpider.Spawn(prefab, Ahead(p, 9f) + new Vector3(r.x, 0f, r.y));
        }
        GameToast.Show(monster.ToUpperInvariant() + " AHEAD", new Color(1f, 0.45f, 0.3f));
    }

    void BuildGameTab(RectTransform p)
    {
        var g = Section(p, "RESOURCES");
        Btn("+50 COINS", g, () => Add(ResourceKind.Coins, 50));
        Btn("+100 SAND", g, () => Add(ResourceKind.Sand, 100));
        Btn("+20 BRICKS", g, () => Add(ResourceKind.Bricks, 20));
        Btn("+100 CRYSTALS", g, () => Add(ResourceKind.Stone, 100));
        Btn("+50 SCRAP", g, () => Add(ResourceKind.Scrap, 50));
        Btn("+20 METAL", g, () => Add(ResourceKind.Metal, 20));
        Btn("ZERO SAND", g, () => Zero(ResourceKind.Sand), Danger);
        Btn("ZERO CRYSTALS", g, () => Zero(ResourceKind.Stone), Danger);

        // the levels the outposts sell, for free and without an outpost (the labels show the level now)
        g = Section(p, "TOOL + WEAPON LEVELS (FREE)");
        Live(Btn("SHOVEL +1", g, () => StepTool(ToolKind.Shovel, 1)), () => "SHOVEL +1" + ToolLv(ToolKind.Shovel));
        Live(Btn("PICKAXE +1", g, () => StepTool(ToolKind.Pickaxe, 1)), () => "PICKAXE +1" + ToolLv(ToolKind.Pickaxe));
        Live(Btn("WEAPON +1", g, () => StepWeapon(1)), () => "WEAPON +1" + WeaponLv());
        Btn("SHOVEL -1", g, () => StepTool(ToolKind.Shovel, -1));
        Btn("PICKAXE -1", g, () => StepTool(ToolKind.Pickaxe, -1));
        Btn("WEAPON -1", g, () => StepWeapon(-1));
        Btn("ALL MAX", g, () => SetAllLevels(true));
        Btn("ALL LV 1", g, () => SetAllLevels(false), Danger);

        // something to smash right in front of the player (loot pops out at HP points, the rest when it breaks)
        g = Section(p, "LOOT DROP TESTS");
        Btn("ROCK AHEAD", g, () => SpawnRock(0));
        Btn("CHEST AHEAD", g, SpawnChest);

        // the missions nearest to the player (pump with its pipeline, TNT rock)
        g = Section(p, "MISSIONS (NEAREST)");
        Btn("PUMP: BUILD PIPE", g, () => { var m = PumpMission.Nearest(PlayerPos()); if (m != null) m.BuildAll(); });
        Btn("PUMP: BREAK A PIPE", g, () => { var m = PumpMission.Nearest(PlayerPos()); if (m != null) m.BreakOne(); }, Danger);
        Btn("PUMP: RESET", g, () => { var m = PumpMission.Nearest(PlayerPos()); if (m != null) m.ResetMission(); });
        Btn("TNT: PLACE CHARGE", g, () => { var m = TntRock.Nearest(PlayerPos()); if (m != null) m.ChargeNow(); });
        Btn("TNT: RESET", g, () => { var m = TntRock.Nearest(PlayerPos()); if (m != null) m.ResetMission(); });

        // rocks / sand above the tool's level (the "LVL n NEEDED" bounce)
        g = Section(p, "TOO-HARD TESTS");
        Btn("ROCK LV 3 AHEAD", g, () => SpawnRock(3));
        Live(Btn("ROCK LV +1", g, () => StepRock(1)), () => "ROCK LV +1" + RockLv());
        Btn("ROCK LV 0", g, () => StepRock(-99), Danger);
        Live(Btn("SAND LV +1", g, () => StepSand(1)), () => "SAND LV +1" + SandLv());
        Btn("SAND LV 0", g, () => StepSand(-99), Danger);

        // the pipe's level follows the player's level
        g = Section(p, "PLAYER");
        Btn("PLAYER LV +1", g, () => { var u = PlayerUpgrades.Instance; if (u != null) u.Upgrades.DevSetLevel(u.Level + 1); });
        Btn("PLAYER MAX", g, () => { var u = PlayerUpgrades.Instance; if (u != null) u.Upgrades.DevSetLevel(u.Upgrades.MaxLevel); });
        Btn("PLAYER RESET", g, () => { var u = PlayerUpgrades.Instance; if (u != null) u.Upgrades.DevReset(); }, Danger);

        g = Section(p, "NEAREST FACTORY");
        Btn("LEVEL +1", g, () => WithUpgrades(u => u.DevSetLevel(u.Level + 1)));
        Btn("MAX LEVEL", g, () => WithUpgrades(u => u.DevSetLevel(u.MaxLevel)));
        Btn("RESET TREE", g, () => WithUpgrades(u => u.DevReset()), Danger);

        g = Section(p, "BATTERIES");
        Btn("GIVE COMMON", g, () => GiveBattery(Rarity.Common));
        Btn("GIVE RARE", g, () => GiveBattery(Rarity.Rare));
        Btn("GIVE 1 EACH", g, () => { foreach (Rarity r in System.Enum.GetValues(typeof(Rarity))) GiveBattery(r); });
    }

    void BuildBotsTab(RectTransform p)
    {
        var g = Section(p, "SPAWN");
        Btn("SPAWN 1 BOT", g, () => Spawn(1, false));
        Btn("SPAWN 5 BOTS", g, () => Spawn(5, false));
        Btn("5 + PROGRAM", g, () => Spawn(5, true));
        Btn("SPAWN DRONE", g, SpawnDrone);
        Btn("3 DRONES", g, () => { for (int i = 0; i < 3; i++) SpawnDrone(); });
        Btn("DELETE BOTS", g, DeleteBots, Danger);
        Btn("DESTROY BUDDY", g, () =>
        {
            if (BuddyBot.Instance != null) BuddyBot.Instance.SelfDestruct();
            else GameToast.Show("NO BUDDY OUT", new Color(0.4f, 1f, 0.75f));
        }, Danger);

        g = Section(p, "BATTERY (ALL BOTS)");
        Btn("BATTERY 100%", g, () => SetBattery(1f));
        Btn("BATTERY 20%", g, () => SetBattery(0.2f));
        Btn("BATTERY 0%", g, () => SetBattery(0f), Danger);

        g = Section(p, "HEALTH");
        Btn("DMG BOT -25", g, () => { var b = NearestBot(); if (b != null && b.Health != null) b.Health.Damage(25f); });
        Btn("BREAK BOT", g, () => { var b = NearestBot(); if (b != null && b.Health != null) b.Health.Kill(); }, Danger);
        Btn("REPAIR BOTS", g, () => { foreach (var b in ScoutBot.All) b.Repair(); });
    }

    // one button per disk program: give it to the player, or put it straight into every robot it fits
    void BuildDisksTab()
    {
        var p = disksPage;
        for (int i = p.childCount - 1; i >= 0; i--)
        {
            var c = p.GetChild(i).gameObject;
            c.SetActive(false);
            Destroy(c);
        }
        var all = AllDisks();
        var inv = PlayerInventory.Instance;

        var g = Section(p, "GIVE TO PLAYER  (tap = +1)");
        foreach (var d in all)
        {
            var disk = d;
            int have = inv != null ? inv.CountOf(disk) : 0;
            Btn(DiskText(disk) + (have > 0 ? "  x" + have : ""), g, () => { GiveDisk(disk); BuildDisksTab(); }, disk.color, new Color32(24, 20, 14, 255));
        }
        if (all.Count == 0) Btn("NO DISKS FOUND", g, () => { });

        g = Section(p, "INVENTORY");
        Btn("GIVE 1 EACH", g, () => { foreach (var d in AllDisks()) GiveDisk(d); BuildDisksTab(); });
        Btn("DRONE DISKS", g, () => { foreach (var d in AllDisks()) if (d.FitsOn(RobotType.Drone)) GiveDisk(d); BuildDisksTab(); });
        Btn("CLEAR DISKS", g, () => { if (inv != null) inv.SetDisks(new List<DiskProgram>()); BuildDisksTab(); }, Danger);

        g = Section(p, "PUT IN ALL ROBOTS IT FITS");
        foreach (var d in all)
        {
            var disk = d;
            Btn(DiskText(disk), g, () => ProgramAllWith(disk), disk.color, new Color32(24, 20, 14, 255));
        }
        Btn("REMOVE FROM ALL", g, () => { foreach (var b in ScoutBot.All) b.SetProgram(null); GameToast.Show("ALL ROBOTS: NO DISK", Accent); }, Danger);
    }

    void BuildCombatTab(RectTransform p)
    {
        var g = Section(p, "ENEMIES");
        Btn("SPAWN DUMMY", g, () => SpawnDummy(false));
        Btn("SPAWN SHOOTER", g, () => SpawnDummy(true));
        Btn("SPAWN SCOUT", g, () => SpawnEnemy(false));
        Btn("SPAWN ENEMY DRONE", g, () => SpawnEnemy(true));
        Btn("SPAWN LEECH", g, SpawnLeech);
        Btn("SPAWN SPIDER", g, SpawnSpider);
        Btn("BOSS: RAVAGER", g, () => SpawnBoss(0));
        Btn("BOSS: ORACLE", g, () => SpawnBoss(1));
        Btn("DROP 5 TRASH", g, () => { var pt = PlayerT(); if (pt != null) LooseTrash.Drop(pt.position + pt.forward * 3f, 5, 1.5f, 0f); });
        Btn("FIRE AT ENEMY", g, FireAtEnemy);
        Btn("KILL ENEMIES", g, KillEnemies, Danger);

        g = Section(p, "PLAYER");
        Btn("DMG PLAYER -20", g, () => { var ph = PlayerHealth.Instance; if (ph != null) ph.Health.Damage(20f); });
        Btn("HEAL PLAYER", g, () => { var ph = PlayerHealth.Instance; if (ph != null) ph.Health.HealFull(); });
        Btn("KO PLAYER", g, () => { var ph = PlayerHealth.Instance; if (ph != null) ph.Health.Kill(); }, Danger);
        Toggle("GOD MODE", g, () => PlayerHealth.GodMode, v => PlayerHealth.GodMode = v);

        g = Section(p, "WEAPONS + HUD A/B");
        Live(Btn("HUD", g, () => MobileHUD.SetBarLayout(!MobileHUD.SavedBarLayout)), HudName);
        Btn("NEXT WEAPON", g, NextWeapon);
        Btn("DROP ALL WEAPONS", g, DropAllWeapons);
        Live(Btn("SHAKE", g, () =>
        {
            // 0 > 0.25 > 0.5 > 1 > 0
            CameraShake.Scale = CameraShake.Scale >= 1f ? 0f : (CameraShake.Scale <= 0f ? 0.25f : CameraShake.Scale * 2f);
        }), () => "SHAKE x" + CameraShake.Scale);
    }

    int outpostTp = -1;

    void BuildWorldTab(RectTransform p)
    {
        var g = Section(p, "TELEPORT");
        Btn("TP BASE", g, () => Teleport(HomeBase.All.Count > 0 ? HomeBase.All[0].transform : null, -4.5f));
        Btn("TP NEXT OUTPOST", g, TeleportNextOutpost);
        Btn("TP FACTORY", g, () => Teleport(Fac() != null ? Fac().transform : null, -4f));
        Btn("TP CHARGER", g, () => Teleport(ChargingStation.All.Count > 0 ? ChargingStation.All[0].transform : null, 4f));

        g = Section(p, "TOGGLES");
        speedLabel = Btn("SPEED x1", g, CycleSpeed).GetComponentInChildren<TMP_Text>();
        Toggle("PIPE", g, () => !PipeTether.Disabled, v => PipeTether.Disabled = !v);
        Toggle("FREE BUILD", g, () => BuildMode.FreeBuild, v => BuildMode.FreeBuild = v);
        Toggle("SHADOWS", g, () => ShadowsOn, SetShadows);
        Toggle("REVEAL MAP", g, () => FogOfWar.Instance != null && FogOfWar.Instance.revealAll, v =>
        {
            var fog = FogOfWar.Instance;
            if (fog == null) return;
            fog.revealAll = v;
            fog.Refresh();
        });

        // outposts (OutpostSite): buried -> ruin -> repaired, without digging or paying
        g = Section(p, "OUTPOSTS");
        Btn("NEXT STATE (ALL)", g, () => { foreach (var o in OutpostSite.All.ToArray()) if (o != null) o.DevAdvance(); });
        Btn("BUILD ALL", g, () => { foreach (var o in OutpostSite.All.ToArray()) if (o != null) o.CompleteNow(); });

        g = Section(p, "PIPE (NEAREST BASE)");
        Btn("CONNECT", g, ConnectPipe);
        Btn("DISCONNECT", g, DisconnectPipe);

        g = Section(p, "AIR (UNPLUG TRIP)");
        // UNPLUG ON = the pipe pops off at full stretch and the air counts down; OFF = the old snap back
        Toggle("UNPLUG", g, () => PipeTether.Instance == null || PipeTether.Instance.unplugAtFullStretch, v =>
        {
            if (PipeTether.Instance != null) PipeTether.Instance.unplugAtFullStretch = v;
        });
        Btn("REFILL AIR", g, () => { if (AirSupply.Instance != null) AirSupply.Instance.Refill(); });
        Btn("AIR +10s", g, () => { if (AirSupply.Instance != null) { AirSupply.Instance.airSeconds += 10f; GameToast.Show("AIR TANK " + Mathf.RoundToInt(AirSupply.Instance.TotalSeconds) + " s", Color.white); } });
    }

    // ------------------------------------------------------------------ actions

    /// Pipe on (and plugged in) at the base nearest to the player. Adds a pipe if the scene has none.
    static void ConnectPipe()
    {
        var p = PlayerT();
        if (p == null) return;
        HomeBase near = null;
        float best = float.MaxValue;
        foreach (var hb in HomeBase.All)
        {
            if (hb == null || !hb.isActiveAndEnabled) continue;
            float d = (hb.transform.position - p.position).sqrMagnitude;
            if (d < best) { best = d; near = hb; }
        }
        PipeTether.Disabled = false;
        var pt = PipeTether.Instance;
        if (pt == null)
        {
            if (near == null) { GameToast.Show("NO BASE IN THE SCENE", Color.white); return; }
            pt = PipeTether.DebugCreateOn(near.gameObject);
        }
        // outside every circle: stand just inside the circle of the nearest base first
        Transform node = null;
        float nd = float.MaxValue;
        foreach (var n in pt.Network)
        {
            if (n == null) continue;
            Vector3 d = n.position - p.position; d.y = 0f;
            if (d.magnitude < nd) { nd = d.magnitude; node = n; }
        }
        if (node != null && nd > pt.RangeOf(node) - 0.5f)
        {
            Vector3 dir = p.position - node.position; dir.y = 0f;
            dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.back;
            TeleportTo(node.position + dir * Mathf.Max(1f, pt.RangeOf(node) - 1.5f));
        }
        pt.DebugReplug();
        GameToast.Show("PIPE CONNECTED", new Color(0.45f, 1f, 0.45f));
    }

    static readonly Dictionary<Light, LightShadows> savedShadows = new Dictionary<Light, LightShadows>();
    static bool ShadowsOn = true;

    /// Shadows of every light in the scene off / back to what they were.
    static void SetShadows(bool on)
    {
        ShadowsOn = on;
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (!on)
            {
                if (!savedShadows.ContainsKey(l)) savedShadows[l] = l.shadows;
                l.shadows = LightShadows.None;
            }
            else if (savedShadows.TryGetValue(l, out var s)) l.shadows = s;
        }
        if (on) savedShadows.Clear();
    }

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

    static void Zero(ResourceKind kind)
    {
        var e = Economy.Instance;
        if (e == null) return;
        e.TrySpend(kind, e.Get(kind));
        GameToast.Show(Economy.Name(kind) + " 0", Color.white);
    }

    static ScoutBot NearestBot()
    {
        var p = PlayerT();
        ScoutBot best = null; float bd = float.MaxValue;
        foreach (var b in ScoutBot.All)
        {
            float d = p != null ? (b.transform.position - p.position).sqrMagnitude : 0f;
            if (d < bd) { bd = d; best = b; }
        }
        return best;
    }

    static Vector3 PlayerPos() { var ph = PlayerHealth.Instance; return ph != null ? ph.transform.position : Vector3.zero; }

    static Vector3 Ahead(Transform p, float dist)
    {
        Vector3 fwd = p.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        return p.position + fwd.normalized * dist;
    }

    // ---- too-hard tests

    /// A copy of a rock from the scene (also a switched-off one), right in front of the player, at this level.
    static void SpawnRock(int level)
    {
        var p = PlayerT();
        if (p == null) return;
        MeleeTarget src = null;
        foreach (var t in FindObjectsByType<MeleeTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.breakOnDeath && t.name.Contains("Rock")) { src = t; break; }
        if (src == null) { GameToast.Show("NO ROCK IN THIS SCENE TO COPY", new Color(1f, 0.6f, 0.25f)); return; }
        Vector3 pos = Ahead(p, 1.6f);   // in pickaxe reach (level 1 reaches 1 m to the edge, a rock is 0.8 m round)
        pos.y = GroundUtil.Height(pos, p.position.y);
        var go = Instantiate(src.gameObject, pos, src.transform.rotation);
        go.name = "Debug Rock LV " + level;
        go.SetActive(true);
        go.GetComponent<MeleeTarget>().requiredLevel = level;
        GameToast.Show("ROCK LV " + level + " AHEAD", new Color(0.85f, 0.8f, 0.7f));
    }

    /// A loot chest (Resources/World/Loot Chest) right in front of the player.
    static void SpawnChest()
    {
        var p = PlayerT();
        if (p == null) return;
        var prefab = Resources.Load<GameObject>("World/Loot Chest");
        if (prefab == null) { GameToast.Show("NO CHEST PREFAB (Tools > AutoMars > Loot > Build Chest Prefab)", new Color(1f, 0.6f, 0.25f)); return; }
        Vector3 pos = Ahead(p, 1.7f);
        pos.y = GroundUtil.Height(pos, p.position.y);
        var go = Instantiate(prefab, pos, Quaternion.Euler(0f, p.eulerAngles.y + 180f, 0f));
        go.name = "Debug Chest";
        GameToast.Show("CHEST AHEAD", new Color(1f, 0.82f, 0.3f));
    }

    static MeleeTarget NearestRock()
    {
        var p = PlayerT();
        if (p == null) return null;
        MeleeTarget best = null; float bd = 30f * 30f;
        foreach (var t in MeleeTarget.All)
        {
            if (t == null || !t.breakOnDeath) continue;   // rocks and crates, not enemies
            float d = (t.transform.position - p.position).sqrMagnitude;
            if (d < bd) { bd = d; best = t; }
        }
        return best;
    }

    static SandField NearestSand()
    {
        var p = PlayerT();
        if (p == null) return null;
        SandField best = null; float bd = 30f;
        foreach (var f in SandField.All)
        {
            if (f == null || f.IsCleared) continue;
            float d = f.DistanceTo(p.position);
            if (d < bd) { bd = d; best = f; }
        }
        return best;
    }

    void StepRock(int delta)
    {
        var r = NearestRock();
        if (r == null) { GameToast.Show("NO ROCK WITHIN 30 m", LevelSame); return; }
        r.requiredLevel = Mathf.Clamp(r.requiredLevel + delta, 0, 9);
        GameToast.Show("ROCK LV " + r.requiredLevel, LevelUp);
        RefreshLive();
    }

    void StepSand(int delta)
    {
        var f = NearestSand();
        if (f == null) { GameToast.Show("NO SAND WITHIN 30 m", LevelSame); return; }
        f.hardness = Mathf.Clamp(f.hardness + delta, 0, 9);
        f.ApplyColour();
        GameToast.Show(f.name.ToUpper() + " LV " + f.hardness, LevelUp);
        RefreshLive();
    }

    static string RockLv() { var r = NearestRock(); return r != null ? "\n<size=72%>NEAREST: " + r.requiredLevel + "</size>" : ""; }
    static string SandLv() { var f = NearestSand(); return f != null ? "\n<size=72%>NEAREST: " + f.hardness + "</size>" : ""; }

    // ---- combat

    static void SpawnDummy(bool shooter)
    {
        var p = PlayerT();
        if (p == null) return;
        Vector3 fwd = p.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        var d = TargetDummy.Spawn(p.position + fwd.normalized * (shooter ? 9f : 5f), shooter);
        d.transform.rotation = Quaternion.LookRotation(-fwd);
        GameToast.Show(shooter ? "SHOOTER DUMMY SPAWNED" : "DUMMY SPAWNED", new Color(1f, 0.6f, 0.25f));
    }

    static void SpawnEnemy(bool drone)
    {
        var p = PlayerT();
        if (p == null) return;
        Vector3 pos = Ahead(p, drone ? 15f : 12f);
        // like the dummy: stands where it is spawned (no patrol, not hidden by fog) and attacks when something comes in range
        if (drone) { var d = EnemyDrone.Spawn(pos, pos); d.homeRadius = 0f; d.hideInFog = false; }
        else EnemyScout.Spawn(pos);
        GameToast.Show(drone ? "ENEMY DRONE SPAWNED" : "ENEMY SCOUT SPAWNED", new Color(1f, 0.4f, 0.3f));
    }

    // a spider 8 m ahead: it notices the player at 9 m, so it comes straight in
    static void SpawnSpider()
    {
        var p = PlayerT();
        if (p == null) return;
        var s = EnemySpider.Spawn(Ahead(p, 8f));
        GameToast.Show(s != null ? "SPIDER SPAWNED" : "NO SPIDER PREFAB (Tools > Trash Game > 13. Enemies (Spider Prefab))", new Color(1f, 0.4f, 0.3f));
    }

    // a boss 16 m ahead, facing the player (it wakes up at 13 m: step toward it)
    static void SpawnBoss(int variant)
    {
        var p = PlayerT();
        if (p == null) return;
        var b = EnemyBoss.Spawn(variant, Ahead(p, 16f), p.position);
        GameToast.Show(b != null ? b.bossName + " 16 m AHEAD" : "NO BOSS PREFAB (Tools > AutoMars > Bosses > Build Boss Prefabs)", new Color(1f, 0.45f, 0.3f));
    }

    static readonly ShotSpec debugShot = new ShotSpec { damage = 20f, speed = 24f };

    // E3: a leech hole 15 m ahead (it wakes up within 14 m, so step toward it)
    static void SpawnLeech()
    {
        var p = PlayerT();
        if (p == null) return;
        EnemyLeech.Spawn(Ahead(p, 15f));
        GameToast.Show("LEECH HOLE 15 m AHEAD", new Color(1f, 0.45f, 0.55f));
    }

    static void FireAtEnemy()
    {
        var p = PlayerT();
        if (p == null) return;
        var t = Targeting.FindNearest(Team.Enemy, p.position, 40f);
        if (t == null) { GameToast.Show("NO ENEMY IN RANGE", new Color(1f, 0.6f, 0.25f)); return; }
        Projectile.Fire(p.position + Vector3.up * 1.4f + p.forward * 0.6f, t, debugShot, Team.Player, p.gameObject);
    }

    static void KillEnemies()
    {
        var list = new List<Health>(Health.All(Team.Enemy));
        foreach (var h in list) if (h != null && !h.IsDead) h.Kill();
        foreach (var l in new List<EnemyLeech>(EnemyLeech.All)) l.Kill();   // also the ones hiding in their hole
    }

    static string HudName() => MobileHUD.SavedBarLayout ? "HUD: B BAR + TAP" : "HUD: A SIDE + AUTO";

    /// Puts the next weapon of Resources/Weapons into the selected weapon slot.
    static void NextWeapon()
    {
        var pw = PlayerWeapon.Instance;
        var all = WeaponDef.LoadAll();
        if (pw == null || all.Length == 0) return;
        var d = all[(Array.IndexOf(all, pw.weapon) + 1) % all.Length];
        pw.Equip(d);
        GameToast.Show(d.displayName, d.color);
    }

    /// A pickup of every weapon in a circle around the player.
    static void DropAllWeapons()
    {
        var pt = PlayerT();
        var all = WeaponDef.LoadAll();
        if (pt == null) return;
        for (int i = 0; i < all.Length; i++)
        {
            float a = i * Mathf.PI * 2f / all.Length;
            Vector3 p = pt.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 3.4f;
            p.y = GroundUtil.Height(p, pt.position.y);
            WeaponPickup.Spawn(all[i], p);
        }
    }

    // ---- bots + disks

    // C3: a combat drone next to the player (from the Drone Bay prefab, built with that bay's stats if there is one)
    static void SpawnDrone()
    {
        BotFactory bay = null;
        foreach (var f in BotFactory.All) if (f.botPrefab != null && f.botPrefab.GetComponent<CombatDrone>() != null) { bay = f; break; }
        if (bay != null) { bay.DevSpawnNow(); GameToast.Show("DRONE SPAWNED AT THE BAY", new Color(0.45f, 0.95f, 1f)); return; }
        CombatDrone src = null;
        foreach (var c in Resources.FindObjectsOfTypeAll<CombatDrone>()) if (!c.gameObject.scene.IsValid()) { src = c; break; }
        var p = PlayerT();
        if (src == null || p == null) { GameToast.Show("NO DRONE PREFAB (RUN BUILDER 12)", new Color(1f, 0.45f, 0.35f)); return; }
        var go = Instantiate(src.gameObject, p.position + p.right * 2.5f, Quaternion.identity);
        var d = go.GetComponent<CombatDrone>();
        d.SourcePrefab = src.gameObject;
        d.Init(go.transform.position, 900 + ScoutBot.All.Count);
        GameToast.Show("DRONE SPAWNED (NO BAY)", new Color(0.45f, 0.95f, 1f));
    }

    static string DiskText(DiskProgram d) => d.displayName.ToUpper() + "  " + RobotTypes.Glyph(d.compatibleWith);

    /// Every disk program in the game: loaded assets plus anything on the map, in robots, factories or the inventory.
    static List<DiskProgram> AllDisks()
    {
        var set = new HashSet<DiskProgram>();
        foreach (var d in Resources.FindObjectsOfTypeAll<DiskProgram>()) if (d != null) set.Add(d);
        foreach (var d in FindObjectsByType<DiskPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (d.program != null) set.Add(d.program);
        foreach (var b in ScoutBot.All) if (b.Program != null) set.Add(b.Program);
        var inv = PlayerInventory.Instance;
        if (inv != null) foreach (var d in inv.disks) if (d != null) set.Add(d);
        var list = new List<DiskProgram>(set);
        // gatherer disks first, then drone disks, by name
        list.Sort((a, b) => a.compatibleWith != b.compatibleWith ? a.compatibleWith.CompareTo(b.compatibleWith) : string.CompareOrdinal(a.displayName, b.displayName));
        return list;
    }

    static void GiveDisk(DiskProgram d)
    {
        var inv = PlayerInventory.Instance;
        if (inv == null || d == null) return;
        inv.Add(d);
        GameToast.Show("+1 " + d.displayName.ToUpper() + " DISK", d.color);
    }

    static void ProgramAllWith(DiskProgram d)
    {
        int n = 0;
        foreach (var b in ScoutBot.All) if (d.FitsOn(b.robotType)) { b.SetProgram(d); n++; }
        GameToast.Show(n > 0 ? d.displayName.ToUpper() + " IN " + n + (n == 1 ? " ROBOT" : " ROBOTS") : "NO " + RobotTypes.Name(d.compatibleWith) + " TO PROGRAM", d.color);
    }

    static DiskProgram FirstProgram()
    {
        foreach (var d in FindObjectsByType<DiskPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (d.program != null && d.program.FitsOn(RobotType.Gatherer)) return d.program;
        var inv = PlayerInventory.Instance;
        if (inv != null) foreach (var d in inv.disks) if (d.FitsOn(RobotType.Gatherer)) return d;
        return null;
    }

    static void Spawn(int n, bool program)
    {
        var f = Fac();
        if (f == null) return;
        var prog = program ? FirstProgram() : null;
        int before = ScoutBot.All.Count;
        for (int i = 0; i < n; i++) f.DevSpawnNow();
        if (prog != null)
            for (int i = before; i < ScoutBot.All.Count; i++) ScoutBot.All[i].SetProgram(prog);
    }

    static void GiveBattery(Rarity r)
    {
        var inv = PlayerInventory.Instance;
        if (inv == null) return;
        foreach (var b in BatteryItem.LoadAll())
            if (b.rarity == r) { if (!inv.AddBattery(b)) GameToast.Show("BATTERY SLOTS FULL", new Color(1f, 0.4f, 0.32f)); return; }
    }

    static void SetBattery(float f)
    {
        foreach (var b in ScoutBot.All) b.SetBattery01(f);
    }

    static void DeleteBots()
    {
        var list = new List<ScoutBot>(ScoutBot.All);
        foreach (var b in list) Destroy(b.gameObject);
    }

    /// The factory nearest to the player (there can be several).
    static BotFactory Fac()
    {
        var p = GameObject.FindWithTag("Player");
        return p != null ? BotFactory.Nearest(p.transform.position) : (BotFactory.All.Count > 0 ? BotFactory.All[0] : null);
    }

    static void WithUpgrades(Action<BuildingUpgrades> a)
    {
        var f = Fac();
        if (f != null && f.Upgrades != null) a(f.Upgrades);
    }

    // ---- world

    void CycleSpeed()
    {
        speedIndex = (speedIndex + 1) % speeds.Length;
        Time.timeScale = speeds[speedIndex];
        speedLabel.text = "SPEED x" + speeds[speedIndex];
    }

    void TeleportNextOutpost()
    {
        if (OutpostSite.All.Count == 0) return;
        outpostTp = (outpostTp + 1) % OutpostSite.All.Count;
        var o = OutpostSite.All[outpostTp];
        if (o == null) return;
        TeleportTo(o.ToWorld(new Vector3(0f, 0.3f, -o.padSize.y * 0.5f - 0.6f)));
        GameToast.Show(o.displayName, o.color);
    }

    static void Teleport(Transform target, float zOffset)
    {
        if (target == null) return;
        TeleportTo(target.position + new Vector3(0f, 0f, zOffset));
    }

    static void TeleportTo(Vector3 pos)
    {
        pos.y = GroundUtil.Height(pos, pos.y) + 0.1f;
        if (PlayerHealth.Instance != null) { PlayerHealth.Instance.Teleport(pos); return; }
        var p = PlayerT();
        if (p == null) return;
        var cc = p.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        p.position = pos;
        if (cc != null) cc.enabled = true;
    }

    // ------------------------------------------------------------------ tool / weapon levels

    static string Lv(int lv, int max) => "\n<size=72%>LV " + lv + "/" + max + "</size>";

    static string ToolLv(ToolKind k)
    {
        var tp = ToolProgress.Instance;
        return tp != null ? Lv(tp.Level(k), tp.MaxLevel(k)) : "";
    }

    static string WeaponLv()
    {
        var wp = WeaponProgress.Instance;
        return wp != null ? Lv(wp.level, wp.MaxLevel) : "";
    }

    // the weapon level lives on the player; a scene built before the Armory outpost doesn't have it yet
    static WeaponProgress Wp()
    {
        if (WeaponProgress.Instance != null) return WeaponProgress.Instance;
        var pw = PlayerWeapon.Instance;
        return pw != null ? pw.gameObject.AddComponent<WeaponProgress>() : null;
    }

    static readonly Color LevelUp = new Color(0.61f, 1f, 0.42f), LevelSame = new Color(0.85f, 0.85f, 0.85f);

    void StepTool(ToolKind k, int delta)
    {
        var tp = ToolProgress.Instance;
        if (tp == null) { GameToast.Show("NO TOOL LEVELS IN THIS SCENE", LevelSame); return; }
        int from = tp.Level(k);
        tp.SetLevel(k, from + delta);
        int to = tp.Level(k);
        if (to == from) GameToast.Show(ToolProgress.Name(k) + (delta > 0 ? " IS MAX" : " IS LVL 1"), LevelSame);
        else GameToast.Show(ToolProgress.Name(k) + " LVL " + to, LevelUp);
        RefreshLive();
    }

    void StepWeapon(int delta)
    {
        var wp = Wp();
        if (wp == null) { GameToast.Show("NO WEAPON SLOT IN THIS SCENE", LevelSame); return; }
        int from = wp.level;
        wp.SetLevel(from + delta);
        if (wp.level == from) GameToast.Show(delta > 0 ? "WEAPON IS MAX" : "WEAPON IS LVL 1", LevelSame);
        else GameToast.Show("WEAPON LVL " + wp.level, LevelUp);
        RefreshLive();
    }

    void SetAllLevels(bool max)
    {
        var tp = ToolProgress.Instance;
        if (tp != null)
        {
            tp.SetLevel(ToolKind.Shovel, max ? tp.MaxLevel(ToolKind.Shovel) : 1);
            tp.SetLevel(ToolKind.Pickaxe, max ? tp.MaxLevel(ToolKind.Pickaxe) : 1);
        }
        var wp = Wp();
        if (wp != null) wp.SetLevel(max ? wp.MaxLevel : 1);
        GameToast.Show(max ? "SHOVEL, PICKAXE, WEAPON MAX" : "SHOVEL, PICKAXE, WEAPON LVL 1", max ? LevelUp : LevelSame);
        RefreshLive();
    }

    // ------------------------------------------------------------------ UI helpers

    // buttons whose text / colour follow a state; refreshed while the panel is open
    readonly List<Action> live = new List<Action>();

    void Live(Button b, Func<string> text)
    {
        var t = b.GetComponentInChildren<TMP_Text>();
        if (t == null) return;
        Action refresh = () => { if (t != null) t.text = text(); };
        b.onClick.AddListener(() => refresh());
        live.Add(refresh);
        refresh();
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

    void RefreshLive()
    {
        foreach (var r in live) r();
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
        openButton.SetActive(!on && !HideOpenButton);
        if (quickBar != null) quickBar.gameObject.SetActive(!on);
        transform.SetAsLastSibling();   // above popups / Workshop
        infoT = 0f;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        Time.timeScale = 1f;
    }

    // ------------------------------------------------------------------ info line

    void Update()
    {
        if (quickBar != null && (quickT -= Time.unscaledDeltaTime) <= 0f) { quickT = 0.2f; RefreshQuickBar(); }   // the pipe pops off / grabs by itself
        if (panel == null || !panel.activeSelf) return;
        infoT -= Time.unscaledDeltaTime;
        if (infoT > 0f) return;
        infoT = 0.4f;
        RefreshLive();   // levels bought at an outpost, toggles changed elsewhere

        string step = TutorialFlow.Running ? "Tutorial: " + TutorialFlow.Current : KeeperRescue.Active != null ? "Rescue: " + KeeperRescue.Status : "Tutorial: done";
        var ph = PlayerHealth.Instance;
        string hp = ph != null ? "HP " + Mathf.CeilToInt(ph.Health.Current) + "/" + Mathf.RoundToInt(ph.Health.maxHP) + (PlayerHealth.GodMode ? " GOD" : "") : "";
        var air = AirSupply.Instance;
        string airText = air != null ? "  ·  air " + Mathf.RoundToInt(air.TotalSeconds) + "s" : "";

        int total = ScoutBot.All.Count, dead = 0, idle = 0;
        foreach (var b in ScoutBot.All)
        {
            if (b.IsDown) dead++;
            else if (b.Program == null) idle++;
        }
        string bots = total > 0 ? "  ·  bots " + total + " (no disk " + idle + ", dead " + dead + ")" : "";
        info.text = step + "  ·  enemies " + Health.All(Team.Enemy).Count + bots +
                    "\n" + hp + airText + "  ·  " + Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime)) + " fps";
    }
}
