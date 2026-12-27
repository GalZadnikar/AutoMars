using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// Makes the monster family out of the Enemy Spider prefab (Assets/Resources/Enemies):
///   Swarmling (tiny, fast, in packs), Brute (big, armour plates), Spitter (acid from a distance), Bomber (runs and blows up),
/// and the nest they crawl out of (Assets/LevelKit/Prefabs/Enemies/Monster Nest).
/// Tools > AutoMars > Enemies > Build Monster Family makes the ones that are missing; Rebuild makes all of them again
/// (hand-made changes to those prefabs are lost then).
public static class MonsterFamilyBuilder
{
    const string Folder = "Assets/Resources/Enemies";
    const string NestFolder = "Assets/LevelKit/Prefabs/Enemies";
    const string MatFolder = "Assets/Materials/Monsters";

    [MenuItem("Tools/AutoMars/Enemies/Build Monster Family (missing ones)", priority = 40)]
    public static void Build() => Run(false);
    [MenuItem("Tools/AutoMars/Enemies/Rebuild Monster Family (loses hand edits)", priority = 41)]
    public static void Rebuild() => Run(true);

    static void Run(bool again)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Enemy Spider.prefab");
        if (src == null) { Debug.LogError("[Monsters] Enemy Spider.prefab is missing"); return; }
        Directory.CreateDirectory(MatFolder);
        AssetDatabase.Refresh();
        Make(src, "Swarmling", again, Swarmling);
        Make(src, "Brute", again, Brute);
        Make(src, "Spitter", again, Spitter);
        Make(src, "Bomber", again, Bomber);
        Nest(again);
        AssetDatabase.SaveAssets();
    }

    static void Make(GameObject src, string name, bool again, Action<EnemySpider> set)
    {
        string path = Folder + "/" + name + ".prefab";
        if (!again && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
        var go = UnityEngine.Object.Instantiate(src);
        go.name = name;
        go.transform.position = Vector3.zero;
        go.transform.rotation = Quaternion.identity;
        set(go.GetComponent<EnemySpider>());
        PrefabUtility.SaveAsPrefabAsset(go, path);
        UnityEngine.Object.DestroyImmediate(go);
        Debug.Log("[Monsters] " + path);
    }

    /// Everything that has to do with its size.
    static void Size(EnemySpider s, float f, float clipSpeed)
    {
        var model = s.GetComponentInChildren<Animator>().transform;
        model.localScale *= f;
        s.walkClipSpeed *= f;
        s.runClipSpeed *= f * clipSpeed;
        s.sinkDepth *= f;
        s.fxScale = f;
        var cc = s.GetComponent<CharacterController>();
        cc.radius *= f; cc.height *= f; cc.center *= f;
        cc.stepOffset = Mathf.Min(cc.stepOffset, cc.height * 0.3f);
        cc.skinWidth = Mathf.Min(cc.skinWidth, cc.radius * 0.1f);
        var h = s.GetComponent<Health>();
        h.aimHeight *= f; h.hitRadius *= f; h.barHeight = Mathf.Max(1.2f, h.barHeight * f); h.barWidth *= Mathf.Clamp(f, 0.6f, 1.6f);
        s.GetComponent<MeleeTarget>().radius *= f;
    }

    static Material Skin(string name, string from, Color tint, Color? glow = null)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Polygonal Alien Horror/Materials/" + from + ".mat");
            m = new Material(src);
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", tint);
        if (glow.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", glow.Value);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Dress(EnemySpider s, Material m) { s.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial = m; }

    static void Loot(EnemySpider s, params LootDrop.Line[] lines)
    {
        var l = s.GetComponent<LootDrop>();
        if (l == null) l = s.gameObject.AddComponent<LootDrop>();
        l.loot = new List<LootDrop.Line>(lines);
        l.stages = 0;
        l.breakShare = 1f;
        l.pieceSize = 0.32f;
        l.scatter = new Vector2(0.3f, 1.2f);
    }

    static LootDrop.Line L(ResourceKind k, int from, int to, float chance = 1f) => new LootDrop.Line { kind = k, amount = new Vector2Int(from, to), chance = chance };

    static EnemyTraits Kind(EnemySpider s, EnemyClass k)
    {
        var t = s.GetComponent<EnemyTraits>();
        if (t == null) t = s.gameObject.AddComponent<EnemyTraits>();
        t.kind = k;
        return t;
    }

    // ------------------------------------------------------------------ the four

    static void Swarmling(EnemySpider s)
    {
        Size(s, 0.5f, 1.35f);
        Dress(s, Skin("Swarmling", "Horror Red", new Color(1f, 0.82f, 0.62f)));
        s.GetComponent<Health>().maxHP = 8f;
        s.GetComponent<Health>().hitRadius = 0.55f;
        s.GetComponent<Health>().showBar = false;
        s.detectRange = 10f; s.loseRange = 18f;
        s.chaseSpeed = 4.3f; s.walkSpeed = 1.3f; s.turnSpeed = 620f; s.stopDistance = 1.0f;
        s.attacks = new[] { new EnemySpider.Attack { name = "Bite", state = "AttackLegs", damage = 3f, startRange = 1.3f, windUp = 0.4f, reach = 1.5f, arc = 130f, lunge = 0.35f, push = 1.6f, shake = 0.1f, recover = 0.35f, clipContact = 0.33f, clipLength = 1f, weight = 1f } };
        s.attackCooldown = new Vector2(0.5f, 1.1f);
        s.aimLockTime = 0.12f;
        s.knockback = 6.5f; s.attackKnockback = 0.8f; s.staggerDamage = 3f; s.staggerTime = 0.35f; s.staggerImmunity = 1.2f;
        s.gooColor = new Color(0.95f, 0.55f, 0.2f);
        s.flingScale = 1.5f; s.deathShake = 0.1f; s.corpseTime = 0.8f; s.sinkTime = 0.7f;
        Kind(s, EnemyClass.Swarm);
        Loot(s, L(ResourceKind.Coins, 1, 1, 0.4f));
    }

    static void Brute(EnemySpider s)
    {
        Size(s, 1.55f, 1f);
        Dress(s, Skin("Brute", "Horror Brown", new Color(0.72f, 0.66f, 0.78f)));
        var h = s.GetComponent<Health>();
        h.maxHP = 95f; h.barWidth = 2f; h.barHeight = 4f;
        s.detectRange = 10f; s.loseRange = 17f;
        s.chaseSpeed = 2.4f; s.walkSpeed = 0.9f; s.turnSpeed = 210f; s.stopDistance = 2.5f;
        s.attacks = new[]
        {
            new EnemySpider.Attack { name = "Slam", state = "AttackLegs", damage = 16f, startRange = 3.1f, windUp = 0.95f, reach = 3.6f, arc = 115f, lunge = 0.7f, push = 9f, shake = 0.7f, recover = 0.9f, clipContact = 0.33f, clipLength = 1f, weight = 2f, marker = true },
            new EnemySpider.Attack { name = "Tail", state = "AttackTail", damage = 20f, startRange = 4.0f, windUp = 1.15f, reach = 4.7f, arc = 48f, lunge = 0.2f, push = 11f, shake = 0.8f, recover = 1f, clipContact = 0.36f, clipLength = 1f, weight = 1f, marker = true },
        };
        s.attackCooldown = new Vector2(1f, 1.8f);
        s.aimLockTime = 0.35f;
        s.knockback = 2.2f; s.attackKnockback = 0.15f; s.staggerDamage = 42f; s.staggerTime = 0.75f; s.staggerImmunity = 3.5f;
        s.flingScale = 0.12f; s.deathShake = 0.8f; s.corpseTime = 3f;
        var t = Kind(s, EnemyClass.Armoured);
        t.armour = 4f;
        t.plates = Plates(s);
        Loot(s, L(ResourceKind.Coins, 8, 12), L(ResourceKind.Scrap, 4, 7), L(ResourceKind.Gems, 1, 1, 0.5f));
    }

    static void Spitter(EnemySpider s)
    {
        Size(s, 0.92f, 1f);
        Dress(s, Skin("Spitter", "Horror Purple", new Color(0.82f, 1f, 0.72f)));
        s.GetComponent<Health>().maxHP = 24f;
        s.detectRange = 12f; s.loseRange = 19f;
        s.chaseSpeed = 3.2f; s.stopDistance = 1.5f;
        foreach (var a in s.attacks) a.damage *= 0.7f;
        s.spit.on = true;
        s.gooColor = new Color(0.62f, 0.95f, 0.2f);
        Bulb(s, "RigTail3", new Vector3(0f, 0.12f, 0f), 0.62f, new Color(0.62f, 0.95f, 0.2f));
        Kind(s, EnemyClass.Normal);
        Loot(s, L(ResourceKind.Coins, 3, 5), L(ResourceKind.Gems, 1, 1, 0.15f));
    }

    static void Bomber(EnemySpider s)
    {
        Size(s, 0.68f, 1.15f);
        Dress(s, Skin("Bomber", "Horror Red", new Color(1f, 0.6f, 0.4f), new Color(0.16f, 0.04f, 0f)));
        s.GetComponent<Health>().maxHP = 13f;
        s.GetComponent<Health>().showBar = false;
        s.detectRange = 11f; s.loseRange = 20f;
        s.chaseSpeed = 4.1f; s.stopDistance = 1f; s.turnSpeed = 520f;
        s.bomb.on = true;
        s.gooColor = new Color(1f, 0.5f, 0.15f);
        Bulb(s, "RigPelvis", new Vector3(0f, 0.32f, -0.12f), 0.95f, new Color(1f, 0.5f, 0.12f));
        Kind(s, EnemyClass.Normal);
        Loot(s, L(ResourceKind.Coins, 2, 3), L(ResourceKind.Scrap, 1, 2, 0.5f));
    }

    // ------------------------------------------------------------------ parts on the bones

    static Transform Bone(EnemySpider s, string name)
    {
        foreach (var t in s.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return s.transform;
    }

    /// A glowing sack (acid, explosive), so the kind is seen at a glance. offset in the model's own space.
    static void Bulb(EnemySpider s, string bone, Vector3 offset, float size, Color c)
    {
        var model = s.GetComponentInChildren<Animator>().transform;
        var b = Bone(s, bone);
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name = "Glow Sack";
        go.transform.position = b.position + model.TransformVector(offset);
        go.transform.localScale = Vector3.one * size * model.lossyScale.x;
        go.transform.SetParent(b, true);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = Flat("Sack " + s.name, c * 0.75f, c * 0.45f, 0.5f);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// Armour: four thick plates over the back, bolted to the bones.
    static Transform[] Plates(EnemySpider s)
    {
        var model = s.GetComponentInChildren<Animator>().transform;
        var steel = Flat("Armour", new Color(0.42f, 0.47f, 0.55f), null, 0.45f);
        var edge = Flat("Armour Edge", new Color(0.93f, 0.55f, 0.18f), null, 0.3f);
        var list = new List<Transform>();
        // place, size and tilt in the model's own space (rest pose: head at z +0.58, tail at the back)
        list.Add(Plate("RigHead", new Vector3(0f, 1.34f, 0.72f), new Vector3(0.62f, 0.12f, 0.5f), new Vector3(24f, 0f, 0f)));
        list.Add(Plate("RigRibcage", new Vector3(-0.27f, 1.46f, 0.14f), new Vector3(0.52f, 0.13f, 0.66f), new Vector3(4f, 0f, 22f)));
        list.Add(Plate("RigRibcage", new Vector3(0.27f, 1.46f, 0.14f), new Vector3(0.52f, 0.13f, 0.66f), new Vector3(4f, 0f, -22f)));
        list.Add(Plate("RigPelvis", new Vector3(0f, 1.55f, -0.42f), new Vector3(0.86f, 0.13f, 0.52f), new Vector3(-16f, 0f, 0f)));
        return list.ToArray();

        Transform Plate(string bone, Vector3 at, Vector3 size, Vector3 tilt)
        {
            var root = new GameObject("Plate").transform;
            root.position = model.TransformPoint(at);
            root.rotation = model.rotation * Quaternion.Euler(tilt);
            root.localScale = model.lossyScale;
            Box(root, Vector3.zero, size, steel);
            Box(root, new Vector3(0f, 0.05f, 0f), new Vector3(size.x * 0.72f, size.y * 0.7f, size.z * 0.66f), steel);
            Box(root, new Vector3(0f, 0.02f, size.z * 0.5f), new Vector3(size.x * 1.03f, size.y * 0.6f, 0.05f), edge);
            for (int i = 0; i < 4; i++) Box(root, new Vector3((i % 2 == 0 ? -1 : 1) * size.x * 0.42f, size.y * 0.5f, (i < 2 ? -1 : 1) * size.z * 0.38f), Vector3.one * 0.07f, edge);
            root.SetParent(Bone(s, bone), true);
            return root;
        }
    }

    static void Box(Transform parent, Vector3 at, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    static Material Flat(string name, Color c, Color? glow = null, float smooth = 0.2f)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        if (glow.HasValue) { m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; m.SetColor("_EmissionColor", glow.Value); }
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ the nest

    static void Nest(bool again)
    {
        string path = NestFolder + "/Monster Nest.prefab";
        if (!again && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
        Directory.CreateDirectory(NestFolder);
        AssetDatabase.Refresh();
        var flesh = Flat("Nest Flesh", new Color(0.46f, 0.2f, 0.42f), null, 0.35f);
        var dark = Flat("Nest Root", new Color(0.24f, 0.12f, 0.26f), null, 0.2f);
        var egg = Flat("Nest Egg", new Color(0.95f, 0.5f, 0.2f), new Color(0.55f, 0.2f, 0.04f), 0.5f);

        var root = new GameObject("Monster Nest");
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        Ball(visual, new Vector3(0f, 0.35f, 0f), new Vector3(2.3f, 1.1f, 2.3f), flesh);
        Ball(visual, new Vector3(0f, 0.85f, 0f), new Vector3(1.5f, 1.0f, 1.5f), flesh);
        var rnd = new System.Random(4);
        float R() => (float)rnd.NextDouble();
        for (int i = 0; i < 9; i++)
        {
            float a = i * Mathf.PI * 2f / 9f + R() * 0.3f, d = 0.72f + R() * 0.45f;
            float sz = 0.38f + R() * 0.3f;
            Ball(visual, new Vector3(Mathf.Cos(a) * d, 0.55f + (1.1f - d) * 0.9f, Mathf.Sin(a) * d), new Vector3(sz, sz * 1.25f, sz), egg);
        }
        Ball(visual, new Vector3(0f, 1.35f, 0f), new Vector3(0.6f, 0.75f, 0.6f), egg);
        for (int i = 0; i < 7; i++)
        {
            float a = i * Mathf.PI * 2f / 7f + 0.2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(visual, false);
            go.transform.localPosition = dir * 1.35f + Vector3.up * 0.12f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (dir + Vector3.down * 0.25f).normalized);
            go.transform.localScale = new Vector3(0.28f, 0.6f + R() * 0.3f, 0.28f);
            go.GetComponent<MeshRenderer>().sharedMaterial = dark;
        }
        var col = visual.gameObject.AddComponent<SphereCollider>();
        col.center = new Vector3(0f, 0.5f, 0f); col.radius = 1.05f;

        var h = root.AddComponent<Health>();
        h.team = Team.Enemy; h.maxHP = 90f; h.aimHeight = 0.9f; h.hitRadius = 1.1f; h.barHeight = 2.4f; h.barWidth = 1.8f;
        var m = root.AddComponent<MeleeTarget>();
        m.visual = visual; m.radius = 1.15f; m.debrisColor = new Color(0.75f, 0.35f, 0.6f); m.breakFXSize = 2.4f; m.breakOnDeath = true;
        m.respawnDelay = 260f; m.respawnAway = 26f; m.punchScale = 0.08f; m.tiltDegrees = 3f; m.fxSize = 1.3f;
        var l = root.AddComponent<LootDrop>();
        l.loot = new List<LootDrop.Line> { L(ResourceKind.Coins, 14, 20), L(ResourceKind.Gems, 1, 2), L(ResourceKind.Scrap, 3, 6) };
        l.stages = 3; l.breakShare = 0.7f;
        var n = root.AddComponent<MonsterNest>();
        n.monster = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Swarmling.prefab");
        n.breathing = visual;
        PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        Debug.Log("[Monsters] " + path);
    }

    static void Ball(Transform parent, Vector3 at, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
    }
}
