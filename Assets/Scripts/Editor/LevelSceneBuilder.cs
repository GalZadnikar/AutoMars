using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Builds the Level Kit's own prefabs (stone, loot chest, companion robot ...) and the two work scenes:
///   LevelDesign_Scene - the player on a small patch of ground, no intro, no tutorial: build a level from nothing;
///   Test_Scene        - flat grey ground with every feature next to the other, everything comes back.
/// Both start as a copy of GamePlay_World (player, cameras, HUD, ground system) with the level taken out.
public static class LevelSceneBuilder
{
    const string World = "Assets/Scenes/GamePlay_World.unity";
    public const string DesignScene = "Assets/Scenes/LevelDesign_Scene.unity";
    public const string TestScene = "Assets/Scenes/Test_Scene.unity";
    const string Kit = LevelKitGUI.KitFolder;
    const string ChestPath = "Assets/Resources/World/Loot Chest.prefab";

    // ------------------------------------------------------------------ menu

    [MenuItem("Tools/AutoMars/Level Kit/New Empty Level Scene...", priority = 20)]
    static void MenuNewLevel()
    {
        string path = EditorUtility.SaveFilePanelInProject("New level scene", "Level_New", "unity", "The player on a small patch of ground, ready for the Level Kit");
        if (string.IsNullOrEmpty(path)) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(BuildDesignScene(path));
    }

    [MenuItem("Tools/AutoMars/Level Kit/Rebuild Test_Scene (hand edits are lost)", priority = 21)]
    static void MenuTest()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(BuildTestScene());
    }

    [MenuItem("Tools/AutoMars/Level Kit/Add Missions to Test_Scene (keeps hand edits)", priority = 24)]
    static void MenuMissions()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(AddMissionsToTestScene());
    }

    [MenuItem("Tools/AutoMars/Level Kit/Rebuild Kit Prefabs", priority = 22)]
    static void MenuPrefabs()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(BuildKitPrefabs());
    }

    // ------------------------------------------------------------------ kit prefabs

    /// Stone, Stone Lv 2, pickups and the cave entrance are copied out of GamePlay_World; the chest and the
    /// companion robot are made here.
    public static string BuildKitPrefabs()
    {
        var log = new System.Text.StringBuilder("Kit prefabs: ");
        var scene = SceneManager.GetActiveScene();
        if (scene.path != World) scene = EditorSceneManager.OpenScene(World, OpenSceneMode.Single);   // already open: read from it as it is
        Capture(scene, "Spawn Spots/Templates (switched off)/Stone", "Rocks and Loot/Stone", log);
        Capture(scene, "Spawn Spots/Templates (switched off)/Stone Lv 2", "Rocks and Loot/Stone Lv 2", log);
        Capture(scene, "Story & Tutorial/Air Canister", "Pickups/Air Canister", log);
        Capture(scene, "Story & Tutorial/Tutorial Shovel", "Pickups/Shovel Pickup", log);
        Capture(scene, "Story & Tutorial/Cave Entrance", "Buildings/Cave Entrance", log);
        BuildChest(log);
        BuildBuddy(log);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return log.ToString();
    }

    static void Capture(Scene scene, string path, string kitName, System.Text.StringBuilder log)
    {
        var src = Find(scene, path);
        if (src == null) { log.Append("[missing " + path + "] "); return; }
        var copy = Object.Instantiate(src.gameObject);
        copy.name = Path.GetFileName(kitName);
        copy.SetActive(true);
        copy.transform.position = Vector3.zero;
        // references to things outside the object can't go into a prefab: count them, so they can be reported
        int lost = 0;
        foreach (var c in copy.GetComponentsInChildren<Component>(true))
        {
            if (c == null || c is Transform) continue;
            var so = new SerializedObject(c);
            var it = so.GetIterator();
            while (it.NextVisible(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null) continue;
                var o = it.objectReferenceValue;
                if (EditorUtility.IsPersistent(o)) continue;
                var tr = o is Component cc ? cc.transform : o is GameObject g ? g.transform : null;
                if (tr != null && !tr.IsChildOf(copy.transform)) lost++;
            }
        }
        string file = Kit + "/" + kitName + ".prefab";
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        PrefabUtility.SaveAsPrefabAsset(copy, file);
        Object.DestroyImmediate(copy);
        log.Append(Path.GetFileName(kitName) + (lost > 0 ? " (" + lost + " scene links lost)" : "") + ", ");
    }

    static void BuildChest(System.Text.StringBuilder log)
    {
        var crate = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PolygonSciFiCity/Prefabs/Props/SM_Prop_Crate_01.prefab");
        var root = new GameObject("Loot Chest");
        var hp = root.AddComponent<Health>();
        hp.team = Team.Enemy; hp.maxHP = 30f; hp.aimHeight = 0.5f; hp.hitRadius = 0.7f; hp.targetable = false;
        hp.barHeight = 1.7f; hp.barWidth = 1.1f;

        var vis = new GameObject("Visual");
        vis.transform.SetParent(root.transform, false);
        if (crate != null)
        {
            var model = Object.Instantiate(crate, vis.transform);
            model.name = "Crate";
            model.transform.localPosition = Vector3.zero;
            model.transform.localScale = Vector3.one * 1.15f;
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        }
        else
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(vis.transform, false);
            cube.transform.localPosition = Vector3.up * 0.4f;
            cube.transform.localScale = new Vector3(0.95f, 0.8f, 0.95f);
        }
        var box = vis.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.42f, 0f);
        box.size = new Vector3(0.98f, 0.84f, 0.98f);

        var mt = root.AddComponent<MeleeTarget>();
        mt.visual = vis.transform; mt.radius = 0.65f; mt.debrisColor = new Color(0.8f, 0.62f, 0.3f);
        mt.stoneYield = 0; mt.respawnDelay = 0f; mt.breakFXSize = 1.2f;

        var loot = root.AddComponent<LootDrop>();
        loot.loot.Add(new LootDrop.Line { kind = ResourceKind.Coins, amount = new Vector2Int(8, 12), chance = 1f });
        loot.loot.Add(new LootDrop.Line { kind = ResourceKind.Gems, amount = new Vector2Int(1, 1), chance = 0.25f });

        Directory.CreateDirectory(Path.GetDirectoryName(ChestPath));
        PrefabUtility.SaveAsPrefabAsset(root, ChestPath);
        Object.DestroyImmediate(root);
        log.Append("Loot Chest, ");
    }

    static Material KitMat(string name, Color c, float smooth, Color? emission = null)
    {
        string path = "Assets/LevelKit/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Directory.CreateDirectory("Assets/LevelKit/Materials");
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Transform Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localEulerAngles = euler;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    /// The companion robot: a round body with one eye, two side pods and an antenna (primitives: swap the Model child for a real model later).
    static void BuildBuddy(System.Text.StringBuilder log)
    {
        var body = KitMat("Buddy Body", new Color(0.92f, 0.93f, 0.9f), 0.55f);
        var accent = KitMat("Buddy Accent", new Color(0.12f, 0.62f, 0.56f), 0.4f);
        var glow = KitMat("Buddy Eye", new Color(0.3f, 1f, 0.75f), 0.8f, new Color(0.5f, 2.4f, 1.7f));
        var dark = KitMat("Buddy Dark", new Color(0.13f, 0.14f, 0.17f), 0.5f);

        var root = new GameObject("Buddy Bot");
        var model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        Part(model, PrimitiveType.Sphere, "Body", Vector3.zero, new Vector3(0.62f, 0.56f, 0.66f), Vector3.zero, body);
        Part(model, PrimitiveType.Sphere, "Visor", new Vector3(0f, 0.03f, 0.2f), new Vector3(0.44f, 0.3f, 0.34f), Vector3.zero, dark);
        var eye = Part(model, PrimitiveType.Sphere, "Eye", new Vector3(0f, 0.03f, 0.33f), Vector3.one * 0.16f, Vector3.zero, glow);
        Part(model, PrimitiveType.Cylinder, "Pod L", new Vector3(-0.38f, -0.02f, 0f), new Vector3(0.2f, 0.07f, 0.2f), Vector3.zero, accent);
        Part(model, PrimitiveType.Cylinder, "Pod R", new Vector3(0.38f, -0.02f, 0f), new Vector3(0.2f, 0.07f, 0.2f), Vector3.zero, accent);
        Part(model, PrimitiveType.Cylinder, "Belt", Vector3.zero, new Vector3(0.66f, 0.03f, 0.7f), Vector3.zero, accent);
        Part(model, PrimitiveType.Cylinder, "Antenna", new Vector3(0.12f, 0.36f, -0.1f), new Vector3(0.025f, 0.14f, 0.025f), new Vector3(0f, 0f, -12f), dark);
        Part(model, PrimitiveType.Sphere, "Antenna Tip", new Vector3(0.15f, 0.51f, -0.1f), Vector3.one * 0.07f, Vector3.zero, glow);
        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(model, false);
        lightGo.transform.localPosition = new Vector3(0f, -0.2f, 0.2f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(0.4f, 1f, 0.8f); l.range = 4f; l.intensity = 1.2f; l.shadows = LightShadows.None;

        var b = root.AddComponent<BuddyBot>();
        b.model = model; b.eye = eye;
        string file = Kit + "/Friends/Buddy Bot.prefab";
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        PrefabUtility.SaveAsPrefabAsset(root, file);
        Object.DestroyImmediate(root);
        log.Append("Buddy Bot");
    }

    // ------------------------------------------------------------------ scenes

    /// A copy of GamePlay_World with the level taken out: systems, cameras, light, HUD, the player and the ground stay.
    static Scene EmptyCopy(string path)
    {
        var world = SceneManager.GetActiveScene();
        if (world.path != World) world = EditorSceneManager.OpenScene(World, OpenSceneMode.Single);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        EditorSceneManager.SaveScene(world, path, true);
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

        foreach (var name in new[] { "Buildings", "Story & Tutorial", "Enemies", "_Unused (disabled)", "Layout", "Spawn Spots" })
        {
            var t = Find(scene, name);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }
        foreach (var name in new[] { "Ground/Rocks", "Ground/Dressing (Dune Graveyard)", "Ground/Hole Fill (demo)" })
        {
            var t = Find(scene, name);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }
        foreach (var name in new[] { "Ground/Ground Zones", "Ground/Sand Prototype", "Ground/Biome Prototype" })
        {
            var t = Find(scene, name);
            if (t == null) continue;
            for (int i = t.childCount - 1; i >= 0; i--) Object.DestroyImmediate(t.GetChild(i).gameObject);
        }
        var arrival = Find(scene, "Cameras/Arrival Camera");
        if (arrival != null) arrival.gameObject.SetActive(false);   // the crash intro's camera
        return scene;
    }

    public static string BuildDesignScene(string path = DesignScene)
    {
        var scene = EmptyCopy(path);
        var paint = Object.FindFirstObjectByType<GroundPaint>(FindObjectsInactive.Include);
        if (paint != null)
        {
            paint.Fill(0);
            paint.PaintCircle(Vector3.zero, 13f, 1);   // the small patch the player stands on; draw the rest
            paint.Apply();
            EditorUtility.SetDirty(paint);
        }
        PutPlayer(Vector3.zero);
        var kit = MakeKit(out var start);
        start.revealMap = true;
        start.weapon = AssetDatabase.LoadAssetAtPath<WeaponDef>("Assets/Resources/Weapons/Weapon_Pistol.asset");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = kit.gameObject;
        return "Level scene saved: " + path;
    }

    public static string BuildTestScene()
    {
        var scene = EmptyCopy(TestScene);

        // flat grey floor
        const string greyPath = "Assets/LevelKit/Biomes/Test Grey.asset";
        var grey = AssetDatabase.LoadAssetAtPath<BiomeDef>(greyPath);
        if (grey == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(greyPath));
            AssetDatabase.CopyAsset("Assets/BiomePrototype/Biomes/Crash Flats.asset", greyPath);
            grey = AssetDatabase.LoadAssetAtPath<BiomeDef>(greyPath);
        }
        var gso = new SerializedObject(grey);
        Col(gso, "groundA", new Color(0.56f, 0.57f, 0.6f)); Col(gso, "groundB", new Color(0.52f, 0.53f, 0.56f));
        Col(gso, "rock", new Color(0.45f, 0.46f, 0.5f)); Col(gso, "cliffSide", new Color(0.38f, 0.39f, 0.43f)); Col(gso, "cliffTop", new Color(0.6f, 0.61f, 0.64f));
        Num(gso, "hueShift", 0f); Num(gso, "saturation", 1f); Num(gso, "brightness", 1f); Num(gso, "hills", 0f);
        gso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(grey);

        var map = Object.FindFirstObjectByType<BiomeMap>(FindObjectsInactive.Include);
        if (map != null) { var so = new SerializedObject(map); Ref(so, "baseBiome", grey); Ref(so, "look", null); so.ApplyModifiedPropertiesWithoutUndo(); }
        var ground = Object.FindFirstObjectByType<LowPolyGround>(FindObjectsInactive.Include);
        if (ground != null) { var so = new SerializedObject(ground); Num(so, "height", 0f); Num(so, "roughness", 0f); Int(so, "rockCount", 0); so.ApplyModifiedPropertiesWithoutUndo(); }
        var paint = Object.FindFirstObjectByType<GroundPaint>(FindObjectsInactive.Include);
        if (paint != null)
        {
            paint.areas.Clear();
            paint.areas.Add(new GroundPaint.Area { name = "Test Floor", biome = grey, colour = new Color(0.6f, 0.6f, 0.65f) });
            paint.Fill(0);
            for (int z = 0; z < paint.height; z++)
                for (int x = 0; x < paint.width; x++)
                {
                    Vector3 c = paint.CellCentre(x, z);
                    if (Mathf.Abs(c.x) <= 48f && Mathf.Abs(c.z) <= 30f) paint.SetCell(x, z, 1);
                }
            paint.Apply();
            EditorUtility.SetDirty(paint);
        }
        GroundUtil.Refresh();
        PutPlayer(new Vector3(0f, 0f, -12f));
        var kit = MakeKit(out var start);
        start.revealMap = true;
        start.stone = 0;

        // ---- WEAPONS: every weapon in a row, targets and enemy pads behind them
        var pick = kit.Group("Pickups");
        var weapons = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Weapons" });
        for (int i = 0; i < weapons.Length; i++)
            Put(AssetDatabase.GUIDToAssetPath(weapons[i]), new Vector3(-44f + i * 2.4f, 0f, -6f), pick);
        Label(kit.transform, "WEAPONS\n<size=60%>walk into one to take it  -  the old one drops in its place</size>", new Vector3(-30f, 0f, -9.5f));

        var en = kit.Group("Enemies");
        string E = "Assets/Resources/Enemies/";
        Pad(en, "SPIDER", E + "Enemy Spider.prefab", new Vector3(-42f, 0f, 1f), 9f, 3, new Color(1f, 0.55f, 0.25f));
        Pad(en, "ENEMY DRONE", E + "Enemy Drone.prefab", new Vector3(-37f, 0f, 1f), 10f, 2, new Color(1f, 0.35f, 0.35f));
        Pad(en, "SCOUT (THIEF)", E + "Enemy Scout.prefab", new Vector3(-32f, 0f, 1f), 9f, 2, new Color(1f, 0.75f, 0.3f));
        Pad(en, "LEECH", E + "Leech Hole.prefab", new Vector3(-27f, 0f, 1f), 12f, 1, new Color(1f, 0.45f, 0.65f));
        var dummies = Spot(en, "Target Dummies (come back)", E + "Target Dummy.prefab", new Vector3(-18f, 0f, 9f), 3, 3.5f, 4f);
        dummies.refill = SpawnSpot.Refill.OneByOne;
        Label(kit.transform, "TARGETS\n<size=60%>stand in a circle: the enemy appears ahead  -  the dummies come back</size>", new Vector3(-30f, 0f, 16f));

        // ---- PICKAXE: stones and chests that come back
        var rocks = kit.Group("Rocks and Loot");
        Spot(rocks, "Stones (come back)", Kit + "/Rocks and Loot/Stone.prefab", new Vector3(-2f, 0f, 8f), 4, 2.6f, 6f).refill = SpawnSpot.Refill.OneByOne;
        Spot(rocks, "Stones Lv 2 (come back)", Kit + "/Rocks and Loot/Stone Lv 2.prefab", new Vector3(6f, 0f, 8f), 3, 2.4f, 6f).refill = SpawnSpot.Refill.OneByOne;
        Spot(rocks, "Chests (come back)", ChestPath, new Vector3(14f, 0f, 8f), 2, 2.2f, 8f).refill = SpawnSpot.Refill.OneByOne;
        Label(kit.transform, "PICKAXE\n<size=60%>stone  -  stone LV 2  -  chests: loot pops out at HP points, the rest when it breaks</size>", new Vector3(6f, 0f, 14f));

        // ---- DIGGING: soft sand with a hole in it, tough sand
        var sandRoot = Find(scene, "Ground/Sand Prototype");
        var soft = Sand(sandRoot, "Sand (soft, with a hole)", new Vector3(28f, 0f, 9f), 0);
        var tough = Sand(sandRoot, "Sand (tough LV 1)", new Vector3(40f, 0f, 9f), 1);
        var hole = new GameObject("Sand Hole");
        hole.transform.SetParent(kit.Group("Sand"), false);
        hole.transform.position = new Vector3(28f, 0f, 9f);
        hole.AddComponent<SandHole>().radius = 1.8f;
        Put(ChestPath, new Vector3(28f, 0f, 9f), rocks);   // a chest in the hole in the sand
        Label(kit.transform, "DIGGING\n<size=60%>the sand comes back 6 s after it is cleared</size>", new Vector3(34f, 0f, 16f));

        // ---- COMPANION
        var friends = kit.Group("Friends");
        var buddy = Pad(friends, "CALL BUDDY", Kit + "/Friends/Buddy Bot.prefab", new Vector3(4f, 0f, -12f), 2f, 1, new Color(0.4f, 1f, 0.75f));
        buddy.replaceOld = false; buddy.spread = 0.5f;
        buddy.removeWhenFull = true; buddy.removeTitle = "DESTROY BUDDY";   // stand in it again: the buddy blows up
        Label(kit.transform, EnemyBossBuilder.BuddyLabel, new Vector3(4f, 0f, -16f));

        AddMissions(kit, start);
        EnemyBossBuilder.AddArena(kit);   // BOSS ARENA north of the stations
        MonowheelBuilder.AddTo(kit);       // four monowheels parked east of the start

        if (soft != null) soft.Build();
        if (tough != null) tough.Build();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = kit.gameObject;
        return "Test scene saved: " + TestScene;
    }

    // ------------------------------------------------------------------ missions (pump + TNT rock)

    /// Opens Test_Scene as it is and puts the MISSIONS stations into it (again: the old ones are replaced).
    /// Nothing else in the scene is touched.
    public static string AddMissionsToTestScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != TestScene) scene = EditorSceneManager.OpenScene(TestScene, OpenSceneMode.Single);
        var kit = Object.FindFirstObjectByType<LevelKit>(FindObjectsInactive.Include);
        if (kit == null) return "Test_Scene has no Level Kit object: rebuild the test scene first";
        AddMissions(kit, kit.GetComponent<LevelStart>());
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = kit.transform.Find("Missions") != null ? kit.transform.Find("Missions").gameObject : kit.gameObject;
        return "Missions added to " + TestScene;
    }

    /// The two mission stations behind the player's start: the pump with its pipeline on the left, the TNT rock on the right.
    static void AddMissions(LevelKit kit, LevelStart start)
    {
        if (MissionKitBuilder.Missing) MissionKitBuilder.Build();
        var old = kit.transform.Find("Missions");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var group = kit.Group("Missions");

        // ---- PUMP: the pipe runs to the right (east), its build circles on the side of the camera
        var pump = Put(MissionKitBuilder.PumpPath, new Vector3(-36f, 0f, -21f), group);
        if (pump != null)
        {
            pump.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            var pm = pump.GetComponent<PumpMission>();
            pm.resetAfter = 12f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(pm);
            PrefabUtility.RecordPrefabInstancePropertyModifications(pump.transform);
        }
        Label(group, "PUMP MISSION\n<size=60%>build the pipes in their circles\nthen defend the pipe for 30 s\nRIDE: next to a built pipe</size>", new Vector3(-26f, 0f, -16.5f));

        // ---- TNT ROCK: the detonator stands away to the left of it
        var tnt = Put(MissionKitBuilder.TntPath, new Vector3(34f, 0f, -20f), group);
        if (tnt != null)
        {
            var tr = tnt.GetComponent<TntRock>();
            tr.resetAfter = 12f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(tr);
        }
        Label(group, "TNT ROCK\n<size=60%>pay for the charge in the circle\nthen carry the fuse to the detonator</size>", new Vector3(28f, 0f, -14.5f));

        // something to pay with from the first second
        if (start != null)
        {
            start.stone = Mathf.Max(start.stone, 60);
            start.bricks = Mathf.Max(start.bricks, 20);
            start.sand = Mathf.Max(start.sand, 30);
            EditorUtility.SetDirty(start);
        }
    }

    // ------------------------------------------------------------------ helpers

    static LevelKit MakeKit(out LevelStart start)
    {
        var go = new GameObject("Level Kit");
        var kit = go.AddComponent<LevelKit>();
        start = go.AddComponent<LevelStart>();
        return kit;
    }

    static void PutPlayer(Vector3 pos)
    {
        var pc = Object.FindFirstObjectByType<JoystickPlayerController>(FindObjectsInactive.Include);
        if (pc == null) return;
        GroundUtil.Refresh();
        pos.y = GroundUtil.Height(pos, 0f) + 0.05f;
        pc.transform.SetPositionAndRotation(pos, Quaternion.identity);
        EditorUtility.SetDirty(pc.transform);
    }

    static GameObject Put(string prefabPath, Vector3 pos, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (asset == null) { Debug.LogWarning("Level Kit: no prefab at " + prefabPath); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.transform.SetParent(parent, true);
        pos.y = GroundUtil.Height(pos, 0f);
        go.transform.position = pos;
        return go;
    }

    static SpawnPad Pad(Transform parent, string title, string prefabPath, Vector3 pos, float distance, int maxAlive, Color color)
    {
        var go = new GameObject("Pad: " + title);
        go.transform.SetParent(parent, false);
        pos.y = GroundUtil.Height(pos, 0f);
        go.transform.position = pos;
        var p = go.AddComponent<SpawnPad>();
        p.title = title; p.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        p.distance = distance; p.maxAlive = maxAlive; p.color = color;
        return p;
    }

    static SpawnSpot Spot(Transform parent, string name, string prefabPath, Vector3 pos, int count, float radius, float respawn)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        pos.y = GroundUtil.Height(pos, 0f);
        go.transform.position = pos;
        var s = go.AddComponent<SpawnSpot>();
        s.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        s.count = count; s.radius = radius; s.respawnSeconds = respawn;
        return s;
    }

    static SandField Sand(Transform parent, string name, Vector3 pos, int hardness)
    {
        var go = Put("Assets/SandPrototype/Prefabs/Sand Field.prefab", pos, parent);
        if (go == null) return null;
        go.name = name;
        var f = go.GetComponent<SandField>();
        f.size = new Vector2(10f, 10f);
        f.hardness = hardness;
        f.materialsTotal = 40;
        go.AddComponent<SandRespawn>().seconds = 6f;
        return f;
    }

    static void Label(Transform parent, string text, Vector3 pos)
    {
        var go = new GameObject("Label: " + text.Split('\n')[0]);
        go.transform.SetParent(parent, false);
        pos.y = GroundUtil.Height(pos, 0f) + 3.2f;
        go.transform.position = pos;
        var t = go.AddComponent<TextMeshPro>();
        t.text = text;
        t.fontSize = 9f;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = new Color(1f, 0.95f, 0.8f);
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(30, 25, 25, 255);
        t.rectTransform.sizeDelta = new Vector2(30f, 5f);
        go.AddComponent<Billboard>();
    }

    /// Finds an object by its path from a root of the scene ("Ground/Rocks"), also when it is switched off.
    static Transform Find(Scene scene, string path)
    {
        string[] parts = path.Split('/');
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name != parts[0]) continue;
            Transform t = root.transform;
            for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
            if (t != null) return t;
        }
        return null;
    }

    static void Col(SerializedObject so, string name, Color c) { var p = so.FindProperty(name); if (p != null) p.colorValue = c; }
    static void Num(SerializedObject so, string name, float v) { var p = so.FindProperty(name); if (p != null) p.floatValue = v; }
    static void Int(SerializedObject so, string name, int v) { var p = so.FindProperty(name); if (p != null) p.intValue = v; }
    static void Ref(SerializedObject so, string name, Object o) { var p = so.FindProperty(name); if (p != null) p.objectReferenceValue = o; }
}
