using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// The Level Kit palette: Tools > AutoMars > Level Kit (window), and the inspector of a LevelKit object.
/// Click a button, then click on the ground in the Scene view: the thing is placed there and selected.
/// Shift + click keeps placing, Esc stops.
///
/// What is on the palette:
///  - the project's own prefabs (enemies, buildings, weapon pickups ...), listed in Categories() below;
///  - every prefab you put into Assets/LevelKit/Prefabs/<Category name>/ (a new folder = a new category);
///  - things made on the spot (spawn spot, spawn pad, sand hole, crater, hill, biome patch, wall block);
///  - three brushes: ground and biomes (GroundPaint), grey block-out walls (BlockoutWalls), sand (painted SandFields).
/// STARTER (a switch on the Level Kit object and at the top of the palette): only the basics for a first block-out.
public class LevelKitWindow : EditorWindow
{
    Vector2 scroll;

    [MenuItem("Tools/AutoMars/Level Kit/Open Level Kit", priority = 0)]
    public static void Open() { GetWindow<LevelKitWindow>("Level Kit").minSize = new Vector2(300f, 300f); }

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        LevelKitGUI.Draw();
        EditorGUILayout.EndScrollView();
    }

    void OnEnable() { wantsMouseMove = true; }
    void OnInspectorUpdate() { Repaint(); }
}

[CustomEditor(typeof(LevelKit))]
public class LevelKitInspector : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        LevelKitGUI.Draw();
    }
}

[InitializeOnLoad]
public static class LevelKitGUI
{
    public const string KitFolder = "Assets/LevelKit/Prefabs";

    class Item
    {
        public string label, category, prefabPath;
        public Func<GameObject> make;
    }

    static List<Item> items;
    static readonly List<string> categories = new List<string>();
    static readonly Dictionary<string, bool> open = new Dictionary<string, bool>();
    static Item pending;

    static LevelKitGUI()
    {
        SceneView.duringSceneGui -= OnScene;
        SceneView.duringSceneGui += OnScene;
        EditorApplication.projectChanged += () => items = null;
    }

    // ------------------------------------------------------------------ what is on the palette

    static void Build()
    {
        items = new List<Item>();
        categories.Clear();

        Cat("Enemies");
        Folder("Enemies", "Assets/Resources/Enemies", n => !n.Contains("Model"));
        Make("Enemies", "Spawn Spot: 2 Spiders", () => Spot("Spawn Spot (Spiders)", "Assets/Resources/Enemies/Enemy Spider.prefab", 2, 4f, 30f));
        Make("Enemies", "Spawn Spot: 1 Drone", () => Spot("Spawn Spot (Drone)", "Assets/Resources/Enemies/Enemy Drone.prefab", 1, 8f, 60f));
        Make("Enemies", "Spawn Spot: empty", () => Spot("Spawn Spot", null, 2, 4f, 30f));
        Make("Enemies", "Spawn Pad (stand to spawn)", () => Pad());

        Cat("Rocks and Loot");
        Prefab("Rocks and Loot", "Assets/Resources/World/Loot Chest.prefab");
        Prefab("Rocks and Loot", "Assets/Prefabs/TrashPile.prefab");
        Make("Rocks and Loot", "Spawn Spot: 4 Stones", () => Spot("Spawn Spot (Stones)", KitFolder + "/Rocks and Loot/Stone.prefab", 4, 2.8f, 25f));
        Make("Rocks and Loot", "Spawn Spot: 2 Chests", () => Spot("Spawn Spot (Chests)", "Assets/Resources/World/Loot Chest.prefab", 2, 3f, 60f));

        Cat("Sand");
        Prefab("Sand", "Assets/SandPrototype/Prefabs/Sand Field.prefab");
        Make("Sand", "Sand Hole (no sand in this circle)", () => New<SandHole>("Sand Hole"));

        Cat("Ground");
        Make("Ground", "Crater", () =>
        {
            var go = New<CraterZone>("Crater");
            // a bowl you can walk into, with its natural wall. (Block Walls on + a short wall = a pit ringed with stone blocks.)
            Set(go, "radius", 6f); Set(go, "depth", 1.5f); Set(go, "rimHeight", 0.6f); Set(go, "wall", 4f); Set(go, "rimWidth", 3f);
            Bool(go, "blockWalls", false);
            return go;
        });
        Make("Ground", "Hill / Plateau", () =>
        {
            var go = New<HeightZone>("Hill");
            Set(go, "height", 2f); Set(go, "radius", 6f); Set(go, "edge", 2f); Enum(go, "shape", "Circle");
            return go;
        });
        Make("Ground", "Flat Pad (levels the ground)", () =>
        {
            var go = New<HeightZone>("Flat Pad");
            Set(go, "height", 0f); Set(go, "radius", 5f); Set(go, "edge", 2f); Set(go, "flatten", 1f); Enum(go, "shape", "Circle");
            return go;
        });
        Make("Ground", "Biome Patch", () => { var go = New<BiomeZone>("Biome Patch"); Set(go, "radius", 6f); Enum(go, "shape", "Circle"); return go; });

        Cat("Blockout");
        Make("Blockout", "Wall Block", WallBlock);

        Cat("Buildings");
        Folder("Buildings", "Assets/Prefabs/Buildings", null);

        Cat("Pickups");
        Folder("Pickups", "Assets/Prefabs/Weapons", null);
        Folder("Pickups", "Assets/Prefabs/Batteries", null);
        Prefab("Pickups", "Assets/Prefabs/Disk.prefab");

        Cat("Friends");
        Prefab("Friends", "Assets/Prefabs/CombatDrone.prefab");
        Prefab("Friends", "Assets/Prefabs/ScoutBot.prefab");

        // your own: every prefab in Assets/LevelKit/Prefabs/<Category>/
        if (AssetDatabase.IsValidFolder(KitFolder))
            foreach (var dir in AssetDatabase.GetSubFolders(KitFolder))
            {
                string cat = Path.GetFileName(dir);
                Cat(cat);
                Folder(cat, dir, null, false);
            }
    }

    static void Cat(string c) { if (!categories.Contains(c)) categories.Add(c); }

    static void Prefab(string cat, string path)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return;
        foreach (var it in items) if (it.prefabPath == path) return;
        string n = Path.GetFileNameWithoutExtension(path).Replace("Pickup_", "Weapon ").Replace("Outpost_", "Outpost ").Replace("_", " ");
        items.Add(new Item { label = n, category = cat, prefabPath = path });
    }

    static void Folder(string cat, string folder, Func<string, bool> filter, bool deep = true)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return;
        foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (!deep && Path.GetDirectoryName(p).Replace('\\', '/') != folder) continue;
            if (filter != null && !filter(Path.GetFileNameWithoutExtension(p))) continue;
            Prefab(cat, p);
        }
    }

    static void Make(string cat, string label, Func<GameObject> make) => items.Add(new Item { label = label, category = cat, make = make });

    static GameObject New<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        go.AddComponent<T>();
        return go;
    }

    static GameObject Spot(string name, string prefabPath, int count, float radius, float respawn)
    {
        var go = New<SpawnSpot>(name);
        var s = go.GetComponent<SpawnSpot>();
        s.prefab = prefabPath != null ? AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) : null;
        s.count = count; s.radius = radius; s.respawnSeconds = respawn;
        return go;
    }

    static GameObject Pad()
    {
        var go = New<SpawnPad>("Spawn Pad");
        var p = go.GetComponent<SpawnPad>();
        p.title = "SPIDER";
        p.prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Enemies/Enemy Spider.prefab");
        return go;
    }

    static void Set(GameObject go, string prop, float v)
    {
        foreach (var c in go.GetComponents<MonoBehaviour>())
        {
            var so = new SerializedObject(c);
            var p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Float) continue;
            p.floatValue = v; so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void Bool(GameObject go, string prop, bool v)
    {
        foreach (var c in go.GetComponents<MonoBehaviour>())
        {
            var so = new SerializedObject(c);
            var p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Boolean) continue;
            p.boolValue = v; so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ------------------------------------------------------------------ block-out pieces

    public const string BlockoutMaterialPath = "Assets/LevelKit/Materials/Blockout Wall.mat";

    /// The plain grey material of block-out walls (made the first time it is needed).
    public static Material BlockoutMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(BlockoutMaterialPath);
        if (m != null) return m;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        m = new Material(sh) { name = "Blockout Wall" };
        var grey = new Color(0.62f, 0.64f, 0.69f);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", grey);
        m.color = grey;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
        if (!AssetDatabase.IsValidFolder("Assets/LevelKit/Materials")) AssetDatabase.CreateFolder("Assets/LevelKit", "Materials");
        AssetDatabase.CreateAsset(m, BlockoutMaterialPath);
        return m;
    }

    /// One grey cube, 2 x 3 x 2 m, standing on its pivot: scale the object and it grows from the ground.
    static GameObject WallBlock()
    {
        var go = new GameObject("Wall Block");
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "Cube";
        cube.transform.SetParent(go.transform, false);
        cube.transform.localScale = new Vector3(2f, 3f, 2f);
        cube.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        cube.GetComponent<MeshRenderer>().sharedMaterial = BlockoutMaterial();
        return go;
    }

    /// The painted walls of the scene. 'create' = make the object when the scene has none (same grid as the Ground Paint).
    static BlockoutWalls Walls(bool create)
    {
        var w = UnityEngine.Object.FindFirstObjectByType<BlockoutWalls>(FindObjectsInactive.Include);
        if (w != null || !create) return w;
        var go = new GameObject("Blockout Walls");
        Undo.RegisterCreatedObjectUndo(go, "Paint walls");
        var kit = Kit();
        if (kit != null) go.transform.SetParent(kit.transform, false);
        go.transform.position = Vector3.zero;
        w = go.AddComponent<BlockoutWalls>();
        var gp = UnityEngine.Object.FindFirstObjectByType<GroundPaint>(FindObjectsInactive.Include);
        if (gp != null) { w.cellSize = gp.cellSize; w.width = gp.width; w.height = gp.height; w.center = gp.center; }
        go.GetComponent<MeshRenderer>().sharedMaterial = WallMaterial(w.look);
        return w;
    }

    /// Rock walls wear the ground's cliff material (the cliff colours of the biome they stand in), cubes the plain grey.
    static Material WallMaterial(BlockoutWalls.Look look)
    {
        if (look == BlockoutWalls.Look.Cubes) return BlockoutMaterial();
        var map = UnityEngine.Object.FindFirstObjectByType<BiomeMap>(FindObjectsInactive.Include);
        Material m = map != null ? map.cliffMaterial : null;
        if (m == null) m = AssetDatabase.LoadAssetAtPath<Material>("Assets/BiomePrototype/Materials/BiomeCliff.mat");
        return m != null ? m : BlockoutMaterial();
    }

    static LevelKit Kit() => UnityEngine.Object.FindFirstObjectByType<LevelKit>();

    static void Enum(GameObject go, string prop, string value)
    {
        foreach (var c in go.GetComponents<MonoBehaviour>())
        {
            var so = new SerializedObject(c);
            var p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Enum) continue;
            int i = Array.IndexOf(p.enumNames, value);
            if (i < 0) continue;
            p.enumValueIndex = i; so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ------------------------------------------------------------------ the palette

    /// The things used most: they get the big coloured tiles at the top and the full colour in their category.
    static readonly string[] Favourites =
    {
        "Enemy Spider", "Enemy Drone", "Spawn Spot: 2 Spiders", "Stone", "Loot Chest", "Sand Field",
        "Sand Hole (no sand in this circle)", "Crater", "Hill / Plateau", "Base", "Buddy Bot", "Spawn Pad (stand to spawn)",
        "Pump Mission", "TNT Rock", "Wall Block",
    };

    /// STARTER: the only things shown while the Starter switch is on (palette label, text on the tile).
    static readonly string[][] StarterItems =
    {
        new[] { "Stone", "Stone" },
        new[] { "Enemy Spider", "Enemy Spider" },
        new[] { "Loot Chest", "Chest" },
        new[] { "Base", "Base" },
        new[] { "Outpost Forge", "Forge  (pickaxe)" },
        new[] { "Outpost DigShop", "Dig Shop  (shovel)" },
        new[] { "Wall Block", "Wall Block  (grey cube)" },
        new[] { "Sand Field", "Sand Field  (set x, y size)" },
    };

    const string StarterPref = "AutoMars.LevelKit.Starter";
    static bool Starter
    {
        get { var k = Kit(); return k != null ? k.starter : EditorPrefs.GetBool(StarterPref, true); }
        set
        {
            var k = Kit();
            if (k != null) { Undo.RecordObject(k, "Level Kit starter"); k.starter = value; EditorUtility.SetDirty(k); }
            EditorPrefs.SetBool(StarterPref, value);
        }
    }

    static readonly Color Orange = new Color(1f, 0.62f, 0.15f);
    static string search = "";
    static GUIStyle tileText, tileTextDark, headText, bannerText;

    static Color CatColour(string cat)
    {
        switch (cat)
        {
            case "Enemies": return new Color(0.78f, 0.27f, 0.22f);
            case "Rocks and Loot": return new Color(0.82f, 0.53f, 0.12f);
            case "Sand": return new Color(0.66f, 0.58f, 0.28f);
            case "Ground": return new Color(0.33f, 0.55f, 0.30f);
            case "Buildings": return new Color(0.22f, 0.47f, 0.78f);
            case "Pickups": return new Color(0.56f, 0.37f, 0.78f);
            case "Friends": return new Color(0.12f, 0.62f, 0.57f);
            case "Missions": return new Color(0.80f, 0.36f, 0.55f);
            case "Blockout": return new Color(0.45f, 0.50f, 0.58f);
            default: return new Color(0.42f, 0.45f, 0.52f);
        }
    }

    static void Styles()
    {
        if (tileText != null) return;
        tileText = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft, fontSize = 11, clipping = TextClipping.Clip, wordWrap = false };
        tileText.normal.textColor = tileText.hover.textColor = Color.white;
        tileTextDark = new GUIStyle(tileText);
        tileTextDark.normal.textColor = tileTextDark.hover.textColor = new Color(0.1f, 0.1f, 0.12f);
        headText = new GUIStyle(tileText) { fontSize = 12 };
        bannerText = new GUIStyle(tileText) { fontSize = 15 };
    }

    /// A flat coloured button: icon, text, lighter while the mouse is over it, outlined while it is the active one.
    static bool Tile(string label, Texture icon, Color c, float height, bool on, string tip = null)
    {
        Rect r = GUILayoutUtility.GetRect(70f, height, GUILayout.ExpandWidth(true));
        r = new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f);
        bool hover = r.Contains(Event.current.mousePosition);
        Color bg = on ? Orange : hover ? Color.Lerp(c, Color.white, 0.18f) : c;
        EditorGUI.DrawRect(r, bg);
        EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2f, r.width, 2f), new Color(0f, 0f, 0f, 0.28f));
        EditorGUI.DrawRect(new Rect(r.x, r.y, 3f, r.height), new Color(1f, 1f, 1f, on ? 0.9f : 0.22f));
        float x = r.x + 8f;
        if (icon != null)
        {
            float s = height - 8f;
            GUI.DrawTexture(new Rect(r.x + 6f, r.y + 3f, s, s), icon, ScaleMode.ScaleToFit);
            x = r.x + s + 10f;
        }
        bool dark = bg.r * 0.3f + bg.g * 0.59f + bg.b * 0.11f > 0.62f;
        GUI.Label(new Rect(x, r.y, r.xMax - x - 3f, r.height - 1f), new GUIContent(label, tip), dark ? tileTextDark : tileText);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    /// A coloured bar with a title. Returns the rect, so it can be clicked (category fold).
    static Rect Bar(string title, Color c, GUIStyle style, float height, string right = null)
    {
        Rect r = GUILayoutUtility.GetRect(70f, height, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(r, c);
        GUI.Label(new Rect(r.x + 8f, r.y, r.width - 12f, r.height), title, style);
        if (right != null)
        {
            var st = new GUIStyle(tileText) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Normal };
            GUI.Label(new Rect(r.x + 8f, r.y, r.width - 16f, r.height), right, st);
        }
        return r;
    }

    static Texture Icon(Item it, bool big)
    {
        if (it.prefabPath == null) return null;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(it.prefabPath);
        if (asset == null) return null;
        Texture t = big ? AssetPreview.GetAssetPreview(asset) : null;   // the rendered picture (comes a moment later)
        return t != null ? t : AssetPreview.GetMiniThumbnail(asset);
    }

    static void Toggle(Item it)
    {
        pending = pending == it ? null : it;
        GroundPaintEditor.painting = false;
        EndStroke(); brush = Brush.None;
        if (pending != null && SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Focus();
        SceneView.RepaintAll();
    }

    static int Columns(float tile) => Mathf.Clamp(Mathf.FloorToInt((EditorGUIUtility.currentViewWidth - 24f) / tile), 1, 5);

    public static void Draw()
    {
        if (items == null) Build();
        Styles();
        if (Event.current.type == EventType.MouseMove) HandleUtility.Repaint();
        bool starter = Starter;

        // ---- banner
        Bar("LEVEL KIT", new Color(0.13f, 0.14f, 0.18f), bannerText, 30f, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        if (Tile(starter ? "STARTER:  ON   -   only the basics for a first block-out   (click = show everything)"
                         : "STARTER:  OFF   -   everything is shown   (click = only the basics)",
                 null, starter ? new Color(0.16f, 0.5f, 0.36f) : new Color(0.3f, 0.32f, 0.4f), 26f, false))
        {
            Starter = !starter;
            GUIUtility.ExitGUI();   // the palette is laid out differently now: draw it again from the top
        }
        if (pending != null)
        {
            if (Tile("PLACING:  " + pending.label + "      click on the ground   -   Shift = more   -   Esc or click here = stop", null, Orange, 34f, true)) pending = null;
        }
        else if (brush != Brush.None)
        {
            if (Tile("PAINTING " + (brush == Brush.Sand ? "SAND" : "WALLS") + ":      drag on the ground   -   Ctrl = erase   -   Esc or click here = stop", null, Orange, 34f, true)) StopBrush();
        }
        else EditorGUILayout.HelpBox("Click a tile, then click on the ground in the Scene view. The new object is selected so you can move it and change its numbers.", MessageType.None);

        string find = "";
        if (!starter)
        {
            GUILayout.Space(2);
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            find = search.Trim().ToLowerInvariant();
        }

        if (starter)
        {
            // ---- the basics: big tiles with a picture
            GUILayout.Space(4);
            Bar("PLACE", new Color(0.2f, 0.21f, 0.26f), headText, 20f, "click a tile, then the ground");
            int cols = Columns(170f), n = 0;
            EditorGUILayout.BeginHorizontal();
            foreach (var pair in StarterItems)
            {
                var it = items.Find(x => x.label == pair[0]);
                if (it == null) continue;
                if (n > 0 && n % cols == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
                n++;
                if (Tile(pair[1], Icon(it, true), CatColour(it.category), 40f, pending == it, it.prefabPath ?? "made on the spot")) Toggle(it);
            }
            for (; n % cols != 0; n++) GUILayoutUtility.GetRect(70f, 40f, GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();
        }
        else if (find.Length == 0)
        {
            // ---- the most used things: big tiles with a picture
            GUILayout.Space(4);
            Bar("MOST USED", new Color(0.2f, 0.21f, 0.26f), headText, 20f);
            int cols = Columns(170f), n = 0;
            EditorGUILayout.BeginHorizontal();
            foreach (var name in Favourites)
            {
                var it = items.Find(x => x.label == name);
                if (it == null) continue;
                if (n > 0 && n % cols == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
                n++;
                if (Tile(it.label.Split('(')[0].Trim(), Icon(it, true), CatColour(it.category), 40f, pending == it, it.category)) Toggle(it);
            }
            for (; n % cols != 0; n++) GUILayoutUtility.GetRect(70f, 40f, GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();
        }

        GroundGUI(starter);
        WallsGUI();
        SandGUI();
        if (!starter) CategoriesGUI(find);
        SelectedGUI();
    }

    static void GroundGUI(bool starter)
    {
        // ---- ground and biomes
        GUILayout.Space(6);
        Bar("PAINT GROUND", new Color(0.3f, 0.42f, 0.24f), headText, 22f);
        var paint = UnityEngine.Object.FindFirstObjectByType<GroundPaint>(FindObjectsInactive.Include);
        if (paint == null) EditorGUILayout.HelpBox("This scene has no Ground Paint object.", MessageType.Info);
        else
        {
            bool drawing = GroundPaintEditor.painting && Selection.activeGameObject == paint.gameObject;
            if (Tile(drawing ? "DRAWING - click here to stop" : "Draw in the Scene view (pick what to draw below)", null, new Color(0.26f, 0.36f, 0.22f), 26f, drawing))
            {
                GroundPaintEditor.painting = !drawing;
                if (!drawing) { Selection.activeGameObject = paint.gameObject; pending = null; EndStroke(); brush = Brush.None; }
                SceneView.RepaintAll();
            }
            GroundPaintEditor.brush = EditorGUILayout.IntSlider("Brush size (cells of " + paint.cellSize.ToString("0.#") + " m)", GroundPaintEditor.brush, 1, 10);
            int cols = Columns(190f), n = 0;
            EditorGUILayout.BeginHorizontal();
            if (Tile("Nothing (a hole: no ground)", null, new Color(0.14f, 0.15f, 0.2f), 24f, drawing && GroundPaintEditor.selected == 0)) Pick(paint, 0);
            n++;
            for (int i = 0; i < paint.areas.Count; i++)
            {
                var a = paint.areas[i];
                if (n % cols == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
                n++;
                Color c = a.colour; c.a = 1f;
                if (Tile(a.name, null, c, 24f, drawing && GroundPaintEditor.selected == i + 1, a.biome != null ? "Biome: " + a.biome.name : "No biome set")) Pick(paint, i + 1);
            }
            for (; n % cols != 0; n++) GUILayoutUtility.GetRect(70f, 24f, GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();

            if (starter) return;

            // a biome that has no area yet: one click makes the area and picks it
            var others = new List<BiomeDef>();
            foreach (var g in AssetDatabase.FindAssets("t:BiomeDef"))
            {
                var b = AssetDatabase.LoadAssetAtPath<BiomeDef>(AssetDatabase.GUIDToAssetPath(g));
                if (b != null && !paint.areas.Exists(x => x.biome == b)) others.Add(b);
            }
            if (others.Count > 0)
            {
                GUILayout.Label("More biomes (click = a new area with this biome)", EditorStyles.miniLabel);
                n = 0;
                EditorGUILayout.BeginHorizontal();
                foreach (var b in others)
                {
                    if (n > 0 && n % cols == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
                    n++;
                    Color c = b.groundA; c.a = 1f;
                    if (Tile("+  " + b.name, null, Color.Lerp(c, new Color(0.2f, 0.2f, 0.22f), 0.35f), 20f, false))
                    {
                        Undo.RecordObject(paint, "Add ground area");
                        paint.areas.Add(new GroundPaint.Area { name = b.name, biome = b, colour = c });
                        EditorUtility.SetDirty(paint);
                        Pick(paint, paint.areas.Count);
                    }
                }
                for (; n % cols != 0; n++) GUILayoutUtility.GetRect(70f, 20f, GUILayout.ExpandWidth(true));
                EditorGUILayout.EndHorizontal();
            }
        }
    }

    static void CategoriesGUI(string find)
    {
        // ---- everything that can be placed, one coloured block per category
        foreach (var cat in categories)
        {
            var list = items.FindAll(x => x.category == cat && (find.Length == 0 || x.label.ToLowerInvariant().Contains(find)));
            if (list.Count == 0) continue;
            GUILayout.Space(6);
            if (!open.TryGetValue(cat, out bool on)) on = true;
            Color cc = CatColour(cat);
            Rect bar = Bar((on || find.Length > 0 ? "▼  " : "►  ") + cat.ToUpperInvariant(), cc, headText, 22f, list.Count.ToString());
            if (GUI.Button(bar, GUIContent.none, GUIStyle.none)) on = !on;
            open[cat] = on;
            if (!on && find.Length == 0) continue;
            Color quiet = Color.Lerp(cc, new Color(0.2f, 0.2f, 0.23f), 0.62f);
            int cols = Columns(170f), n = 0;
            EditorGUILayout.BeginHorizontal();
            foreach (var it in list)
            {
                if (n > 0 && n % cols == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
                n++;
                bool fav = Array.IndexOf(Favourites, it.label) >= 0;
                if (Tile(it.label, Icon(it, false), fav ? Color.Lerp(cc, Color.black, 0.12f) : quiet, 24f, pending == it, it.prefabPath ?? "made on the spot")) Toggle(it);
            }
            for (; n % cols != 0; n++) GUILayoutUtility.GetRect(70f, 24f, GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();
        }
    }

    static void SelectedGUI()
    {
        // ---- the selected object
        GUILayout.Space(8);
        var sel = Selection.activeGameObject;
        Bar("SELECTED", new Color(0.2f, 0.21f, 0.26f), headText, 20f, sel != null ? sel.name : "nothing");
        using (new EditorGUI.DisabledScope(sel == null || EditorUtility.IsPersistent(sel)))
        {
            EditorGUILayout.BeginHorizontal();
            if (Tile("+ Loot Drop", null, CatColour("Rocks and Loot"), 26f, false, "What it drops: material, amount from - to, chance. Needs a Health on the object (enemies, rocks, chests have one)") && sel != null)
            {
                var h = sel.GetComponent<Health>();
                if (h == null) h = sel.GetComponentInChildren<Health>();
                if (h == null) EditorUtility.DisplayDialog("Level Kit", "'" + sel.name + "' has no Health, so nothing can break or kill it. Loot Drop goes on enemies, rocks and chests.", "OK");
                else if (h.GetComponent<LootDrop>() == null)
                {
                    var l = Undo.AddComponent<LootDrop>(h.gameObject);
                    l.loot.Add(new LootDrop.Line());
                    Selection.activeGameObject = h.gameObject;
                }
            }
            if (Tile("Snap to ground", null, CatColour("Ground"), 26f, false) && sel != null)
                foreach (var g in Selection.gameObjects)
                {
                    Undo.RecordObject(g.transform, "Snap to ground");
                    Vector3 p = g.transform.position; p.y = GroundUtil.Height(p, p.y); g.transform.position = p;
                }
            if (Tile("Frame in Scene view", null, new Color(0.3f, 0.32f, 0.4f), 26f, false) && sel != null && SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.FrameSelected();
            EditorGUILayout.EndHorizontal();
        }
        GUILayout.Space(4);
        EditorGUILayout.HelpBox("Your own prefabs: drop them into " + KitFolder + "/<Category>/ and they show up here (a new folder = a new category).", MessageType.None);
    }

    // ------------------------------------------------------------------ the wall brush and the sand brush

    enum Brush { None, Sand, Wall }
    static Brush brush;
    static bool erase;
    static float sandRadius = 1.5f;   // metres
    static int sandLevel;             // hardness of the sand that is painted (0 = soft)
    static int wallBrush = 1;         // radius in cells
    static int wallLevel = 2;         // how many levels high the painted wall is

    static void StartBrush(Brush b, bool er)
    {
        EndStroke();
        if (brush == b && erase == er) { brush = Brush.None; SceneView.RepaintAll(); return; }
        brush = b; erase = er;
        pending = null;
        GroundPaintEditor.painting = false;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Focus();
        SceneView.RepaintAll();
    }

    static void StopBrush() { EndStroke(); brush = Brush.None; SceneView.RepaintAll(); }

    static float WallCell()
    {
        var w = Walls(false);
        if (w != null) return w.cellSize;
        var gp = UnityEngine.Object.FindFirstObjectByType<GroundPaint>(FindObjectsInactive.Include);
        return gp != null ? gp.cellSize : 2f;
    }

    static void WallsGUI()
    {
        GUILayout.Space(6);
        Color c = CatColour("Blockout");
        Bar("PAINT WALLS", c, headText, 22f);
        EditorGUILayout.BeginHorizontal();
        if (Tile("Paint walls", null, Color.Lerp(c, Color.black, 0.15f), 26f, brush == Brush.Wall && !erase, "Drag on the ground: the painted cells become one piece of rock wall the player can't pass")) StartBrush(Brush.Wall, false);
        if (Tile("Erase walls", null, new Color(0.14f, 0.15f, 0.2f), 26f, brush == Brush.Wall && erase)) StartBrush(Brush.Wall, true);
        EditorGUILayout.EndHorizontal();
        // how high the brush paints: painting over a wall changes its height
        EditorGUILayout.BeginHorizontal();
        for (int lv = 1; lv <= 4; lv++)
            if (Tile("Height " + lv, null, wallLevel == lv ? Color.Lerp(c, Color.white, 0.25f) : new Color(0.2f, 0.21f, 0.26f), 22f, false, "Paint walls " + lv + " level" + (lv > 1 ? "s" : "") + " high. Painting over a wall changes its height")) wallLevel = lv;
        EditorGUILayout.EndHorizontal();
        wallBrush = EditorGUILayout.IntSlider("Brush size (cells of " + WallCell().ToString("0.#") + " m)", wallBrush, 1, 6);
        var walls = Walls(false);
        if (walls != null)
        {
            EditorGUI.BeginChangeCheck();
            float h = EditorGUILayout.Slider("Height of one level (m)", walls.wallHeight, 0.5f, 6f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(walls, "Wall height");
                walls.wallHeight = h;
                EditorUtility.SetDirty(walls);
                walls.Rebuild();
            }
            // the look: one piece of rock in the biome's cliff colours, or plain grey cubes
            EditorGUILayout.BeginHorizontal();
            bool rock = walls.look == BlockoutWalls.Look.Rock;
            if (Tile("Look: rock (one piece)", null, rock ? Color.Lerp(c, Color.black, 0.15f) : new Color(0.2f, 0.21f, 0.26f), 22f, false) && !rock) SetWallLook(walls, BlockoutWalls.Look.Rock);
            if (Tile("Look: grey cubes", null, !rock ? Color.Lerp(c, Color.black, 0.15f) : new Color(0.2f, 0.21f, 0.26f), 22f, false) && rock) SetWallLook(walls, BlockoutWalls.Look.Cubes);
            EditorGUILayout.EndHorizontal();
        }
    }

    static void SetWallLook(BlockoutWalls walls, BlockoutWalls.Look look)
    {
        var rend = walls.GetComponent<MeshRenderer>();
        Undo.RecordObjects(new UnityEngine.Object[] { walls, rend }, "Wall look");
        walls.look = look;
        rend.sharedMaterial = WallMaterial(look);
        EditorUtility.SetDirty(walls); EditorUtility.SetDirty(rend);
        walls.Rebuild();
    }

    static void SandGUI()
    {
        GUILayout.Space(6);
        Color c = CatColour("Sand");
        Bar("PAINT SAND", c, headText, 22f);
        EditorGUILayout.BeginHorizontal();
        if (Tile("Paint sand", null, Color.Lerp(c, Color.black, 0.1f), 26f, brush == Brush.Sand && !erase, "Drag on the ground. Starts on sand = that field grows. Starts on bare ground = a new field")) StartBrush(Brush.Sand, false);
        if (Tile("Erase sand", null, new Color(0.14f, 0.15f, 0.2f), 26f, brush == Brush.Sand && erase)) StartBrush(Brush.Sand, true);
        EditorGUILayout.EndHorizontal();
        sandRadius = EditorGUILayout.Slider("Brush size (m)", sandRadius, 0.5f, 6f);
        sandLevel = EditorGUILayout.IntSlider(new GUIContent("Sand level (0 = soft)", "0 = normal sand. 1 and up = tough crusted sand: the shovel / gun needs at least this level. A stroke only joins sand of the same level"), sandLevel, 0, 5);
        GUILayout.Label("Each painted patch is a Sand Field: select it for height, lumps, level, reward, colour.", EditorStyles.miniLabel);
    }

    static bool stroke, strokeErase;
    static SandField strokeField;
    static BlockoutWalls strokeWalls;
    static readonly List<SandField> touched = new List<SandField>();
    static readonly int BrushHint = "AutoMarsLevelKitBrush".GetHashCode();

    /// Sand the brush may touch: fields of the open scene, but not the sand cover an outpost keeps over its ruin.
    static bool InScene(SandField f) => f != null && f.isActiveAndEnabled && !EditorUtility.IsPersistent(f) && f.gameObject.scene.IsValid()
        && UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() == null && f.GetComponentInParent<OutpostSite>() == null;

    static Vector3 lastStrokePoint;

    static void BrushScene(SceneView sv)
    {
        if (Application.isPlaying) return;
        Event e = Event.current;
        int id = GUIUtility.GetControlID(BrushHint, FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { StopBrush(); e.Use(); return; }
        if (e.rawType == EventType.MouseUp && stroke)
        {
            EndStroke();
            if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
            e.Use();
            return;
        }

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!GroundUtil.Raycast(ray, out Vector3 p)) return;
        bool er = stroke ? strokeErase : erase || e.control;
        float radius = brush == Brush.Sand ? sandRadius : (wallBrush - 0.5f) * WallCell();
        if (e.type == EventType.Repaint)
        {
            if (brush == Brush.Sand) SandOverlay();
            Handles.color = er ? new Color(1f, 0.35f, 0.25f) : Color.white;
            Handles.DrawWireDisc(p + Vector3.up * 0.1f, Vector3.up, radius, 2.5f);
        }
        if (e.type == EventType.MouseMove) sv.Repaint();
        if (e.alt || e.button != 0) return;
        if (e.type == EventType.MouseDown || (e.type == EventType.MouseDrag && stroke))
        {
            if (!stroke)
            {
                stroke = true; strokeErase = er; strokeField = null; strokeWalls = null; touched.Clear();
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName(brush == Brush.Sand ? "Paint sand" : "Paint walls");
                GUIUtility.hotControl = id;
                lastStrokePoint = p;
            }
            // a fast drag: fill in the points between this mouse position and the last one, so the stroke has no gaps
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(lastStrokePoint, p) / Mathf.Max(0.25f, radius * 0.5f)), 1, 200);
            for (int k = 1; k <= steps; k++)
            {
                Vector3 q = Vector3.Lerp(lastStrokePoint, p, k / (float)steps);
                if (brush == Brush.Sand) SandStroke(q, radius); else WallStroke(q, radius);
            }
            lastStrokePoint = p;
            e.Use();
            sv.Repaint();
        }
    }

    static void Touch(SandField f)
    {
        if (touched.Contains(f)) return;
        Undo.RecordObjects(new UnityEngine.Object[] { f, f.transform }, "Paint sand");
        f.holdBuild = true;
        touched.Add(f);
    }

    static void SandStroke(Vector3 p, float radius)
    {
        if (strokeErase)
        {
            // the eraser works on every sand field it touches, whatever its level
            foreach (var f in new List<SandField>(SandField.All))
            {
                if (!InScene(f) || !f.PaintNear(p, radius)) continue;
                Touch(f);
                f.PaintCircle(p, radius, false);
            }
            return;
        }
        if (strokeField == null)
        {
            // the stroke goes on in the sand it starts on (same level only); on bare ground it starts a new field
            foreach (var f in SandField.All)
                if (InScene(f) && f.hardness == sandLevel && f.PaintNear(p, radius * 0.5f + 0.5f)) { strokeField = f; break; }
            if (strokeField == null) strokeField = NewSand(p);
            if (strokeField == null) return;
        }
        Touch(strokeField);
        strokeField.PaintCircle(p, radius, true);
    }

    static SandField NewSand(Vector3 p)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SandPrototype/Prefabs/Sand Field.prefab");
        if (asset == null) { Debug.LogWarning("Level Kit: Assets/SandPrototype/Prefabs/Sand Field.prefab is missing, can't paint sand."); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        Undo.RegisterCreatedObjectUndo(go, "Paint sand");
        var kit = Kit();
        if (kit != null) go.transform.SetParent(kit.Group("Sand"), true);
        go.name = sandLevel > 0 ? "Tough Sand Lv " + sandLevel + " (painted)" : "Sand (painted)";
        var f = go.GetComponent<SandField>();
        f.holdBuild = true;
        go.transform.position = p;
        f.paintCell = 1f;
        f.StartEmptyPaint(3, 3);
        f.hardness = sandLevel;
        f.seed = UnityEngine.Random.Range(1, 9999);
        f.rewardPerSquareMetre = 2.4f * (1f + 0.75f * sandLevel);   // 60 for a soft 5 x 5 m patch, like the Sand Field prefab
        if (sandLevel > 0) { f.hueShift = -12f; f.saturation = 1.05f; f.brightness = 0.86f; }   // the darker burnt orange of crusted sand
        touched.Add(f);
        return f;
    }

    static void WallStroke(Vector3 p, float radius)
    {
        if (strokeWalls == null)
        {
            strokeWalls = Walls(!strokeErase);
            if (strokeWalls == null) return;
            Undo.RecordObject(strokeWalls, "Paint walls");
        }
        if (!strokeWalls.PaintCircle(p, radius, strokeErase ? 0 : wallLevel)) return;
        strokeWalls.Rebuild();
        EditorUtility.SetDirty(strokeWalls);
    }

    /// The mouse was released (or the brush was switched off): the painted sand is built now.
    static void EndStroke()
    {
        if (!stroke) return;
        stroke = false;
        foreach (var f in touched)
        {
            if (f == null) continue;
            f.holdBuild = false;
            if (!f.TrimPaint()) { Undo.DestroyObjectImmediate(f.gameObject); continue; }   // everything was erased
            f.Build();
            f.ApplyColour();
            EditorUtility.SetDirty(f);
            if (PrefabUtility.IsPartOfPrefabInstance(f))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(f.transform);
            }
        }
        touched.Clear();
        strokeField = null; strokeWalls = null;
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    }

    /// Where sand is painted: one rectangle per run of painted cells (the sand mesh itself is only rebuilt on mouse-up).
    static void SandOverlay()
    {
        var verts = new Vector3[4];
        var clear = new Color(0f, 0f, 0f, 0f);
        foreach (var f in SandField.All)
        {
            if (!InScene(f) || !f.painted) continue;
            Color face = f.hardness > 0 ? new Color(1f, 0.5f, 0.2f, 0.3f) : new Color(1f, 0.85f, 0.3f, 0.3f);
            Vector3 up = Vector3.up * 0.15f;
            for (int z = 0; z < f.PaintH; z++)
            {
                int x = 0;
                while (x < f.PaintW)
                {
                    if (!f.PaintAt(x, z)) { x++; continue; }
                    int x1 = x + 1;
                    while (x1 < f.PaintW && f.PaintAt(x1, z)) x1++;
                    verts[0] = f.PaintPoint(x, z) + up; verts[1] = f.PaintPoint(x1, z) + up;
                    verts[2] = f.PaintPoint(x1, z + 1) + up; verts[3] = f.PaintPoint(x, z + 1) + up;
                    Handles.DrawSolidRectangleWithOutline(verts, face, clear);
                    x = x1;
                }
            }
        }
    }

    static void Pick(GroundPaint paint, int value)
    {
        GroundPaintEditor.selected = value;
        GroundPaintEditor.painting = true;
        pending = null;
        EndStroke(); brush = Brush.None;
        Selection.activeGameObject = paint.gameObject;
        SceneView.RepaintAll();
    }

    // ------------------------------------------------------------------ placing in the Scene view

    static void OnScene(SceneView sv)
    {
        if (brush != Brush.None) { BrushScene(sv); return; }
        if (pending == null) return;
        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { pending = null; e.Use(); return; }

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!GroundUtil.Raycast(ray, out Vector3 p)) return;
        if (e.type == EventType.Repaint)
        {
            Handles.color = new Color(1f, 0.8f, 0.2f);
            Handles.DrawWireDisc(p + Vector3.up * 0.05f, Vector3.up, 1f);
            Handles.DrawLine(p, p + Vector3.up * 2f);
            Handles.Label(p + Vector3.up * 2.4f, pending.label);
        }
        if (e.type == EventType.MouseMove) sv.Repaint();
        if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            var kit = UnityEngine.Object.FindFirstObjectByType<LevelKit>();
            Place(pending, p, kit);
            if (!(e.shift && (kit == null || kit.keepPlacingWithShift))) pending = null;
            e.Use();
        }
    }

    static GameObject Place(Item it, Vector3 pos, LevelKit kit)
    {
        GameObject go;
        if (it.prefabPath != null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(it.prefabPath);
            if (asset == null) return null;
            go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        }
        else go = it.make();
        if (go == null) return null;
        Undo.RegisterCreatedObjectUndo(go, "Place " + it.label);
        if (kit != null) go.transform.SetParent(kit.Group(it.category), true);
        if (kit != null && !kit.snapToGround) pos.y = 0f;
        go.transform.position = pos;
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        return go;
    }

    /// Places a palette item by its button text from code (the scene builders use it). Null if there is no such item.
    public static GameObject PlaceByLabel(string label, Vector3 pos, LevelKit kit)
    {
        if (items == null) Build();
        foreach (var it in items) if (it.label == label) return Place(it, pos, kit);
        return null;
    }
}
