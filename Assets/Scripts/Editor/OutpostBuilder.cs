using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// Builds the upgrade outposts of a scene: every child of "BuildingPlacements" becomes an OutpostSite with
///   Pad (flat marked ground), Outline (rope, posts, cones, X), Ruin (broken parts), Building (the stall with its keeper),
///   Zone Marks, Badge and a Sand Cover (a sand field over the whole plot),
/// plus the popup under the mobile UI, and it bakes the ground flat under the plots.
/// Safe to re-run: kind, name, colour, costs and the plot size of an existing OutpostSite are kept; its child objects
/// listed above are rebuilt (hand edits to those are lost). Change a site's Kind in the Inspector and re-run to get
/// that kind's models.
public static class OutpostBuilder
{
    const string Synty = "Assets/PolygonSciFiCity/Prefabs/";
    const string MatDir = "Assets/Materials/Outposts";
    const string MeshDir = "Assets/Models/Outposts";
    // the few GUI Pro-FantasyRPG files the game uses (the rest of the pack was taken out of the project)
    const string Pack = "Assets/UI/Packs/GUI Pro-FantasyRPG/ResourcesData/";
    const string Sprites = Pack + "Sprites/Component/";
    const string UiOut = "Assets/UI/Mobile";

    static readonly string[] Generated = { "Pad", "Outline", "Ruin", "Building", "Zone Marks", "Badge", "Sand Cover" };
    // which placement becomes what, in the order of the children (only for sites that are new)
    static readonly OutpostKind[] Order = { OutpostKind.Shovel, OutpostKind.Weapon, OutpostKind.Pickaxe, OutpostKind.Player };

    static readonly Color PanelCol = new Color(0.34f, 0.24f, 0.33f, 0.97f);
    static readonly Color HeaderCol = new Color(0.47f, 0.40f, 0.66f);
    static readonly Color BorderCol = new Color(0.95f, 0.47f, 0.20f);
    static readonly Color PillCol = new Color(0.16f, 0.13f, 0.24f, 0.88f);
    static readonly Color Soft = new Color(1f, 1f, 1f, 0.78f);

    static TMP_FontAsset font;
    static Material fontMat;
    static Material wood, woodDark, rope, coneOrange, coneWhite, padInner, padBorder, scaffold, ruinMat, zoneMark, signDark, metal, white, syntyMat;

    struct Def
    {
        public string name, keeper;
        public Color color;
        public int sand;
        public float time;
    }

    static Def DefOf(OutpostKind k)
    {
        switch (k)
        {
            case OutpostKind.Shovel: return new Def { name = "DIG SHOP", color = new Color(1f, 0.80f, 0.28f), sand = 35, time = 6f, keeper = "Character_Garbage_Male_01" };
            case OutpostKind.Pickaxe: return new Def { name = "FORGE", color = new Color(1f, 0.50f, 0.18f), sand = 45, time = 6f, keeper = "Character_Muscle_Male_01" };
            case OutpostKind.Weapon: return new Def { name = "ARMORY", color = new Color(0.98f, 0.33f, 0.33f), sand = 60, time = 7f, keeper = "Character_CyberPunk_Male_01" };
            default: return new Def { name = "SUIT LAB", color = new Color(0.32f, 0.85f, 1f), sand = 25, time = 5f, keeper = "Character_Medical_Male_01" };
        }
    }

    // ------------------------------------------------------------------ menu

    [MenuItem("Tools/AutoMars/Outposts/Build Outposts (plots, ruins, buildings, popup)")]
    public static void Build()
    {
        if (!BuildModels()) return;
        BuildPanel();
        GroundBakeTool.Bake();   // flat pads under the plots; sets the sites on them, rebuilds the sand covers, saves the scene
        Debug.Log("Outposts built: " + Object.FindObjectsByType<OutpostSite>(FindObjectsSortMode.None).Length + " site(s).");
    }

    [MenuItem("Tools/AutoMars/Outposts/Rebuild Models Only (no ground bake, no popup)")]
    public static void BuildModelsMenu() => BuildModels();

    [MenuItem("Tools/AutoMars/Outposts/Rebuild Popup Only")]
    public static void BuildPanelMenu() { BuildPanel(); }

    static bool BuildModels()
    {
        var rootGo = GameObject.Find("BuildingPlacements");
        if (rootGo == null) { Debug.LogError("Outposts: no 'BuildingPlacements' object in the scene. Make one and put an empty child where every outpost goes (its Y rotation = which way it faces; the front is -Z)."); return false; }
        EnsureFolder(MatDir);
        EnsureFolder(MeshDir);
        LoadFont();
        Materials();

        var children = new List<Transform>();
        foreach (Transform c in rootGo.transform) children.Add(c);
        for (int i = 0; i < children.Count; i++)
        {
            var t = children[i];
            var site = t.GetComponent<OutpostSite>();
            if (site == null)
            {
                site = t.gameObject.AddComponent<OutpostSite>();
                site.kind = Order[i % Order.Length];
                var d = DefOf(site.kind);
                site.displayName = d.name;
                site.color = d.color;
                site.sandCost = d.sand;
                site.repairTime = d.time;
            }
            BuildSite(site);
            EditorUtility.SetDirty(site);
        }

        // the weapon level lives on the player
        var pw = Object.FindFirstObjectByType<PlayerWeapon>(FindObjectsInactive.Include);
        if (pw != null && pw.GetComponent<WeaponProgress>() == null) { pw.gameObject.AddComponent<WeaponProgress>(); EditorUtility.SetDirty(pw.gameObject); }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return true;
    }

    // ------------------------------------------------------------------ one site

    static void BuildSite(OutpostSite site)
    {
        var t = site.transform;
        var def = DefOf(site.kind);

        // the placeholder (a plane) goes; the object stays where it was put
        foreach (var c in t.GetComponents<Collider>()) Object.DestroyImmediate(c);
        var mr = t.GetComponent<MeshRenderer>(); if (mr != null) Object.DestroyImmediate(mr);
        var mf = t.GetComponent<MeshFilter>(); if (mf != null) Object.DestroyImmediate(mf);
        t.localScale = Vector3.one;
        t.rotation = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
        var p = t.position; p.y = GroundUtil.Height(p, p.y); t.position = p;
        foreach (var n in Generated) { var c = t.Find(n); if (c != null) Object.DestroyImmediate(c.gameObject); }
        if (!t.name.Contains("(")) t.name = t.name + " (" + site.displayName + ")";

        float hx = site.padSize.x * 0.5f, hz = site.padSize.y * 0.5f;
        var signMat = Mat("Outpost_Sign_" + site.kind, Color.Lerp(site.color, Color.black, 0.12f), false, site.color * 0.25f);
        Sprite icon = KindIcon(site.kind);

        // ---- pad: the flat, darker ground of the plot
        var pad = Group(t, "Pad");
        Flat(pad, "Border", new Vector3(0f, 0.025f, 0f), new Vector2(site.padSize.x + 0.36f, site.padSize.y + 0.36f), padBorder);
        Flat(pad, "Ground", new Vector3(0f, 0.04f, 0f), site.padSize, padInner);

        // ---- outline: posts, rope, cones, the X
        var outline = Group(t, "Outline");
        var corners = new[] { new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz), new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz) };
        for (int i = 0; i < 4; i++)
        {
            Cyl(outline, "Post " + i, corners[i] + Vector3.up * 0.42f, 0.085f, 0.84f, wood);
            Cyl(outline, "Post Cap " + i, corners[i] + Vector3.up * 0.76f, 0.11f, 0.1f, woodDark);
            Rope(outline, "Rope " + i, corners[i] + Vector3.up * 0.72f, corners[(i + 1) % 4] + Vector3.up * 0.72f);
        }
        Cone(outline, new Vector3(-hx - 0.45f, 0f, -hz + 0.5f));
        Cone(outline, new Vector3(hx + 0.4f, 0f, hz - 0.7f));
        var cross = Group(outline, "X");
        cross.localPosition = new Vector3(0f, 0.09f, -hz + 0.95f);
        Box(cross, "Plank A", Vector3.zero, new Vector3(1.25f, 0.08f, 0.3f), woodDark, new Vector3(0f, 45f, 0f));
        Box(cross, "Plank B", new Vector3(0f, 0.05f, 0f), new Vector3(1.25f, 0.08f, 0.3f), woodDark, new Vector3(0f, -45f, 0f));

        // ---- the outpost itself + its ruin
        var building = Group(t, "Building");
        var ruin = Group(t, "Ruin");
        site.solidFrontZ = -1.3f;
        site.badgeHeightBuilt = 5.1f;
        site.badgeBuiltBack = 1.3f;
        OutpostKeeper keeper = BuildKind(site, def, building, ruin, signMat, icon);
        // a lamp over the counter: the keeper and the goods stand out against the roof behind them
        Glow(building, new Vector3(0f, 2.4f, -1.1f), Color.Lerp(site.color, Color.white, 0.7f), 5.5f, 5f);
        var box = building.gameObject.AddComponent<BoxCollider>();   // the counter and what stands behind it
        float back = hz - 0.15f;
        box.center = new Vector3(0f, 1f, (site.solidFrontZ + back) * 0.5f);
        box.size = new Vector3(site.padSize.x - 0.6f, 2f, back - site.solidFrontZ);
        foreach (var r in ruin.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++) if (mats[i] == syntyMat) { mats[i] = ruinMat; changed = true; }
            if (changed) r.sharedMaterials = mats;
        }
        building.gameObject.SetActive(false);

        // ---- zone marks: corner brackets around the customer zone
        var marks = Group(t, "Zone Marks");
        float mx = hx + 0.45f, mz = hz + 0.45f;
        for (int i = 0; i < 4; i++)
        {
            float sx = i == 0 || i == 3 ? -1f : 1f, sz = i < 2 ? -1f : 1f;
            Flat(marks, "Mark " + i + "a", new Vector3(sx * (mx - 0.45f), 0.06f, sz * mz), new Vector2(0.9f, 0.17f), zoneMark);
            Flat(marks, "Mark " + i + "b", new Vector3(sx * mx, 0.06f, sz * (mz - 0.45f)), new Vector2(0.17f, 1.07f), zoneMark);
        }
        marks.gameObject.SetActive(false);

        // ---- floating marker
        var badge = Group(t, "Badge");
        badge.localPosition = new Vector3(0f, site.badgeHeightRuin, 0f);
        badge.gameObject.AddComponent<Billboard>();
        var ring = Spr(badge, "Ring", S("Button/Button_Circle_01_White_Bg"), 1.32f, 0.005f, 29);
        ring.color = new Color(0.13f, 0.1f, 0.16f);
        var back0 = Spr(badge, "Back", S("Button/Button_Circle_01_White_Bg"), 1.14f, 0f, 30);
        back0.color = new Color(0.62f, 0.6f, 0.66f);
        var bIcon = Spr(badge, "Icon", S("Icon_ItemIcons/Shadow/256/icon_equip_hammer"), 0.86f, -0.01f, 32);
        badge.gameObject.SetActive(false);

        // ---- the sand over it all
        SandField sand = null;
        var sandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SandPrototype/Prefabs/Sand Field.prefab");
        if (sandPrefab != null)
        {
            var sg = (GameObject)PrefabUtility.InstantiatePrefab(sandPrefab, t);
            sg.name = "Sand Cover";
            sg.transform.localPosition = Vector3.zero;
            sg.transform.localRotation = Quaternion.identity;
            sand = sg.GetComponent<SandField>();
            sand.size = site.padSize + new Vector2(3.6f, 3.6f);
            sand.cornerRadius = 2.6f;
            sand.edgeWobble = 0.9f;
            sand.seed = 11 + (int)site.kind * 7;
            sand.materialsTotal = 90;
            sand.Build();
            EditorUtility.SetDirty(sand);
        }
        else Debug.LogWarning("Outposts: 'Assets/SandPrototype/Prefabs/Sand Field.prefab' not found, the plots start as ruins.");

        // sand fields that were already lying over the plot count too
        var more = new List<SandField>();
        foreach (var f in Object.FindObjectsByType<SandField>(FindObjectsSortMode.None))
        {
            if (f == sand || f.GetComponentInParent<OutpostSite>() != null) continue;
            // real sand on the plot, not only the field's rectangle touching it
            bool over = false;
            for (int ix = 0; ix <= 8 && !over; ix++)
                for (int iz = 0; iz <= 6 && !over; iz++)
                    over = f.AmountAt(site.ToWorld(new Vector3(Mathf.Lerp(-hx, hx, ix / 8f), 0f, Mathf.Lerp(-hz, hz, iz / 6f)))) > 0.1f;
            if (over) more.Add(f);
        }
        site.moreSand = more.ToArray();
        site.sandCover = sand;
        site.outline = outline.gameObject;
        site.ruin = ruin.gameObject;
        site.building = building.gameObject;
        site.zoneMarks = marks.gameObject;
        site.keeper = keeper;
        site.badge = badge;
        site.badgeBack = back0;
        site.badgeIcon = bIcon;
        site.repairSprite = bIcon.sprite;
        site.upgradeSprite = icon != null ? icon : S("IconMisc/Icon_Booster_Up");
        site.scaffoldMaterial = scaffold;
        site.state = sand != null ? OutpostState.Buried : OutpostState.Ruin;
    }

    // ------------------------------------------------------------------ the four kinds (front = -Z)

    static OutpostKeeper BuildKind(OutpostSite site, Def def, Transform b, Transform ruin, Material signMat, Sprite icon)
    {
        var pl = GameObject.FindWithTag("Player");
        var tools = pl != null ? pl.GetComponent<PlayerTools>() : null;
        var progress = pl != null ? pl.GetComponent<ToolProgress>() : null;
        var weapons = WeaponDef.LoadAll();
        string keeperPath = Synty + "Characters/FixedScaleCharacters/" + def.keeper + ".prefab";
        OutpostKeeper keeper;
        // layout, front to back: customer strip, counter (z -0.75), keeper in the open (z 0.05), roof and shelves behind him (z 1+),
        // the name board above the roof - so the camera, which looks down from the front, sees the keeper and the counter
        const float CounterZ = -0.75f, KeeperZ = 0.05f;

        switch (site.kind)
        {
            // ---------------- DIG SHOP: striped tent, shovels everywhere, a heap of dug sand
            case OutpostKind.Shovel:
            {
                P(b, "Props/SM_Prop_MarketCover_01", new Vector3(0f, 0f, 1.3f), Vector3.zero, 1.05f);
                P(b, "Props/SM_Prop_MarketTable_02", new Vector3(0f, 0f, CounterZ), Vector3.zero, 1.1f);
                P(b, "Environments/SM_Env_Dirt_Mound_Small_01", new Vector3(2.15f, 0f, -0.2f), new Vector3(0f, 30f, 0f), 0.95f);
                P(b, "Props/SM_Prop_Crate_01", new Vector3(-2.3f, 0f, 0.25f), new Vector3(0f, 12f, 0f), 1.1f);
                P(b, "Props/SM_Prop_Box_Supplies_01", new Vector3(-2.25f, 0f, -0.85f), new Vector3(0f, -20f, 0f), 1f);
                if (tools != null && tools.shovelModel != null)
                {
                    Tool(b, "Shovel on table A", tools.shovelModel, new Vector3(-0.75f, 0.98f, CounterZ), new Vector3(90f, 75f, 0f), 1.15f);
                    Tool(b, "Shovel on table B", tools.shovelModel, new Vector3(0.35f, 0.98f, CounterZ + 0.05f), new Vector3(90f, 110f, 0f), 1.15f);
                    Tool(b, "Shovel in heap A", tools.shovelModel, new Vector3(2.0f, 1.55f, -0.25f), new Vector3(172f, 20f, 8f), 1.3f);
                    Tool(b, "Shovel in heap B", tools.shovelModel, new Vector3(2.45f, 1.45f, 0.1f), new Vector3(190f, -40f, -10f), 1.3f);
                    Tool(b, "Shovel by crate", tools.shovelModel, new Vector3(-1.75f, 1.1f, 0.3f), new Vector3(180f, 10f, -14f), 1.2f);
                }
                keeper = Keeper(b, keeperPath, new Vector3(0f, 0f, KeeperZ));
                Sign(b, def.name, site.color, signMat, icon, new Vector3(0f, 3.6f, 1.3f), 18f);

                P(ruin, "Props/SM_Prop_MarketCover_01", new Vector3(0.5f, -0.35f, 0.9f), new Vector3(8f, 25f, 62f), 1.05f);
                P(ruin, "Props/SM_Prop_MarketTable_02", new Vector3(-1.1f, -0.22f, -0.2f), new Vector3(14f, -20f, 9f), 1.1f);
                P(ruin, "Props/SM_Prop_Crate_01", new Vector3(1.9f, -0.2f, -0.9f), new Vector3(20f, 40f, 12f), 1.1f);
                if (tools != null && tools.shovelModel != null)
                    Tool(ruin, "Shovel", tools.shovelModel, new Vector3(-2.1f, 1.25f, 1.1f), new Vector3(170f, 0f, 22f), 1.3f);
                break;
            }

            // ---------------- FORGE: wooden roof, a burning barrel, rocks, pickaxes
            case OutpostKind.Pickaxe:
            {
                P(b, "Props/SM_Prop_MarketCover_04", new Vector3(0f, 0f, 0.95f), Vector3.zero, 1.1f);
                P(b, "Props/SM_Prop_MarketCover_05", new Vector3(0f, 0f, 1.9f), Vector3.zero, 1.1f);
                P(b, "Props/SM_Prop_MarketTable_01", new Vector3(0f, 0f, CounterZ), Vector3.zero, 1.05f);
                P(b, "Props/SM_Prop_Cylinder_01", new Vector3(2.4f, 0f, -0.15f), Vector3.zero, 1.5f);
                Fx(b, "Assets/Epic Toon FX/Prefabs/Environment/Fire/Cartoon/Torch/ToonFireTorchRed.prefab", new Vector3(2.4f, 1.15f, -0.15f), 0.55f);
                Glow(b, new Vector3(2.4f, 1.7f, -0.45f), new Color(1f, 0.55f, 0.2f), 4.5f, 6f);
                Rock(b, "Assets/Sci-Fi RTS pack/Prefabs/Landscape_rock_001.prefab", new Vector3(-2.35f, 0f, 0.1f), new Vector3(0f, 40f, 0f), 1.5f);
                Rock(b, "Assets/Sci-Fi RTS pack/Prefabs/Landscape_rock_002.prefab", new Vector3(-2.4f, 0f, -1.1f), new Vector3(0f, 110f, 0f), 0.8f);
                P(b, "Props/SM_Prop_Cog_01", new Vector3(1.75f, 0.42f, -0.5f), new Vector3(70f, 60f, 0f), 2.2f);
                if (progress != null && progress.pickaxeModels != null)
                {
                    var pm = progress.pickaxeModels;
                    if (pm.Length > 0) Tool(b, "Pickaxe on table A", pm[0], new Vector3(-0.7f, 0.9f, CounterZ), new Vector3(90f, 70f, 0f), 1.15f);
                    if (pm.Length > 1) Tool(b, "Pickaxe on table B", pm[1], new Vector3(0.1f, 0.9f, CounterZ), new Vector3(90f, 95f, 0f), 1.15f);
                    if (pm.Length > 2) Tool(b, "Pickaxe on table C", pm[2], new Vector3(0.9f, 0.9f, CounterZ), new Vector3(90f, 115f, 0f), 1.15f);
                    if (pm.Length > 0) Tool(b, "Pickaxe in rock", pm[0], new Vector3(-2.2f, 2.1f, 0f), new Vector3(180f, 30f, 25f), 1.25f);
                }
                keeper = Keeper(b, keeperPath, new Vector3(0f, 0f, KeeperZ));
                Sign(b, def.name, site.color, signMat, icon, new Vector3(0f, 3.2f, 1.45f), 18f);

                P(ruin, "Props/SM_Prop_MarketCover_04", new Vector3(0.3f, -0.3f, 0.8f), new Vector3(60f, 15f, 14f), 1.1f);
                P(ruin, "Props/SM_Prop_MarketTable_01", new Vector3(-0.9f, -0.25f, -0.4f), new Vector3(-12f, 25f, 14f), 1.05f);
                P(ruin, "Props/SM_Prop_Cylinder_01", new Vector3(2.0f, 0.2f, -0.8f), new Vector3(0f, 30f, 86f), 1.5f);
                Rock(ruin, "Assets/Sci-Fi RTS pack/Prefabs/Landscape_rock_001.prefab", new Vector3(-2.2f, -0.1f, 0.9f), new Vector3(0f, 40f, 0f), 1.3f);
                if (progress != null && progress.pickaxeModels != null && progress.pickaxeModels.Length > 0)
                    Tool(ruin, "Pickaxe", progress.pickaxeModels[0], new Vector3(-2.05f, 1.75f, 0.85f), new Vector3(180f, 30f, 28f), 1.25f);
                break;
            }

            // ---------------- ARMORY: red awning with lanterns, a shelf of parts, guns on the counter
            case OutpostKind.Weapon:
            {
                P(b, "Props/SM_Prop_MarketCover_03", new Vector3(0f, 0f, 0.95f), Vector3.zero, 1.3f);
                P(b, "Props/SM_Prop_Shelf_Preset_01", new Vector3(0f, 0f, 1.45f), Vector3.zero, 1f);
                P(b, "Props/SM_Prop_MarketTable_02", new Vector3(0f, 0f, CounterZ), Vector3.zero, 1.1f);
                P(b, "Props/SM_Prop_Crate_Military_01", new Vector3(-2.4f, 0f, -0.4f), new Vector3(0f, 80f, 0f), 1.15f);
                P(b, "Props/SM_Prop_Crate_Military_02", new Vector3(-2.35f, 0.47f, -0.4f), new Vector3(0f, 100f, 0f), 1.05f);
                P(b, "Props/SM_Prop_Crate_Military_03", new Vector3(2.4f, 0f, 0.1f), new Vector3(0f, -75f, 0f), 1.15f);
                P(b, "Weapons/SM_Wep_Rifle_Plasma_01", new Vector3(2.35f, 0.8f, -0.55f), new Vector3(-72f, 20f, 0f), 1.5f);
                P(b, "Weapons/SM_Wep_Shotgun_Plasma_01", new Vector3(-2.35f, 1.3f, 0.3f), new Vector3(-80f, -15f, 0f), 1.5f);
                for (int i = 0; i < 3; i++)
                {
                    var w = Weapon(weapons, new[] { "Weapon_Pistol", "Weapon_Scatter", "Weapon_RayGun" }[i]);
                    if (w != null && w.model != null) Gun(b, w.model, new Vector3(-0.85f + i * 0.85f, 0.95f, CounterZ), new Vector3(90f, 30f - i * 28f, 0f), 0.8f);
                }
                keeper = Keeper(b, keeperPath, new Vector3(0f, 0f, KeeperZ));
                Sign(b, def.name, site.color, signMat, icon, new Vector3(0f, 3.55f, 1.2f), 18f);

                P(ruin, "Props/SM_Prop_MarketCover_03", new Vector3(0.2f, -0.3f, 0.6f), new Vector3(-70f, 20f, 10f), 1.3f);
                P(ruin, "Props/SM_Prop_MarketTable_02", new Vector3(1.2f, -0.25f, -0.5f), new Vector3(10f, 30f, -16f), 1.1f);
                P(ruin, "Props/SM_Prop_Crate_Military_01", new Vector3(-1.9f, -0.05f, -0.6f), new Vector3(24f, 50f, 8f), 1.15f);
                P(ruin, "Props/SM_Prop_Crate_Military_03", new Vector3(-2.1f, 0.05f, 1.0f), new Vector3(-10f, 15f, 30f), 1.15f);
                P(ruin, "Weapons/SM_Wep_Rifle_Plasma_01", new Vector3(-1.2f, 0.35f, 0.2f), new Vector3(-20f, 60f, 80f), 1.5f);
                break;
            }

            // ---------------- SUIT LAB: teal awning, a white counter, a suit on a stand, the machine that fits it
            default:
            {
                P(b, "Props/SM_Prop_MarketCover_02", new Vector3(0f, 0f, 1.1f), Vector3.zero, 1.38f);
                Box(b, "Counter", new Vector3(0f, 0.45f, CounterZ), new Vector3(2.5f, 0.9f, 0.8f), white);
                Box(b, "Counter Top", new Vector3(0f, 0.93f, CounterZ), new Vector3(2.7f, 0.08f, 0.95f), signMat);
                Box(b, "Counter Stripe", new Vector3(0f, 0.5f, CounterZ - 0.41f), new Vector3(2.5f, 0.16f, 0.02f), signMat);
                P(b, "Props/SM_Prop_Medical_Machine_01", new Vector3(2.2f, 0f, 0.6f), new Vector3(0f, 200f, 0f), 0.78f);
                P(b, "Props/SM_Prop_Monitor_01", new Vector3(-0.9f, 0f, 1.75f), new Vector3(0f, 175f, 0f), 1f);
                P(b, "Props/SM_Prop_ChargingStation_01", new Vector3(-2.55f, 0f, 0.9f), new Vector3(0f, 110f, 0f), 1f);
                P(b, "Props/SM_Prop_ControlPanel_01", new Vector3(0.8f, 0.97f, CounterZ + 0.05f), new Vector3(0f, 90f, 0f), 0.45f);
                // the suit on show
                Box(b, "Suit Stand", new Vector3(-2.3f, 0.09f, -0.6f), new Vector3(1.1f, 0.18f, 1.1f), metal);
                Suit(b, new Vector3(-2.3f, 0.18f, -0.6f), new Vector3(0f, 165f, 0f), 1.8f);
                keeper = Keeper(b, keeperPath, new Vector3(0f, 0f, KeeperZ));
                Sign(b, def.name, site.color, signMat, icon, new Vector3(0f, 3.55f, 1.25f), 18f);

                P(ruin, "Props/SM_Prop_MarketCover_02", new Vector3(0.4f, -0.25f, 0.7f), new Vector3(0f, 30f, 74f), 1.38f);
                P(ruin, "Props/SM_Prop_Monitor_01", new Vector3(-1.5f, -0.15f, 0.9f), new Vector3(-40f, 150f, 8f), 1f);
                P(ruin, "Props/SM_Prop_ChargingStation_01", new Vector3(1.6f, 0.15f, -0.7f), new Vector3(78f, 40f, 0f), 1f);
                Suit(ruin, new Vector3(-1.4f, 0.12f, -0.7f), new Vector3(-80f, 35f, 0f), 1.8f);
                break;
            }
        }

        // every ruin: rubble, and the old sign leaning in the dirt (it tells what stood here)
        P(ruin, "Props/SM_Prop_Sidewalk_Rubble_01", new Vector3(1.2f, 0f, 1.5f), new Vector3(0f, 20f, 0f), 1.8f);
        P(ruin, "Props/SM_Prop_Sidewalk_Rubble_01", new Vector3(-0.3f, 0f, -1.6f), new Vector3(0f, 140f, 0f), 1.5f);
        P(ruin, "Props/SM_Prop_Sidewalk_Rubble_01", new Vector3(2.3f, 0f, 0.3f), new Vector3(0f, 250f, 0f), 1.4f);
        P(ruin, "Props/SM_Prop_Robotic_Part_01", new Vector3(0.6f, 0f, -0.9f), new Vector3(0f, 70f, 0f), 1.3f);
        var oldSign = Sign(ruin, def.name, Color.Lerp(site.color, new Color(0.5f, 0.42f, 0.38f), 0.45f), signMat, icon, new Vector3(0.9f, 0.45f, -1.5f), 58f);
        oldSign.localRotation = Quaternion.Euler(58f, -14f, 9f);
        return keeper;
    }

    /// A space suit on show: the astronaut body with its helmet and backpack (both from CartoonSpaceForce), `height` metres tall.
    static void Suit(Transform parent, Vector3 pos, Vector3 euler, float height)
    {
        var holder = Group(parent, "Suit");
        var body = Any(holder, "Assets/CartoonSpaceForce/Prefabs/Astronaut_white.prefab", Vector3.zero, Vector3.zero);
        var gear = Any(holder, "Assets/CartoonSpaceForce/Prefabs/Astronaut_accessories.prefab", Vector3.zero, Vector3.zero);
        if (gear != null)
            foreach (var r in gear.GetComponentsInChildren<Renderer>(true))
                if (r.name != "helm01" && r.name != "backpack") Object.DestroyImmediate(r.gameObject);
        if (body != null)
        {
            var rs = body.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var bounds = rs[0].bounds;
                foreach (var r in rs) bounds.Encapsulate(r.bounds);
                if (bounds.size.y > 0.01f) holder.localScale = Vector3.one * (height / bounds.size.y);
            }
        }
        holder.localPosition = pos;
        holder.localRotation = Quaternion.Euler(euler);
    }


    static WeaponDef Weapon(WeaponDef[] all, string name)
    {
        foreach (var w in all) if (w != null && w.name == name) return w;
        return all.Length > 0 ? all[0] : null;
    }

    // ------------------------------------------------------------------ parts

    static Transform Group(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    /// A PolygonSciFiCity prefab (path under its Prefabs folder, no extension), unpacked, without colliders.
    static GameObject P(Transform parent, string path, Vector3 pos, Vector3 euler, float scale = 1f) => Any(parent, Synty + path + ".prefab", pos, euler, scale);

    static GameObject Any(Transform parent, string assetPath, Vector3 pos, Vector3 euler, float scale = 1f)
    {
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (pf == null) { Debug.LogWarning("Outposts: missing " + assetPath); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        if (PrefabUtility.IsPartOfPrefabInstance(go)) PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = go.transform.localScale * scale;
        Strip(go);
        return go;
    }

    // decoration only: no colliders, scripts or animators
    static void Strip(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true)) if (c != null && !(c is TMP_Text) && !(c is UniversalAdditionalLightData)) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<TrailRenderer>(true)) Object.DestroyImmediate(c.gameObject);
    }

    static void FitHeight(GameObject go, float height)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        var bounds = rs[0].bounds;
        foreach (var r in rs) bounds.Encapsulate(r.bounds);
        float h = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        if (h > 0.01f) go.transform.localScale *= height / h;
    }

    static void Rock(Transform parent, string assetPath, Vector3 pos, Vector3 euler, float height)
    {
        var go = Any(parent, assetPath, pos, euler);
        if (go != null) FitHeight(go, height);
    }

    /// A copy of one of the player's tool models (handle along the holder's +Y, the working end up), k times its real size.
    static Transform Tool(Transform parent, string name, GameObject source, Vector3 pos, Vector3 euler, float k)
    {
        var holder = Group(parent, name);
        holder.localPosition = pos;
        holder.localRotation = Quaternion.Euler(euler);
        holder.localScale = Vector3.one * k;
        // the Shovel object has a "Model" child; a pickaxe model is the mesh object itself
        Transform src = source.transform.Find("Model");
        if (src == null) src = source.transform;
        var copy = Object.Instantiate(src.gameObject, holder);
        copy.name = "Model";
        copy.SetActive(true);
        copy.transform.localPosition = src.localPosition - new Vector3(0f, 0.65f, 0f);   // the holder's origin = the middle of the handle
        copy.transform.localRotation = src.localRotation;
        copy.transform.localScale = src.localScale;
        Strip(copy);
        return holder;
    }

    /// A weapon model lying around: its longest side along the holder's X, `length` metres long.
    static void Gun(Transform parent, GameObject model, Vector3 pos, Vector3 euler, float length)
    {
        var holder = Group(parent, model.name);
        var copy = (GameObject)PrefabUtility.InstantiatePrefab(model, holder);
        if (copy == null) copy = Object.Instantiate(model, holder);
        if (PrefabUtility.IsPartOfPrefabInstance(copy)) PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Strip(copy);
        var rs = copy.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0)
        {
            var bounds = rs[0].bounds;
            foreach (var r in rs) bounds.Encapsulate(r.bounds);
            Vector3 s = bounds.size;
            // longest side onto X
            if (s.z >= s.x && s.z >= s.y) copy.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * copy.transform.rotation;
            else if (s.y >= s.x && s.y >= s.z) copy.transform.rotation = Quaternion.Euler(0f, 0f, 90f) * copy.transform.rotation;
            bounds = rs[0].bounds;
            foreach (var r in rs) bounds.Encapsulate(r.bounds);
            float len = Mathf.Max(bounds.size.x, 0.01f);
            copy.transform.localScale *= length / len;
            bounds = rs[0].bounds;
            foreach (var r in rs) bounds.Encapsulate(r.bounds);
            copy.transform.position -= bounds.center - holder.position;
        }
        holder.localPosition = pos;
        holder.localRotation = Quaternion.Euler(euler);
    }

    static void Fx(Transform parent, string assetPath, Vector3 pos, float scale)
    {
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (pf == null) return;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.transform.localPosition = pos;
        go.transform.localScale = Vector3.one * scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            var m = ps.main;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
    }

    static void Glow(Transform parent, Vector3 pos, Color c, float range, float intensity)
    {
        var go = new GameObject("Glow");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = c;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
    }

    /// The keeper behind the counter, facing the front, arms brought down from the T-pose onto the counter.
    static OutpostKeeper Keeper(Transform parent, string prefabPath, Vector3 pos)
    {
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (pf == null) { Debug.LogWarning("Outposts: missing keeper " + prefabPath); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        if (PrefabUtility.IsPartOfPrefabInstance(go)) PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Keeper";
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        go.transform.localScale = Vector3.one * 1.12f;   // a little larger than life: he has to read from the game camera
        // the character prefabs carry every character's mesh (all but one switched off): drop the unused ones
        var kill = new List<GameObject>();
        foreach (Transform c in go.transform) if (!c.gameObject.activeSelf && c.GetComponent<SkinnedMeshRenderer>() != null) kill.Add(c.gameObject);
        foreach (var k in kill) Object.DestroyImmediate(k);

        var keeper = go.AddComponent<OutpostKeeper>();
        keeper.spine = Deep(go.transform, "Spine_02");
        keeper.head = Deep(go.transform, "Head");
        keeper.leftArm = Deep(go.transform, "Shoulder_L");
        keeper.rightArm = Deep(go.transform, "Shoulder_R");
        Vector3 fwd = go.transform.forward, down = Vector3.down;
        foreach (var side in new[] { "L", "R" })
        {
            var upper = Deep(go.transform, "Shoulder_" + side);
            var elbow = Deep(go.transform, "Elbow_" + side);
            if (upper == null || elbow == null) continue;
            Vector3 d = (elbow.position - upper.position).normalized;
            Vector3 outward = Vector3.ProjectOnPlane(d, Vector3.up).normalized;
            upper.rotation = Quaternion.FromToRotation(d, (down * 0.9f + outward * 0.28f + fwd * 0.22f).normalized) * upper.rotation;
            Transform hand = null;
            foreach (Transform c in elbow) if (c.name.Contains("Hand")) hand = c;
            if (hand == null) continue;
            Vector3 d2 = (hand.position - elbow.position).normalized;
            elbow.rotation = Quaternion.FromToRotation(d2, (fwd * 0.85f + down * 0.42f - outward * 0.22f).normalized) * elbow.rotation;
        }
        return keeper;
    }

    static Transform Deep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var r = Deep(c, name);
            if (r != null) return r;
        }
        return null;
    }

    /// A name board: coloured plate in a dark frame, the kind's icon and the name. Faces -Z, tilted back by `tilt` degrees.
    static Transform Sign(Transform parent, string text, Color color, Material plate, Sprite icon, Vector3 pos, float tilt)
    {
        var s = Group(parent, "Sign");
        s.localPosition = pos;
        s.localRotation = Quaternion.Euler(tilt, 0f, 0f);
        const float W = 3.1f, H = 0.86f;
        Box(s, "Frame", new Vector3(0f, 0f, 0.04f), new Vector3(W + 0.16f, H + 0.16f, 0.1f), signDark);
        var board = Box(s, "Plate", Vector3.zero, new Vector3(W, H, 0.1f), plate);
        if (color != Color.clear && plate != null && plate.HasProperty("_BaseColor") && plate.GetColor("_BaseColor") != color)
        {
            var tint = board.AddComponent<MeshTint>();   // the ruin's faded copy
            tint.color = color;
            tint.Apply();
        }
        float textLeft = -W * 0.5f + 0.12f;
        if (icon != null)
        {
            var disc = Spr(s, "Icon Back", S("Button/Button_Circle_01_White_Bg"), 0.76f, -0.056f, 1);
            disc.transform.localPosition = new Vector3(-W * 0.5f + 0.52f, 0f, -0.056f);
            disc.color = new Color(0.13f, 0.1f, 0.16f);
            var ic = Spr(s, "Icon", icon, 0.66f, -0.062f, 2);
            ic.transform.localPosition = new Vector3(-W * 0.5f + 0.52f, 0f, -0.062f);
            textLeft = -W * 0.5f + 0.98f;
        }
        var go = new GameObject("Name");
        go.transform.SetParent(s, false);
        var tmp = go.AddComponent<TextMeshPro>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = new Color(0.13f, 0.1f, 0.16f);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 1f;
        tmp.fontSizeMax = 7f;
        float right = W * 0.5f - 0.12f;
        tmp.rectTransform.sizeDelta = new Vector2(right - textLeft, H - 0.14f);
        tmp.rectTransform.localPosition = new Vector3((textLeft + right) * 0.5f, 0f, -0.058f);
        return s;
    }

    static SpriteRenderer Spr(Transform parent, string name, Sprite sprite, float size, float z, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = order;
        if (sprite != null)
        {
            float m = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
            if (m > 0.0001f) go.transform.localScale = Vector3.one * (size / m);
        }
        return sr;
    }

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    static GameObject Cyl(Transform parent, string name, Vector3 pos, float radius, float height, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    /// A rectangle lying on the ground (size = X and Z in metres).
    static GameObject Flat(Transform parent, string name, Vector3 pos, Vector2 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(size.x, size.y, 1f);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    static void Rope(Transform parent, string name, Vector3 a, Vector3 b)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        const int N = 9;
        lr.positionCount = N;
        for (int i = 0; i < N; i++)
        {
            float k = i / (N - 1f);
            var p = Vector3.Lerp(a, b, k);
            p.y -= 0.22f * 4f * k * (1f - k);
            lr.SetPosition(i, p);
        }
        lr.startWidth = lr.endWidth = 0.065f;
        lr.sharedMaterial = rope;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.numCapVertices = 2;
        lr.alignment = LineAlignment.View;
    }

    static void Cone(Transform parent, Vector3 pos)
    {
        var c = Group(parent, "Cone");
        c.localPosition = pos;
        c.localRotation = Quaternion.Euler(0f, 20f, 0f);
        Box(c, "Base", new Vector3(0f, 0.025f, 0f), new Vector3(0.5f, 0.05f, 0.5f), coneOrange);
        Frustum(c, "Bottom", 0.19f, 0.135f, 0.05f, 0.27f, coneOrange);
        Frustum(c, "Stripe", 0.135f, 0.09f, 0.27f, 0.45f, coneWhite);
        Frustum(c, "Top", 0.09f, 0.035f, 0.45f, 0.68f, coneOrange);
    }

    static void Frustum(Transform parent, string name, float r0, float r1, float y0, float y1, Material m)
    {
        string path = MeshDir + "/Cone_" + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null)
        {
            const int N = 14;
            var v = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < N; i++)
            {
                float a0 = i * Mathf.PI * 2f / N, a1 = (i + 1) * Mathf.PI * 2f / N;
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0), b1 = new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
                Vector3 t0 = new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1), t1 = new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);
                int s = v.Count;
                v.Add(b0); v.Add(t0); v.Add(t1); v.Add(b1);
                tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                // lid
                s = v.Count;
                v.Add(new Vector3(0f, y1, 0f)); v.Add(t1); v.Add(t0);
                tris.AddRange(new[] { s, s + 2, s + 1 });
            }
            mesh = new Mesh { name = "Cone_" + name };
            mesh.SetVertices(v);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
        }
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
    }

    // ------------------------------------------------------------------ materials, icons

    static void Materials()
    {
        wood = Mat("Outpost_Wood", new Color(0.50f, 0.31f, 0.18f));
        woodDark = Mat("Outpost_WoodDark", new Color(0.33f, 0.19f, 0.12f));
        rope = Mat("Outpost_Rope", new Color(0.40f, 0.24f, 0.13f), true);
        coneOrange = Mat("Outpost_ConeOrange", new Color(1f, 0.42f, 0.14f));
        coneWhite = Mat("Outpost_ConeWhite", new Color(0.96f, 0.95f, 0.9f));
        padInner = Mat("Outpost_PadGround", new Color(0.52f, 0.27f, 0.22f));
        padBorder = Mat("Outpost_PadBorder", new Color(0.93f, 0.62f, 0.48f));
        scaffold = Mat("Outpost_Scaffold", new Color(0.50f, 0.57f, 0.88f));
        zoneMark = Mat("Outpost_ZoneMark", Color.white, true);
        signDark = Mat("Outpost_SignFrame", new Color(0.15f, 0.12f, 0.19f));
        metal = Mat("Outpost_Metal", new Color(0.36f, 0.38f, 0.45f));
        white = Mat("Outpost_White", new Color(0.92f, 0.93f, 0.96f));

        syntyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/PolygonSciFiCity/Materials/PolygonScifi_01_A.mat");
        if (syntyMat == null)
            foreach (var g in AssetDatabase.FindAssets("PolygonScifi_01_A t:Material"))
            {
                syntyMat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                if (syntyMat != null && syntyMat.name == "PolygonScifi_01_A") break;
            }
        string rp = MatDir + "/Outpost_Ruin.mat";
        ruinMat = AssetDatabase.LoadAssetAtPath<Material>(rp);
        if (ruinMat == null && syntyMat != null)
        {
            ruinMat = new Material(syntyMat) { name = "Outpost_Ruin" };
            ruinMat.SetColor("_BaseColor", new Color(0.66f, 0.52f, 0.46f));   // dusty, sun-bleached
            AssetDatabase.CreateAsset(ruinMat, rp);
        }
    }

    static Material Mat(string name, Color c, bool unlit = false, Color? emission = null)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", c);
        if (!unlit)
        {
            m.SetFloat("_Smoothness", 0.05f);
            m.SetFloat("_SpecularHighlights", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Sprite KindIcon(OutpostKind k)
    {
        switch (k)
        {
            case OutpostKind.Shovel: return AssetDatabase.LoadAssetAtPath<Sprite>(UiOut + "/Icon_Shovel.png");
            case OutpostKind.Pickaxe:
                var p = AssetDatabase.LoadAssetAtPath<Sprite>(UiOut + "/Icon_Pickaxe1.png");
                return p != null ? p : AssetDatabase.LoadAssetAtPath<Sprite>(UiOut + "/Icon_Pickaxe.png");
            case OutpostKind.Weapon:
                var w = Weapon(WeaponDef.LoadAll(), "Weapon_Pistol");
                return w != null ? w.icon : null;
            default: return PlayerIcon();
        }
    }

    /// The player's icon: the astronaut model seen from the front (rendered once into Assets/UI/Mobile/Icon_Suit.png).
    static Sprite PlayerIcon()
    {
        string path = UiOut + "/Icon_SuitHelmet.png";
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (s != null) return s;
        try
        {
            var temp = new GameObject("Icon Suit");
            temp.transform.position = new Vector3(0f, -600f, 0f);
            Suit(temp.transform, Vector3.zero, new Vector3(0f, 180f, 0f), 1.8f);
            RenderFront(temp, path);
        }
        catch (System.Exception e) { Debug.LogWarning("Outposts: could not render the suit icon (" + e.Message + ")"); }
        s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        return s != null ? s : S("Icon_ItemIcons/Shadow/256/icon_equip_armor");
    }

    /// Renders the top half of an object standing in the scene (it faces -Z) into a sprite, then removes the object.
    static void RenderFront(GameObject go, string path)
    {
        const int N = 512, Layer = 31;
        foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true)) if (c != null) Object.DestroyImmediate(c);
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        var rs = go.GetComponentsInChildren<Renderer>();
        var bounds = rs[0].bounds;
        foreach (var r in rs) bounds.Encapsulate(r.bounds);
        // head and shoulders
        float top = bounds.max.y, size = bounds.size.y * 0.56f;
        var camGo = new GameObject("Icon Cam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = size * 0.5f * 1.08f;
        cam.transform.position = new Vector3(bounds.center.x, top - size * 0.5f + size * 0.04f, bounds.center.z - 10f);
        cam.transform.rotation = Quaternion.identity;
        cam.nearClipPlane = 0.1f; cam.farClipPlane = 30f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.cullingMask = 1 << Layer;
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        var lightGo = new GameObject("Icon Light") { hideFlags = HideFlags.HideAndDontSave };
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Directional; l.intensity = 1.1f; l.cullingMask = 1 << Layer;
        lightGo.transform.rotation = Quaternion.Euler(30f, 20f, 0f);
        var rt = RenderTexture.GetTemporary(N, N, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, N, N), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);
        Object.DestroyImmediate(camGo);
        Object.DestroyImmediate(lightGo);
        Object.DestroyImmediate(go);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ------------------------------------------------------------------ the popup (same look as the mobile HUD panels)

    static void BuildPanel()
    {
        var canvasGo = GameObject.Find("UI Canvas");
        var safe = canvasGo != null ? canvasGo.transform.Find("MobileUI/SafeArea") : null;
        if (safe == null) { Debug.LogError("Outposts: no 'UI Canvas/MobileUI/SafeArea' in the scene (run Tools > AutoMars > Mobile UI > Build Mobile UI first)."); return; }
        if (UIKitBuilder.HasTheme)
        {
            // the UI kit V4 panel (light glass at the bottom); the older look below is kept for scenes without the kit
            UIKitBuilder.BuildOutpostPanel(safe);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            return;
        }
        LoadFont();
        var old = safe.Find("OutpostPanel");
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var root = RT("OutpostPanel", safe);
        Stretch(root);
        var op = root.gameObject.AddComponent<OutpostPanel>();
        // above the HUD pieces, under the full-screen popups (those are siblings of SafeArea)
        var basePanel = safe.Find("BasePanel");
        if (basePanel != null) root.SetSiblingIndex(basePanel.GetSiblingIndex() + 1);

        // at the bottom, over the tool bar: the outpost and its keeper stand above the player on the screen and stay in view.
        // Only the button takes taps, so a thumb put down on the panel still moves the joystick behind it.
        const float W = 720f, H = 412f;
        var p = RT("Panel", root);
        Place(p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 392f), new Vector2(W, H));
        var bg = Img("Bg", p, S("Popup/Popup_02_White_Bg"), PanelCol);
        Stretch(bg.rectTransform);
        var border = Img("Border", p, S("Popup/Popup_02_White_Border"), BorderCol);
        Stretch(border.rectTransform, -2f);
        var head = Img("Header", p, S("Frame/BasicFrame_Square_l"), HeaderCol);
        head.rectTransform.anchorMin = new Vector2(0f, 1f);
        head.rectTransform.anchorMax = new Vector2(1f, 1f);
        head.rectTransform.pivot = new Vector2(0.5f, 1f);
        head.rectTransform.offsetMin = new Vector2(14f, -100f);
        head.rectTransform.offsetMax = new Vector2(-14f, -14f);
        var title = Txt("Title", head.transform, "DIG SHOP", 46f, Color.white, TextAlignmentOptions.Center);
        Stretch(title.rectTransform);

        var slot = Img("Slot", p, S("Frame/ItemFrame_02_Bg_Single_Blue"), Color.white);
        Place(slot.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -112f), new Vector2(156f, 156f));
        var icon = Img("Icon", slot.transform, null, Color.white);
        Stretch(icon.rectTransform, 16f, 26f, 16f, 10f);
        icon.preserveAspect = true;
        var level = Txt("Level", slot.transform, "LVL 1", 30f, Color.white, TextAlignmentOptions.Center);
        Place(level.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(156f, 36f));

        var headline = Txt("Headline", p, "SHOVEL", 40f, Color.white, TextAlignmentOptions.MidlineLeft);
        Place(headline.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(196f, -108f), new Vector2(506f, 52f));
        var lines = new TMP_Text[3];
        for (int i = 0; i < 3; i++)
        {
            var l = Txt("Line " + (i + 1), p, "", 27f, Color.white, TextAlignmentOptions.MidlineLeft);
            Place(l.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(196f, -162f - i * 37f), new Vector2(506f, 36f));
            lines[i] = l;
        }

        var sandIcon = AssetDatabase.LoadAssetAtPath<Sprite>(UiOut + "/Icon_Sand.png");
        var stoneIcon = S("Icon_EquipIcons/Shadow/256/equip_icon_stone");
        op.sandChip = CostChip(p, "Sand Cost", sandIcon, new Vector2(22f, -288f), out op.sandText);
        op.stoneChip = CostChip(p, "Stone Cost", stoneIcon, new Vector2(22f, -344f), out op.stoneText);

        op.canSprite = S("Button/Button_Rectangle_01_Convex_Green");
        op.cantSprite = S("Button/Button_Rectangle_01_Convex_Gray");
        op.button = Btn("Button", p, op.canSprite, "REPAIR", 40f, out var label);
        Place((RectTransform)op.button.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-22f, 22f), new Vector2(330f, 104f));
        op.buttonImage = op.button.GetComponent<Image>();
        op.buttonLabel = label;

        op.panel = p;
        op.header = head;
        op.titleText = title;
        op.headlineText = headline;
        op.levelText = level;
        op.icon = icon;
        op.lines = lines;
        op.repairIcon = S("Icon_ItemIcons/Shadow/256/icon_equip_hammer");
        op.playerIcon = PlayerIcon();
        var pistol = Weapon(WeaponDef.LoadAll(), "Weapon_Pistol");
        op.weaponIcon = pistol != null ? pistol.icon : null;
        p.gameObject.SetActive(false);

        EditorUtility.SetDirty(op);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    static GameObject CostChip(Transform parent, string name, Sprite icon, Vector2 pos, out TMP_Text text)
    {
        var bg = Img(name, parent, S("UI_Etc/Resource_Bg"), PillCol);
        Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, new Vector2(190f, 50f));
        var ic = Img("Icon", bg.transform, icon, Color.white);
        Place(ic.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26f, 0f), new Vector2(58f, 58f));
        ic.preserveAspect = true;
        var t = Txt("Value", bg.transform, "0/0", 28f, Color.white, TextAlignmentOptions.Midline);
        Stretch(t.rectTransform, 56f, 0f, 12f, 0f);
        text = t;
        return bg.gameObject;
    }

    static RectTransform RT(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    static void Stretch(RectTransform r, float inset = 0f) => Stretch(r, inset, inset, inset, inset);

    static void Stretch(RectTransform r, float left, float bottom, float right, float top)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = new Vector2(left, bottom);
        r.offsetMax = new Vector2(-right, -top);
    }

    static Image Img(string name, Transform parent, Sprite s, Color c, bool raycast = false)
    {
        var img = RT(name, parent).gameObject.AddComponent<Image>();
        img.sprite = s;
        img.color = c;
        img.raycastTarget = raycast;
        if (s != null && s.border != Vector4.zero) img.type = Image.Type.Sliced;
        return img;
    }

    static TextMeshProUGUI Txt(string name, Transform parent, string text, float size, Color c, TextAlignmentOptions align)
    {
        var t = RT(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        if (fontMat != null) t.fontSharedMaterial = fontMat;
        t.text = text;
        t.fontSize = size;
        t.color = c;
        t.alignment = align;
        t.raycastTarget = false;
        t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    static Button Btn(string name, Transform parent, Sprite s, string label, float fontSize, out TextMeshProUGUI text)
    {
        var img = Img(name, parent, s, Color.white, true);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        text = Txt("Label", img.transform, label, fontSize, Color.white, TextAlignmentOptions.Center);
        Stretch(text.rectTransform, 4f, 10f, 4f, 2f);
        return b;
    }

    static Sprite S(string path)
    {
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(Sprites + path + ".png");
        if (s == null) Debug.LogWarning("Outposts: sprite not found: " + Sprites + path + ".png");
        return s;
    }

    static void LoadFont()
    {
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Pack + "Fonts/Alata-Regular SDF.asset");
        if (font == null) font = TMP_Settings.defaultFontAsset;
        fontMat = AssetDatabase.LoadAssetAtPath<Material>(UiOut + "/HUD Text Outline.mat");
    }
}
