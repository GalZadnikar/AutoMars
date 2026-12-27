using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// Makes the crystal rocks (what the pickaxe is for): the shapes, the colours, and the two prefabs of the Level Kit
///   Rocks and Loot/Stone          teal, any pickaxe
///   Rocks and Loot/Stone Lv 2     pink, pickaxe level 2
/// The prefabs keep their file, so every spawn spot and gate that already uses them gets the new look.
/// Only the model is made again; HP, yield and level on the prefabs stay as they are set there.
public static class CrystalKitBuilder
{
    const string Rocks = "Assets/LevelKit/Prefabs/Rocks and Loot", World = "Assets/Resources/World";
    const string MeshFile = Rocks + "/Crystal Shapes.asset";

    static readonly Color TealLight = new Color(0.35f, 1f, 0.92f), PinkLight = new Color(1f, 0.55f, 0.95f);

    [MenuItem("Tools/AutoMars/Progression/Rebuild Crystal Rocks", priority = 3)]
    public static void Build()
    {
        Directory.CreateDirectory(World);
        AssetDatabase.Refresh();
        Crystal("Teal", new Color(0.02f, 0.70f, 0.74f), new Color(0.01f, 0.20f, 0.42f), new Color(0.55f, 1f, 0.95f));
        Crystal("Pink", new Color(0.94f, 0.14f, 0.68f), new Color(0.33f, 0.03f, 0.50f), new Color(1f, 0.72f, 0.95f));
        var glowTeal = Glow("Teal", new Color(0.05f, 0.62f, 0.58f));
        var glowPink = Glow("Pink", new Color(0.75f, 0.14f, 0.56f));
        var stone = AssetDatabase.LoadAssetAtPath<Material>(World + "/Crystal Rock.mat");
        if (stone == null) { stone = new Material(Shader.Find("AutoMars/Painted Lit")); AssetDatabase.CreateAsset(stone, World + "/Crystal Rock.mat"); }
        stone.SetColor("_ShadeColor", new Color(0.50f, 0.42f, 0.60f));
        stone.SetFloat("_Glow", 1.5f);
        stone.SetFloat("_RimStrength", 0.12f);
        stone.enableInstancing = true;
        EditorUtility.SetDirty(stone);

        // all shapes in one file
        var old = AssetDatabase.LoadAllAssetsAtPath(MeshFile);
        var have = new Dictionary<string, Mesh>();
        foreach (var o in old) if (o is Mesh m) have[m.name] = m;
        Mesh Keep(Mesh m)
        {
            if (m == null) return null;
            if (have.TryGetValue(m.name, out var was))
            {
                // same object, new content: prefabs keep pointing at it
                was.Clear();
                EditorUtility.CopySerialized(m, was);
                UnityEngine.Object.DestroyImmediate(m);
                EditorUtility.SetDirty(was);
                return was;
            }
            // (the first object of a file takes the name of the file, so an empty one goes first)
            if (AssetDatabase.LoadMainAssetAtPath(MeshFile) == null) AssetDatabase.CreateAsset(new Mesh { name = "Crystal Shapes" }, MeshFile);
            AssetDatabase.AddObjectToAsset(m, MeshFile);
            have[m.name] = m;
            return m;
        }

        var teal = new[] { Crown("Teal A", false, 11, Keep), Split("Teal B", false, 23, Keep), Ring("Teal C", false, 37, Keep) };
        var pink = new[] { Crown("Pink A", true, 51, Keep), Split("Pink B", true, 67, Keep), Ring("Pink C", true, 83, Keep) };
        Dress(Rocks + "/Stone.prefab", teal, "Teal", TealLight, glowTeal, stone, new Vector3(0f, 0.5f, 0f), new Vector3(1.25f, 1.0f, 1.15f), 1.95f);
        Dress(Rocks + "/Stone Lv 2.prefab", pink, "Pink", PinkLight, glowPink, stone, new Vector3(0f, 0.65f, 0f), new Vector3(1.55f, 1.3f, 1.45f), 2.1f);
        AssetDatabase.SaveAssets();
        Debug.Log("[Crystals] 2 prefabs, " + have.Count + " shapes");
    }

    /// Rocks that were made by hand (in the cave) get the crystal look too; their HP, yield and level stay.
    [MenuItem("Tools/AutoMars/Progression/Crystal Look for the Loose Rocks of the Open Scenes", priority = 4)]
    public static void DressLoose()
    {
        var stone = AssetDatabase.LoadAssetAtPath<Material>(World + "/Crystal Rock.mat");
        var teal = Shapes("Teal");
        var pink = Shapes("Pink");
        if (teal == null || pink == null || stone == null) { Debug.LogError("[Crystals] build the crystal rocks first"); return; }
        int n = 0;
        foreach (var t in UnityEngine.Object.FindObjectsByType<MeleeTarget>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (t.stoneYield <= 0 || !t.breakOnDeath || t.GetComponent<CrystalRock>() != null || PrefabUtility.IsPartOfPrefabInstance(t)) continue;
            bool hard = t.requiredLevel > 1;
            t.transform.localScale = Vector3.one * (hard ? 1.1f : 1f);
            Dress(t.gameObject, hard ? pink : teal, hard ? "Pink" : "Teal", hard ? PinkLight : TealLight, AssetDatabase.LoadAssetAtPath<Material>(World + "/Ground Glow " + (hard ? "Pink" : "Teal") + ".mat"), stone,
                  hard ? new Vector3(0f, 0.65f, 0f) : new Vector3(0f, 0.5f, 0f), hard ? new Vector3(1.55f, 1.3f, 1.45f) : new Vector3(1.25f, 1.0f, 1.15f), hard ? 2.1f : 1.95f);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
            n++;
        }
        Debug.Log("[Crystals] " + n + " loose rocks dressed");
    }

    // ------------------------------------------------------------------ the big rock that has to be blown up

    const string BlastMesh = "Assets/LevelKit/Prefabs/Rocks and Loot/Blast Rock.asset";

    /// Every TNT Rock of the open scenes: a dark boulder with fire in its cracks, so it looks as if it could go off.
    [MenuItem("Tools/AutoMars/Progression/Blast Look for the TNT Rocks of the Open Scenes", priority = 5)]
    public static void DressTnt()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(World + "/Blast Rock.mat");
        if (mat == null) { mat = new Material(Shader.Find("AutoMars/Painted Lit")); AssetDatabase.CreateAsset(mat, World + "/Blast Rock.mat"); }
        mat.SetColor("_ShadeColor", new Color(0.46f, 0.38f, 0.58f));
        mat.SetFloat("_Glow", 1.9f);
        mat.SetFloat("_RimStrength", 0.1f);
        EditorUtility.SetDirty(mat);

        var s = new Stones(411)
        {
            Top = new Color(0.50f, 0.38f, 0.40f), Side = new Color(0.31f, 0.22f, 0.27f), Foot = new Color(0.15f, 0.09f, 0.14f), Gap = new Color(0.10f, 0.03f, 0.05f), footHeight = 1.1f,
        };
        var fire = new Color(1f, 0.50f, 0.12f);
        var main = s.Boulder(new Vector3(0f, 1.75f, 0f), new Vector3(2.75f, 2.75f, 2.75f), 0f, 3);
        var side = s.Boulder(new Vector3(-1.75f, 0.9f, 0.9f), new Vector3(1.35f, 1.5f, 1.5f), 40f, 2);
        var back = s.Boulder(new Vector3(1.6f, 1.1f, 1.3f), new Vector3(1.5f, 1.9f, 1.4f), -25f, 2);
        s.Boulder(new Vector3(2.35f, 0.25f, -1.25f), new Vector3(0.62f, 0.55f, 0.58f), 15f, 1);
        s.Boulder(new Vector3(-2.15f, 0.2f, -1.55f), new Vector3(0.52f, 0.42f, 0.5f), 65f, 1);
        s.Boulder(new Vector3(-1.45f, 0.1f, -2.25f), new Vector3(0.32f, 0.26f, 0.3f), 5f, 1);
        for (int i = 0; i < 9; i++) s.Crack(main, 180f + i * 40f, fire, 3.1f);
        s.Crack(side, 250f, fire, 2.2f); s.Crack(side, 330f, fire, 2.2f); s.Crack(back, 90f, fire, 2.2f); s.Crack(back, 20f, fire, 2.2f);
        var made = s.Make("Blast Rock");
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(BlastMesh);
        if (mesh == null) { AssetDatabase.CreateAsset(made, BlastMesh); mesh = made; }
        else { mesh.Clear(); EditorUtility.CopySerialized(made, mesh); UnityEngine.Object.DestroyImmediate(made); EditorUtility.SetDirty(mesh); }

        int n = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<TntRock>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r.rock == null) continue;
            var f = r.rock.GetComponentInChildren<MeshFilter>(true);
            if (f == null) continue;
            f.sharedMesh = mesh;
            var mr = f.GetComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { mat };
            f.transform.localScale = Vector3.one;
            var p = f.transform.localPosition; p.y = -0.1f; f.transform.localPosition = p;
            var box = f.GetComponent<BoxCollider>();
            if (box != null) { box.center = new Vector3(0f, 2.1f, 0.1f); box.size = new Vector3(5.0f, 4.4f, 4.9f); }
            // the charge sits on its front again
            if (r.tnt != null && f.transform == r.rock)
            {
                Vector3 q = s.Surface(main, new Vector3(0.03f, -0.16f, -1f));
                r.tnt.localPosition = new Vector3(r.tnt.localPosition.x, 1.25f, p.z + q.z - 0.22f);
            }
            EditorUtility.SetDirty(r); EditorUtility.SetDirty(f.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(r.gameObject.scene);
            n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[TNT] " + n + " rocks, " + mesh.vertexCount + " corners");
    }

    /// The pillars of the boss arena: a column of boulders with crystals round its foot instead of the plain cylinder of
    /// the blockout. The collider stays as it is, so the boss still crashes into it.
    [MenuItem("Tools/AutoMars/Progression/Rock Look for the Arena Pillars of the Open Scenes", priority = 6)]
    public static void DressPillars()
    {
        const string path = "Assets/LevelKit/Prefabs/Rocks and Loot/Arena Pillar.asset";
        var rockMat = AssetDatabase.LoadAssetAtPath<Material>(World + "/Crystal Rock.mat");
        var crystalMat = AssetDatabase.LoadAssetAtPath<Material>(World + "/Crystal Pink.mat");
        if (rockMat == null || crystalMat == null) { Debug.LogWarning("[Pillars] build the crystal rocks first"); return; }

        var s = new Stones(97)
        {
            Top = new Color(0.68f, 0.47f, 0.47f), Side = new Color(0.43f, 0.27f, 0.32f), Foot = new Color(0.19f, 0.10f, 0.17f), Gap = new Color(0.12f, 0.04f, 0.11f), footHeight = 1.5f,
        };
        var low = s.Boulder(new Vector3(0f, 0.75f, 0f), new Vector3(1.42f, 1.25f, 1.42f), 0f, 3);
        var mid = s.Boulder(new Vector3(0.10f, 2.10f, -0.04f), new Vector3(1.18f, 1.10f, 1.16f), 48f, 2, 5f);
        var up = s.Boulder(new Vector3(-0.06f, 3.30f, 0.04f), new Vector3(0.98f, 0.98f, 0.94f), 110f, 2, -6f);
        s.Boulder(new Vector3(1.35f, 0.20f, -0.70f), new Vector3(0.52f, 0.44f, 0.50f), 20f, 1);
        s.Boulder(new Vector3(-1.30f, 0.16f, -0.80f), new Vector3(0.44f, 0.36f, 0.42f), 70f, 1);
        s.Boulder(new Vector3(0.45f, 0.10f, -1.50f), new Vector3(0.30f, 0.24f, 0.28f), 10f, 1);
        s.Boulder(new Vector3(-1.05f, 0.12f, 1.10f), new Vector3(0.38f, 0.32f, 0.36f), 130f, 1);
        for (int i = 0; i < 6; i++) s.Crack(low, 150f + i * 60f, Pink, 1.35f);
        for (int i = 0; i < 4; i++) s.Crack(mid, 185f + i * 90f, Pink, 1.15f);
        for (int i = 0; i < 3; i++) s.Crack(up, 170f + i * 120f, Pink, 0.95f);

        var c = new CrystalMesh();
        void Bunch(float around, float out_, float size, int seed)
        {
            Vector3 side = Quaternion.Euler(0f, around, 0f) * Vector3.forward, at = side * out_ - Vector3.up * 0.1f;
            for (int i = 0; i < 5; i++)
            {
                float a = around + (i - 2) * 34f, tilt = i == 2 ? 14f : 30f + i * 4f;
                Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                c.Shard(at + d * 0.10f * size, (Vector3.up * Mathf.Cos(tilt * Mathf.Deg2Rad) + d * Mathf.Sin(tilt * Mathf.Deg2Rad)).normalized, (i == 2 ? 1.25f : 0.75f - (i % 2) * 0.12f) * size, (i == 2 ? 0.20f : 0.14f) * size, seed + i * 7);
            }
        }
        Bunch(205f, 1.25f, 1.05f, 11); Bunch(140f, 1.30f, 0.8f, 47); Bunch(20f, 1.2f, 0.85f, 83);

        // both shapes in one file, the rock first
        var old = AssetDatabase.LoadAllAssetsAtPath(path);
        Mesh Keep(Mesh m)
        {
            foreach (var o in old) if (o is Mesh k && k.name == m.name) { k.Clear(); EditorUtility.CopySerialized(m, k); UnityEngine.Object.DestroyImmediate(m); EditorUtility.SetDirty(k); return k; }
            if (AssetDatabase.LoadMainAssetAtPath(path) == null) AssetDatabase.CreateAsset(m, path); else AssetDatabase.AddObjectToAsset(m, path);
            return m;
        }
        var rock = Keep(s.Make("Arena Pillar"));
        var crystals = Keep(c.Make("Arena Pillar Crystals"));

        int n = 0;
        foreach (var col in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!col.name.StartsWith("Arena Pillar")) continue;
            var t = col.transform;
            col.name = "Arena Pillar";
            var plain = col.GetComponent<MeshRenderer>();
            if (plain != null) plain.enabled = false;
            var look = t.Find("Look");
            if (look != null) UnityEngine.Object.DestroyImmediate(look.gameObject);
            look = new GameObject("Look").transform;
            look.SetParent(t, false);
            var ls = t.lossyScale;
            look.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
            var p = t.position; p.y = GroundUtil.Height(p, p.y - 1.9f) - 0.05f;
            look.position = p;
            look.rotation = Quaternion.Euler(0f, n * 120f + 10f, 0f);
            Add(look, "Rock", rock, rockMat);
            Add(look, "Crystals", crystals, crystalMat);
            EditorUtility.SetDirty(col.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(col.gameObject.scene);
            n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Pillars] " + n + ", " + (rock.vertexCount + crystals.vertexCount) + " corners each");

        void Add(Transform parent, string name, Mesh m, Material mat)
        {
            var go = new GameObject(name) { layer = parent.parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }

    static void Crystal(string name, Color c, Color foot, Color tip)
    {
        string path = World + "/Crystal " + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return;   // hand edits stay
        m = new Material(Shader.Find("AutoMars/Crystal"));
        m.SetColor("_BaseColor", c); m.SetColor("_FootColor", foot); m.SetColor("_TipColor", tip);
        m.enableInstancing = true;
        AssetDatabase.CreateAsset(m, path);
    }

    static Material Glow(string name, Color c)
    {
        string path = World + "/Ground Glow " + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("AutoMars/Ground Glow")); m.SetColor("_BaseColor", c); AssetDatabase.CreateAsset(m, path); }
        return m;
    }

    /// Puts the new model into a prefab (or an object in a scene) that already has Health and MeleeTarget.
    static void Dress(string path, CrystalRock.Look[] looks, string colour, Color light, Material glow, Material stone, Vector3 boxAt, Vector3 box, float bar)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        Dress(root, looks, colour, light, glow, stone, boxAt, box, bar);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
    }

    public static void Dress(GameObject root, CrystalRock.Look[] looks, string colour, Color light, Material glow, Material stone, Vector3 boxAt, Vector3 box, float bar)
    {
        var melee = root.GetComponent<MeleeTarget>();
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            var c = root.transform.GetChild(i);
            if (c.name == "Visual" || (melee != null && melee.visual == c)) UnityEngine.Object.DestroyImmediate(c.gameObject);
        }
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        visual.gameObject.layer = root.layer;
        var col = visual.gameObject.AddComponent<BoxCollider>();
        col.center = boxAt; col.size = box;
        var crystal = AssetDatabase.LoadAssetAtPath<Material>(World + "/Crystal " + colour + ".mat");
        MeshFilter Part(string name, Mesh m, Material mat)
        {
            var go = new GameObject(name) { layer = root.layer };
            go.transform.SetParent(visual, false);
            var f = go.AddComponent<MeshFilter>();
            f.sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return f;
        }
        var k = root.GetComponent<CrystalRock>();
        if (k == null) k = root.AddComponent<CrystalRock>();
        k.colour = colour; k.light = light; k.looks = looks; k.glowMaterial = glow;
        k.glowRadius = colour == "Pink" ? 2.1f : 1.9f;
        k.rock = Part("Rock", looks[0].rock, stone);
        k.core = Part("Core Crystals", looks[0].core, crystal);
        k.second = Part("Middle Crystals", looks[0].second, crystal);
        k.first = Part("Outer Crystals", looks[0].first, crystal);
        melee.visual = visual;
        melee.debrisColor = colour == "Pink" ? new Color(0.95f, 0.40f, 0.80f) : new Color(0.25f, 0.85f, 0.82f);
        melee.breakFXSize = 1.15f;
        melee.punchScale = 0.12f; melee.tiltDegrees = 5f;
        var h = root.GetComponent<Health>();
        h.barHeight = bar; h.aimHeight = 0.6f; h.hitRadius = 0.7f;
        EditorUtility.SetDirty(root);
    }

    /// The shapes for things outside of the two prefabs (the rocks in the cave).
    public static CrystalRock.Look[] Shapes(string colour)
    {
        var p = AssetDatabase.LoadAssetAtPath<GameObject>(Rocks + (colour == "Pink" ? "/Stone Lv 2.prefab" : "/Stone.prefab"));
        return p != null && p.GetComponent<CrystalRock>() != null ? p.GetComponent<CrystalRock>().looks : null;
    }

    // ------------------------------------------------------------------ the three shapes

    /// A boulder with a crown of crystals on top.
    static CrystalRock.Look Crown(string name, bool big, int seed, Func<Mesh, Mesh> keep)
    {
        var s = new Stones(seed);
        float k = big ? 1.15f : 1f;
        var main = s.Boulder(new Vector3(0f, big ? 0.42f : 0.27f, 0f), new Vector3(0.74f, big ? 0.72f : 0.50f, 0.68f) * k, 0f, 2);
        s.Boulder(new Vector3(0.70f, 0.08f, 0.32f) * k, new Vector3(0.26f, 0.2f, 0.24f), 30f, 1);
        s.Boulder(new Vector3(-0.62f, 0.06f, -0.46f) * k, new Vector3(0.24f, 0.17f, 0.2f), 70f, 1);
        s.Boulder(new Vector3(-0.42f, 0.04f, 0.66f) * k, new Vector3(0.17f, 0.12f, 0.16f), 10f, 1);
        for (int i = 0; i < (big ? 7 : 5); i++) s.Crack(main, i * 360f / (big ? 7f : 5f) + 20f, big ? Pink : Teal);
        var g = new Group(seed);
        float top = big ? 0.78f : 0.48f;
        g.Core(new Vector3(0f, top, 0f), 4f, 0f, big ? 1.25f : 1.02f, big ? 0.25f : 0.20f);
        g.Core(new Vector3(0.17f, top - 0.04f, 0.08f), 20f, 40f, big ? 0.95f : 0.76f, big ? 0.19f : 0.15f);
        for (int i = 0; i < 3; i++) g.Second(new Vector3(0f, top - 0.08f, 0f), 30f + i * 5f, 110f + i * 115f, 0.26f, (big ? 0.80f : 0.62f) - i * 0.05f, big ? 0.15f : 0.12f);
        for (int i = 0; i < 5; i++) g.First(new Vector3(0f, top - 0.18f, 0f), 50f + (i % 2) * 12f, 70f + i * 72f, 0.44f * k, (big ? 0.56f : 0.44f) - (i % 3) * 0.05f, big ? 0.11f : 0.09f);
        return Finish(name, s, g, keep);
    }

    /// A rock that has burst in two, with the crystals in the gap.
    static CrystalRock.Look Split(string name, bool big, int seed, Func<Mesh, Mesh> keep)
    {
        var s = new Stones(seed);
        float k = big ? 1.12f : 1f, up = big ? 1.35f : 1f;
        var a = s.Boulder(new Vector3(-0.46f * k, 0.30f * up, 0.03f), new Vector3(0.42f * k, 0.58f * up, 0.62f * k), 8f, 2, 16f);
        var b = s.Boulder(new Vector3(0.48f * k, 0.24f * up, -0.04f), new Vector3(0.40f * k, 0.46f * up, 0.56f * k), -12f, 2, -18f);
        s.Boulder(new Vector3(0.12f, 0.05f, 0.72f) * k, new Vector3(0.22f, 0.16f, 0.2f), 40f, 1);
        s.Boulder(new Vector3(-0.2f, 0.04f, -0.74f) * k, new Vector3(0.18f, 0.13f, 0.16f), 5f, 1);
        for (int i = 0; i < 3; i++) { s.Crack(a, 120f + i * 65f, big ? Pink : Teal); s.Crack(b, -60f + i * 65f, big ? Pink : Teal); }
        var g = new Group(seed);
        g.Core(new Vector3(0f, 0.12f, 0.06f), 6f, 200f, big ? 1.75f : 1.32f, big ? 0.24f : 0.19f);
        g.Core(new Vector3(0.04f, 0.12f, -0.20f), 17f, 180f, big ? 1.40f : 1.02f, big ? 0.19f : 0.15f);
        g.Second(new Vector3(-0.03f, 0.10f, 0.30f), 24f, 5f, 0f, big ? 1.15f : 0.86f, big ? 0.16f : 0.13f);
        g.Second(new Vector3(0.05f, 0.10f, -0.42f), 34f, 170f, 0f, big ? 0.95f : 0.70f, big ? 0.14f : 0.11f);
        g.Second(new Vector3(-0.08f, 0.18f, 0.12f), 15f, 280f, 0f, big ? 1.20f : 0.84f, big ? 0.13f : 0.10f);
        for (int i = 0; i < 5; i++) g.First(new Vector3((i % 2 == 0 ? 0.1f : -0.1f), 0.04f, 0.5f - i * 0.25f), 38f + i * 5f, i % 2 == 0 ? 60f - i * 20f : -40f - i * 30f, 0.06f, big ? 0.58f : 0.42f, big ? 0.10f : 0.08f);
        return Finish(name, s, g, keep);
    }

    /// Stones in a ring, a dense cluster in the middle.
    static CrystalRock.Look Ring(string name, bool big, int seed, Func<Mesh, Mesh> keep)
    {
        var s = new Stones(seed);
        int n = big ? 6 : 6;
        float k = big ? 1.12f : 1f;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n + 0.3f, h = (i % 2 == 0 ? 0.34f : 0.24f) * (big ? 1.7f : 1.15f);
            var b = s.Boulder(new Vector3(Mathf.Cos(a) * 0.56f, h * 0.45f, Mathf.Sin(a) * 0.52f) * k, new Vector3(0.34f, h, 0.30f) * k, a * Mathf.Rad2Deg, i % 2 == 0 ? 2 : 1, 0f);
            if (i % 2 == 0) { s.Crack(b, a * Mathf.Rad2Deg, big ? Pink : Teal, 0.75f); s.Crack(b, a * Mathf.Rad2Deg + 70f, big ? Pink : Teal, 0.6f); }
        }
        var g = new Group(seed);
        g.Core(new Vector3(0f, 0.08f, 0f), 3f, 90f, big ? 1.72f : 1.28f, big ? 0.26f : 0.21f);
        g.Core(new Vector3(0.14f, 0.08f, -0.10f), 15f, 320f, big ? 1.36f : 0.98f, big ? 0.20f : 0.16f);
        g.Core(new Vector3(-0.13f, 0.08f, 0.10f), 14f, 140f, big ? 1.22f : 0.90f, big ? 0.18f : 0.14f);
        for (int i = 0; i < 4; i++) g.Second(new Vector3(0f, 0.08f, 0f), 27f + (i % 2) * 6f, 30f + i * 90f, 0.24f, (big ? 0.98f : 0.72f) - (i % 2) * 0.1f, big ? 0.15f : 0.12f);
        for (int i = 0; i < 6; i++) g.First(new Vector3(0f, 0.06f, 0f), 46f + (i % 2) * 10f, 10f + i * 60f, 0.34f, (big ? 0.66f : 0.48f) - (i % 3) * 0.05f, big ? 0.10f : 0.08f);
        return Finish(name, s, g, keep);
    }

    static readonly Color Teal = new Color(0.30f, 1f, 0.92f), Pink = new Color(1f, 0.38f, 0.86f);

    static CrystalRock.Look Finish(string name, Stones s, Group g, Func<Mesh, Mesh> keep)
    {
        var look = new CrystalRock.Look
        {
            rock = keep(s.Make(name + " Rock")), core = keep(g.core.Make(name + " Core")),
            second = keep(g.second.Make(name + " Middle")), first = keep(g.first.Make(name + " Outer")),
            tips = g.Tips(), height = g.top,
        };
        look.coreAt = look.core.bounds.center; look.secondAt = look.second.bounds.center; look.firstAt = look.first.bounds.center;
        return look;
    }

    /// The crystals of one rock, in the three groups they break off in.
    class Group
    {
        public readonly CrystalMesh core = new CrystalMesh(), second = new CrystalMesh(), first = new CrystalMesh();
        readonly List<Vector3> t0 = new List<Vector3>(), t1 = new List<Vector3>(), t2 = new List<Vector3>();
        public float top;
        int seed;
        public Group(int seed) { this.seed = seed * 31; }

        public void Core(Vector3 at, float tilt, float around, float length, float radius) => Put(core, t0, at, tilt, around, 0f, length, radius);
        public void Second(Vector3 at, float tilt, float around, float out_, float length, float radius) => Put(second, t1, at, tilt, around, out_, length, radius);
        public void First(Vector3 at, float tilt, float around, float out_, float length, float radius) => Put(first, t2, at, tilt, around, out_, length, radius);

        /// tilt = degrees away from upright, around = to which side, out = how far from `at` it stands.
        void Put(CrystalMesh m, List<Vector3> tips, Vector3 at, float tilt, float around, float out_, float length, float radius)
        {
            Vector3 side = Quaternion.Euler(0f, around, 0f) * Vector3.forward;
            Vector3 dir = (Vector3.up * Mathf.Cos(tilt * Mathf.Deg2Rad) + side * Mathf.Sin(tilt * Mathf.Deg2Rad)).normalized;
            Vector3 foot = at + side * out_ - dir * 0.08f;
            m.Shard(foot, dir, length + 0.08f, radius, ++seed);
            Vector3 end = foot + dir * (length + 0.04f);
            tips.Add(end);
            top = Mathf.Max(top, end.y);
        }

        public Vector3[] Tips() { var l = new List<Vector3>(t0); l.AddRange(t1); l.AddRange(t2); return l.ToArray(); }
    }

    /// Chiselled boulders with glowing cracks, painted with vertex colours (shader AutoMars/Painted Lit).
    class Stones
    {
        public class B { public Vector3 at, half; public Quaternion turn; public List<Vector4> cuts = new List<Vector4>(); public Vector3 off; }

        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Color> c = new List<Color>();
        readonly List<int> t = new List<int>();
        readonly System.Random r;
        public Color Top = new Color(0.60f, 0.50f, 0.55f), Side = new Color(0.40f, 0.32f, 0.41f), Foot = new Color(0.24f, 0.17f, 0.25f), Gap = new Color(0.11f, 0.06f, 0.13f);
        public float footHeight = 0.32f;

        public Stones(int seed) { r = new System.Random(seed * 101 + 7); }
        float Rnd(float a, float b) => a + (b - a) * (float)r.NextDouble();
        static Color Lin(Color k, bool glow) { k = QualitySettings.activeColorSpace == ColorSpace.Linear ? k.linear : k; k.a = glow ? 0f : 1f; return k; }

        /// Point of the surface in this direction (direction in the boulder's own space).
        static Vector3 On(B b, Vector3 dir)
        {
            dir = dir.normalized;
            float bump = Mathf.PerlinNoise(dir.x * 1.6f + b.off.x, dir.y * 1.6f + b.off.y) + Mathf.PerlinNoise(dir.z * 1.6f + b.off.z, dir.x * 1.3f + b.off.y) - 1f;
            Vector3 p = dir * (1f + 0.16f * bump);
            foreach (var q in b.cuts)
            {
                Vector3 m = new Vector3(q.x, q.y, q.z);
                float o = Vector3.Dot(p, m) - q.w;
                if (o > 0f) p -= m * o;
            }
            return b.at + b.turn * Vector3.Scale(p, b.half);
        }

        public B Boulder(Vector3 at, Vector3 half, float yaw, int detail, float lean = 0f)
        {
            var b = new B { at = at, half = half, turn = Quaternion.Euler(0f, yaw, lean), off = new Vector3(Rnd(0f, 50f), Rnd(0f, 50f), Rnd(0f, 50f)) };
            // flat faces all around, as if cut with a chisel
            int cuts = 15;
            for (int i = 0; i < cuts; i++)
            {
                float y = 1f - (i + 0.5f) * 2f / cuts, a = i * 2.39996f + Rnd(-0.35f, 0.35f), q = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                Vector3 d = new Vector3(Mathf.Cos(a) * q, y + Rnd(-0.15f, 0.15f), Mathf.Sin(a) * q).normalized;
                b.cuts.Add(new Vector4(d.x, d.y, d.z, Rnd(0.70f, 0.90f)));
            }
            var f = Ico(detail);
            for (int i = 0; i < f.Count; i += 3)
            {
                Vector3 p0 = On(b, f[i]), p1 = On(b, f[i + 1]), p2 = On(b, f[i + 2]);
                Vector3 nn = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                if (Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y)) < -0.12f) continue;   // under the ground
                float up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.1f, 0.85f, nn.y));
                Color face = Color.Lerp(Side, Top, up) * (1f + 0.10f * Mathf.Sin(nn.x * 9f + nn.z * 7f + nn.y * 5f));
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = k == 0 ? p0 : k == 1 ? p1 : p2;
                    t.Add(v.Count); v.Add(p); n.Add(nn);
                    c.Add(Lin(Color.Lerp(Foot, face, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.05f, footHeight, p.y))), false));
                }
            }
            return b;
        }

        /// A crack that glows: it starts near the top, runs down the side `around` (degrees) and forks.
        public void Crack(B b, float around, Color light, float size = 1f)
        {
            Vector3 start = Quaternion.Euler(0f, around, 0f) * new Vector3(0f, 0.86f, 0.5f);
            Vector3 end = Quaternion.Euler(0f, around + Rnd(-22f, 22f), 0f) * new Vector3(0f, Rnd(-0.25f, 0.1f), 1f);
            Line(b, start.normalized, end.normalized, 0.075f * size, light, size > 2f ? 16 : 9);
            // the fork
            Vector3 mid = Vector3.Slerp(start.normalized, end.normalized, Rnd(0.35f, 0.55f));
            Vector3 to = Quaternion.Euler(0f, around + (r.NextDouble() < 0.5 ? -1f : 1f) * Rnd(32f, 52f), 0f) * new Vector3(0f, Rnd(-0.1f, 0.35f), 1f);
            Line(b, mid, to.normalized, 0.05f * size, light, size > 2f ? 10 : 6);
        }

        /// Point of the surface in a direction seen from outside (for things that sit on it).
        public Vector3 Surface(B b, Vector3 dir) => On(b, Quaternion.Inverse(b.turn) * dir);

        void Line(B b, Vector3 from, Vector3 to, float width, Color light, int steps)
        {
            var p = new Vector3[steps + 1];
            var nn = new Vector3[steps + 1];
            // small rocks: a sharp zigzag. Long cracks on a big rock: a wandering line with a kink here and there
            bool big = steps > 9;
            float wave = Rnd(0f, 6.28f), off = 0f;
            for (int i = 0; i <= steps; i++)
            {
                float k = i / (float)steps;
                Vector3 d = Vector3.Slerp(from, to, k);
                Vector3 side = Vector3.Cross(d, to - from).normalized;
                if (big) { off = Mathf.Sin(wave + k * 7f) * 0.055f + Rnd(-0.02f, 0.02f); if (i > 0 && i < steps) d = (d + side * off).normalized; }
                else if (i > 0 && i < steps) d = (d + side * (i % 2 == 0 ? 1f : -1f) * Rnd(0.03f, 0.10f)).normalized;   // zigzag
                p[i] = On(b, d);
                Vector3 e = Vector3.Cross(d, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(d, Vector3.up).normalized : Vector3.right, g = Vector3.Cross(e, d);
                nn[i] = Vector3.Cross(On(b, d + e * 0.12f) - On(b, d - e * 0.12f), On(b, d + g * 0.12f) - On(b, d - g * 0.12f)).normalized;
                if (Vector3.Dot(nn[i], p[i] - b.at) < 0f) nn[i] = -nn[i];
            }
            Strip(p, nn, width * 1.9f, 0.012f, Lin(Gap, false), Lin(Gap, false));
            Strip(p, nn, width, 0.021f, Lin(light, true), Lin(light * 0.8f, true));
        }

        /// A band along the points that gets thinner to the end.
        void Strip(Vector3[] p, Vector3[] nn, float width, float lift, Color a, Color z)
        {
            int last = p.Length - 1;
            // the sideways direction at every point, the same for the piece before and after it (no gaps at the bends)
            var across = new Vector3[p.Length];
            for (int i = 0; i <= last; i++)
                across[i] = Vector3.Cross(nn[i], p[Mathf.Min(i + 1, last)] - p[Mathf.Max(i - 1, 0)]).normalized;
            for (int i = 0; i < last; i++)
            {
                float w0 = width * (1f - 0.85f * i / last) * (i == 0 ? 0.55f : 1f), w1 = width * (1f - 0.85f * (i + 1) / last);
                Vector3 s0 = across[i], s1 = across[i + 1];
                Vector3 l0 = p[i] + nn[i] * lift - s0 * w0 * 0.5f, r0 = p[i] + nn[i] * lift + s0 * w0 * 0.5f;
                Vector3 l1 = p[i + 1] + nn[i + 1] * lift - s1 * w1 * 0.5f, r1 = p[i + 1] + nn[i + 1] * lift + s1 * w1 * 0.5f;
                Color c0 = Color.Lerp(a, z, i / (float)last), c1 = Color.Lerp(a, z, (i + 1f) / last);
                Tri(l0, l1, r1, nn[i], c0, c1, c1);
                Tri(l0, r1, r0, nn[i], c0, c1, c0);
            }
        }

        void Tri(Vector3 a, Vector3 b, Vector3 d, Vector3 out_, Color ca, Color cb, Color cd)
        {
            Vector3 q = Vector3.Cross(b - a, d - a);
            if (q.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(q, out_) < 0f) { var x = b; b = d; d = x; var y = cb; cb = cd; cd = y; }
            t.Add(v.Count); v.Add(a); n.Add(out_); c.Add(ca);
            t.Add(v.Count); v.Add(b); n.Add(out_); c.Add(cb);
            t.Add(v.Count); v.Add(d); n.Add(out_); c.Add(cd);
        }

        public Mesh Make(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        static List<Vector3> Ico(int detail)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var p = new[]
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0), new Vector3(0, -1, g), new Vector3(0, 1, g),
                new Vector3(0, -1, -g), new Vector3(0, 1, -g), new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var l = new List<Vector3>();
            foreach (int i in f) l.Add(p[i].normalized);
            for (int d = 0; d < detail; d++)
            {
                var m = new List<Vector3>(l.Count * 4);
                for (int i = 0; i < l.Count; i += 3)
                {
                    Vector3 a = l[i], b = l[i + 1], c = l[i + 2], ab = ((a + b) * 0.5f).normalized, bc = ((b + c) * 0.5f).normalized, ca = ((c + a) * 0.5f).normalized;
                    m.Add(a); m.Add(ab); m.Add(ca); m.Add(ab); m.Add(b); m.Add(bc); m.Add(ca); m.Add(bc); m.Add(c); m.Add(ab); m.Add(bc); m.Add(ca);
                }
                l = m;
            }
            for (int i = 0; i < l.Count; i += 3)
                if (Vector3.Dot(Vector3.Cross(l[i + 1] - l[i], l[i + 2] - l[i]), l[i]) < 0f) { var x = l[i + 1]; l[i + 1] = l[i + 2]; l[i + 2] = x; }
            return l;
        }
    }
}
