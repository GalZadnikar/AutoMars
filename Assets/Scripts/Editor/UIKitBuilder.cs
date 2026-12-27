using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// Builds the game UI from the approved Claude Design canvas "AutoMars Game UI Design" (V4, SurvivalClean + casual layer).
///   Tools > AutoMars > UI Kit > Apply V5 Design       = Make Assets + Rebuild Scene UI
///   Make Assets      : Lilita One SDF font + its outline / shadow materials, the baked rounded shapes, UIKitTheme
///   Rebuild Scene UI : restyles the HUD under UI Canvas/MobileUI in place (settings gear, goal card, coin / gem pills,
///                      material rows, minimap frame, HP / air box, tool cards, two weapon slots), the tool info popup,
///                      the info popup (DANGER!), the outpost panel, the tutorial hand and the joystick.
/// Safe to re-run: every piece it makes is replaced. Objects it does not know are left alone.
/// Positions are the design's (390 x 844 phone) times UIKit.K; the top row starts at the safe area's top.
public static class UIKitBuilder
{
    const string Root = "Assets/UI/Kit";
    const string SpriteDir = Root + "/Sprites";
    const string FontDir = Root + "/Fonts";
    const string ThemePath = Root + "/Resources/UIKitTheme.asset";

    /// The design's y of the safe area's top (under the phone's status bar) and of its bottom (over the home bar).
    const float SafeTop = 44f, SafeBottom = 810f;

    static float K => UIKit.K;
    static UIKitTheme th;

    public static bool HasTheme => AssetDatabase.LoadAssetAtPath<UIKitTheme>(ThemePath) != null;

    // ------------------------------------------------------------------ menu

    [MenuItem("Tools/AutoMars/UI Kit/Apply V5 Design (assets + HUD + popups)")]
    public static void ApplyAll()
    {
        if (MakeAssets() == null) return;
        BuildScene();
    }

    [MenuItem("Tools/AutoMars/UI Kit/Make Assets Only (font, sprites, theme)")]
    public static UIKitTheme MakeAssets()
    {
        Folder(Root); Folder(SpriteDir); Folder(FontDir); Folder(Root + "/Resources");
        var theme = AssetDatabase.LoadAssetAtPath<UIKitTheme>(ThemePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<UIKitTheme>();
            AssetDatabase.CreateAsset(theme, ThemePath);
        }

        // fonts
        theme.lilita = MakeLilita();
        if (theme.lilita == null) return null;
        var ink = UIKit.Ink;
        theme.lilitaOutline = FontMat(theme.lilita, "Outline", m => Effects(m, ink, 0.42f, 0.5f, 0.84f, 0f));
        theme.lilitaOutlineBig = FontMat(theme.lilita, "Outline Big", m => Effects(m, ink, 0.29f, 0.41f, 0.58f, 0f));
        theme.lilitaShadow = FontMat(theme.lilita, "Shadow", m => Effects(m, new Color(ink.r, ink.g, ink.b, 0f), 0f, 0.22f, 0.12f, 0.35f, new Color(11 / 255f, 20 / 255f, 38 / 255f, 0.85f)));
        theme.lilitaButton = FontMat(theme.lilita, "Button", m => Effects(m, new Color(0f, 20 / 255f, 10 / 255f, 0.55f), 0.29f, 0.41f, 0.58f, 0f));
        theme.rubik = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Packs/GUI Pro-SimpleCasual/ResourcesData/Fonts/Rubik-SemiBold SDF.asset");

        // shapes
        theme.round3 = Round("Kit_Round3", 8);
        theme.round8 = Round("Kit_Round8", 22);
        theme.round9 = Round("Kit_Round9", 25);
        theme.round10 = Round("Kit_Round10", 28);
        theme.round12 = Round("Kit_Round12", 33);
        theme.round16 = Round("Kit_Round16", 44);
        theme.pill = Round("Kit_Pill", 11);
        theme.rbar = Round("Kit_RBar", 17);
        theme.ring10Thin = Ring("Kit_Ring10_Thin", 28, 3f);
        theme.ring10 = Ring("Kit_Ring10", 28, 5.5f);
        theme.ring10Thick = Ring("Kit_Ring10_Thick", 28, 7f);
        theme.ring16 = Ring("Kit_Ring16", 44, 4f);
        theme.ring9 = Ring("Kit_Ring9", 25, 4f);
        theme.selRing = Ring("Kit_SelRing", 36, 8.5f);
        theme.glow10 = Glow("Kit_Glow10", 28, 36);
        theme.solidCard = SolidCard("Kit_SolidCard", 28, new Vector4(30, 30, 30, 36));
        // V5: rectangular cards (4 px corners), the goal card's rim, the goal bar's gradients
        theme.round4 = Round("Kit_Round4", 11);
        theme.solidCard4 = SolidCard("Kit_SolidCard4", 11, new Vector4(13, 13, 13, 19));
        theme.selRing4 = Ring("Kit_SelRing4", 20, 8.5f);
        theme.glow4 = Glow("Kit_Glow4", 11, 36);
        theme.goalRim = GoalRim();
        theme.barBlue = BarFill("Kit_BarBlue", UIKit.Hex("64d8ff"), UIKit.Hex("1b8ef0"));
        theme.barGreen = BarFill("Kit_BarGreen", UIKit.Hex("8af59b"), UIKit.Hex("27b552"));
        theme.circle = Shape("Kit_Circle", 128, 128, (x, y) => Disc(x, y, 64f, 64f, 63f) ? Color.white : Clear, Vector4.zero);
        theme.circleRing = Shape("Kit_CircleRing", 128, 128, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(64f, 64f));
            return d <= 63f && d >= 51f ? Color.white : Clear;
        }, Vector4.zero);
        theme.softDot = Shape("Kit_SoftDot", 128, 128, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(64f, 64f)) / 64f;
            float a = Mathf.Clamp01(1f - d / 0.68f);
            return new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
        }, Vector4.zero, 1);
        theme.badgeUp = BadgeUp();
        theme.closeX = CloseX();
        theme.hex = Shape("Kit_Hex", 64, 56, (x, y) => InPoly(new Vector2(x, y), new[] { new Vector2(16, 56), new Vector2(48, 56), new Vector2(64, 28), new Vector2(48, 0), new Vector2(16, 0), new Vector2(0, 28) }) ? Color.white : Clear, Vector4.zero);
        theme.triangleDown = Shape("Kit_TriangleDown", 32, 20, (x, y) => InPoly(new Vector2(x, y), new[] { new Vector2(0, 20), new Vector2(32, 20), new Vector2(16, 0) }) ? Color.white : Clear, Vector4.zero);
        theme.bandFade = Shape("Kit_BandFade", 256, 8, (x, y) =>
        {
            float u = x / 256f;
            float a = u < 0.2f ? u / 0.2f : u > 0.8f ? (1f - u) / 0.2f : 1f;
            return new Color(1f, 1f, 1f, a);
        }, Vector4.zero, 1);
        theme.vGradient = Shape("Kit_VGradient", 8, 64, (x, y) => new Color(1f, 1f, 1f, y / 64f), Vector4.zero, 1);
        // red screen edge (9-sliced, so the glow keeps its width on any screen)
        theme.vignette = Shape("Kit_EdgeGlow", 256, 256, (x, y) =>
        {
            float d = Mathf.Min(Mathf.Min(x, 256f - x), Mathf.Min(y, 256f - y));
            float t = 1f - Mathf.Clamp01(d / 128f);
            return new Color(1f, 1f, 1f, t * t);
        }, Vector4.one * 127f, 1);
        theme.bubble = Shape("Kit_Bubble", 70, 70, (x, y) =>
        {
            float d = RR(x, y, 35f, 35f, 35f, 35f, 33f);
            return d > 0f ? Clear : d > -7f ? UIKit.Ink : Color.white;
        }, new Vector4(36, 36, 36, 36));
        theme.bubbleTail = BubbleTail();

        // pack sprites
        theme.btnGreen = Find("Btn_TextButton_Square01_Green");
        theme.btnBlue = Find("Btn_TextButton_Square01_Blue");
        theme.btnOrange = Find("Btn_TextButton_Square01_Orange");
        theme.btnGray = Find("Btn_TextButton_Square01_Gray");
        theme.btnRed = Find("Btn_TextButton_Square01_Red");
        theme.tagRed = Find("Label_Tag01_Red");
        theme.tagOrange = Find("Label_Tag01_Orange");
        theme.tagSky = Find("Label_Tag01_SkyBlue");
        theme.tagGreen = Find("Label_Tag01_Green");
        theme.tagBlue = Find("Label_Tag01_Blue");
        theme.toastRed = Find("Frame_LIneFrame06_Red");
        theme.toastOrange = Find("Frame_LIneFrame06_Orange");
        theme.toastBlue = Find("Frame_LIneFrame06_Blue");
        theme.minimapFrame = Find("Play_Minimap_Frame_bg");
        theme.minimapDeco = new[] { Find("Play_Minimap_Frame_Deco1"), Find("Play_Minimap_Frame_Deco2"), Find("Play_Minimap_Frame_Deco3"), Find("Play_Minimap_Frame_Deco4") };
        theme.joystickRing = Find("Play_Joystick_Direction01");
        theme.joystickKnob = Find("Play_Joystick_Direction04");
        theme.tutorialCircle = Find("Icon_TutorialIcon_Circle01");

        // icons
        theme.coin = Find("Item_Icon_Coin", "NoShadow_256");
        theme.gem = Find("icon_gem_0_blue", "NoShadow/256");
        theme.stone = Find("equip_icon_stone", "NoShadow/256");
        theme.sand = Find("Icon_Sand", "Assets/UI/Mobile");
        theme.brick = Find("Icon_Brick", "Assets/UI/Mobile");
        theme.metal = Find("Icon_Metal", "Assets/UI/Mobile");
        theme.scrap = Find("Item_Icon_Parts", "Assets/Layer Lab/GUI Pro-SurvivalClean/ResourcesData/Sprites/Components/Icon_ItemIcons(x2)/NoShadow_256");
        theme.heart = Find("Item_Icon_Heart", "NoShadow_128");
        theme.air = Find("Item_Icon_Water", "NoShadow_128");
        theme.bullet = Find("Icon_PictoIcon_Bullet_White");
        theme.emptyGun = Find("Icon_MapInfoIcon_Gun_Pistol");
        theme.statArrow = Find("Icon_PictoIcon_Arrow03");
        theme.settings = Find("Icon_Setting", "(x2)/128");
        theme.building = Find("Icon_Bank", "(x2)/128");
        theme.rocket = Find("Icon_Rocket", "(x2)/128");
        theme.exclaim = Find("Icon_PictoIcon_ExclamationMark_White01");
        theme.baseIcon = Find("Icon_Base", "Assets/UI/Mobile");

        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        th = theme;
        Debug.Log("UI Kit: assets made (" + ThemePath + ").");
        return theme;
    }

    [MenuItem("Tools/AutoMars/UI Kit/Rebuild Scene UI Only")]
    public static void BuildScene()
    {
        th = AssetDatabase.LoadAssetAtPath<UIKitTheme>(ThemePath);
        if (th == null) { Debug.LogError("UI Kit: make the assets first (Tools > AutoMars > UI Kit > Make Assets Only)."); return; }
        var canvasGo = GameObject.Find("UI Canvas");
        var mobile = canvasGo != null ? canvasGo.transform.Find("MobileUI") : null;
        var safe = mobile != null ? mobile.Find("SafeArea") : null;
        var hud = mobile != null ? mobile.GetComponent<MobileHUD>() : null;
        if (safe == null || hud == null) { Debug.LogError("UI Kit: no 'UI Canvas/MobileUI/SafeArea' with MobileHUD in the scene (build the mobile UI first)."); return; }

        BuildHUD(canvasGo.transform, mobile, safe, hud);
        BuildToolInfo(mobile, hud);
        BuildInfoPopup(canvasGo.transform);
        BuildOutpostPanel(safe);
        StyleHand(canvasGo.transform);
        StyleJoystick(canvasGo.transform);

        // the tutorial's first goal shows the rocket (design: HUD · tutorial step 1)
        var tf = Object.FindFirstObjectByType<TutorialFlow>(FindObjectsInactive.Include);
        if (tf != null && th.rocket != null)
        {
            var so = new SerializedObject(tf);
            var prop = so.FindProperty("iconShip");
            if (prop != null) { prop.objectReferenceValue = th.rocket; so.ApplyModifiedProperties(); }
        }

        EditorUtility.SetDirty(hud);
        EditorSceneManager.MarkSceneDirty(canvasGo.scene);
        Debug.Log("UI Kit: V5 design applied to the scene UI.");
    }

    // ================================================================== HUD

    static void BuildHUD(Transform canvas, Transform mobile, Transform safe, MobileHUD hud)
    {
        // dark fade behind the top row
        Kill(mobile, "Top Shade");
        var shade = UIKit.Img("Top Shade", mobile, th.vGradient, UIKit.Css(new Color(3 / 255f, 10 / 255f, 24 / 255f, 0.45f)));
        shade.type = Image.Type.Simple;
        UIKit.Place(shade.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 170f * K));
        shade.rectTransform.anchorMin = new Vector2(0f, 1f);
        shade.rectTransform.anchorMax = new Vector2(1f, 1f);
        shade.rectTransform.SetSiblingIndex(0);

        // settings gear
        Kill(safe, "Settings");
        var gear = UIKit.Img("Settings", safe, null, new Color(0f, 0f, 0f, 0f), true);
        P(gear.rectTransform, 10f, 67f, 44f, 44f);   // V5.2: level with the goal card's top
        var gb = gear.gameObject.AddComponent<Button>();
        gb.targetGraphic = gear;
        gb.transition = Selectable.Transition.None;
        var gi = UIKit.Icon("Icon", gear.transform, th.settings, 2f, UIKit.Ink);
        UIKit.Place(gi.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * 36f * K);
        gear.gameObject.AddComponent<SettingsButton>();
        gear.transform.SetAsFirstSibling();

        // goal card (GoalBanner builds its children at start; this is its place and width)
        var goal = safe.Find("GoalBanner");
        if (goal != null)
        {
            // V5: centred; GOAL / STEP n OF 10 (14 px + 4 px gap) over the card, the card 206 wide from y 67
            P((RectTransform)goal, 92f, 67f, 206f, 58f);
            var b = goal.GetComponent<GoalBanner>();
            if (b != null)
            {
                b.font = th.lilita;
                b.fontMaterial = th.lilitaShadow;
                EditorUtility.SetDirty(b);
            }
        }

        var rows = TopRight(safe);
        Minimap(safe);
        Vitals(safe);
        DevTools(canvas, safe);
        var tools = Tools(safe);
        var weapons = Weapons(safe, tools);

        var inv = safe.Find("InventoryButton");
        if (inv != null) inv.gameObject.SetActive(false);   // no BAG on the HUD for now (V4)

        // counters: the new HUD rows + the inventory's tiles
        var inventory = mobile.Find("Inventory");
        if (inventory != null) rows.AddRange(inventory.GetComponentsInChildren<ResourceRow>(true));
        hud.rows = rows.ToArray();
        hud.sideTools = tools.gameObject;
        hud.weaponBar = weapons.gameObject;
        hud.underOutpostPanel = new[] { tools.GetComponent<CanvasGroup>(), weapons.GetComponent<CanvasGroup>() };
    }

    static List<ResourceRow> TopRight(Transform safe)
    {
        var top = (RectTransform)safe.Find("TopRight");
        if (top == null) top = UIKit.Rect("TopRight", safe);
        // keep the order and kinds of the counters that are there
        var kinds = new List<ResourceKind>();
        foreach (var r in top.GetComponentsInChildren<ResourceRow>(true)) if (!kinds.Contains(r.kind)) kinds.Add(r.kind);
        if (kinds.Count == 0) kinds.AddRange(new[] { ResourceKind.Coins, ResourceKind.Gems, ResourceKind.Sand, ResourceKind.Stone });
        for (int i = top.childCount - 1; i >= 0; i--) Object.DestroyImmediate(top.GetChild(i).gameObject);

        // V5: coins, gems and materials all one small 60 x 20 row, 5 px apart, 8 px from the right edge
        // V5.2: the first row level with the goal card's top (y 67)
        UIKit.Place(top, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f * K, -(67f - SafeTop) * K), new Vector2(60f * K, 10f));
        var vl = top.GetComponent<VerticalLayoutGroup>();
        if (vl == null) vl = top.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 5f * K;
        vl.childAlignment = TextAnchor.UpperRight;
        vl.childControlWidth = vl.childControlHeight = false;
        vl.childForceExpandWidth = vl.childForceExpandHeight = false;
        vl.padding = new RectOffset();
        var fit = top.GetComponent<ContentSizeFitter>();
        if (fit == null) fit = top.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var rows = new List<ResourceRow>();
        foreach (var k in kinds)
        {
            bool currency = k == ResourceKind.Coins || k == ResourceKind.Gems;
            rows.Add(currency ? CurrencyPill(top, k) : MaterialRow(top, k));
        }
        return rows;
    }

    static ResourceRow CurrencyPill(Transform parent, ResourceKind kind)
    {
        var r = UIKit.Rect(kind + " Bar", parent);
        r.sizeDelta = new Vector2(60f, 20f) * K;
        var bg = UIKit.Img("Bg", r, th.rbar, UIKit.Navy);
        UIKit.Stretch(bg.rectTransform);
        var val = UIKit.Txt("Value", r, "0", 13.5f, Color.white, TextAlignmentOptions.MidlineRight, UIKit.Style.Shadow);
        UIKit.Stretch(val.rectTransform, 2f * K, 0f, 24f * K, 0f);
        var ic = UIKit.Icon("Icon", r, kind == ResourceKind.Coins ? th.coin : th.gem, 1f);
        UIKit.Place(ic.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(5f, 3f) * K, Vector2.one * 26f * K);
        var row = r.gameObject.AddComponent<ResourceRow>();
        row.kind = kind;
        row.valueText = val;
        return row;
    }

    static ResourceRow MaterialRow(Transform parent, ResourceKind kind)
    {
        var r = UIKit.Rect(kind + " Row", parent);
        r.sizeDelta = new Vector2(60f, 20f) * K;
        var bg = UIKit.Img("Bg", r, th.rbar, UIKit.TintBg);
        UIKit.Stretch(bg.rectTransform);
        var val = UIKit.Txt("Value", r, "0", 13.5f, Color.white, TextAlignmentOptions.MidlineRight, UIKit.Style.Shadow);
        UIKit.Stretch(val.rectTransform, 2f * K, 0f, 24f * K, 0f);
        var ic = UIKit.Icon("Icon", r, MaterialIcon(kind), 1f);
        UIKit.Place(ic.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(4f, 2f) * K, Vector2.one * 24f * K);
        var row = r.gameObject.AddComponent<ResourceRow>();
        row.kind = kind;
        row.valueText = val;
        row.hideWhenZero = true;
        return row;
    }

    static Sprite MaterialIcon(ResourceKind kind) => th.Of(kind);

    static void Minimap(Transform safe)
    {
        var frame = (RectTransform)safe.Find("Minimap Frame");
        var map = frame != null ? frame.GetComponentInChildren<Minimap>(true) : safe.GetComponentInChildren<Minimap>(true);
        if (frame == null)
        {
            frame = UIKit.Rect("Minimap Frame", safe);
            if (map != null) frame.SetSiblingIndex(map.transform.GetSiblingIndex());
        }
        // everything but the map itself is rebuilt
        for (int i = frame.childCount - 1; i >= 0; i--)
            if (map == null || frame.GetChild(i) != map.transform) Object.DestroyImmediate(frame.GetChild(i).gameObject);
        P(frame, 10f, 132f, 104f, 104f);

        // the pack frame is a see-through slate (81 % alpha); in Linear colour space that reads far lighter than in the
        // design, so it is drawn twice (~96 %, close to the design's 0.92 opacity in a browser)
        var bg = UIKit.Img("Frame", frame, th.minimapFrame, Color.white);
        bg.type = Image.Type.Simple;
        UIKit.Stretch(bg.rectTransform);
        bg.transform.SetAsFirstSibling();
        var back = UIKit.Img("Frame Back", frame, th.minimapFrame, Color.white);
        back.type = Image.Type.Simple;
        UIKit.Stretch(back.rectTransform);
        back.transform.SetAsFirstSibling();
        if (map != null)
        {
            var mr = (RectTransform)map.transform;
            mr.SetParent(frame, false);
            UIKit.Stretch(mr, 6f * K);
            mr.SetSiblingIndex(2);
            // V5.1 (design: a reddish area on a dark inside, in the slate grid frame): dark background, the level's
            // ground is Mars red where explored, the fog is the same dark navy
            map.backgroundColor = new Color(8 / 255f, 13 / 255f, 26 / 255f, 1f);   // outside the level: as dark as the fog
            map.borderColor = new Color(1f, 1f, 1f, 0f);
            map.padding = 2f;
            map.groundColor = UIKit.Css(new Color(200 / 255f, 110 / 255f, 60 / 255f, 0.5f));
            // the fog texture is white and the tint colours it (the texture is linear, so a colour written into it
            // would come out lighter); dark navy, nearly opaque: unexplored = dark (user, V5.1)
            map.fogTint = new Color(8 / 255f, 13 / 255f, 26 / 255f, 1f);
            EditorUtility.SetDirty(map);
        }
        var fog = Object.FindFirstObjectByType<FogOfWar>(FindObjectsInactive.Include);
        if (fog != null)
        {
            fog.minimapFogColor = Color.white;   // coloured by the minimap's fogTint
            EditorUtility.SetDirty(fog);
        }
        // the four corner pieces: Deco1 top left, 2 top right, 3 bottom left, 4 bottom right
        var corners = new[] { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
        for (int i = 0; i < 4; i++)
        {
            var s = th.minimapDeco != null && i < th.minimapDeco.Length ? th.minimapDeco[i] : null;
            if (s == null) continue;
            var d = UIKit.Img("Deco " + (i + 1), frame, s, Color.white);
            d.type = Image.Type.Simple;
            var c = corners[i];
            UIKit.Place(d.rectTransform, c, c, new Vector2(c.x > 0.5f ? 2f : -2f, c.y > 0.5f ? 2f : -2f) * K, new Vector2(14f, 20f) * K);
        }
    }

    /// Dev tools the design leaves out: the DEBUG button's place under the HP / air box and the camera distance
    /// slider under it (it used to sit over the weapon slots).
    static void DevTools(Transform canvas, Transform safe)
    {
        Kill(safe, "Debug Button Spot");
        var spot = UIKit.Rect("Debug Button Spot", safe);
        P(spot, 10f, 306f, 54f, 22f);
        spot.gameObject.AddComponent<DebugButtonSpot>();
        var vit = safe.Find("Vitals");
        if (vit != null) spot.SetSiblingIndex(vit.GetSiblingIndex() + 1);

        var slider = canvas.Find("CameraDistanceSlider");
        if (slider == null) slider = safe.Find("CameraDistanceSlider");
        if (slider != null)
        {
            slider.SetParent(safe, false);
            P((RectTransform)slider, 10f, 336f, 116f, 22f);
            slider.SetSiblingIndex(spot.GetSiblingIndex() + 1);
            slider.gameObject.SetActive(true);
        }
    }

    static void Vitals(Transform safe)
    {
        Kill(safe, "Vitals");
        var root = UIKit.Rect("Vitals", safe);
        P(root, 10f, 244f, 116f, 52f);
        var mm = safe.Find("Minimap Frame");
        if (mm != null) root.SetSiblingIndex(mm.GetSiblingIndex() + 1);
        var v = root.gameObject.AddComponent<VitalsPanel>();
        v.background = UIKit.Img("Bg", root, th.round8, UIKit.TintBg);
        UIKit.Stretch(v.background.rectTransform);
        v.padding = 6f * K;
        v.rowHeight = 17f * K;
        v.gap = 6f * K;
        v.hpRow = VitalRow(root, "HP", th.heart, UIKit.HpGreen, out v.hpFill, out v.hpFillImage, out v.hpText);
        v.airRow = VitalRow(root, "Air", th.air, UIKit.AirBlue, out v.airFill, out v.airFillImage, out v.airText);
    }

    static RectTransform VitalRow(Transform parent, string name, Sprite icon, Color c, out RectTransform fill, out Image fillImg, out TMP_Text text)
    {
        var row = UIKit.Rect(name, parent);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.offsetMin = new Vector2(8f * K, -17f * K);
        row.offsetMax = new Vector2(-8f * K, 0f);
        var ic = UIKit.Icon("Icon", row, icon);
        UIKit.Place(ic.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.one * 17f * K);
        var track = UIKit.Img("Track", row, th.pill, UIKit.BarTrack);
        var tr = track.rectTransform;
        tr.anchorMin = new Vector2(0f, 0.5f);
        tr.anchorMax = new Vector2(1f, 0.5f);
        tr.pivot = new Vector2(0.5f, 0.5f);
        tr.offsetMin = new Vector2(23f * K, -4f * K);
        tr.offsetMax = new Vector2(-28f * K, 4f * K);
        fillImg = UIKit.Img("Fill", tr, th.pill, c);
        fill = fillImg.rectTransform;
        UIKit.SetFill(fill, 1f);
        text = UIKit.Txt("Value", row, "100", 11f, Color.white, TextAlignmentOptions.MidlineRight, UIKit.Style.Shadow);
        UIKit.Place(text.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(24f * K, 17f * K));
        return row;
    }

    // ------------------------------------------------------------------ tools (left) and weapons (bottom right)

    static RectTransform Tools(Transform safe)
    {
        var col = (RectTransform)safe.Find("Tools");
        if (col == null) col = UIKit.Rect("Tools", safe);
        foreach (var n in new[] { "Weapon Slot", "Shovel Slot", "Pickaxe Slot" }) Kill(col, n);
        // bottom card (pickaxe) ends 98 px over the safe area's bottom; V5 cards 56 x 68 (rectangular), 20 px apart
        UIKit.Place(col, Vector2.zero, Vector2.zero, new Vector2(12f * K, (SafeBottom - 712f) * K), new Vector2(56f * K, 10f));
        var vl = col.GetComponent<VerticalLayoutGroup>();
        if (vl == null) vl = col.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 20f * K;
        vl.childAlignment = TextAnchor.LowerLeft;
        vl.childControlWidth = vl.childControlHeight = false;
        vl.childForceExpandWidth = vl.childForceExpandHeight = false;
        var fit = col.GetComponent<ContentSizeFitter>();
        if (fit == null) fit = col.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        if (col.GetComponent<CanvasGroup>() == null) col.gameObject.AddComponent<CanvasGroup>();

        var tp = Object.FindFirstObjectByType<ToolProgress>(FindObjectsInactive.Include);
        ToolCard(col, ToolKind.Shovel, tp != null && tp.shovelIcon != null ? tp.shovelIcon : Find("Icon_Shovel", "Assets/UI/Mobile"));
        ToolCard(col, ToolKind.Pickaxe, tp != null && tp.pickaxeIcon != null ? tp.pickaxeIcon : Find("Icon_Pickaxe", "Assets/UI/Mobile"));
        return col;
    }

    /// The V4 tool card: solid navy, the tool sticking out of the top right, "LVL 2" bottom left,
    /// yellow frame while in the hands, green round arrow badge while an upgrade is ready.
    static ToolSlotView ToolCard(Transform parent, ToolKind kind, Sprite icon)
    {
        var root = UIKit.Rect(kind + " Slot", parent);
        root.sizeDelta = new Vector2(56f, 68f) * K;
        var view = root.gameObject.AddComponent<ToolSlotView>();
        view.kind = kind;
        view.levelFormat = "LVL <size=220%>{0}</size>";
        SolidCard(root, out var card, out view.activeFrame);
        view.button = root.gameObject.AddComponent<Button>();
        view.button.targetGraphic = card;
        view.icon = UIKit.Icon("Icon", root, icon);
        UIKit.Place(view.icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, 16f) * K, Vector2.one * 66f * K);
        view.levelText = UIKit.Txt("Level", root, "LVL <size=220%>1</size>", 10f, Color.white, TextAlignmentOptions.BottomLeft, UIKit.Style.Outline);
        // the outline grows with the letters: the thinner material keeps the big number's outline near the design's 1.5 px
        if (th.lilitaOutlineBig != null) view.levelText.fontSharedMaterial = th.lilitaOutlineBig;
        UIKit.Place(view.levelText.rectTransform, Vector2.zero, Vector2.zero, new Vector2(6f, 1f) * K, new Vector2(52f, 30f) * K);
        var badge = UIKit.Img("Upgrade", root, th.badgeUp, Color.white);
        badge.type = Image.Type.Simple;
        UIKit.Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-7f, 7f) * K, Vector2.one * 22f * K);
        view.upgradeArrow = badge.rectTransform;
        return view;
    }

    /// Shadow, selection frame (off), the solid card itself. `sel` = the frame object (yellow ring + glow).
    static void SolidCard(RectTransform root, out Image card, out GameObject sel)
    {
        // V5: 4 px corners (the V4 10 px sprites when the theme has no V5 ones yet)
        bool v5 = th.solidCard4 != null;
        var shadow = UIKit.Img("Shadow", root, v5 ? th.round4 : th.round10, UIKit.Css(new Color(0f, 0f, 0f, 0.35f)));
        UIKit.Stretch(shadow.rectTransform, 0f, -3f * K, 0f, 3f * K);
        var frame = UIKit.Rect("In Hands", root);
        UIKit.Stretch(frame);
        var glow = UIKit.Img("Glow", frame, v5 ? th.glow4 : th.glow10, UIKit.A(UIKit.Yellow, 0.75f));
        UIKit.Stretch(glow.rectTransform, -36f);
        var ring = UIKit.Img("Ring", frame, v5 ? th.selRing4 : th.selRing, UIKit.Yellow);
        UIKit.Stretch(ring.rectTransform, -8.5f);
        sel = frame.gameObject;
        sel.SetActive(false);
        card = UIKit.Img("Card", root, v5 ? th.solidCard4 : th.solidCard, Color.white, true);
        UIKit.Stretch(card.rectTransform);
    }

    static RectTransform Weapons(Transform safe, RectTransform tools)
    {
        Kill(safe, "Weapons");
        var bar = UIKit.Rect("Weapons", safe);
        bar.SetSiblingIndex(tools.GetSiblingIndex() + 1);
        // two 72 x 82 slots, 6 px apart, 10 px from the right edge, on the safe area's bottom (+ a little air)
        UIKit.Place(bar, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-10f * K, 8f * K), new Vector2(150f * K, 94f * K));
        bar.gameObject.AddComponent<CanvasGroup>();
        for (int i = 0; i < 2; i++) WeaponSlot(bar, i, i * 78f * K);
        return bar;
    }

    static KitWeaponSlot WeaponSlot(Transform parent, int index, float x)
    {
        var root = UIKit.Rect("Weapon " + (index + 1), parent);
        UIKit.Place(root, Vector2.zero, Vector2.zero, new Vector2(x, 0f), new Vector2(72f, 82f) * K);
        var s = root.gameObject.AddComponent<KitWeaponSlot>();
        s.slot = index;
        s.lift = 12f * K;
        s.group = root.gameObject.AddComponent<CanvasGroup>();
        s.borderNormal = th.ring10;
        s.borderSelected = th.ring10Thick;
        s.bgNormal = UIKit.Css(new Color(0.063f, 0.10f, 0.18f, 0.70f));
        s.bgEmpty = UIKit.Css(new Color(6 / 255f, 12 / 255f, 24 / 255f, 0.34f));
        s.lineNormal = UIKit.Css(new Color(1f, 1f, 1f, 0.22f));
        s.lineEmpty = UIKit.Css(new Color(1f, 1f, 1f, 0.14f));
        s.fillNormal = UIKit.Css(new Color(210 / 255f, 225 / 255f, 245 / 255f, 0.42f));

        var body = UIKit.Rect("Body", root);
        UIKit.Stretch(body);
        s.body = body;
        s.glow = UIKit.Img("Glow", body, th.glow10, UIKit.A(UIKit.Yellow, 0f));
        UIKit.Stretch(s.glow.rectTransform, -33f);
        s.glow.enabled = false;

        s.background = UIKit.Img("Slot", body, th.round10, s.bgNormal, true);
        UIKit.Stretch(s.background.rectTransform);
        var mask = s.background.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = true;
        s.button = root.gameObject.AddComponent<Button>();
        s.button.targetGraphic = s.background;
        s.button.transition = Selectable.Transition.None;

        s.icon = UIKit.Icon("Icon", s.background.transform, null, 2f);
        UIKit.Place(s.icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(1f, 4f) * K, new Vector2(70f, 70f) * K);

        // ammo band: empties shot by shot; bullet glyph + count on top
        var band = UIKit.Img("Ammo", s.background.transform, null, UIKit.Css(new Color(0f, 0f, 0f, 0.42f)));
        UIKit.Place(band.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 20f * K));
        band.rectTransform.anchorMin = new Vector2(0f, 0f);
        band.rectTransform.anchorMax = new Vector2(1f, 0f);
        s.ammoFillImage = UIKit.Img("Fill", band.transform, null, s.fillNormal);
        s.ammoFill = s.ammoFillImage.rectTransform;
        UIKit.SetFill(s.ammoFill, 1f);
        var count = UIKit.Rect("Count", band.transform);
        UIKit.Stretch(count);
        var hl = count.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.childAlignment = TextAnchor.MiddleCenter;
        hl.spacing = 4f * K;
        hl.childControlWidth = true;
        hl.childControlHeight = false;
        hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        s.bullet = UIKit.Img("Bullet", count, th.bullet, Color.white);
        s.bullet.preserveAspect = true;
        s.bullet.rectTransform.sizeDelta = Vector2.one * 10f * K;
        var le = s.bullet.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = 10f * K;
        s.ammoText = UIKit.Txt("Value", count, "6", 13f, Color.white, TextAlignmentOptions.Midline, UIKit.Style.Shadow);
        s.ammoText.rectTransform.sizeDelta = new Vector2(30f * K, 20f * K);

        // reloading: darker, cyan ring filling around the seconds left
        var rel = UIKit.Rect("Reload", s.background.transform);
        UIKit.Stretch(rel, 0f, 20f * K, 0f, 0f);
        var dim = UIKit.Img("Dim", rel, null, UIKit.Css(new Color(4 / 255f, 8 / 255f, 18 / 255f, 0.5f)));
        UIKit.Stretch(dim.rectTransform);
        var ringBg = UIKit.Img("Ring Back", s.background.transform, th.circleRing, UIKit.Css(new Color(1f, 1f, 1f, 0.2f)));
        ringBg.rectTransform.SetParent(rel, false);
        UIKit.Place(ringBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -7f) * K, Vector2.one * 40f * K);
        s.reloadRing = UIKit.Img("Ring", rel, th.circleRing, UIKit.Cyan);
        UIKit.Place(s.reloadRing.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -7f) * K, Vector2.one * 40f * K);
        s.reloadRing.type = Image.Type.Filled;
        s.reloadRing.fillMethod = Image.FillMethod.Radial360;
        s.reloadRing.fillOrigin = (int)Image.Origin360.Top;
        s.reloadRing.fillClockwise = true;
        s.reloadRing.fillAmount = 0.64f;
        var inner = UIKit.Img("Inner", rel, th.circle, UIKit.Ink);
        UIKit.Place(inner.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -11f) * K, Vector2.one * 32f * K);
        s.reloadText = UIKit.Txt("Seconds", inner.transform, "2.0", 13f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Plain);
        UIKit.Stretch(s.reloadText.rectTransform);
        s.reloadGroup = rel.gameObject;
        rel.gameObject.SetActive(false);

        // empty slot: a faint gun and EMPTY
        var empty = UIKit.Rect("Empty", s.background.transform);
        UIKit.Stretch(empty);
        var gun = UIKit.Icon("Gun", empty, th.emptyGun);
        gun.color = UIKit.Css(new Color(1f, 1f, 1f, 0.3f));
        UIKit.Place(gun.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(17f, -17f) * K, Vector2.one * 34f * K);
        var el = UIKit.Txt("Label", empty, "EMPTY", 11f, UIKit.Css(new Color(234 / 255f, 246 / 255f, 1f, 0.45f)), TextAlignmentOptions.Center, UIKit.Style.Plain);
        el.characterSpacing = 6f;
        UIKit.Place(el.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f * K), new Vector2(72f * K, 16f * K));
        s.emptyGroup = empty.gameObject;
        empty.gameObject.SetActive(false);

        s.border = UIKit.Img("Border", body, th.ring10, s.lineNormal);
        UIKit.Stretch(s.border.rectTransform);
        return s;
    }

    // ================================================================== tool info popup

    static void BuildToolInfo(Transform mobile, MobileHUD hud)
    {
        var rootT = mobile.Find("ToolInfo");
        RectTransform root = rootT != null ? (RectTransform)rootT : UIKit.Rect("ToolInfo", mobile);
        UIKit.Stretch(root);
        var info = root.GetComponent<ToolInfoPopup>();
        if (info == null) info = root.gameObject.AddComponent<ToolInfoPopup>();
        for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);

        info.backdrop = Backdrop(root, UIKit.Css(new Color(0f, 0f, 0f, 0.42f)), out _);
        var p = UIKit.Rect("Panel", root);
        UIKit.Place(p, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(350f, 500f) * K);
        Glass(p);
        info.panel = p;

        info.titleText = UIKit.Txt("Title", p, "SHOVEL", 28f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Outline);
        P(info.titleText.rectTransform, 0f, 16f, 350f, 34f);
        info.closeButton = CloseButton(p);

        // tool card + level + description
        var cardRt = UIKit.Rect("Card", p);
        P(cardRt, 20f, 74f, 92f, 100f);
        SolidCard(cardRt, out _, out var sel);
        sel.SetActive(true);
        info.icon = UIKit.Icon("Icon", cardRt, null);
        UIKit.Place(info.icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(9f, 24f) * K, Vector2.one * 112f * K);

        info.levelText = UIKit.Txt("Level", p, "LVL 2", 26f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        P(info.levelText.rectTransform, 128f, 84f, 70f, 32f);
        info.pips = new Image[5];
        for (int i = 0; i < 5; i++)
        {
            var back = UIKit.Img("Pip " + (i + 1), p, th.round3, UIKit.Ink);
            P(back.rectTransform, 200f + i * 19.8f, 94f, 16.8f, 12f);
            var f = UIKit.Img("Fill", back.transform, th.round3, UIKit.PipOn);
            UIKit.Stretch(f.rectTransform, 1.5f * K);
            info.pips[i] = f;
        }
        info.pipOn = UIKit.PipOn;
        info.pipOff = UIKit.PipOff;
        info.descText = UIKit.Txt("Description", p, "", 14f, UIKit.Muted, TextAlignmentOptions.TopLeft, UIKit.Style.Body);
        info.descText.textWrappingMode = TextWrappingModes.Normal;
        P(info.descText.rectTransform, 128f, 124f, 202f, 44f);

        // NEXT LEVEL pill
        var pill = UIKit.Panel("Pill", p, th.round9, UIKit.Hex("0e1a31"), th.ring9, UIKit.Hex("c9d6ea"));
        UIKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -188f * K), new Vector2(190f, 26f) * K);
        info.pillText = UIKit.Txt("Text", pill.transform, "NEXT LEVEL · LVL 3", 12.5f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Body);
        info.pillText.fontStyle = FontStyles.Bold;
        info.pillText.characterSpacing = 6f;
        UIKit.Stretch(info.pillText.rectTransform);

        // stat rows: label .... now > next
        int n = 3;
        info.statLabels = new TMP_Text[n];
        info.statNow = new TMP_Text[n];
        info.statNext = new TMP_Text[n];
        info.statArrows = new GameObject[n];
        info.statValues = new TMP_Text[n];
        for (int i = 0; i < n; i++)
        {
            var row = UIKit.Rect("Stat " + (i + 1), p);
            P(row, 20f, 220f + i * 32f, 310f, 32f);
            info.statLabels[i] = UIKit.Txt("Label", row, "Bite", 14f, UIKit.Muted, TextAlignmentOptions.MidlineLeft, UIKit.Style.Body);
            UIKit.Stretch(info.statLabels[i].rectTransform);
            info.statNext[i] = UIKit.Txt("Next", row, "1.6", 18f, UIKit.Good, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
            UIKit.Place(info.statNext[i].rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(40f, 30f) * K);
            var arrow = UIKit.Icon("Arrow", row, th.statArrow);
            UIKit.Place(arrow.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-48f * K, 0f), new Vector2(20f, 13f) * K);
            info.statArrows[i] = arrow.gameObject;
            info.statNow[i] = UIKit.Txt("Now", row, "1.3", 18f, Color.white, TextAlignmentOptions.MidlineRight, UIKit.Style.Outline);
            UIKit.Place(info.statNow[i].rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-76f * K, 0f), new Vector2(80f, 30f) * K);
            info.statValues[i] = info.statNow[i];
            if (i < n - 1)
            {
                var line = UIKit.Img("Divider", row, null, UIKit.Css(new Color(1f, 1f, 1f, 0.08f)));
                UIKit.Place(line.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 1f * K));
                line.rectTransform.anchorMin = new Vector2(0f, 0f);
                line.rectTransform.anchorMax = new Vector2(1f, 0f);
            }
        }

        // cost
        var cost = UIKit.Rect("Cost", p);
        P(cost, 20f, 330f, 310f, 40f);
        var cl = UIKit.Txt("Label", cost, "Cost", 14f, UIKit.Muted, TextAlignmentOptions.MidlineLeft, UIKit.Style.Body);
        UIKit.Stretch(cl.rectTransform);
        var chips = UIKit.Rect("Chips", cost);
        UIKit.Stretch(chips);
        var hl = chips.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.childAlignment = TextAnchor.MiddleRight;
        hl.spacing = 8f * K;
        hl.childControlWidth = hl.childControlHeight = false;
        hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        var sandIcon = Find("Icon_Sand", "Assets/UI/Mobile");
        info.sandChip = Chip(chips, "Sand Cost", sandIcon, 40f, 32f, 18f, out info.sandText);
        info.stoneChip = Chip(chips, "Stone Cost", th.stone, 40f, 32f, 18f, out info.stoneText);
        info.costRow = cost.gameObject;

        info.hintText = UIKit.Txt("Hint", p, "Upgrade at the DIG SHOP", 14f, UIKit.Soft, TextAlignmentOptions.Center, UIKit.Style.Body);
        P(info.hintText.rectTransform, 0f, 382f, 350f, 24f);

        info.okButton = UIKit.Btn("OK", p, th.btnBlue, "OK", 22f, out _);
        SliceButton(info.okButton.GetComponent<Image>());
        UIKit.Place((RectTransform)info.okButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f * K), new Vector2(160f, 50f) * K);

        info.nextText = null;
        root.gameObject.SetActive(false);
        hud.toolInfo = info;
        EditorUtility.SetDirty(info);
    }

    // ================================================================== info popup (DANGER!)

    static void BuildInfoPopup(Transform canvas)
    {
        var rootT = canvas.Find("InfoPopup");
        if (rootT == null) return;
        var root = (RectTransform)rootT;
        var ip = root.GetComponent<InfoPopup>();
        if (ip == null) return;
        for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);

        var back = UIKit.Img("Backdrop", root, null, UIKit.Css(new Color(0f, 0f, 0f, 0.42f)), true);   // swallows taps under the popup
        UIKit.Stretch(back.rectTransform);
        ip.backdrop = back.gameObject;
        ip.backdropImage = back;

        ip.vignette = UIKit.Img("Red Edge", root, th.vignette, new Color(1f, 0.16f, 0.24f, 0.42f));
        ip.vignette.type = Image.Type.Sliced;
        ip.vignette.pixelsPerUnitMultiplier = 0.7f;   // ~180 units of red at the edges
        UIKit.Stretch(ip.vignette.rectTransform);
        ip.vignette.gameObject.SetActive(false);

        var band = UIKit.Img("Warning Band", root, th.bandFade, UIKit.Css(new Color(1f, 0.29f, 0.37f, 0.85f)));
        band.type = Image.Type.Simple;
        band.rectTransform.anchorMin = new Vector2(0f, 1f);
        band.rectTransform.anchorMax = new Vector2(1f, 1f);
        band.rectTransform.pivot = new Vector2(0.5f, 1f);
        band.rectTransform.anchoredPosition = new Vector2(0f, -46f * K);
        band.rectTransform.sizeDelta = new Vector2(0f, 34f * K);
        var bt = UIKit.Txt("Text", band.transform, "<i>WARNING!!</i>      <i>WARNING!!</i>      <i>WARNING!!</i>", 19f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Outline);
        UIKit.Stretch(bt.rectTransform);
        ip.warningBand = band.gameObject.AddComponent<CanvasGroup>();
        band.gameObject.SetActive(false);

        var p = UIKit.Rect("Panel", root);
        UIKit.Place(p, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -4f * K), new Vector2(350f, 440f) * K);
        ip.panelLine = Glass(p);
        ip.panel = p;

        ip.title = UIKit.Txt("Title", p, "DANGER!", 28f, UIKit.Hex("ff6b7a"), TextAlignmentOptions.Center, UIKit.Style.Outline);
        P(ip.title.rectTransform, 0f, 16f, 350f, 34f);
        ip.closeButton = CloseButton(p);
        ip.pausedLabel = UIKit.Txt("Paused", p, "GAME PAUSED", 11f, UIKit.Hex("ff9aa6"), TextAlignmentOptions.Center, UIKit.Style.Body);
        ip.pausedLabel.fontStyle = FontStyles.Bold;
        ip.pausedLabel.characterSpacing = 20f;
        P(ip.pausedLabel.rectTransform, 0f, 52f, 350f, 16f);

        ip.glow = UIKit.Img("Glow", p, th.softDot, UIKit.Css(new Color(1f, 0.29f, 0.37f, 0.55f)));
        ip.glow.type = Image.Type.Simple;
        UIKit.Place(ip.glow.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f * K), new Vector2(200f, 175f) * K);
        ip.icon = UIKit.Icon("Picture", p, null);
        UIKit.Place(ip.icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -81f * K), new Vector2(132f, 148f) * K);

        ip.headline = UIKit.Txt("Headline", p, "SCORPION AHEAD", 24f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Outline);
        P(ip.headline.rectTransform, 0f, 244f, 350f, 30f);
        ip.body = UIKit.Txt("Body", p, "", 15f, UIKit.Hex("e7c9ce"), TextAlignmentOptions.Top, UIKit.Style.Body);
        ip.body.textWrappingMode = TextWrappingModes.Normal;
        P(ip.body.rectTransform, 20f, 288f, 310f, 64f);

        ip.button = UIKit.Btn("Button", p, th.btnOrange, "OK", 24f, out var label);
        SliceButton(ip.button.GetComponent<Image>());
        UIKit.Place((RectTransform)ip.button.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f * K), new Vector2(200f, 54f) * K);
        ip.buttonLabel = label;
        ip.buttonImage = ip.button.GetComponent<Image>();
        ip.orangeButton = th.btnOrange;
        ip.blueButton = th.btnBlue;
        ip.header = null;

        back.gameObject.SetActive(false);
        p.gameObject.SetActive(false);
        EditorUtility.SetDirty(ip);
    }

    // ================================================================== outpost panel

    /// The V4 outpost panel (also used by Tools > AutoMars > Outposts > Rebuild Popup Only).
    public static void BuildOutpostPanel(Transform safe)
    {
        if (th == null) th = AssetDatabase.LoadAssetAtPath<UIKitTheme>(ThemePath);
        if (th == null) return;
        var rootT = safe.Find("OutpostPanel");
        RectTransform root = rootT != null ? (RectTransform)rootT : UIKit.Rect("OutpostPanel", safe);
        UIKit.Stretch(root);
        var op = root.GetComponent<OutpostPanel>();
        if (op == null) op = root.gameObject.AddComponent<OutpostPanel>();
        for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
        var weapons = safe.Find("Weapons");
        if (weapons != null) root.SetSiblingIndex(weapons.GetSiblingIndex() + 1);

        var p = UIKit.Rect("Panel", root);
        // bottom of the screen, 38 px over the safe area's bottom; grows upwards with its content
        UIKit.Place(p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, (SafeBottom - 772f) * K), new Vector2(370f, 186f) * K);
        Glass(p);
        op.panel = p;

        // header: icon, name, state tag
        var hi = UIKit.Icon("Icon", p, th.building, 2f, UIKit.Ink);
        P(hi.rectTransform, 14f, 13f, 18f, 18f);
        op.titleText = UIKit.Txt("Title", p, "DIG SHOP", 19f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        P(op.titleText.rectTransform, 40f, 11f, 230f, 22f);
        op.stateTag = UIKit.Img("Tag", p, th.tagSky, Color.white);
        SliceTo(op.stateTag, 8f * K);
        UIKit.Place(op.stateTag.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -12f) * K, new Vector2(60f, 20f) * K);
        op.stateTagText = UIKit.Txt("Text", op.stateTag.transform, "BUILT", 12f, Color.white, TextAlignmentOptions.Center, UIKit.Style.Plain);
        op.stateTagText.characterSpacing = 5f;
        UIKit.Stretch(op.stateTagText.rectTransform, 8f * K, 0f, 20f * K, 0f);
        op.tagRed = th.tagRed;
        op.tagOrange = th.tagOrange;
        op.tagSky = th.tagSky;

        // ruin: what it is for
        var ruin = UIKit.Rect("Ruin", p);
        P(ruin, 14f, 42f, 342f, 18f);
        op.purposeText = UIKit.Txt("Purpose", ruin, "", 14f, UIKit.Muted, TextAlignmentOptions.MidlineLeft, UIKit.Style.Body);
        UIKit.Stretch(op.purposeText.rectTransform);
        op.ruinGroup = ruin.gameObject;

        // repairing: bar + seconds, a caption
        var rep = UIKit.Rect("Repairing", p);
        P(rep, 14f, 42f, 342f, 50f);
        var rbar = UIKit.Img("Bar", rep, th.rbar, UIKit.Ink);
        P(rbar.rectTransform, 0f, 2f, 300f, 18f);
        var rtrack = UIKit.Rect("Track", rbar.transform);
        UIKit.Stretch(rtrack, 2f * K);
        var rfill = UIKit.Img("Fill", rtrack, th.pill, UIKit.Hex("f8c23a"));
        op.repairFill = rfill.rectTransform;
        UIKit.SetFill(op.repairFill, 0.4f);
        op.repairSeconds = UIKit.Txt("Seconds", rep, "3 s", 18f, UIKit.Yellow, TextAlignmentOptions.MidlineRight, UIKit.Style.Outline);
        P(op.repairSeconds.rectTransform, 300f, 0f, 42f, 22f);
        var cap = UIKit.Txt("Caption", rep, "Scaffolding goes up, the blueprint builds itself.", 12.5f, UIKit.Hex("8094b0"), TextAlignmentOptions.MidlineLeft, UIKit.Style.Body);
        P(cap.rectTransform, 0f, 32f, 342f, 16f);
        op.repairGroup = rep.gameObject;

        // outpost: tool card, LVL 1 > LVL 2, stats on the right
        var offer = UIKit.Rect("Offer", p);
        P(offer, 14f, 42f, 342f, 68f);
        var card = UIKit.Rect("Card", offer);
        P(card, 0f, 6f, 56f, 62f);
        SolidCard(card, out _, out _);
        op.icon = UIKit.Icon("Icon", card, null);
        UIKit.Place(op.icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(5f, 13f) * K, Vector2.one * 60f * K);
        op.subjectText = UIKit.Txt("Subject", offer, "SHOVEL", 18f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        P(op.subjectText.rectTransform, 68f, 14f, 170f, 22f);
        var levels = UIKit.Rect("Levels", offer);
        P(levels, 68f, 38f, 130f, 20f);
        var lh = levels.gameObject.AddComponent<HorizontalLayoutGroup>();
        lh.childAlignment = TextAnchor.MiddleLeft;
        lh.spacing = 6f * K;
        lh.childControlWidth = true;
        lh.childControlHeight = false;
        lh.childForceExpandWidth = lh.childForceExpandHeight = false;
        op.fromLevelText = UIKit.Txt("From", levels, "LVL 1", 16f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        op.fromLevelText.rectTransform.sizeDelta = new Vector2(10f, 20f * K);
        var la = UIKit.Icon("Arrow", levels, th.statArrow);
        la.rectTransform.sizeDelta = new Vector2(18f, 12f) * K;
        la.gameObject.AddComponent<LayoutElement>().preferredWidth = 18f * K;
        op.levelArrow = la.gameObject;
        op.toLevelText = UIKit.Txt("To", levels, "LVL 2", 16f, UIKit.Good, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        op.toLevelText.rectTransform.sizeDelta = new Vector2(10f, 20f * K);

        int n = 3;
        op.statRows = new GameObject[n];
        op.statLabels = new TMP_Text[n];
        op.statNow = new TMP_Text[n];
        op.statNext = new TMP_Text[n];
        op.statArrows = new GameObject[n];
        for (int i = 0; i < n; i++)
        {
            var row = UIKit.Rect("Stat " + (i + 1), offer);
            P(row, 162f, 8f + i * 20f, 180f, 18f);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleRight;
            h.spacing = 6f * K;
            h.childControlWidth = true;
            h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            op.statLabels[i] = UIKit.Txt("Label", row, "Bite", 12.5f, UIKit.Muted, TextAlignmentOptions.MidlineRight, UIKit.Style.Body);
            op.statNow[i] = UIKit.Txt("Now", row, "1.0", 14f, Color.white, TextAlignmentOptions.MidlineRight, UIKit.Style.Outline);
            var ar = UIKit.Icon("Arrow", row, th.statArrow);
            ar.rectTransform.sizeDelta = new Vector2(14f, 9f) * K;
            ar.gameObject.AddComponent<LayoutElement>().preferredWidth = 14f * K;
            op.statArrows[i] = ar.gameObject;
            op.statNext[i] = UIKit.Txt("Next", row, "1.3", 14f, UIKit.Good, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
            foreach (var t in new[] { op.statLabels[i], op.statNow[i], op.statNext[i] }) t.rectTransform.sizeDelta = new Vector2(10f, 18f * K);
            op.statRows[i] = row.gameObject;
        }
        op.offerGroup = offer.gameObject;

        // keeper away
        var away = UIKit.Rect("Keeper Away", p);
        P(away, 14f, 42f, 342f, 26f);
        var hex = UIKit.Img("Badge", away, th.hex, UIKit.Hex("ff8f2e"));
        hex.type = Image.Type.Simple;
        P(hex.rectTransform, 0f, 0f, 30f, 26f);
        var ex = UIKit.Icon("Mark", hex.transform, th.exclaim);
        UIKit.Place(ex.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * 13f * K);
        op.awayText = UIKit.Txt("Text", away, "", 14f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Body);
        P(op.awayText.rectTransform, 40f, 0f, 302f, 26f);
        op.awayGroup = away.gameObject;

        // the bottom row: cost chips and the button
        var act = UIKit.Rect("Action", p);
        act.anchorMin = new Vector2(0f, 0f);
        act.anchorMax = new Vector2(1f, 0f);
        act.pivot = new Vector2(0.5f, 0f);
        act.offsetMin = new Vector2(14f * K, 14f * K);
        act.offsetMax = new Vector2(-14f * K, (14f + 52f) * K);
        op.actionRow = act.gameObject;
        var sandIcon = Find("Icon_Sand", "Assets/UI/Mobile");
        op.sandChip = Chip(act, "Sand Cost", sandIcon, 40f, 32f, 18f, out op.sandText);
        op.stoneChip = Chip(act, "Stone Cost", th.stone, 40f, 32f, 18f, out op.stoneText);
        foreach (var c in new[] { op.sandChip, op.stoneChip })
        {
            var r = (RectTransform)c.transform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = Vector2.zero;
        }
        op.button = UIKit.Btn("Button", act, th.btnGreen, "REPAIR", 22f, out var label);
        SliceButton(op.button.GetComponent<Image>());
        UIKit.Stretch((RectTransform)op.button.transform);
        op.buttonImage = op.button.GetComponent<Image>();
        op.buttonLabel = label;
        op.canSprite = th.btnGreen;
        op.cantSprite = th.btnGray;
        if (op.coinIcon == null) op.coinIcon = th.coin;
        if (op.playerIcon == null) op.playerIcon = Find("Icon_SuitHelmet", "Assets/UI/Mobile");
        if (op.weaponIcon == null)
            foreach (var w in WeaponDef.LoadAll())
                if (w != null && w.name == "Weapon_Pistol") { op.weaponIcon = w.icon; break; }

        op.header = null;
        op.headlineText = null;
        op.levelText = null;
        op.lines = new TMP_Text[0];
        p.gameObject.SetActive(false);
        EditorUtility.SetDirty(op);
    }

    // ================================================================== base popup

    [MenuItem("Tools/AutoMars/UI Kit/Base Popup in the Kit Look", priority = 40)]
    public static void BuildBasePopupMenu()
    {
        var bp = Object.FindFirstObjectByType<BaseUpgradePanel>(FindObjectsInactive.Include);
        if (bp == null) { Debug.LogError("[UI Kit] no BaseUpgradePanel in this scene"); return; }
        BuildBasePopup(bp);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(bp.gameObject.scene);
    }

    /// The popup at the base (longer pipe for bricks) in the look and at the place of the shop popups.
    public static void BuildBasePopup(BaseUpgradePanel bp)
    {
        if (th == null) th = AssetDatabase.LoadAssetAtPath<UIKitTheme>(ThemePath);
        if (th == null) return;
        var root = (RectTransform)bp.transform;
        UIKit.Stretch(root);
        for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
        var shops = root.parent != null ? root.parent.Find("OutpostPanel") : null;
        if (shops != null) root.SetSiblingIndex(shops.GetSiblingIndex() + 1);

        var p = UIKit.Rect("Panel", root);
        UIKit.Place(p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, (SafeBottom - 772f) * K), new Vector2(370f, 186f) * K);
        Glass(p);
        bp.panel = p;

        var hi = UIKit.Icon("Icon", p, th.building, 2f, UIKit.Ink);
        P(hi.rectTransform, 14f, 13f, 18f, 18f);
        bp.titleText = UIKit.Txt("Title", p, "BASE", 19f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        P(bp.titleText.rectTransform, 40f, 11f, 230f, 22f);
        bp.stateTag = UIKit.Img("Tag", p, th.tagSky, Color.white);
        SliceTo(bp.stateTag, 8f * K);
        UIKit.Place(bp.stateTag.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -12f) * K, new Vector2(60f, 20f) * K);
        bp.stateTagText = UIKit.Txt("Text", bp.stateTag.transform, "LVL 1", 12f, UIKit.Hex("06233f"), TextAlignmentOptions.Center, UIKit.Style.Plain);
        bp.stateTagText.characterSpacing = 5f;
        UIKit.Stretch(bp.stateTagText.rectTransform, 8f * K, 0f, 20f * K, 0f);

        var offer = UIKit.Rect("Offer", p);
        P(offer, 14f, 42f, 342f, 68f);
        var card = UIKit.Rect("Card", offer);
        P(card, 0f, 6f, 56f, 62f);
        SolidCard(card, out _, out _);
        bp.icon = UIKit.Icon("Icon", card, bp.baseIcon);
        UIKit.Place(bp.icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-1f, 8f) * K, Vector2.one * 60f * K);
        bp.subjectText = UIKit.Txt("Subject", offer, "LONGER PIPE", 18f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        P(bp.subjectText.rectTransform, 68f, 14f, 170f, 22f);
        var levels = UIKit.Rect("Levels", offer);
        P(levels, 68f, 38f, 130f, 20f);
        var lh = levels.gameObject.AddComponent<HorizontalLayoutGroup>();
        lh.childAlignment = TextAnchor.MiddleLeft;
        lh.spacing = 6f * K;
        lh.childControlWidth = true;
        lh.childControlHeight = false;
        lh.childForceExpandWidth = lh.childForceExpandHeight = false;
        bp.fromLevelText = UIKit.Txt("From", levels, "LVL 1", 16f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        bp.fromLevelText.rectTransform.sizeDelta = new Vector2(10f, 20f * K);
        var la = UIKit.Icon("Arrow", levels, th.statArrow);
        la.rectTransform.sizeDelta = new Vector2(18f, 12f) * K;
        la.gameObject.AddComponent<LayoutElement>().preferredWidth = 18f * K;
        bp.levelArrow = la.gameObject;
        bp.toLevelText = UIKit.Txt("To", levels, "LVL 2", 16f, UIKit.Good, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        bp.toLevelText.rectTransform.sizeDelta = new Vector2(10f, 20f * K);

        const int n = 2;
        bp.statRows = new GameObject[n];
        bp.statLabels = new TMP_Text[n];
        bp.statNow = new TMP_Text[n];
        bp.statNext = new TMP_Text[n];
        bp.statArrows = new GameObject[n];
        for (int i = 0; i < n; i++)
        {
            var row = UIKit.Rect("Stat " + (i + 1), offer);
            P(row, 162f, 16f + i * 22f, 180f, 18f);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleRight;
            h.spacing = 6f * K;
            h.childControlWidth = true;
            h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            bp.statLabels[i] = UIKit.Txt("Label", row, "PIPE", 12.5f, UIKit.Muted, TextAlignmentOptions.MidlineRight, UIKit.Style.Body);
            bp.statNow[i] = UIKit.Txt("Now", row, "12 m", 14f, Color.white, TextAlignmentOptions.MidlineRight, UIKit.Style.Outline);
            var ar = UIKit.Icon("Arrow", row, th.statArrow);
            ar.rectTransform.sizeDelta = new Vector2(14f, 9f) * K;
            ar.gameObject.AddComponent<LayoutElement>().preferredWidth = 14f * K;
            bp.statArrows[i] = ar.gameObject;
            bp.statNext[i] = UIKit.Txt("Next", row, "16 m", 14f, UIKit.Good, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
            foreach (var t in new[] { bp.statLabels[i], bp.statNow[i], bp.statNext[i] }) t.rectTransform.sizeDelta = new Vector2(10f, 18f * K);
            bp.statRows[i] = row.gameObject;
        }

        var act = UIKit.Rect("Action", p);
        act.anchorMin = new Vector2(0f, 0f);
        act.anchorMax = new Vector2(1f, 0f);
        act.pivot = new Vector2(0.5f, 0f);
        act.offsetMin = new Vector2(14f * K, 14f * K);
        act.offsetMax = new Vector2(-14f * K, (14f + 52f) * K);
        bp.costChip = Chip(act, "Brick Cost", th.brick != null ? th.brick : bp.brickIcon, 40f, 32f, 18f, out bp.costText);
        bp.costIcon = null;
        var cr = (RectTransform)bp.costChip.transform;
        cr.anchorMin = cr.anchorMax = new Vector2(0f, 0.5f);
        cr.pivot = new Vector2(0f, 0.5f);
        cr.anchoredPosition = Vector2.zero;
        bp.button = UIKit.Btn("Button", act, th.btnGreen, "UPGRADE", 22f, out var label);
        SliceButton(bp.button.GetComponent<Image>());
        UIKit.Stretch((RectTransform)bp.button.transform);
        bp.buttonImage = bp.button.GetComponent<Image>();
        bp.buttonLabel = label;
        bp.canSprite = th.btnGreen;
        bp.cantSprite = th.btnGray;
        bp.header = null; bp.headlineText = null; bp.levelText = null; bp.lines = new TMP_Text[0];
        p.gameObject.SetActive(false);
        EditorUtility.SetDirty(bp);
    }

    // ================================================================== ship popup

    [MenuItem("Tools/AutoMars/UI Kit/Ship Popup in the Kit Look", priority = 41)]
    public static void BuildShipPopupMenu()
    {
        var sp = Object.FindFirstObjectByType<ShipPanel>(FindObjectsInactive.Include);
        if (sp == null) { Debug.LogError("[UI Kit] no ShipPanel in this scene"); return; }
        BuildShipPopup(sp);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(sp.gameObject.scene);
    }

    /// The popup at the wreck, the first one of the game, in the look and at the place of the shop popups.
    public static void BuildShipPopup(ShipPanel sp)
    {
        if (th == null) th = AssetDatabase.LoadAssetAtPath<UIKitTheme>(ThemePath);
        if (th == null) return;
        var root = (RectTransform)sp.transform;
        UIKit.Stretch(root);
        for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);

        var p = UIKit.Rect("Panel", root);
        UIKit.Place(p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, (SafeBottom - 772f) * K), new Vector2(370f, 186f) * K);
        Glass(p);
        sp.panel = p;

        var hi = UIKit.Icon("Mark", p, th.rocket, 2f, UIKit.Ink);
        P(hi.rectTransform, 14f, 13f, 18f, 18f);
        sp.titleText = UIKit.Txt("Title", p, "YOUR SHIP", 19f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        P(sp.titleText.rectTransform, 40f, 11f, 230f, 22f);

        var card = UIKit.Rect("Card", p);
        P(card, 14f, 44f, 64f, 64f);
        SolidCard(card, out _, out _);
        var wreck = Find("Icon_ShipWreck", "Assets/UI/Mobile");
        sp.icon = UIKit.Icon("Icon", card, wreck);
        UIKit.Place(sp.icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-2f, 6f) * K, Vector2.one * 69f * K);
        sp.crystalIcon = wreck;

        sp.headlineText = UIKit.Txt("Headline", p, "It will never fly again.", 19f, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        P(sp.headlineText.rectTransform, 92f, 50f, 268f, 24f);
        sp.headlineText.enableAutoSizing = true;
        sp.headlineText.fontSizeMax = 19f * K;
        sp.headlineText.fontSizeMin = 13f * K;
        sp.lines = new TMP_Text[1];
        sp.lines[0] = UIKit.Txt("Line 1", p, "Find another way out of here.", 14.5f, UIKit.Soft, TextAlignmentOptions.TopLeft, UIKit.Style.Body);
        P(sp.lines[0].rectTransform, 92f, 78f, 264f, 34f);

        var act = UIKit.Rect("Action", p);
        act.anchorMin = new Vector2(0f, 0f);
        act.anchorMax = new Vector2(1f, 0f);
        act.pivot = new Vector2(0.5f, 0f);
        act.offsetMin = new Vector2(92f * K, 14f * K);
        act.offsetMax = new Vector2(-92f * K, (14f + 48f) * K);
        sp.button = UIKit.Btn("Button", act, th.btnGreen, "OK", 22f, out var label);
        SliceButton(sp.button.GetComponent<Image>());
        UIKit.Stretch((RectTransform)sp.button.transform);
        sp.buttonImage = sp.button.GetComponent<Image>();
        sp.buttonLabel = label;
        sp.canSprite = th.btnGreen;
        sp.cantSprite = th.btnGray;
        sp.header = null; sp.levelText = null; sp.crystalChip = null; sp.crystalText = null; sp.crystalChipIcon = null;
        p.gameObject.SetActive(false);
        EditorUtility.SetDirty(sp);
    }

    // ================================================================== hand, joystick

    static void StyleHand(Transform canvas)
    {
        var hand = canvas.GetComponentInChildren<TutorialHand>(true);
        if (hand == null) return;
        hand.font = th.lilita;
        hand.fontMaterial = th.lilitaOutlineBig;
        hand.labelSize = 22f * K;
        hand.touchSprite = th.tutorialCircle;
        hand.touchSize = 90f * K;
        hand.handSize = 64f * K;
        var s = Find("Tutorial hand", "DawnOfPlay");
        if (s != null) hand.hand = s;
        EditorUtility.SetDirty(hand);
    }

    static void StyleJoystick(Transform canvas)
    {
        var joy = canvas.Find("Floating Joystick");
        if (joy == null) return;
        var bg = joy.Find("Background");
        var knob = bg != null ? bg.Find("Handle") : null;
        if (bg != null && th.joystickRing != null)
        {
            var img = bg.GetComponent<Image>();
            img.sprite = th.joystickRing;
            img.type = Image.Type.Simple;
            img.color = new Color(1f, 1f, 1f, 0.8f);
            EditorUtility.SetDirty(img);
        }
        if (knob != null && th.joystickKnob != null)
        {
            var img = knob.GetComponent<Image>();
            img.sprite = th.joystickKnob;
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            img.color = Color.white;
            EditorUtility.SetDirty(img);
        }
    }

    // ================================================================== small pieces

    /// Design rect (x, y from the top-left of the parent, in design px). In the safe area the top row is measured
    /// from the design's safe top.
    static void P(RectTransform r, float x, float y, float w, float h)
    {
        bool inSafe = r.parent != null && r.parent.name == "SafeArea";
        UIKit.TopLeft(r, x * K, (inSafe ? y - SafeTop : y) * K, w * K, h * K);
    }

    static void Kill(Transform parent, string name)
    {
        var t = parent.Find(name);
        while (t != null)
        {
            Object.DestroyImmediate(t.gameObject);
            t = parent.Find(name);
        }
    }

    /// Light popup panel: navy-black 80 %, a hairline border, radius 16. Returns the border line.
    static Image Glass(RectTransform p)
    {
        var bg = UIKit.Img("Bg", p, th.round16, UIKit.GlassBg, true);   // swallows taps on the panel
        UIKit.Stretch(bg.rectTransform);
        var line = UIKit.Img("Line", p, th.ring16, UIKit.GlassLine);
        UIKit.Stretch(line.rectTransform);
        return line;
    }

    static Button Backdrop(RectTransform root, Color c, out Image img)
    {
        img = UIKit.Img("Backdrop", root, null, c, true);
        UIKit.Stretch(img.rectTransform);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.transition = Selectable.Transition.None;
        return b;
    }

    /// Round see-through close button, top right of a popup.
    static Button CloseButton(RectTransform p)
    {
        var c = UIKit.Img("Close", p, th.circle, UIKit.Css(new Color(1f, 1f, 1f, 0.12f)), true);
        c.type = Image.Type.Simple;
        UIKit.Place(c.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -10f) * K, Vector2.one * 36f * K);
        var x = UIKit.Img("X", c.transform, th.closeX, Color.white);
        x.type = Image.Type.Simple;
        UIKit.Place(x.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * 14f * K);
        var b = c.gameObject.AddComponent<Button>();
        b.targetGraphic = c;
        return b;
    }

    /// Cost chip: dark rounded box, icon, "have / need" (the code sizes it to its text).
    static GameObject Chip(Transform parent, string name, Sprite icon, float h, float iconPx, float textPx, out TMP_Text text)
    {
        var bg = UIKit.Img(name, parent, th.round8, UIKit.ChipBg);
        bg.rectTransform.sizeDelta = new Vector2(110f, h) * K;
        var ic = UIKit.Icon("Icon", bg.transform, icon, 1.5f);
        UIKit.Place(ic.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f * K, 0f), Vector2.one * iconPx * K);
        var t = UIKit.Txt("Value", bg.transform, "0 / 0", textPx, Color.white, TextAlignmentOptions.MidlineLeft, UIKit.Style.Outline);
        UIKit.Stretch(t.rectTransform, (8f + iconPx) * K, 0f, 11f * K, 0f);
        text = t;
        return bg.gameObject;
    }

    /// The pack's buttons have big 9-slice borders; scale them so the corners look like the design's.
    static void SliceButton(Image img) => SliceTo(img, 22f * K);

    static void SliceTo(Image img, float leftUnits)
    {
        if (img == null || img.sprite == null || img.sprite.border.x <= 0f) return;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = img.sprite.border.x * 100f / (img.sprite.pixelsPerUnit * leftUnits);
    }

    // ================================================================== font

    const string Chars = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~·×–—‘’“”…•°";

    static TMP_FontAsset MakeLilita()
    {
        string path = FontDir + "/LilitaOne SDF.asset";
        var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (fa != null) return fa;
        var font = AssetDatabase.LoadAssetAtPath<Font>(FontDir + "/LilitaOne-Regular.ttf");
        if (font == null) { Debug.LogError("UI Kit: " + FontDir + "/LilitaOne-Regular.ttf is missing."); return null; }
        // big padding: the design's outline + drop shadow need about 0.3 em around each letter
        fa = TMP_FontAsset.CreateFontAsset(font, 64, 20, GlyphRenderMode.SDFAA, 2048, 1024, AtlasPopulationMode.Dynamic, false);
        fa.name = "LilitaOne SDF";
        AssetDatabase.CreateAsset(fa, path);
        var tex = fa.atlasTextures[0];
        tex.name = "LilitaOne SDF Atlas";
        AssetDatabase.AddObjectToAsset(tex, fa);
        fa.material.name = "LilitaOne SDF Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);
        fa.TryAddCharacters(Chars, out string missing);
        if (!string.IsNullOrEmpty(missing)) Debug.Log("UI Kit: Lilita One has no glyph for: " + missing);
        if (TMP_Settings.defaultFontAsset != null && fa.fallbackFontAssetTable != null && !fa.fallbackFontAssetTable.Contains(TMP_Settings.defaultFontAsset))
            fa.fallbackFontAssetTable.Add(TMP_Settings.defaultFontAsset);
        EditorUtility.SetDirty(tex);
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        return fa;
    }

    static Material FontMat(TMP_FontAsset fa, string name, System.Action<Material> setup)
    {
        string p = FontDir + "/LilitaOne SDF - " + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null)
        {
            m = new Material(fa.material);
            AssetDatabase.CreateAsset(m, p);
        }
        else
        {
            m.shader = fa.material.shader;
            m.CopyPropertiesFromMaterial(fa.material);
            m.shaderKeywords = fa.material.shaderKeywords;
        }
        m.name = "LilitaOne SDF - " + name;
        setup(m);
        var upd = typeof(ShaderUtilities).GetMethod("UpdateShaderRatios", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (upd != null) { try { upd.Invoke(null, new object[] { m }); } catch { } }
        EditorUtility.SetDirty(m);
        return m;
    }

    /// outline = width (0..1 of the SDF padding), drop = underlay offset down, dilate = underlay thickness
    /// (twice the outline, so the drop has the outline's shape).
    static void Effects(Material m, Color outline, float outlineW, float drop, float dilate, float softness, Color? underlay = null)
    {
        // TMP draws the outline across the letter's edge (half inside): grow the face by the same amount so the
        // whole outline sits outside, like the design's text-shadow outline
        m.SetFloat("_FaceDilate", outlineW);
        if (outlineW > 0f)
        {
            m.EnableKeyword("OUTLINE_ON");
            m.SetColor("_OutlineColor", outline);
            m.SetFloat("_OutlineWidth", outlineW);
            m.SetFloat("_OutlineSoftness", 0f);
        }
        else
        {
            m.DisableKeyword("OUTLINE_ON");
            m.SetFloat("_OutlineWidth", 0f);
        }
        m.EnableKeyword("UNDERLAY_ON");
        m.SetColor("_UnderlayColor", underlay ?? outline);
        m.SetFloat("_UnderlayOffsetX", 0f);
        m.SetFloat("_UnderlayOffsetY", -drop);
        m.SetFloat("_UnderlayDilate", dilate);
        m.SetFloat("_UnderlaySoftness", softness);
    }

    // ================================================================== baked shapes

    static readonly Color Clear = new Color(1f, 1f, 1f, 0f);
    delegate Color Px(float x, float y);

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    /// Signed distance to a rounded rectangle (negative inside). Pixel space, y up.
    static float RR(float x, float y, float cx, float cy, float hw, float hh, float r)
    {
        float qx = Mathf.Abs(x - cx) - (hw - r), qy = Mathf.Abs(y - cy) - (hh - r);
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    static bool Disc(float x, float y, float cx, float cy, float r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;

    static bool InPoly(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        return inside;
    }

    /// White rounded rectangle filling the whole texture, 9-sliced (radius r canvas units).
    static Sprite Round(string name, int r)
    {
        int n = 2 * r + 4;
        return Shape(name, n, n, (x, y) => RR(x, y, n * 0.5f, n * 0.5f, n * 0.5f, n * 0.5f, r) <= 0f ? Color.white : Clear, Vector4.one * (r + 1));
    }

    /// The border line of a rounded rectangle (inside its edge, thickness t).
    static Sprite Ring(string name, int r, float t)
    {
        int n = 2 * r + 4;
        return Shape(name, n, n, (x, y) =>
        {
            float d = RR(x, y, n * 0.5f, n * 0.5f, n * 0.5f, n * 0.5f, r);
            return d <= 0f && d >= -t ? Color.white : Clear;
        }, Vector4.one * (r + 1));
    }

    /// Soft glow outside a rounded rectangle (radius r) that reaches `spread` units out. The image's rect is the
    /// element's rect grown by `spread` on every side.
    static Sprite Glow(string name, int r, int spread)
    {
        int n = 2 * (r + spread) + 4;
        float h = n * 0.5f;
        return Shape(name, n, n, (x, y) =>
        {
            float d = RR(x, y, h, h, h - spread, h - spread, r);
            if (d <= 0f) return Clear;
            float a = Mathf.Exp(-(d / (spread * 0.42f)) * (d / (spread * 0.42f)));
            return new Color(1f, 1f, 1f, a);
        }, Vector4.one * (r + spread + 1), 1);
    }

    /// The tool card: navy gradient, 2.5 px dark border, a light line along the inside of the top.
    /// V4: radius 10 design px (28 units); V5: radius 4 (11 units).
    static Sprite SolidCard(string name, int r, Vector4 slice)
    {
        const int w = 96, h = 200;
        const float border = 7f, hi = 5.5f;
        var top = UIKit.Hex("34466e");
        var bottom = UIKit.Hex("212e4d");
        return Shape(name, w, h, (x, y) =>
        {
            float d = RR(x, y, w * 0.5f, h * 0.5f, w * 0.5f, h * 0.5f, r);
            if (d > 0f) return Clear;
            if (d > -border) return UIKit.Ink;
            var c = Color.Lerp(bottom, top, y / h);
            // inset 0 2px 0 rgba(255,255,255,.13): lit where the point a little higher is outside the padding box
            float din = RR(x, y + hi, w * 0.5f, h * 0.5f, w * 0.5f - border, h * 0.5f - border, r - border);
            if (din > 0f) c = Color.Lerp(c, Color.white, 0.13f);
            c.a = 1f;
            return c;
        }, slice);
    }

    /// V5 goal card rim: 2 px dark outline outside a 3 px steel-blue border, radius 9 (design px), hollow inside.
    /// The image is the card's rect grown by 2 design px on every side.
    static Sprite GoalRim()
    {
        const int n = 84;
        float r = 11f * K, ink = 2f * K, blue = 3f * K;
        var steel = UIKit.Hex("3a64a6");
        return Shape("Kit_GoalRim", n, n, (x, y) =>
        {
            float d = RR(x, y, n * 0.5f, n * 0.5f, n * 0.5f, n * 0.5f, r);
            if (d > 0f) return Clear;
            if (d > -ink) return UIKit.Ink;
            if (d > -(ink + blue)) return steel;
            return Clear;
        }, Vector4.one * 38f);
    }

    /// The goal bar's fill: a vertical gradient (light top, dark bottom), radius 3 design px, 10 px tall.
    static Sprite BarFill(string name, Color top, Color bottom)
    {
        const int w = 40, h = 28;
        return Shape(name, w, h, (x, y) =>
        {
            if (RR(x, y, w * 0.5f, h * 0.5f, w * 0.5f, h * 0.5f, 8f) > 0f) return Clear;
            var c = Color.Lerp(bottom, top, y / h);
            c.a = 1f;
            return c;
        }, new Vector4(10, 9, 10, 9));
    }

    /// The green round "upgrade ready" badge with a white arrow.
    static Sprite BadgeUp()
    {
        const int n = 128;
        float k = n / 24f;
        var light = UIKit.Hex("8cf06c");
        var dark = UIKit.Hex("2fae2a");
        // the arrow: M6 1.5 L10.5 7 H7.6 V10.5 H4.4 V7 H1.5 Z in a 12 box, drawn 11 px big in the middle of the 24 px badge
        var pts = new[] { new Vector2(6f, 1.5f), new Vector2(10.5f, 7f), new Vector2(7.6f, 7f), new Vector2(7.6f, 10.5f), new Vector2(4.4f, 10.5f), new Vector2(4.4f, 7f), new Vector2(1.5f, 7f) };
        var poly = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            float px = 6.5f + pts[i].x * 11f / 12f, py = 6.5f + pts[i].y * 11f / 12f;   // badge px, y down
            poly[i] = new Vector2(px * k, n - py * k);
        }
        var c0 = new Vector2(0.35f * n, n - 0.30f * n);
        return Shape("Kit_BadgeUp", n, n, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(n * 0.5f, n * 0.5f));
            if (d > n * 0.5f - 0.5f) return Clear;
            if (d > n * 0.5f - 2f * k) return UIKit.Ink;
            if (InPoly(new Vector2(x, y), poly)) return Color.white;
            float t = Mathf.Clamp01(Vector2.Distance(new Vector2(x, y), c0) / (n * 0.72f));
            return Color.Lerp(light, dark, t);
        }, Vector4.zero);
    }

    static Sprite CloseX()
    {
        const int n = 64;
        float k = n / 14f, w = 1.4f * k;
        var a0 = new Vector2(2.5f, 2.5f) * k; var a1 = new Vector2(11.5f, 11.5f) * k;
        var b0 = new Vector2(11.5f, 2.5f) * k; var b1 = new Vector2(2.5f, 11.5f) * k;
        return Shape("Kit_CloseX", n, n, (x, y) =>
        {
            var p = new Vector2(x, y);
            return SegDist(p, a0, a1) <= w || SegDist(p, b0, b1) <= w ? Color.white : Clear;
        }, Vector4.zero);
    }

    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    /// The speech bubble's tail (fits the chat bubble prefab's Extender: 78 x 56, its top 14 units inside the bubble).
    static Sprite BubbleTail()
    {
        const int w = 78, h = 56;
        const float cx = 39f, top = 7f, tip = 46f, half = 27f, line = 7f;
        float slope = half / (tip - top);
        float inset = line * Mathf.Sqrt(1f + slope * slope);
        return Shape("Kit_BubbleTail", w, h, (x, y) =>
        {
            float v = h - y;   // from the top, down
            float dx = Mathf.Abs(x - cx);
            float hwDark = slope * (tip - v);
            float hwWhite = hwDark - inset;
            if (dx <= hwWhite) return Color.white;
            if (v >= top && dx <= hwDark) return UIKit.Ink;
            return Clear;
        }, Vector4.zero);
    }

    /// Renders a sprite (ss x ss samples per pixel), saves it as a PNG under Assets/UI/Kit/Sprites and imports it
    /// as a 100 px-per-unit sprite (1 px = 1 canvas unit) with the given 9-slice border.
    static Sprite Shape(string name, int w, int h, Px f, Vector4 border, int ss = 4)
    {
        string path = SpriteDir + "/" + name + ".png";
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color[w * h];
        float inv = 1f / (ss * ss);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float r = 0f, g = 0f, b = 0f, a = 0f;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        var c = f(x + (sx + 0.5f) / ss, y + (sy + 0.5f) / ss);
                        r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                    }
                px[y * w + x] = a > 0f ? new Color(r / a, g / a, b / a, a * inv) : new Color(1f, 1f, 1f, 0f);
            }
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.filterMode = FilterMode.Bilinear;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.spritePixelsPerUnit = 100f;
        imp.spriteBorder = border;
        var st = new TextureImporterSettings();
        imp.ReadTextureSettings(st);
        st.spriteMeshType = SpriteMeshType.FullRect;
        st.spriteAlignment = (int)SpriteAlignment.Center;
        imp.SetTextureSettings(st);
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// A sprite by its file name (case-insensitive), optionally only from a path containing `where`.
    static Sprite Find(string name, string where = null)
    {
        foreach (var g in AssetDatabase.FindAssets(name))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (!string.Equals(Path.GetFileNameWithoutExtension(p), name, System.StringComparison.OrdinalIgnoreCase)) continue;
            if (where != null && p.IndexOf(where, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(p);
            if (s != null) return s;
        }
        Debug.LogWarning("UI Kit: sprite not found: " + name + (where != null ? " (in " + where + ")" : ""));
        return null;
    }
}
