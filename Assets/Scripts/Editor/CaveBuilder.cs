using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// Tools > AutoMars > Cave
///  - Build Cave Scene: (re)makes Assets/Scenes/Cave.unity from code and adds it to Build Settings.
///    HAND EDITS IN Cave.unity ARE LOST when this runs again. Materials / volume in Assets/Cave are updated in place.
///  - Add Cave Entrance (open scene): a cave entrance at the Scene view pivot of the open surface scene.
/// Layout numbers are cave-local metres; the cave sits at `Origin` (far from the surface, see CaveTrip).
public static class CaveBuilder
{
    const string ScenePath = "Assets/Scenes/Cave.unity";
    const string Folder = "Assets/Cave";
    const string MatFolder = Folder + "/Materials";
    public static readonly Vector3 Origin = new Vector3(0f, 0f, 600f);

    // the look (kept in one place: scene lighting for the editor + CaveLevel for play)
    static readonly Color AmbSky = new Color(0.30f, 0.28f, 0.34f);
    static readonly Color AmbEq = new Color(0.21f, 0.18f, 0.18f);
    static readonly Color AmbGround = new Color(0.09f, 0.08f, 0.08f);
    static readonly Color FogCol = new Color(0.035f, 0.03f, 0.035f);
    const float FogStart = 24f, FogEnd = 52f;

    static readonly Color[] CrystalColors =
    {
        new Color(0.3f, 0.85f, 1f),    // 0 cyan
        new Color(0.72f, 0.4f, 1f),    // 1 violet
        new Color(0.35f, 1f, 0.6f),    // 2 green
        new Color(1f, 0.62f, 0.2f),    // 3 amber (ore in stone)
        new Color(1f, 0.35f, 0.85f),   // 4 pink (gem loot)
        new Color(1f, 0.82f, 0.25f),   // 5 gold (coin loot)
    };

    static System.Random rnd;
    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

    // assets used while building
    static Material groundMat, pebbleMat, rockMat, holeMat, beamMat, ringMat, dustMat, stoneMat, diamondMat;
    static Material[] crystalMats;
    static GameObject crystalBig, crystalPiece, rockSpike, rockBoulder, spiderPrefab, dronePrefab, sandPrefab, diamondTakeFx;
    static Mesh diamondMesh;
    static Mesh stoneMesh;

    // ======================================================================= menu

    [MenuItem("Tools/AutoMars/Cave/Build Cave Scene")]
    public static void BuildScene()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[CaveBuilder] stop Play mode first"); return; }
        LoadAssets();
        MakeMaterials();
        var profile = MakeVolumeProfile();

        var previous = SceneManager.GetActiveScene();
        var old = SceneManager.GetSceneByPath(ScenePath);
        if (old.IsValid() && old.isLoaded) EditorSceneManager.CloseScene(old, true);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        rnd = new System.Random(4242);

        // lighting of the cave scene itself (what you see when you open it in the editor)
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = AmbSky;
        RenderSettings.ambientEquatorColor = AmbEq;
        RenderSettings.ambientGroundColor = AmbGround;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = FogCol;
        RenderSettings.fogStartDistance = FogStart;
        RenderSettings.fogEndDistance = FogEnd;

        var root = new GameObject("Cave");
        root.transform.position = Origin;
        var level = root.AddComponent<CaveLevel>();
        level.ambientSky = AmbSky; level.ambientEquator = AmbEq; level.ambientGround = AmbGround;
        level.fogColor = FogCol; level.background = FogCol; level.fogStart = FogStart; level.fogEnd = FogEnd;
        level.dustMaterial = dustMat;
        root.AddComponent<CaveMap>();   // the cave's tunnels on the minimap

        BuildLighting(root.transform, profile);
        var ground = BuildGround(root.transform);   // zones first, then the ground mesh
        BuildExit(root.transform, level);
        BuildCrystals(root.transform);
        BuildRocks(root.transform);
        BuildStone(root.transform);
        BuildSand(root.transform);
        BuildLoot(root.transform);
        BuildEnemies(root.transform);
        BuildBurrows(root.transform);
        BuildDiamond(root.transform);
        ground.Build();
        GroundUtil.Refresh();

        EditorSceneManager.SaveScene(scene, ScenePath);
        if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        EditorSceneManager.CloseScene(scene, true);
        AddToBuildSettings();
        AssetDatabase.SaveAssets();
        Debug.Log("[CaveBuilder] built " + ScenePath);
    }

    [MenuItem("Tools/AutoMars/Cave/Add Cave Entrance (open scene)")]
    static void AddEntranceMenu()
    {
        var sv = SceneView.lastActiveSceneView;
        var go = AddEntrance(sv != null ? sv.pivot : Vector3.zero, 90f);
        Selection.activeGameObject = go;
    }

    // ======================================================================= assets

    static void LoadAssets()
    {
        crystalBig = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Hovl Studio/HSFiles/Models/HOVLCrystal.fbx");
        crystalPiece = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Hovl Studio/HSFiles/Models/HOVLCrystalPiese.fbx");
        rockSpike = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sci-Fi RTS pack/Prefabs/Landscape_rock_001.prefab");
        rockBoulder = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sci-Fi RTS pack/Prefabs/Landscape_rock_002.prefab");
        spiderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Enemies/Enemy Spider.prefab");
        dronePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Enemies/Enemy Drone.prefab");
        diamondMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Models/Diamond/Diamond.asset");
        diamondTakeFx = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath("0a9aa7cbab47dd34fad18af6ec82969d"));   // the tutorial diamond's take FX
        sandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SandPrototype/Prefabs/Sand Field.prefab");
        var all = AssetDatabase.LoadAllAssetsAtPath("Assets/URP_WasteOvergrowth_SA/Mesh/rock-terrasse.fbx");
        stoneMesh = all.OfType<Mesh>().FirstOrDefault();
        stoneMat = all.OfType<Material>().FirstOrDefault(m => m.name == "LOWPOLY-COLORS");
    }

    static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Cave");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder(Folder, "Materials");
    }

    static Material Mat(string name, Shader shader, Material copyFrom = null)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = copyFrom != null ? new Material(copyFrom) : new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        else if (copyFrom != null) { m.shader = copyFrom.shader; m.CopyPropertiesFromMaterial(copyFrom); }
        else m.shader = shader;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void MakeMaterials()
    {
        EnsureFolders();
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var sprite = Shader.Find("Sprites/Default");

        // ground: the surface's biome material with every biome set to dark grey-brown
        var biomeGround = AssetDatabase.LoadAssetAtPath<Material>("Assets/BiomePrototype/Materials/BiomeGround.mat");
        var biomeRock = AssetDatabase.LoadAssetAtPath<Material>("Assets/BiomePrototype/Materials/BiomeRock.mat");
        groundMat = Mat("CaveGround", lit, biomeGround);
        pebbleMat = Mat("CavePebbles", lit, biomeRock);
        foreach (var m in new[] { groundMat, pebbleMat })
            for (int b = 0; b < 4; b++)
            {
                m.SetColor("_B" + b + "A", new Color(0.40f, 0.34f, 0.32f));
                m.SetColor("_B" + b + "B", new Color(0.35f, 0.30f, 0.28f));
                m.SetColor("_B" + b + "R", new Color(0.26f, 0.22f, 0.21f));
            }

        // rock props: the Sci-Fi pack texture, darkened
        rockMat = Mat("CaveRock", lit);
        var src = rockSpike != null ? rockSpike.GetComponentInChildren<Renderer>().sharedMaterial : null;
        if (src != null && src.HasProperty("_BaseMap")) rockMat.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
        rockMat.SetColor("_BaseColor", new Color(0.42f, 0.38f, 0.38f));
        rockMat.SetFloat("_Smoothness", 0.12f);

        holeMat = Mat("CaveHole", unlit);
        holeMat.SetColor("_BaseColor", new Color(0.01f, 0.008f, 0.01f));

        beamMat = Mat("CaveLightBeam", sprite);
        beamMat.SetColor("_Color", new Color(1f, 0.85f, 0.6f, 0.07f));
        ringMat = Mat("CaveRing", sprite);
        dustMat = Mat("CaveDust", sprite);

        string[] names = { "CrystalCyan", "CrystalViolet", "CrystalGreen", "CrystalAmber", "CrystalPink", "CrystalGold" };
        crystalMats = new Material[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            var m = Mat(names[i], lit);
            Color c = CrystalColors[i];
            m.SetColor("_BaseColor", c * 0.55f);
            m.SetFloat("_Smoothness", 0.85f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * 2.2f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            crystalMats[i] = m;
        }

        diamondMat = Mat("CaveDiamond", lit);
        diamondMat.SetColor("_BaseColor", new Color(1f, 0.55f, 0.95f));
        diamondMat.SetFloat("_Smoothness", 0.95f);
        diamondMat.SetFloat("_Metallic", 0.2f);
        diamondMat.EnableKeyword("_EMISSION");
        diamondMat.SetColor("_EmissionColor", new Color(1f, 0.35f, 0.9f) * 1.6f);
    }

    static VolumeProfile MakeVolumeProfile()
    {
        EnsureFolders();
        string path = Folder + "/CaveVolume.asset";
        var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (p == null) { p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, path); }
        foreach (var c in p.components.ToArray()) if (c != null) Object.DestroyImmediate(c, true);
        p.components.Clear();

        var bloom = p.Add<Bloom>(false);
        bloom.threshold.Override(0.85f);
        bloom.intensity.Override(1.1f);
        bloom.scatter.Override(0.7f);
        var vig = p.Add<Vignette>(false);
        vig.color.Override(Color.black);
        vig.intensity.Override(0.42f);
        vig.smoothness.Override(0.45f);
        var ca = p.Add<ColorAdjustments>(false);
        ca.postExposure.Override(0.15f);
        ca.contrast.Override(12f);
        ca.saturation.Override(-12f);
        foreach (var c in p.components) { c.name = c.GetType().Name; AssetDatabase.AddObjectToAsset(c, p); }
        EditorUtility.SetDirty(p);
        return p;
    }

    // ======================================================================= helpers

    static Vector3 W(float x, float z) => Origin + new Vector3(x, 0f, z);

    static Vector3 G(float x, float z, float lift = 0f)
    {
        Vector3 p = W(x, z);
        p.y = GroundUtil.Height(p, 0f) + lift;
        return p;
    }

    static Transform Group(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, Quaternion rot, float scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = Vector3.one * scale;
        return go;
    }

    static void SetMat(GameObject go, Material m)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = m;
            r.sharedMaterials = mats;
        }
    }

    static void NoShadows(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static GameObject Disc(Transform parent, string name, Vector3 pos, Vector2 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        go.transform.localScale = new Vector3(size.x, 0.02f, size.y);
        go.GetComponent<Renderer>().sharedMaterial = m;
        NoShadows(go);
        return go;
    }

    static TextMeshPro Label(Transform parent, string text, Vector3 localPos, Color color, float size)
    {
        var go = new GameObject("Label");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = new Color32(15, 10, 10, 255);
        tmp.rectTransform.sizeDelta = new Vector2(8f, 2f);
        go.AddComponent<Billboard>();
        return tmp;
    }

    static Light PointLight(Transform parent, Vector3 localPos, Color c, float intensity, float range)
    {
        var go = new GameObject("Glow");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = c;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        return l;
    }

    /// One crystal cluster: a big crystal + pieces leaning outwards. Optionally with a light.
    static GameObject CrystalCluster(Transform parent, string name, Vector3 pos, int color, float size, bool big, int pieces)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, true);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
        var mat = crystalMats[color];
        if (big && crystalBig != null)
        {
            var c = Place(crystalBig, root.transform, pos, root.transform.rotation * Quaternion.Euler(R(-8f, 8f), 0f, R(-8f, 8f)), size);
            c.name = "Crystal";
            SetMat(c, mat);
        }
        for (int i = 0; i < pieces && crystalPiece != null; i++)
        {
            float a = i / (float)pieces * 360f + R(-25f, 25f);
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            float dist = (big ? 0.9f : 0.25f) * size + R(0f, 0.25f) * size;
            var c = Place(crystalPiece, root.transform, pos + dir * dist,
                Quaternion.LookRotation(dir) * Quaternion.Euler(R(18f, 40f), 0f, 0f), size * R(0.55f, 0.95f) * (big ? 1f : 0.8f));
            c.name = "Piece";
            SetMat(c, mat);
        }
        return root;
    }

    // ======================================================================= the cave

    static void BuildLighting(Transform root, VolumeProfile profile)
    {
        var g = Group(root, "Lighting");
        var sun = new GameObject("Cave Fill Light");
        sun.transform.SetParent(g, false);
        sun.transform.rotation = Quaternion.Euler(62f, 150f, 0f);
        var l = sun.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = new Color(0.6f, 0.66f, 0.82f);
        l.intensity = 0.45f;
        l.shadows = LightShadows.Soft;
        l.shadowStrength = 0.6f;

        var vgo = new GameObject("Cave Volume");
        vgo.transform.SetParent(g, false);
        var vol = vgo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 10f;   // above the surface's Global Volume
        vol.sharedProfile = profile;
    }

    static LowPolyGround BuildGround(Transform root)
    {
        var g = Group(root, "Ground");

        // rock walls and pillars inside the cave: split it into a few chambers
        var zones = Group(g, "Cave Walls (Height Zones)");
        Ridge(zones, "Ridge West", -13f, -3f, 15f, 3.2f, 18f, 4.5f);
        Ridge(zones, "Ridge East", 14f, 3f, 13f, 3.2f, -22f, 4.5f);
        Pillar(zones, "Pillar Middle", 1f, 8f, 3.2f, 5.5f);
        Pillar(zones, "Pillar NW", -17f, 17f, 2.6f, 5f);
        Pillar(zones, "Pillar NE", 17f, 19f, 3f, 5f);

        var go = new GameObject("Cave Ground");
        go.transform.SetParent(g, false);
        var lp = go.AddComponent<LowPolyGround>();
        lp.size = 84f;
        lp.cells = 105;
        lp.height = 0.7f;
        lp.noiseScale = 0.13f;
        lp.roughness = 0.1f;
        lp.rockCount = 420;
        lp.rockSize = new Vector2(0.06f, 0.32f);
        lp.seed = 11;
        lp.addCollider = true;
        lp.craterHeight = 7f;
        lp.craterVary = 0.45f;
        lp.craterFront = 0.45f;
        lp.craterRadius = 30f;
        lp.craterWall = 1.8f;
        lp.craterWobble = 4f;
        lp.craterSquare = 0.25f;
        lp.craterPanel = 4f;
        lp.craterFold = 0.9f;
        lp.craterSkirt = 18f;
        go.GetComponent<MeshRenderer>().sharedMaterials = new[] { groundMat, pebbleMat };
        lp.Build();
        GroundUtil.Refresh();
        return lp;
    }

    static void Ridge(Transform parent, string name, float x, float z, float length, float width, float yaw, float height)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = W(x, z);
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        var hz = go.AddComponent<HeightZone>();
        hz.shape = HeightZone.Shape.Box;
        hz.boxSize = new Vector2(length, width);
        hz.boxCornerRadius = width * 0.45f;
        hz.height = height;
        hz.edge = 1f;
        hz.wobble = 0.8f;
        hz.seed = name.Length;
    }

    static void Pillar(Transform parent, string name, float x, float z, float radius, float height)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = W(x, z);
        var hz = go.AddComponent<HeightZone>();
        hz.shape = HeightZone.Shape.Circle;
        hz.radius = radius;
        hz.height = height;
        hz.edge = 0.9f;
        hz.wobble = 0.7f;
        hz.seed = name.Length * 3;
    }

    /// Where the player comes down (and goes back up): a shaft of warm light from a hole in the ceiling.
    static void BuildExit(Transform root, CaveLevel level)
    {
        var shaft = new GameObject("Light Shaft (Exit)");
        shaft.transform.SetParent(root, false);
        shaft.transform.position = G(0f, -21f);
        var portal = shaft.AddComponent<CavePortal>();
        portal.kind = CavePortal.Kind.Exit;
        portal.radius = 1.6f;
        portal.ringMaterial = ringMat;
        portal.ringColor = new Color(1f, 0.85f, 0.55f, 0.55f);

        var spawn = new GameObject("Spawn Point");
        spawn.transform.SetParent(shaft.transform, false);
        level.spawnPoint = spawn.transform;

        var spot = new GameObject("Sky Light");
        spot.transform.SetParent(shaft.transform, false);
        spot.transform.localPosition = new Vector3(0f, 16f, 0f);
        spot.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var l = spot.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = new Color(1f, 0.8f, 0.58f);
        l.intensity = 300f;
        l.range = 24f;
        l.spotAngle = 36f;
        l.innerSpotAngle = 18f;
        l.shadows = LightShadows.None;

        Label(shaft.transform, "EXIT", new Vector3(0f, 3.2f, 0f), new Color(1f, 0.9f, 0.65f), 5f);

        // rubble that came down with the player
        var rub = Group(shaft.transform, "Rubble");
        for (int i = 0; i < 4 && rockBoulder != null; i++)
        {
            float a = i * 90f + R(-20f, 20f) + 45f;
            Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward * R(2.3f, 2.9f);
            var r = Place(rockBoulder, rub, G(d.x, -21f + d.z, -0.1f), Quaternion.Euler(0f, R(0f, 360f), 0f), R(0.025f, 0.045f));
            SetMat(r, rockMat);
        }
    }

    static void BuildCrystals(Transform root)
    {
        var g = Group(root, "Light Crystals");
        // x, z, colour, size
        float[,] list =
        {
            { -9f, -18f, 0, 0.75f }, { 10f, -15f, 1, 0.6f }, { -4.5f, -7.5f, 0, 0.8f }, { 6.5f, 3.5f, 1, 0.7f },
            { -22f, 6f, 2, 0.8f }, { 3.5f, 12.5f, 0, 0.65f }, { -14f, 20f, 1, 0.7f }, { 20f, 15f, 2, 0.75f },
            { -3f, 24f, 0, 0.9f }, { 13f, 21f, 1, 0.7f }, { 23f, -8f, 2, 0.7f }, { -22f, -11f, 1, 0.7f },
        };
        for (int i = 0; i < list.GetLength(0); i++)
        {
            int col = (int)list[i, 2];
            float s = list[i, 3];
            var c = CrystalCluster(g, "Crystal " + (i + 1), G(list[i, 0], list[i, 1], -0.1f), col, s, true, 3);
            var cc = c.AddComponent<CaveCrystal>();
            cc.glow = PointLight(c.transform, new Vector3(0f, 1.4f * s + 0.6f, 0f), CrystalColors[col], 2.6f + s * 1.5f, 7f + s * 4f);
            var cap = c.AddComponent<CapsuleCollider>();
            cap.radius = 0.75f * s;
            cap.height = 2.2f * s + 1f;
            cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
        }
        // small unlit clusters for sparkle
        for (int i = 0; i < 14; i++)
        {
            float a = R(0f, Mathf.PI * 2f), d = R(8f, 25f);
            var c = CrystalCluster(g, "Sparkle " + (i + 1), G(Mathf.Cos(a) * d, Mathf.Sin(a) * d, -0.05f), (int)R(0f, 2.99f), R(0.35f, 0.55f), false, 3);
            NoShadows(c);
        }
    }

    /// Stalagmites and boulders along the walls and around the pillars.
    static void BuildRocks(Transform root)
    {
        var g = Group(root, "Rock Props");
        int n = 0;
        for (int i = 0; i < 22; i++)
        {
            float ang = i / 22f * 360f + R(-6f, 6f);
            if (ang > 235f && ang < 305f) continue;   // keep the camera side (south) clear
            float rad = R(24.5f, 27.5f);
            Vector3 d = Quaternion.Euler(0f, -ang, 0f) * Vector3.right * rad;
            bool spike = i % 3 != 0;
            var prefab = spike ? rockSpike : rockBoulder;
            if (prefab == null) continue;
            float s = spike ? R(0.08f, 0.14f) : R(0.1f, 0.18f);
            var r = Place(prefab, g, G(d.x, d.z, -0.3f), Quaternion.Euler(R(-6f, 6f), R(0f, 360f), R(-6f, 6f)), s);
            r.name = (spike ? "Stalagmite " : "Boulder ") + (++n);
            SetMat(r, rockMat);
            AddRockCollider(r, spike ? 0.55f * s / 0.1f : 0.9f * s / 0.1f, spike ? 3f : 1.6f);
        }
        // a few inside, near the ridges and pillars
        float[,] inner = { { -8f, 1f, 1 }, { 9f, 7.5f, 1 }, { -2.5f, 11f, 0 }, { -19f, 13f, 1 }, { 14f, 16f, 0 }, { 18f, -2f, 1 }, { -17f, -8f, 0 } };
        for (int i = 0; i < inner.GetLength(0); i++)
        {
            bool spike = inner[i, 2] > 0.5f;
            var prefab = spike ? rockSpike : rockBoulder;
            float s = spike ? R(0.07f, 0.11f) : R(0.08f, 0.12f);
            var r = Place(prefab, g, G(inner[i, 0], inner[i, 1], -0.25f), Quaternion.Euler(0f, R(0f, 360f), 0f), s);
            r.name = (spike ? "Stalagmite " : "Boulder ") + (++n);
            SetMat(r, rockMat);
            AddRockCollider(r, spike ? 0.55f * s / 0.1f : 0.9f * s / 0.1f, spike ? 3f : 1.6f);
        }
    }

    static void AddRockCollider(GameObject r, float radius, float height)
    {
        var cap = r.AddComponent<CapsuleCollider>();
        float s = r.transform.localScale.x;
        cap.radius = radius / s;
        cap.height = height / s;
        cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
    }

    /// Mineable rocks (pickaxe): stone, with a few amber ore crystals in them so they read as "mine me".
    static void BuildStone(Transform root)
    {
        var g = Group(root, "Stone (mine with pickaxe)");
        float[,] list = { { -4f, -15f }, { 6f, -19f }, { -17f, -5f }, { -19f, 10f }, { 8.5f, 9f }, { -7f, 17f }, { 19.5f, 7.5f }, { 5f, 21f }, { -12f, 22f }, { 20f, -12f }, { -11f, -11f }, { 13f, -7f } };
        for (int i = 0; i < list.GetLength(0); i++)
        {
            var go = new GameObject("Stone " + (i + 1));
            go.transform.SetParent(g, true);
            go.transform.position = G(list[i, 0], list[i, 1], 0.1f);
            go.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
            var hp = go.AddComponent<Health>();
            hp.team = Team.Enemy;
            hp.maxHP = 24f;
            hp.aimHeight = 0.6f;
            hp.hitRadius = 0.8f;
            hp.targetable = false;
            hp.barHeight = 1.9f;
            hp.barWidth = 1.3f;

            var vis = new GameObject("Visual");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localPosition = new Vector3(0f, -0.1f, 0f);
            float s = R(0.9f, 1.2f);
            vis.transform.localScale = new Vector3(0.24f, 0.62f, 0.2f) * s;
            vis.AddComponent<MeshFilter>().sharedMesh = stoneMesh;
            vis.AddComponent<MeshRenderer>().sharedMaterial = stoneMat;
            vis.AddComponent<BoxCollider>();
            // ore: kept under Visual so the hit flash / punch includes it
            for (int k = 0; k < 2 && crystalPiece != null; k++)
            {
                Vector3 local = new Vector3(R(-0.35f, 0.35f), 0.75f, R(-0.3f, 0.3f));
                Vector3 wpos = go.transform.TransformPoint(local);
                var c = Place(crystalPiece, vis.transform, wpos, Quaternion.Euler(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)), 0.28f);
                c.name = "Ore";
                SetMat(c, crystalMats[3]);
                NoShadows(c);
            }

            var mt = go.AddComponent<MeleeTarget>();
            mt.visual = vis.transform;
            mt.radius = 0.8f;
            mt.requiredLevel = 1;
            mt.stoneYield = 5;
            mt.respawnDelay = 0f;   // gone for this visit (the cave reloads fresh every time)
            mt.debrisColor = new Color(0.42f, 0.38f, 0.36f);
        }
    }

    static void BuildSand(Transform root)
    {
        if (sandPrefab == null) return;
        var g = Group(root, "Sand");
        // x, z, size x, size z
        float[,] list = { { -14f, -15f, 6f, 5f }, { 15f, -5f, 6f, 6f }, { -10f, 11f, 7f, 5f }, { 12f, 13f, 6f, 5f }, { 0f, 19f, 6f, 4.5f } };
        for (int i = 0; i < list.GetLength(0); i++)
        {
            var sf = Place(sandPrefab, g, G(list[i, 0], list[i, 1]), Quaternion.Euler(0f, R(0f, 360f), 0f), 1f);
            sf.name = "Cave Sand " + (i + 1);
            var so = new SerializedObject(sf.GetComponent<SandField>());
            so.FindProperty("size").vector2Value = new Vector2(list[i, 2], list[i, 3]);
            so.FindProperty("seed").intValue = 20 + i;
            so.FindProperty("materialsTotal").intValue = 70;
            so.FindProperty("saturation").floatValue = 0.35f;
            so.FindProperty("brightness").floatValue = 0.42f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void BuildLoot(Transform root)
    {
        var g = Group(root, "Loot (later: chests)");
        // x, z, 0 = gems / 1 = coins, amount
        float[,] list =
        {
            { -10.5f, -19.5f, 0, 2 }, { 12f, -17f, 1, 15 }, { -23f, 2f, 0, 2 }, { 21.5f, -9.5f, 1, 20 },
            { -15.5f, 22f, 0, 3 }, { 13.5f, 20f, 0, 2 }, { -1f, 3f, 1, 12 }, { -1.5f, 25f, 0, 3 },
        };
        for (int i = 0; i < list.GetLength(0); i++)
        {
            bool coins = list[i, 2] > 0.5f;
            var go = new GameObject((coins ? "Coin Cache " : "Gem Cluster ") + (i + 1));
            go.transform.SetParent(g, true);
            go.transform.position = G(list[i, 0], list[i, 1]);
            var vis = Group(go.transform, "Visual");
            vis.localPosition = new Vector3(0f, 0.15f, 0f);
            var c = CrystalCluster(vis, "Shards", vis.position, coins ? 5 : 4, 0.38f, false, 4);
            NoShadows(c);
            var loot = go.AddComponent<CaveLoot>();
            loot.reward = coins ? ResourceKind.Coins : ResourceKind.Gems;
            loot.amount = (int)list[i, 3];
            loot.visual = vis;
            loot.fxColor = CrystalColors[coins ? 5 : 4];
        }
    }

    /// Spiders lying around from the start (they fight only when you come close).
    static void BuildEnemies(Transform root)
    {
        if (spiderPrefab == null) return;
        var g = Group(root, "Enemies (scattered)");
        float[,] list = { { -12f, 6f }, { 10f, -3f }, { -2f, 16f }, { 16f, 12f }, { -18f, -12f } };
        for (int i = 0; i < list.GetLength(0); i++)
        {
            var s = Place(spiderPrefab, g, G(list[i, 0], list[i, 1], 0.05f), Quaternion.Euler(0f, R(0f, 360f), 0f), 1f);
            s.transform.localScale = spiderPrefab.transform.localScale;
            s.name = "Enemy Spider " + (i + 1);
            var es = s.GetComponent<EnemySpider>();
            es.respawnDelay = 0f;
            es.wanderRadius = 3f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(es);
        }
        if (dronePrefab == null) return;
        float[,] drones = { { -18f, 3f }, { 13f, 17f } };
        for (int i = 0; i < drones.GetLength(0); i++)
        {
            var d = Place(dronePrefab, g, G(drones[i, 0], drones[i, 1]), Quaternion.Euler(0f, R(0f, 360f), 0f), 1f);
            d.transform.localScale = dronePrefab.transform.localScale;
            d.name = "Enemy Drone " + (i + 1);
            var ed = d.GetComponent<EnemyDrone>();
            ed.homeRadius = 6f;
            ed.leashRadius = 16f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(ed);
        }
    }

    /// The prize: a floating diamond on a rock in the far north chamber, lit pink. Taking it starts the escape.
    static void BuildDiamond(Transform root)
    {
        var go = new GameObject("THE DIAMOND");
        go.transform.SetParent(root, true);
        go.transform.position = G(8f, 21.5f);
        if (rockBoulder != null)
        {
            var ped = Place(rockBoulder, go.transform, go.transform.position + Vector3.down * 0.25f, Quaternion.Euler(0f, R(0f, 360f), 0f), 0.05f);
            ped.name = "Pedestal";
            SetMat(ped, rockMat);
        }
        var vis = Group(go.transform, "Visual");
        vis.localPosition = new Vector3(0f, 1.2f, 0f);
        var model = new GameObject("Model");
        model.transform.SetParent(vis, false);
        model.transform.localScale = Vector3.one * 1.4f;
        model.AddComponent<MeshFilter>().sharedMesh = diamondMesh;
        model.AddComponent<MeshRenderer>().sharedMaterial = diamondMat;
        var shards = CrystalCluster(go.transform, "Shards", go.transform.position + Vector3.down * 0.05f, 4, 0.6f, false, 6);
        NoShadows(shards);
        var dm = go.AddComponent<CaveDiamond>();
        dm.visual = vis;
        dm.glow = PointLight(go.transform, new Vector3(0f, 1.8f, 0f), CrystalColors[4], 4.5f, 10f);
        dm.color = CrystalColors[4];
        dm.takeFx = diamondTakeFx;
        Label(go.transform, "DIAMOND", new Vector3(0f, 3.1f, 0f), new Color(1f, 0.7f, 0.98f), 4f);
    }

    /// Holes the wave spiders crawl out of. CaveWaves sits on the group.
    static void BuildBurrows(Transform root)
    {
        var g = Group(root, "Burrows (waves)");
        float[,] list = { { -22f, 13f }, { 22f, 10f }, { 2f, 25.5f }, { -9f, 22f }, { 22f, -1f }, { -23f, -6f } };
        var holes = new List<(Transform t, Vector3 p)>();
        for (int i = 0; i < list.GetLength(0); i++)
        {
            var b = new GameObject("Burrow " + (i + 1));
            b.transform.SetParent(g, true);
            b.transform.position = W(list[i, 0], list[i, 1]);
            var cz = b.AddComponent<CraterZone>();
            cz.radius = 1.3f;
            cz.depth = 0.6f;
            cz.rimHeight = 0.35f;
            cz.wall = 0.9f;
            cz.rimWidth = 1.2f;
            cz.wobble = 0.3f;
            cz.seed = i;
            holes.Add((b.transform, W(list[i, 0], list[i, 1])));
        }
        // the ground has to include the dents before the holes are put at their bottom
        foreach (var lp in Object.FindObjectsByType<LowPolyGround>(FindObjectsSortMode.None))
            if (lp.gameObject.scene == root.gameObject.scene) lp.Build();
        GroundUtil.Refresh();
        foreach (var h in holes)
        {
            Vector3 p = h.p;
            p.y = GroundUtil.Height(p, 0f);
            h.t.position = p;
            Disc(h.t, "Hole", p + Vector3.up * 0.03f, new Vector2(1.5f, 1.5f), holeMat);
            for (int k = 0; k < 3 && rockBoulder != null; k++)
            {
                Vector3 d = Quaternion.Euler(0f, k * 120f + R(-30f, 30f), 0f) * Vector3.forward * R(1.6f, 2f);
                var r = Place(rockBoulder, h.t, new Vector3(p.x + d.x, GroundUtil.Height(p + d, p.y) - 0.1f, p.z + d.z), Quaternion.Euler(0f, R(0f, 360f), 0f), R(0.02f, 0.035f));
                SetMat(r, rockMat);
            }
        }
        g.gameObject.AddComponent<CaveWaves>();
    }

    // ======================================================================= surface entrance

    public static GameObject AddEntrance(Vector3 pos, float yaw)
    {
        LoadAssets();
        MakeMaterials();
        rnd = new System.Random(77);
        var scene = SceneManager.GetActiveScene();

        var root = new GameObject("Cave Entrance");
        SceneManager.MoveGameObjectToScene(root, scene);
        pos.y = GroundUtil.Height(pos, pos.y);
        root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

        // a small pit in the ground with a black hole at the bottom
        var pit = new GameObject("Pit (Crater Zone)");
        pit.transform.SetParent(root.transform, false);
        var cz = pit.AddComponent<CraterZone>();
        cz.radius = 2.1f;
        cz.depth = 0.7f;
        cz.rimHeight = 0.45f;
        cz.wall = 1.8f;
        cz.rimWidth = 1.6f;
        cz.wobble = 0.4f;
        foreach (var lp in Object.FindObjectsByType<LowPolyGround>(FindObjectsSortMode.None))
            if (lp.gameObject.scene == scene) lp.Build();
        GroundUtil.Refresh();
        float floor = GroundUtil.Height(pos, pos.y);
        var hole = Disc(root.transform, "Hole", new Vector3(pos.x, floor + 0.12f, pos.z), new Vector2(2.9f, 2.4f), holeMat);
        hole.transform.rotation = root.transform.rotation;

        var portal = root.AddComponent<CavePortal>();
        portal.kind = CavePortal.Kind.Entrance;
        portal.radius = 1.5f;
        portal.ringMaterial = ringMat;

        var exit = new GameObject("Exit Point");
        exit.transform.SetParent(root.transform, false);
        exit.transform.localPosition = new Vector3(0f, 0f, 3.6f);
        portal.exitPoint = exit.transform;

        // rocks around the back of the hole
        var rocks = Group(root.transform, "Rocks");
        void Rock(GameObject prefab, float lx, float lz, float s)
        {
            if (prefab == null) return;
            Vector3 w = root.transform.TransformPoint(new Vector3(lx, 0f, lz));
            w.y = GroundUtil.Height(w, pos.y) - 0.2f;
            var r = Place(prefab, rocks, w, Quaternion.Euler(0f, R(0f, 360f), 0f), s);
            AddRockCollider(r, prefab == rockSpike ? 0.55f * s / 0.1f : 0.8f * s / 0.1f, prefab == rockSpike ? 3f : 1.6f);
        }
        Rock(rockBoulder, -1.9f, -2.3f, 0.16f);
        Rock(rockBoulder, 2.1f, -1.9f, 0.12f);
        Rock(rockSpike, 0.3f, -3.2f, 0.09f);
        Rock(rockBoulder, -3f, 0.2f, 0.08f);
        Rock(rockSpike, 3f, 0.4f, 0.06f);

        // a hint of what's down there
        var glow = Group(root.transform, "Glow");
        foreach (var lp in new[] { new Vector2(-1.2f, -1.1f), new Vector2(1.1f, -1f) })
        {
            Vector3 w = root.transform.TransformPoint(new Vector3(lp.x, 0f, lp.y));
            w.y = GroundUtil.Height(w, pos.y) - 0.05f;
            CrystalCluster(glow, "Crystals", w, 0, 0.45f, false, 3);
        }
        PointLight(glow, new Vector3(0f, 1f, -0.6f), CrystalColors[0], 2.5f, 5f);

        Label(root.transform, "CAVE", new Vector3(0f, 4.2f, -1f), new Color(0.6f, 0.92f, 1f), 6f);

        EditorSceneManager.MarkSceneDirty(scene);
        return root;
    }

    // ======================================================================= build settings

    static void AddToBuildSettings()
    {
        var list = EditorBuildSettings.scenes.ToList();
        if (list.Any(s => s.path == ScenePath)) return;
        list.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}
