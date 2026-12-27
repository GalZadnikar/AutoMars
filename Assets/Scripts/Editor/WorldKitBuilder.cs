using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// Makes the building blocks of the living world as prefabs, so they can be placed by hand from the Level Kit palette:
///   Scrap      Assets/LevelKit/Prefabs/Scrap        things to smash with the pickaxe (small, medium, big = pickaxe level 2)
///   Life       Assets/LevelKit/Prefabs/Life         herds of harmless animals, grass, a whole oasis
///   Smelter    Assets/Prefabs/Buildings/Outposts/Outpost_Smelter.prefab
/// "Missing ones" never touches a prefab that is already there; the Rebuild items make them again.
public static class WorldKitBuilder
{
    const string Scrap = "Assets/LevelKit/Prefabs/Scrap", Life = "Assets/LevelKit/Prefabs/Life", Props = "Assets/PolygonSciFiCity/Prefabs/Props/";
    const string SmelterPath = "Assets/Prefabs/Buildings/Outposts/Outpost_Smelter.prefab", MatFolder = "Assets/Materials/Smelter";

    [MenuItem("Tools/AutoMars/Progression/Build World Kit (missing prefabs)", priority = 1)]
    public static void Build() { BuildScrap(false); BuildLife(false); BuildSmelter(false); BuildRobotBay(false); AssetDatabase.SaveAssets(); }
    [MenuItem("Tools/AutoMars/Progression/Rebuild Robot Bay Prefab")] static void ReBay() { BuildRobotBay(true); AssetDatabase.SaveAssets(); }
    [MenuItem("Tools/AutoMars/Progression/Rebuild Scrap Prefabs")] static void ReScrap() { BuildScrap(true); AssetDatabase.SaveAssets(); }
    [MenuItem("Tools/AutoMars/Progression/Rebuild Smelter Prefab")] static void ReSmelter() { BuildSmelter(true); AssetDatabase.SaveAssets(); }

    [MenuItem("Tools/AutoMars/Progression/Make the Rover Panel (UI)", priority = 20)]
    public static void MakeRoverPanel()
    {
        var safe = GameObject.Find("UI Canvas");
        var t = safe != null ? safe.transform.Find("MobileUI/SafeArea") : null;
        if (t == null) { Debug.LogError("[Rover] no UI Canvas/MobileUI/SafeArea in this scene"); return; }
        var old = t.Find("RoverPanel");
        var go = old != null ? old.gameObject : new GameObject("RoverPanel", typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(t, false);
        var op = t.Find("OutpostPanel");
        if (op != null) go.transform.SetSiblingIndex(op.GetSiblingIndex() + 1);
        var p = go.GetComponent<RoverPanel>();
        if (p == null) p = go.AddComponent<RoverPanel>();
        p.Build();
        p.panel.gameObject.SetActive(false);
        EditorUtility.SetDirty(go);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
    }

    // ------------------------------------------------------------------ scrap

    enum Size { Small, Medium, Big }

    public static void BuildScrap(bool again)
    {
        Directory.CreateDirectory(Scrap);
        AssetDatabase.Refresh();
        // name, model, size, how it lies (euler), sunk into the ground (m), scale
        One("Scrap Pipes", "SM_Prop_Pipes_01", Size.Small, new Vector3(0f, 0f, 4f), 0.02f, 0.85f);
        One("Scrap Bent Pipe", "SM_Prop_Pipes_02", Size.Small, new Vector3(8f, 0f, 0f), -0.06f, 1f);
        One("Scrap Valve", "SM_Prop_Pipes_03", Size.Small, new Vector3(20f, 30f, 70f), -0.05f, 1.2f);
        One("Scrap Gears", "SM_Prop_Cog_01", Size.Small, new Vector3(12f, 0f, 9f), 0f, 2.2f);
        One("Scrap Arm", "SM_Prop_Robotic_Part_04", Size.Small, new Vector3(0f, 0f, 12f), 0.05f, 1.35f);
        One("Scrap Plate", "SM_Prop_Robotic_Part_02", Size.Small, new Vector3(6f, 0f, -5f), 0.02f, 1.4f);
        One("Scrap Leg", "SM_Prop_Robotic_Part_05", Size.Small, new Vector3(0f, 0f, 8f), 0f, 1.4f);
        One("Scrap Joint", "SM_Prop_Robotic_Part_01", Size.Small, new Vector3(10f, 0f, 14f), 0.03f, 1.5f);
        One("Scrap Tank", "SM_Prop_Cylinder_02", Size.Small, new Vector3(0f, 0f, 84f), -0.2f, 1.25f);
        One("Scrap Vent", "SM_Prop_Vent_04", Size.Medium, new Vector3(9f, 0f, -6f), 0.25f, 0.8f);
        One("Scrap Chimney", "SM_Prop_Vent_03", Size.Medium, new Vector3(0f, 0f, 82f), -0.42f, 0.85f);
        One("Scrap Cooler", "SM_Prop_AirConditioningUnit_01", Size.Medium, new Vector3(-8f, 0f, 11f), 0.1f, 1.35f);
        One("Scrap Fan Box", "SM_Prop_AirConditioningUnit_02", Size.Medium, new Vector3(12f, 0f, 5f), 0.12f, 1.35f);
        One("Scrap Beams", "SM_Prop_Beams_01", Size.Medium, new Vector3(3f, 0f, 0f), -0.12f, 0.62f);
        One("Scrap Crate", "SM_Prop_Crate_01", Size.Medium, new Vector3(0f, 0f, 10f), 0.08f, 1.15f);
        One("Scrap Robot Parts", "SM_Prop_Box_RobotParts_01", Size.Medium, new Vector3(0f, 0f, 0f), 0.05f, 1.1f);
        One("Scrap Barrier", "SM_Prop_Barrier_02", Size.Medium, new Vector3(0f, 0f, 76f), -0.2f, 0.9f);
        One("Big Scrap Dumpster", "SM_Prop_Dumpster_01", Size.Big, new Vector3(5f, 0f, -7f), 0.18f, 1.05f);
        One("Big Scrap Heap", "SM_Prop_RubbishPile_01", Size.Big, new Vector3(0f, 0f, 0f), -0.12f, 1.05f);
        One("Big Scrap Tower", "SM_Prop_Vent_02", Size.Big, new Vector3(0f, 0f, 14f), 0.3f, 1.05f);
        Barrel(again);

        void One(string name, string model, Size size, Vector3 lie, float sink, float scale)
        {
            string path = Scrap + "/" + name + ".prefab";
            if (!again && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(Props + model + ".prefab");
            if (src == null) { Debug.LogWarning("[Scrap] no model " + model); return; }
            var root = new GameObject(name);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var m = (GameObject)PrefabUtility.InstantiatePrefab(src, visual);
            PrefabUtility.UnpackPrefabInstance(m, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var l in m.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(l.gameObject);
            m.transform.localRotation = Quaternion.Euler(lie);
            m.transform.localScale = Vector3.one * scale;
            m.transform.localPosition = Vector3.zero;
            // the middle of it on the root, its foot on the ground (minus how deep it is sunk)
            var b = Bounds(m);
            m.transform.localPosition = new Vector3(-b.center.x, -b.min.y - sink, -b.center.z);
            b = Bounds(m);
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = size == Size.Small ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            if (size != Size.Small)
            {
                var bc = visual.gameObject.AddComponent<BoxCollider>();
                bc.center = b.center;
                bc.size = Vector3.Scale(b.size, new Vector3(0.86f, 1f, 0.86f));
            }

            var h = root.AddComponent<Health>();
            h.team = Team.Enemy;
            h.targetable = false;
            h.maxHP = size == Size.Small ? 6f : size == Size.Medium ? 14f : 48f;
            h.aimHeight = Mathf.Clamp(b.center.y, 0.2f, 1.2f);
            h.hitRadius = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) * 0.8f, 0.3f, 1.2f);
            h.barHeight = b.max.y + 0.7f;
            h.barWidth = size == Size.Big ? 1.6f : 1.1f;
            h.showBar = size == Size.Big;
            var t = root.AddComponent<MeleeTarget>();
            t.visual = visual;
            t.radius = Mathf.Clamp((b.extents.x + b.extents.z) * 0.5f, 0.35f, 1.4f);
            t.debrisColor = new Color(0.62f, 0.66f, 0.7f);
            t.fxSize = size == Size.Small ? 0.8f : 1.1f;
            t.breakFXSize = size == Size.Small ? 0.9f : size == Size.Medium ? 1.4f : 2.4f;
            t.requiredLevel = size == Size.Big ? 2 : 0;
            t.respawnDelay = size == Size.Small ? 110f : size == Size.Medium ? 150f : 260f;
            t.respawnAway = 17f;
            var d = root.AddComponent<LootDrop>();
            d.loot = size == Size.Small ? new List<LootDrop.Line> { L(ResourceKind.Scrap, 1, 2) }
                   : size == Size.Medium ? new List<LootDrop.Line> { L(ResourceKind.Scrap, 3, 4), L(ResourceKind.Coins, 1, 2, 0.3f) }
                   : new List<LootDrop.Line> { L(ResourceKind.Scrap, 9, 13), L(ResourceKind.Metal, 1, 2, 0.6f), L(ResourceKind.Coins, 3, 6), L(ResourceKind.Gems, 1, 1, 0.12f) };
            d.stages = size == Size.Small ? 1 : 3;
            d.breakShare = size == Size.Big ? 0.4f : 0.5f;
            d.pieceSize = 0.3f;
            PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    static void Barrel(bool again)
    {
        string path = Scrap + "/Explosive Barrel.prefab";
        if (!again && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
        var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/WONILMAX/Sci-Fi Barrel Pack/Prefabs/Sci-Fi Barrel_Red.prefab");
        if (src == null) return;
        var root = new GameObject("Explosive Barrel");
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        var m = (GameObject)PrefabUtility.InstantiatePrefab(src, visual);
        PrefabUtility.UnpackPrefabInstance(m, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var c in m.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        m.transform.localPosition = Vector3.zero;
        var b = Bounds(m);
        m.transform.localScale *= 1.15f / Mathf.Max(0.1f, b.size.y);
        b = Bounds(m);
        m.transform.localPosition = new Vector3(-b.center.x, -b.min.y - 0.04f, -b.center.z);
        b = Bounds(m);
        var col = visual.gameObject.AddComponent<CapsuleCollider>();
        col.center = b.center; col.height = b.size.y; col.radius = b.extents.x * 0.95f;
        var h = root.AddComponent<Health>();
        h.team = Team.Enemy; h.targetable = false; h.maxHP = 5f; h.aimHeight = 0.6f; h.hitRadius = 0.6f; h.showBar = false; h.barHeight = 1.7f;
        var t = root.AddComponent<MeleeTarget>();
        t.visual = visual; t.radius = 0.45f; t.debrisColor = new Color(1f, 0.5f, 0.2f); t.respawnDelay = 180f; t.respawnAway = 17f; t.breakFXSize = 0.6f;
        root.AddComponent<ExplosiveBarrel>();
        PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
    }

    static LootDrop.Line L(ResourceKind k, int from, int to, float chance = 1f) => new LootDrop.Line { kind = k, amount = new Vector2Int(from, to), chance = chance };

    /// Bounds in the space of the object's parent.
    static Bounds Bounds(GameObject go)
    {
        var space = go.transform.parent != null ? go.transform.parent.worldToLocalMatrix : Matrix4x4.identity;
        var b = new Bounds();
        bool first = true;
        foreach (var f in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (f.sharedMesh == null) continue;
            var m = space * f.transform.localToWorldMatrix;
            foreach (var v in f.sharedMesh.vertices)
            {
                var p = m.MultiplyPoint3x4(v);
                if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    // ------------------------------------------------------------------ life

    public static void BuildLife(bool again)
    {
        Directory.CreateDirectory(Life);
        Directory.CreateDirectory("Assets/Resources/Life");
        AssetDatabase.Refresh();
        var paint = Asset("Assets/Resources/Life/Painted Lit.mat", "AutoMars/Painted Lit");
        paint.enableInstancing = true;
        Asset("Assets/Resources/Life/Grass.mat", "AutoMars/Grass");

        var a = new Color(1f, 1f, 1f);
        Group("Herd of Puffs", Herd.Animal.Puff, 5, 3.5f, new Vector2(0.8f, 1.25f), a, new Color(1f, 0.86f, 0.55f), new Color(1f, 0.72f, 0.9f));
        Group("Wigglers", Herd.Animal.Wiggler, 2, 3.5f, new Vector2(0.85f, 1.3f), a, new Color(0.7f, 1f, 0.75f));
        Group("Strider", Herd.Animal.Strider, 1, 6f, new Vector2(0.95f, 1.1f), a);
        Group("Strider Family", Herd.Animal.Strider, 3, 7f, new Vector2(0.55f, 1.1f), a, new Color(1f, 0.92f, 0.8f));

        string gp = Life + "/Grass Patch.prefab";
        if (again || AssetDatabase.LoadAssetAtPath<GameObject>(gp) == null)
        {
            var go = new GameObject("Grass Patch");
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Life/Grass.mat");
            go.AddComponent<GrassPatch>().radius = 5f;
            go.GetComponent<MeshFilter>().sharedMesh = null;
            PrefabUtility.SaveAsPrefabAsset(go, gp);
            UnityEngine.Object.DestroyImmediate(go);
        }

        void Group(string name, Herd.Animal animal, int count, float radius, Vector2 size, params Color[] tints)
        {
            string path = Life + "/" + name + ".prefab";
            if (!again && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var go = new GameObject(name);
            var h = go.AddComponent<Herd>();
            h.animal = animal; h.count = count; h.radius = radius; h.size = size; h.tints = tints;
            PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    static Material Asset(string path, string shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
        return m;
    }

    // ------------------------------------------------------------------ the smelter

    static Material steel, dark, light, orange, glow, stone, white;

    static Material Mat(string name, Color c, float smooth = 0.15f, Color? emission = null)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; m.SetColor("_EmissionColor", emission.Value); }
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 at, Vector3 size, Material m, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    static GameObject Box(string n, Transform p, Vector3 at, Vector3 size, Material m, Vector3 e = default) => Shape(PrimitiveType.Cube, n, p, at, size, m, e);
    /// radius, height
    static GameObject Cyl(string n, Transform p, Vector3 at, float r, float h, Material m, Vector3 e = default) => Shape(PrimitiveType.Cylinder, n, p, at, new Vector3(r * 2f, h * 0.5f, r * 2f), m, e);

    /// A four-sided funnel / roof: half sizes at the bottom and at the top. The mesh is saved next to the materials.
    static GameObject Funnel(string name, Transform parent, Vector3 at, Vector2 bottom, Vector2 top, float height, Material m, Vector3 euler = default)
    {
        string path = MatFolder + "/" + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool fresh = mesh == null;
        if (fresh) mesh = new Mesh { name = name };
        Vector3 P(int i, Vector2 h, float y) => new Vector3((i == 0 || i == 3 ? -1 : 1) * h.x, y, (i < 2 ? -1 : 1) * h.y);
        var v = new List<Vector3>(); var t = new List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int s = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 }); }
        for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; Quad(P(i, bottom, 0f), P(i, top, height), P(j, top, height), P(j, bottom, 0f)); }
        Quad(P(0, top, height), P(3, top, height), P(2, top, height), P(1, top, height));
        Quad(P(0, bottom, 0f), P(1, bottom, 0f), P(2, bottom, 0f), P(3, bottom, 0f));
        mesh.Clear(); mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        if (fresh) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    static Transform Prop(string model, Transform parent, Vector3 at, Vector3 euler, float scale)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(Props + model + ".prefab");
        if (src == null) return null;
        var m = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        PrefabUtility.UnpackPrefabInstance(m, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var c in m.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        m.transform.localPosition = at; m.transform.localRotation = Quaternion.Euler(euler); m.transform.localScale = Vector3.one * scale;
        return m.transform;
    }

    public static void BuildSmelter(bool again)
    {
        if (!again && AssetDatabase.LoadAssetAtPath<GameObject>(SmelterPath) != null) return;
        var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/Outposts/Outpost_BrickMaker.prefab");
        if (src == null) { Debug.LogError("[Smelter] Outpost_BrickMaker.prefab is missing"); return; }
        Directory.CreateDirectory(MatFolder);
        AssetDatabase.Refresh();
        steel = Mat("Steel", new Color(0.36f, 0.46f, 0.56f), 0.3f);
        dark = Mat("Steel Dark", new Color(0.17f, 0.21f, 0.28f), 0.25f);
        light = Mat("Steel Light", new Color(0.66f, 0.74f, 0.82f), 0.35f);
        orange = Mat("Orange", new Color(0.95f, 0.50f, 0.14f), 0.2f);
        glow = Mat("Fire Glow", new Color(1f, 0.55f, 0.15f), 0f, new Color(2.4f, 0.95f, 0.18f));
        stone = Mat("Floor", new Color(0.42f, 0.38f, 0.40f), 0.05f);
        white = Mat("Dial", new Color(0.95f, 0.95f, 0.9f), 0.2f);

        // the plot (rope, cones, marker, pad) is the brick maker's; the building and the ruin are new
        var root = UnityEngine.Object.Instantiate(src);
        root.name = "Outpost_Smelter";
        root.transform.position = Vector3.zero;
        var site = root.GetComponent<OutpostSite>();
        if (site.building != null) UnityEngine.Object.DestroyImmediate(site.building);
        if (site.ruin != null) UnityEngine.Object.DestroyImmediate(site.ruin);

        var b = new GameObject("Smelter").transform;
        b.SetParent(root.transform, false);
        b.localPosition = new Vector3(0f, 0f, 0.35f);
        var sm = b.gameObject.AddComponent<Smelter>();
        Box("Floor", b, new Vector3(0f, 0.08f, 0.55f), new Vector3(3.9f, 0.16f, 2.6f), stone);
        Box("Floor Edge", b, new Vector3(0f, 0.05f, -0.78f), new Vector3(3.9f, 0.1f, 0.14f), orange);

        var body = new GameObject("Furnace").transform;
        body.SetParent(b, false);
        body.localPosition = new Vector3(-0.45f, 0.14f, 0.6f);
        Funnel("Furnace Body", body, Vector3.zero, new Vector2(1.12f, 1.02f), new Vector2(0.98f, 0.9f), 1.85f, steel);
        Box("Band Low", body, new Vector3(0f, 0.2f, 0f), new Vector3(2.36f, 0.2f, 2.16f), dark);
        Box("Band High", body, new Vector3(0f, 1.78f, 0f), new Vector3(2.16f, 0.2f, 2.0f), orange);
        Funnel("Furnace Roof", body, new Vector3(0f, 1.86f, 0f), new Vector2(1.04f, 0.96f), new Vector2(0.45f, 0.42f), 0.62f, dark);
        Cyl("Chimney", body, new Vector3(0f, 2.95f, 0f), 0.36f, 1.15f, steel);
        Cyl("Chimney Ring", body, new Vector3(0f, 2.75f, 0f), 0.42f, 0.14f, orange);
        Cyl("Chimney Cap", body, new Vector3(0f, 3.5f, 0f), 0.46f, 0.16f, dark);
        for (int i = 0; i < 2; i++)
            for (int k = 0; k < 3; k++) Cyl("Bolt", body, new Vector3((i == 0 ? -1 : 1) * 0.86f, 0.55f + k * 0.42f, -0.98f + k * 0.028f), 0.055f, 0.08f, light, new Vector3(90f, 0f, 0f));
        // the mouth with the fire in it
        Box("Mouth Frame", body, new Vector3(0f, 0.72f, -0.98f), new Vector3(1.34f, 1.12f, 0.2f), dark);
        var fire = Box("Fire", body, new Vector3(0f, 0.72f, -1.05f), new Vector3(1.04f, 0.82f, 0.12f), glow);
        Box("Mouth Hood", body, new Vector3(0f, 1.36f, -1.12f), new Vector3(1.5f, 0.13f, 0.44f), orange, new Vector3(-14f, 0f, 0f));
        for (int i = -1; i <= 1; i++) Box("Grate", body, new Vector3(i * 0.28f, 0.72f, -1.13f), new Vector3(0.07f, 0.84f, 0.06f), dark);
        // tongue down to the pad
        Box("Slide", body, new Vector3(0f, 0.26f, -1.46f), new Vector3(0.86f, 0.09f, 0.95f), light, new Vector3(20f, 0f, 0f));
        Box("Slide Rail L", body, new Vector3(-0.46f, 0.33f, -1.46f), new Vector3(0.08f, 0.17f, 0.95f), dark, new Vector3(20f, 0f, 0f));
        Box("Slide Rail R", body, new Vector3(0.46f, 0.33f, -1.46f), new Vector3(0.08f, 0.17f, 0.95f), dark, new Vector3(20f, 0f, 0f));
        // dial and side pipe
        Cyl("Dial", body, new Vector3(-0.7f, 1.45f, -0.96f), 0.17f, 0.08f, white, new Vector3(90f, 0f, 0f));
        Box("Needle", body, new Vector3(-0.7f, 1.5f, -1.01f), new Vector3(0.03f, 0.14f, 0.02f), orange, new Vector3(0f, 0f, -28f));
        Cyl("Side Pipe", body, new Vector3(-1.28f, 0.85f, 0.35f), 0.13f, 1.5f, light);
        Cyl("Side Pipe Top", body, new Vector3(-1.1f, 1.58f, 0.35f), 0.13f, 0.5f, light, new Vector3(0f, 0f, 90f));
        var hot = Cyl("Chimney Glow", body, new Vector3(0f, 3.59f, 0f), 0.3f, 0.03f, glow);

        // the hopper for the scrap, on four legs, with a chute into the furnace
        var hop = new GameObject("Hopper").transform;
        hop.SetParent(b, false);
        hop.localPosition = new Vector3(1.32f, 0.14f, 0.62f);
        for (int i = 0; i < 4; i++) Box("Leg", hop, new Vector3(i % 2 == 0 ? -0.42f : 0.42f, 0.55f, i < 2 ? -0.42f : 0.42f), new Vector3(0.1f, 1.1f, 0.1f), dark);
        Funnel("Hopper Funnel", hop, new Vector3(0f, 0.85f, 0f), new Vector2(0.26f, 0.26f), new Vector2(0.68f, 0.68f), 0.72f, orange);
        Box("Hopper Rim F", hop, new Vector3(0f, 1.6f, -0.66f), new Vector3(1.46f, 0.12f, 0.1f), light);
        Box("Hopper Rim B", hop, new Vector3(0f, 1.6f, 0.66f), new Vector3(1.46f, 0.12f, 0.1f), light);
        Box("Hopper Rim L", hop, new Vector3(-0.68f, 1.6f, 0f), new Vector3(0.1f, 0.12f, 1.42f), light);
        Box("Hopper Rim R", hop, new Vector3(0.68f, 1.6f, 0f), new Vector3(0.1f, 0.12f, 1.42f), light);
        Box("Chute", hop, new Vector3(-0.52f, 0.72f, 0f), new Vector3(0.8f, 0.32f, 0.4f), dark, new Vector3(0f, 0f, 18f));
        Prop("SM_Prop_Robotic_Part_04", hop, new Vector3(0.05f, 1.55f, 0.05f), new Vector3(18f, 35f, 12f), 1.1f);
        Prop("SM_Prop_Cog_01", hop, new Vector3(-0.2f, 1.62f, -0.2f), new Vector3(35f, 0f, 20f), 1.6f);

        // the pad where the bars land
        var pad = new GameObject("Metal Pad").transform;
        pad.SetParent(b, false);
        pad.localPosition = new Vector3(-0.45f, 0f, -1.75f);
        Box("Pad Plate", pad, new Vector3(0f, 0.05f, 0f), new Vector3(2.05f, 0.1f, 1.3f), dark);
        Box("Pad Stripe F", pad, new Vector3(0f, 0.07f, -0.6f), new Vector3(2.05f, 0.1f, 0.1f), orange);
        Box("Pad Stripe L", pad, new Vector3(-0.98f, 0.07f, 0f), new Vector3(0.1f, 0.1f, 1.3f), orange);
        Box("Pad Stripe R", pad, new Vector3(0.98f, 0.07f, 0f), new Vector3(0.1f, 0.1f, 1.3f), orange);

        var input = Point("Scrap Input", b, new Vector3(1.95f, 0f, -1.25f));
        var mouth = Point("Mouth Point", b, new Vector3(-0.45f, 0.75f, -0.75f));
        var top = Point("Hopper Top", b, new Vector3(1.32f, 1.8f, 0.62f));
        var smoke = Point("Smoke Point", b, new Vector3(-0.45f, 3.85f, 0.6f));

        var c1 = b.gameObject.AddComponent<BoxCollider>(); c1.center = new Vector3(-0.45f, 1.1f, 0.6f); c1.size = new Vector3(2.3f, 2.2f, 2.2f);
        var c2 = b.gameObject.AddComponent<BoxCollider>(); c2.center = new Vector3(1.32f, 0.9f, 0.62f); c2.size = new Vector3(1.2f, 1.8f, 1.2f);

        sm.input = input; sm.mouth = mouth; sm.hopper = top; sm.pad = pad; sm.smokePoint = smoke; sm.body = body;
        sm.glows = new[] { fire.GetComponent<Renderer>(), hot.GetComponent<Renderer>() };

        // the ruin: the same parts, fallen over and half sunk
        var ruin = new GameObject("Ruin").transform;
        ruin.SetParent(root.transform, false);
        var rb = new GameObject("Furnace").transform; rb.SetParent(ruin, false); rb.localPosition = new Vector3(-0.55f, -0.5f, 0.9f); rb.localRotation = Quaternion.Euler(9f, 14f, -13f);
        Funnel("Furnace Body", rb, Vector3.zero, new Vector2(1.12f, 1.02f), new Vector2(0.98f, 0.9f), 1.85f, dark);
        Box("Band Low", rb, new Vector3(0f, 0.75f, 0f), new Vector3(2.3f, 0.2f, 2.1f), steel);
        Box("Mouth Frame", rb, new Vector3(0f, 1.05f, -0.98f), new Vector3(1.34f, 1.0f, 0.2f), steel);
        Funnel("Furnace Roof", ruin, new Vector3(1.05f, 0.02f, -0.7f), new Vector2(1.04f, 0.96f), new Vector2(0.45f, 0.42f), 0.62f, dark, new Vector3(24f, 40f, 158f));
        Cyl("Chimney", ruin, new Vector3(-1.1f, 0.2f, -1.2f), 0.36f, 1.4f, steel, new Vector3(80f, 38f, 0f));
        Cyl("Chimney Ring", ruin, new Vector3(-0.72f, 0.24f, -0.75f), 0.42f, 0.14f, orange, new Vector3(80f, 38f, 0f));
        Funnel("Hopper Funnel", ruin, new Vector3(1.2f, 0.35f, 1.3f), new Vector2(0.26f, 0.26f), new Vector2(0.68f, 0.68f), 0.72f, orange, new Vector3(100f, 25f, 0f));
        Box("Plate", ruin, new Vector3(0.35f, 0.05f, -1.75f), new Vector3(1.1f, 0.07f, 0.7f), light, new Vector3(4f, 32f, -5f));
        Prop("SM_Prop_Pipes_01", ruin, new Vector3(-1.5f, 0.08f, 0.1f), new Vector3(0f, 70f, 0f), 0.7f);
        Prop("SM_Prop_Cog_01", ruin, new Vector3(1.4f, 0.05f, 0.25f), new Vector3(10f, 0f, 14f), 2f);

        site.kind = OutpostKind.Building;
        site.displayName = "SMELTER";
        site.color = new Color(1f, 0.62f, 0.25f);
        site.purpose = "Melts scrap into <color=#ffad5c>METAL</color> for better tools.";
        site.building = b.gameObject;
        site.ruin = ruin.gameObject;
        site.sandCover = null; site.moreSand = null;
        site.coinCost = 0; site.sandCost = 0; site.stoneCost = 6; site.scrapCost = 12; site.metalCost = 0;
        site.state = OutpostState.Ruin;
        site.repairTime = 5f;
        site.blueprintSkip = new[] { "Fire", "Chimney Glow" };
        site.solidFrontZ = -0.4f;
        b.gameObject.SetActive(false);
        PrefabUtility.SaveAsPrefabAsset(root, SmelterPath);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log("[Smelter] " + SmelterPath);
    }

    // ------------------------------------------------------------------ the robot bay

    const string BayPath = "Assets/Prefabs/Buildings/Outposts/Outpost_RobotBay.prefab", BuddyPath = "Assets/LevelKit/Prefabs/Friends/Buddy Bot.prefab";

    /// A dock between two lamp posts, a wall with a screen behind it, and Buddy asleep in the middle.
    public static void BuildRobotBay(bool again)
    {
        if (!again && AssetDatabase.LoadAssetAtPath<GameObject>(BayPath) != null) return;
        var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/Outposts/Outpost_BrickMaker.prefab");
        var buddy = AssetDatabase.LoadAssetAtPath<GameObject>(BuddyPath);
        if (src == null || buddy == null) { Debug.LogError("[Robot Bay] Outpost_BrickMaker or Buddy Bot prefab is missing"); return; }
        Directory.CreateDirectory(MatFolder);
        AssetDatabase.Refresh();
        steel = Mat("Steel", new Color(0.36f, 0.46f, 0.56f), 0.3f);
        dark = Mat("Steel Dark", new Color(0.17f, 0.21f, 0.28f), 0.25f);
        light = Mat("Steel Light", new Color(0.66f, 0.74f, 0.82f), 0.35f);
        orange = Mat("Orange", new Color(0.95f, 0.50f, 0.14f), 0.2f);
        var mint = Mat("Mint Glow", new Color(0.4f, 1f, 0.75f), 0.2f, new Color(0.35f, 1.1f, 0.75f));

        var root = UnityEngine.Object.Instantiate(src);
        root.name = "Outpost_RobotBay";
        root.transform.position = Vector3.zero;
        var site = root.GetComponent<OutpostSite>();
        if (site.building != null) UnityEngine.Object.DestroyImmediate(site.building);
        if (site.ruin != null) UnityEngine.Object.DestroyImmediate(site.ruin);

        var b = new GameObject("Robot Bay").transform;
        b.SetParent(root.transform, false);
        b.localPosition = new Vector3(0f, 0f, 0.3f);
        var bay = b.gameObject.AddComponent<RobotBay>();
        Box("Floor", b, new Vector3(0f, 0.08f, 0.1f), new Vector3(3.8f, 0.16f, 3.2f), dark);
        Box("Floor Edge", b, new Vector3(0f, 0.06f, -1.52f), new Vector3(3.8f, 0.12f, 0.12f), orange);
        // the wall with the screen
        Box("Wall", b, new Vector3(0f, 1.25f, 1.45f), new Vector3(3.3f, 2.3f, 0.28f), steel);
        Box("Wall Top", b, new Vector3(0f, 2.46f, 1.38f), new Vector3(3.5f, 0.2f, 0.55f), orange);
        Box("Screen Frame", b, new Vector3(0f, 1.62f, 1.28f), new Vector3(1.75f, 1.0f, 0.1f), dark);
        var screen = Box("Screen", b, new Vector3(0f, 1.62f, 1.22f), new Vector3(1.55f, 0.8f, 0.06f), mint);
        // a robot face on the screen
        Box("Eye L", b, new Vector3(-0.32f, 1.7f, 1.18f), new Vector3(0.2f, 0.28f, 0.04f), dark);
        Box("Eye R", b, new Vector3(0.32f, 1.7f, 1.18f), new Vector3(0.2f, 0.28f, 0.04f), dark);
        Box("Smile", b, new Vector3(0f, 1.4f, 1.18f), new Vector3(0.5f, 0.07f, 0.04f), dark);
        // lamp posts
        var lamps = new List<Renderer> { screen.GetComponent<Renderer>() };
        for (int i = -1; i <= 1; i += 2)
        {
            Box("Post", b, new Vector3(i * 1.62f, 1.05f, -0.55f), new Vector3(0.32f, 2.0f, 0.32f), steel);
            Box("Post Foot", b, new Vector3(i * 1.62f, 0.26f, -0.55f), new Vector3(0.52f, 0.24f, 0.52f), dark);
            Box("Post Band", b, new Vector3(i * 1.62f, 1.55f, -0.55f), new Vector3(0.38f, 0.14f, 0.38f), orange);
            lamps.Add(Shape(PrimitiveType.Sphere, "Lamp", b, new Vector3(i * 1.62f, 2.2f, -0.55f), Vector3.one * 0.42f, mint).GetComponent<Renderer>());
            Box("Rail", b, new Vector3(i * 1.62f, 0.55f, 0.45f), new Vector3(0.12f, 0.12f, 1.75f), light);
        }
        // the dock with its glowing ring, and the cables that feed it
        Cyl("Dock", b, new Vector3(0f, 0.26f, -0.15f), 0.92f, 0.24f, steel);
        lamps.Add(Cyl("Dock Ring", b, new Vector3(0f, 0.385f, -0.15f), 0.78f, 0.03f, mint).GetComponent<Renderer>());
        Cyl("Dock Plate", b, new Vector3(0f, 0.41f, -0.15f), 0.62f, 0.04f, dark);
        Cyl("Cable", b, new Vector3(-0.62f, 0.2f, 0.85f), 0.07f, 1.1f, orange, new Vector3(78f, 18f, 0f));
        Cyl("Cable", b, new Vector3(0.62f, 0.2f, 0.85f), 0.07f, 1.1f, light, new Vector3(78f, -18f, 0f));
        Cyl("Antenna", b, new Vector3(1.25f, 3.05f, 1.4f), 0.035f, 1.1f, light);
        lamps.Add(Shape(PrimitiveType.Sphere, "Antenna Lamp", b, new Vector3(1.25f, 3.62f, 1.4f), Vector3.one * 0.17f, mint).GetComponent<Renderer>());
        Prop("SM_Prop_Robotic_Part_04", b, new Vector3(-1.3f, 0.3f, 0.95f), new Vector3(0f, 60f, 0f), 1.1f);
        Prop("SM_Prop_Cog_01", b, new Vector3(1.32f, 0.2f, 0.9f), new Vector3(8f, 0f, 0f), 1.8f);

        // Buddy asleep: a copy of his model
        var sleep = Asleep(buddy, b, new Vector3(0f, 0.78f, -0.15f), new Vector3(16f, 180f, 9f));
        bay.sleeper = sleep;
        bay.robot = buddy;
        bay.lamps = lamps.ToArray();
        var col = b.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 1.2f, 1.4f); col.size = new Vector3(3.4f, 2.4f, 0.5f);
        var col2 = b.gameObject.AddComponent<BoxCollider>(); col2.center = new Vector3(0f, 0.6f, -0.15f); col2.size = new Vector3(1.7f, 1.2f, 1.7f);

        // the ruin: the wall lies on its back, a post has fallen over, and he looks out of the sand
        var ruin = new GameObject("Ruin").transform;
        ruin.SetParent(root.transform, false);
        Box("Wall", ruin, new Vector3(-0.2f, 0.42f, 1.35f), new Vector3(3.1f, 2.1f, 0.28f), dark, new Vector3(-68f, 8f, 4f));
        Box("Wall Top", ruin, new Vector3(1.0f, 0.22f, 0.1f), new Vector3(2.2f, 0.2f, 0.5f), orange, new Vector3(6f, 38f, 8f));
        Box("Post", ruin, new Vector3(-1.45f, 0.75f, -0.5f), new Vector3(0.32f, 1.7f, 0.32f), steel, new Vector3(6f, 12f, 17f));
        Box("Post", ruin, new Vector3(1.0f, 0.2f, -1.15f), new Vector3(0.32f, 1.9f, 0.32f), steel, new Vector3(4f, 24f, 84f));
        Cyl("Dock", ruin, new Vector3(-0.2f, 0.05f, -0.2f), 0.85f, 0.24f, steel, new Vector3(7f, 0f, -9f));
        Prop("SM_Prop_Cog_01", ruin, new Vector3(1.4f, 0.06f, 0.95f), new Vector3(10f, 0f, 14f), 1.8f);
        Asleep(buddy, ruin, new Vector3(-0.25f, 0.42f, -0.25f), new Vector3(-18f, 205f, 32f));

        site.kind = OutpostKind.Building;
        site.displayName = "ROBOT BAY";
        site.color = new Color(0.4f, 1f, 0.75f);
        site.purpose = "Somebody sleeps in there. Repair it to <color=#7dffc0>wake him up</color>.";
        site.building = b.gameObject;
        site.ruin = ruin.gameObject;
        site.sandCover = null; site.moreSand = null;
        site.coinCost = 0; site.stoneCost = 0; site.scrapCost = 0; site.sandCost = 60; site.metalCost = 12;
        site.state = OutpostState.Ruin;
        site.repairTime = 6f;
        site.blueprintSkip = new[] { "Sleeping Buddy", "Eye L", "Eye R", "Smile" };
        site.solidFrontZ = -0.6f;
        b.gameObject.SetActive(false);
        PrefabUtility.SaveAsPrefabAsset(root, BayPath);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log("[Robot Bay] " + BayPath);
    }

    /// Only the looks of the robot, eyes shut (dark).
    static Transform Asleep(GameObject buddy, Transform parent, Vector3 at, Vector3 euler)
    {
        var go = UnityEngine.Object.Instantiate(buddy);
        var model = go.GetComponent<BuddyBot>() != null && go.GetComponent<BuddyBot>().model != null ? go.GetComponent<BuddyBot>().model : go.transform.GetChild(0);
        model.SetParent(parent, false);
        model.name = "Sleeping Buddy";
        model.localPosition = at;
        model.localRotation = Quaternion.Euler(euler);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        foreach (var l in model.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(l);
        var off = Mat("Robot Eye Off", new Color(0.12f, 0.2f, 0.2f), 0.4f);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true)) if (r.name.ToLowerInvariant().Contains("eye")) r.sharedMaterial = off;
        UnityEngine.Object.DestroyImmediate(go);
        return model;
    }

    static Transform Point(string name, Transform parent, Vector3 at)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = at;
        return t;
    }
}
