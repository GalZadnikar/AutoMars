using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Builds the two bosses (model: Swearsoft Alien Arachnoid Drone) and the BOSS ARENA station of Test_Scene.
///   Tools > AutoMars > Bosses > Build Boss Prefabs        - materials, animator, Resources/Enemies/Boss Ravager + Boss Oracle
///   Tools > AutoMars > Bosses > Add Boss Arena to Test_Scene - a round arena north of the stations, two pads, three pillars
/// The prefabs land in Resources/Enemies, so they also show up in the Level Kit palette (Enemies).
public static class EnemyBossBuilder
{
    const string Pack = "Assets/Swearsoft/Alien Arachnoid Drone/";
    const string ModelPrefab = Pack + "Prefab/AlienArachnoidDrone.prefab";
    const string ModelFbx = Pack + "Meshes/AlienArachnoidDrone.FBX";
    const string Tex = Pack + "Textures/AlienArachnoidDrone_";
    const string MatFolder = "Assets/Materials/Enemies";
    const string FxFolder = "Assets/Resources/BossFX";
    const string ControllerPath = "Assets/Animations/Enemies/EnemyBoss.controller";
    public const string RavagerPath = "Assets/Resources/Enemies/Boss Ravager.prefab";
    public const string OraclePath = "Assets/Resources/Enemies/Boss Oracle.prefab";
    const string PillarMesh = "Assets/Darth_Artisan/Alien_Plants_Pack/Meshes/Stones_and_Clouds/Stone_03.fbx";

    /// Centre of the Test_Scene arena and its ground radius.
    static readonly Vector3 ArenaCentre = new Vector3(0f, 0f, 47f);
    const float ArenaGround = 16f;

    public static bool Missing => AssetDatabase.LoadAssetAtPath<GameObject>(RavagerPath) == null || AssetDatabase.LoadAssetAtPath<GameObject>(OraclePath) == null;

    [MenuItem("Tools/AutoMars/Bosses/Build Boss Prefabs (overwrites them)", priority = 40)]
    static void MenuBuild() => Debug.Log(Build());

    [MenuItem("Tools/AutoMars/Bosses/Add Boss Arena to Test_Scene (keeps hand edits)", priority = 41)]
    static void MenuArena() => Debug.Log(AddArenaToTestScene());

    // ------------------------------------------------------------------ prefabs

    public static string Build()
    {
        Folder(MatFolder);
        Folder(FxFolder);
        Folder(Path.GetDirectoryName(ControllerPath).Replace('\\', '/'));
        FxMaterials();
        var ctrl = Controller();
        var ravagerMat = BodyMaterial("Boss Ravager", new Color(1f, 0.6f, 0.5f));
        var oracleMat = BodyMaterial("Boss Oracle", new Color(0.62f, 0.9f, 0.82f));

        MakeBoss(RavagerPath, ravagerMat, ctrl, 1.35f, 650f, b =>
        {
            b.bossName = "ARACHNOID RAVAGER";
            b.style = EnemyBoss.Style.Chaser;
            b.moveSpeed = 3.3f;
            b.turnSpeed = 190f;
            b.keepRange = new Vector2(2.5f, 4.5f);
            b.pause = 0.75f;
            b.walkClipSpeed = 1.8f;
            b.arenaRadius = 14f;
            b.phases = new[]
            {
                new EnemyBoss.Phase { name = "PHASE 1", startsAt = 1f, tempo = 1f,
                    pattern = new[] { EnemyBoss.Move.Slam, EnemyBoss.Move.Claw, EnemyBoss.Move.Charge, EnemyBoss.Move.Exposed } },
                new EnemyBoss.Phase { name = "PHASE 2", startsAt = 0.6f, tempo = 1.15f, spidersOnStart = 2,
                    pattern = new[] { EnemyBoss.Move.Charge, EnemyBoss.Move.Slam, EnemyBoss.Move.Claw, EnemyBoss.Move.Charge, EnemyBoss.Move.Charge, EnemyBoss.Move.Exposed } },
                new EnemyBoss.Phase { name = "ENRAGED", startsAt = 0.3f, tempo = 1.3f,
                    pattern = new[] { EnemyBoss.Move.Brood, EnemyBoss.Move.Slam, EnemyBoss.Move.Slam, EnemyBoss.Move.Charge, EnemyBoss.Move.Charge, EnemyBoss.Move.Charge, EnemyBoss.Move.Exposed } },
            };
            b.brood.count = 3;
            b.brood.maxAlive = 4;
        });

        MakeBoss(OraclePath, oracleMat, ctrl, 1.15f, 540f, b =>
        {
            b.bossName = "ARACHNOID ORACLE";
            b.style = EnemyBoss.Style.Keeper;
            b.moveSpeed = 2.8f;
            b.turnSpeed = 170f;
            b.keepRange = new Vector2(6f, 9f);
            b.pause = 0.9f;
            b.walkClipSpeed = 1.55f;
            b.arenaRadius = 14f;
            b.phases = new[]
            {
                new EnemyBoss.Phase { name = "PHASE 1", startsAt = 1f, tempo = 1f,
                    pattern = new[] { EnemyBoss.Move.AcidTrail, EnemyBoss.Move.RedPulse, EnemyBoss.Move.AcidRing, EnemyBoss.Move.Exposed } },
                new EnemyBoss.Phase { name = "PHASE 2", startsAt = 0.6f, tempo = 1.1f,
                    pattern = new[] { EnemyBoss.Move.AcidLine, EnemyBoss.Move.Burrow, EnemyBoss.Move.BluePulse, EnemyBoss.Move.AcidRing, EnemyBoss.Move.RedPulse, EnemyBoss.Move.Exposed } },
                new EnemyBoss.Phase { name = "ENRAGED", startsAt = 0.3f, tempo = 1.25f, spidersOnStart = 2,
                    pattern = new[] { EnemyBoss.Move.Burrow, EnemyBoss.Move.BluePulse, EnemyBoss.Move.RedPulse, EnemyBoss.Move.AcidTrail, EnemyBoss.Move.Burrow, EnemyBoss.Move.AcidRing, EnemyBoss.Move.Exposed } },
            };
            b.gooColor = new Color(0.5f, 0.95f, 0.75f);
            b.acid.damage = 8f;
            b.acid.trailShots = 5;
        });

        AssetDatabase.SaveAssets();
        return "Bosses built: " + RavagerPath + ", " + OraclePath;
    }

    static void MakeBoss(string path, Material body, RuntimeAnimatorController ctrl, float scale, float hp, System.Action<EnemyBoss> setup)
    {
        var root = new GameObject(Path.GetFileNameWithoutExtension(path));
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        var pose = new GameObject("Pose").transform;
        pose.SetParent(visual, false);

        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPrefab));
        model.name = "Model";
        model.transform.SetParent(pose, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one * scale;
        var anim = model.GetComponent<Animator>();
        if (anim == null) anim = model.AddComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.sharedMaterial = body;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        var h = root.AddComponent<Health>();
        h.team = Team.Enemy;
        h.maxHP = hp;
        h.aimHeight = 1.3f * scale;
        h.hitRadius = 1.3f * scale;
        h.showBar = false;          // the boss bar at the top of the screen shows it
        h.barHeight = 2.7f * scale; // damage numbers appear above this

        var cc = root.AddComponent<CharacterController>();
        cc.radius = 1.15f * scale;
        cc.height = Mathf.Max(cc.radius * 2f + 0.1f, 2.2f * scale);
        cc.center = new Vector3(0f, cc.height * 0.5f + 0.05f, 0f);
        cc.slopeLimit = 50f;
        cc.stepOffset = 0.4f;
        cc.skinWidth = 0.08f;

        var mt = root.AddComponent<MeleeTarget>();
        mt.visual = visual;
        mt.radius = cc.radius + 0.25f;
        mt.requiredLevel = 0;
        mt.breakOnDeath = false;
        mt.respawnDelay = 0f;
        mt.stoneYield = 0;
        mt.punchScale = 0.04f;
        mt.tiltDegrees = 2f;
        mt.fxSize = 1.5f;
        mt.debrisColor = new Color(0.55f, 0.9f, 0.25f);

        var loot = root.AddComponent<LootDrop>();
        loot.loot = new List<LootDrop.Line>
        {
            new LootDrop.Line { kind = ResourceKind.Gems, amount = new Vector2Int(5, 8), chance = 1f },
            new LootDrop.Line { kind = ResourceKind.Coins, amount = new Vector2Int(25, 40), chance = 1f },
        };
        loot.stages = 0;   // everything when it dies
        loot.maxPieces = 14;
        loot.scatter = new Vector2(1.2f, 3.2f);
        loot.tossHeight = 2.2f;

        var boss = root.AddComponent<EnemyBoss>();
        setup(boss);

        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    static Material BodyMaterial(string matName, Color tint)
    {
        string path = MatFolder + "/" + matName + ".mat";
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
        m.shader = lit;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "AlbedoTransparency.png"));
        m.SetColor("_BaseColor", tint);
        m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "Normal.png"));
        m.SetFloat("_BumpScale", 1f);
        m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "MetallicSmoothness.png"));
        m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.SetFloat("_Smoothness", 0.6f);
        m.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "AmbientOcclusion.png"));
        m.SetFloat("_OcclusionStrength", 1f);
        m.EnableKeyword("_OCCLUSIONMAP");
        m.EnableKeyword("_EMISSION");   // the tells glow (EnemyBoss sets the colour); the albedo as emission map keeps the detail
        m.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "AlbedoTransparency.png"));
        // not quite black: URP switches the _EMISSION keyword off for black emission and a build would then strip the glow
        m.SetColor("_EmissionColor", new Color(0.004f, 0.004f, 0.004f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void FxMaterials()
    {
        string tPath = FxFolder + "/Boss Telegraph.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(tPath) == null)
            AssetDatabase.CreateAsset(new Material(Shader.Find("Sprites/Default")), tPath);
        string aPath = FxFolder + "/Boss Acid.mat";
        var acid = AssetDatabase.LoadAssetAtPath<Material>(aPath);
        if (acid == null)
        {
            acid = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(acid, aPath);
        }
        acid.SetColor("_BaseColor", new Color(0.62f, 1f, 0.28f));
        EditorUtility.SetDirty(acid);
    }

    static RuntimeAnimatorController Controller()
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ctrl != null) return ctrl;
        ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        var clips = AssetDatabase.LoadAllAssetsAtPath(ModelFbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToArray();
        var sm = ctrl.layers[0].stateMachine;
        AnimatorState first = null;
        foreach (var (state, clip) in new[] { ("Idle", "Drone_Idle"), ("Walk", "Drone_Walk"), ("Attack", "Drone_Attack") })
        {
            var s = sm.AddState(state);
            s.motion = clips.FirstOrDefault(c => c.name == clip);
            if (first == null) first = s;
        }
        sm.defaultState = first;
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ------------------------------------------------------------------ Test_Scene arena

    /// Opens Test_Scene as it is, puts the BOSS ARENA into it (again: the old one is replaced) and lets the
    /// CALL BUDDY pad destroy the buddy too. Nothing else in the scene is touched.
    public static string AddArenaToTestScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != LevelSceneBuilder.TestScene) scene = EditorSceneManager.OpenScene(LevelSceneBuilder.TestScene, OpenSceneMode.Single);
        var kit = Object.FindFirstObjectByType<LevelKit>(FindObjectsInactive.Include);
        if (kit == null) return "Test_Scene has no Level Kit object: rebuild the test scene first";
        AddArena(kit);
        BuddyPad(kit);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "Boss arena added to " + LevelSceneBuilder.TestScene;
    }

    /// The round arena north of the stations: its ground, three pillars to lure the charge into, one pad per boss.
    public static void AddArena(LevelKit kit)
    {
        if (Missing) Build();
        var old = kit.transform.Find("Boss Arena");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var group = kit.Group("Boss Arena");

        // ground: a circle joined to the test floor
        var paint = Object.FindFirstObjectByType<GroundPaint>(FindObjectsInactive.Include);
        if (paint != null)
        {
            int area = paint.areas.FindIndex(a => a.name == "Test Floor") + 1;
            if (area <= 0) area = 1;
            for (int z = 0; z < paint.height; z++)
                for (int x = 0; x < paint.width; x++)
                {
                    Vector3 c = paint.CellCentre(x, z);
                    bool inCircle = new Vector2(c.x - ArenaCentre.x, c.z - ArenaCentre.z).magnitude <= ArenaGround;
                    bool neck = Mathf.Abs(c.x) <= 7f && c.z >= 27f && c.z <= 36f;
                    if (inCircle || neck) paint.SetCell(x, z, (byte)area);
                }
            paint.Apply();
            EditorUtility.SetDirty(paint);
        }
        GroundUtil.Refresh();
        Bounds(kit);

        // pillars (north, south-east, south-west; the way in from the south stays open)
        var stone = AssetDatabase.LoadAssetAtPath<GameObject>(PillarMesh);
        for (int i = 0; i < 3; i++)
        {
            float a = i * 120f * Mathf.Deg2Rad;
            Vector3 p = ArenaCentre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 9f;
            p.y = GroundUtil.Height(p, 0f) - 0.2f;
            GameObject pillar;
            if (stone != null)
            {
                pillar = (GameObject)PrefabUtility.InstantiatePrefab(stone);
                pillar.transform.localScale = new Vector3(2.6f, 3.4f, 2.6f);
                foreach (var mf in pillar.GetComponentsInChildren<MeshFilter>())
                    if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            else
            {
                pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.transform.localScale = new Vector3(2.4f, 1.4f, 2.4f);
                p.y += 1.4f;
            }
            pillar.name = "Arena Pillar";
            pillar.transform.SetParent(group, true);
            pillar.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, i * 97f + 20f, 0f));
        }

        // one pad per boss, both send theirs to the middle of the arena
        Pad(group, "BOSS A: RAVAGER", RavagerPath, new Vector3(-6f, 0f, 25f), new Color(1f, 0.45f, 0.2f));
        Pad(group, "BOSS B: ORACLE", OraclePath, new Vector3(6f, 0f, 25f), new Color(0.55f, 0.95f, 0.45f));
        Label(group, "BOSS ARENA\n<size=58%>stand in a circle: the boss appears in the arena, walk in to wake it\n" +
                     "stand in the circle again to remove it  -  leave the arena: it heals and sleeps</size>", new Vector3(0f, 0f, 20.5f));
    }

    /// The invisible walls of Ground/Level Bounds were 80 x 80 m: they cut the arena (and the first weapons of the
    /// test floor, x < -39.5). Now they go round the whole test floor and the arena.
    static void Bounds(LevelKit kit)
    {
        var scene = kit.gameObject.scene;
        foreach (var root in scene.GetRootGameObjects())
        {
            var lb = root.transform.Find("Level Bounds");
            if (lb == null) continue;
            Wall(lb, "North", new Vector3(0f, 5f, 64.5f), new Vector3(101f, 20f, 1f));
            Wall(lb, "East", new Vector3(49.5f, 5f, 12.5f), new Vector3(1f, 20f, 105f));
            Wall(lb, "West", new Vector3(-49.5f, 5f, 12.5f), new Vector3(1f, 20f, 105f));
        }
    }

    static void Wall(Transform parent, string wallName, Vector3 pos, Vector3 size)
    {
        var t = parent.Find(wallName);
        if (t == null) return;
        var bc = t.GetComponent<BoxCollider>();
        if (bc == null) return;
        t.position = pos;
        t.localScale = Vector3.one;
        bc.center = Vector3.zero;
        bc.size = size;
        EditorUtility.SetDirty(t);
        EditorUtility.SetDirty(bc);
    }

    /// CALL BUDDY: standing in it again destroys the buddy.
    static void BuddyPad(LevelKit kit)
    {
        foreach (var pad in kit.GetComponentsInChildren<SpawnPad>(true))
        {
            if (pad.title != "CALL BUDDY") continue;
            pad.removeWhenFull = true;
            pad.removeTitle = "DESTROY BUDDY";
            EditorUtility.SetDirty(pad);
        }
        foreach (var t in kit.GetComponentsInChildren<TextMeshPro>(true))
        {
            if (!t.gameObject.name.StartsWith("Label: COMPANION")) continue;
            t.text = BuddyLabel;
            EditorUtility.SetDirty(t);
        }
    }

    public const string BuddyLabel = "COMPANION\n<size=60%>it shoots enemies, cuts rocks and clears sand near you\n" +
                                     "destroy it: stand in the circle again, or tap the buddy twice</size>";

    static void Pad(Transform parent, string title, string prefabPath, Vector3 pos, Color color)
    {
        var go = new GameObject("Pad: " + title);
        go.transform.SetParent(parent, false);
        pos.y = GroundUtil.Height(pos, 0f);
        Vector3 to = ArenaCentre - pos;
        to.y = 0f;
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(to));
        var p = go.AddComponent<SpawnPad>();
        p.title = title;
        p.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        p.distance = to.magnitude;
        p.spread = 0f;
        p.maxAlive = 1;
        p.radius = 1.5f;
        p.holdSeconds = 1f;
        p.color = color;
        p.removeWhenFull = true;
        p.removeTitle = "REMOVE BOSS";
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
}
