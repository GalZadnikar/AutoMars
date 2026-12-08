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
///  - things made on the spot (spawn spot, spawn pad, sand hole, crater, hill, biome patch).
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
            Set(go, "radius", 6f); Set(go, "depth", 2f); Set(go, "rimHeight", 0.8f); Set(go, "wall", 2f); Set(go, "rimWidth", 2f);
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
        "Pump Mission", "TNT Rock",
    };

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
        if (pending != null && SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Focus();
        SceneView.RepaintAll();
    }

    static int Columns(float tile) => Mathf.Clamp(Mathf.FloorToInt((EditorGUIUtility.currentViewWidth - 24f) / tile), 1, 5);

    public static void Draw()
    {
        if (items == null) Build();
        Styles();
        if (Event.current.type == EventType.MouseMove) HandleUtility.Repaint();

        // ---- banner
        Bar("LEVEL KIT", new Color(0.13f, 0.14f, 0.18f), bannerText, 30f, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        if (pending != null)
        {
            if (Tile("PLACING:  " + pending.label + "      click on the ground   -   Shift = more   -   Esc or click here = stop", null, Orange, 34f, true)) pending = null;
        }
        else EditorGUILayout.HelpBox("Click a tile, then click on the ground in the Scene view. The new object is selected so you can move it and change its numbers.", MessageType.None);

        GUILayout.Space(2);
        search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
        string find = search.Trim().ToLowerInvariant();

        // ---- the most used things: big tiles with a picture
        if (find.Length == 0)
        {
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

        // ---- ground and biomes
        GUILayout.Space(6);
        Bar("DRAW GROUND AND BIOMES", new Color(0.3f, 0.42f, 0.24f), headText, 22f);
        var paint = UnityEngine.Object.FindFirstObjectByType<GroundPaint>(FindObjectsInactive.Include);
        if (paint == null) EditorGUILayout.HelpBox("This scene has no Ground Paint object.", MessageType.Info);
        else
        {
            bool drawing = GroundPaintEditor.painting && Selection.activeGameObject == paint.gameObject;
            if (Tile(drawing ? "DRAWING - click here to stop" : "Draw in the Scene view (pick what to draw below)", null, new Color(0.26f, 0.36f, 0.22f), 26f, drawing))
            {
                GroundPaintEditor.painting = !drawing;
                if (!drawing) { Selection.activeGameObject = paint.gameObject; pending = null; }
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

    static void Pick(GroundPaint paint, int value)
    {
        GroundPaintEditor.selected = value;
        GroundPaintEditor.painting = true;
        pending = null;
        Selection.activeGameObject = paint.gameObject;
        SceneView.RepaintAll();
    }

    // ------------------------------------------------------------------ placing in the Scene view

    static void OnScene(SceneView sv)
    {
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
