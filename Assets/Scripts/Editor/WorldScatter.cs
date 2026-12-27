using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Two brushes that fill the world, both only on free ground (not on rocks, sand, buildings, pickups or each other):
///   Tools > AutoMars > Progression > New Oasis        green ground, trees, flowers, grass, air and a herd of animals
///   Tools > AutoMars > Progression > Scatter Scrap    small, medium and a few big pieces to smash
/// Both work in the middle of the Scene view. Everything they make is a normal object: move it, delete it, change it.
public static class WorldScatter
{
    const string Plants = "Assets/Art_Environment/AlienPlants_Prefabs", ScrapFolder = "Assets/LevelKit/Prefabs/Scrap", LifeFolder = "Assets/LevelKit/Prefabs/Life";
    const string Green = "Assets/BiomePrototype/Biomes/Oasis Green.asset";

    // name | size
    static readonly string[] Trees = { "Tree_A_08|0.40", "Bottle_Tree_A_01|0.72", "Tree_A_10|0.62", "Palm_Tree_A_02|0.80", "Tree_C_01|0.50", "Tree_A_08|0.34", "Bottle_Tree_A_03|0.85" };
    static readonly string[] Bushes = { "Flower_A_01|0.62", "Bottle_Tree_B_02|0.48", "Flower_A_05|0.58", "Palm_Tree_A_01|0.42", "Flower_A_08|0.55", "Grass_A_Green_03|0.5", "Purple_Plant_05|0.42", "Flower_A_03|0.6", "Plant_Little_07|0.45", "Grass_B_Green_04|0.42", "Purple_Plant_04|0.36", "Mushroom_A_02|0.42" };

    // ------------------------------------------------------------------ free ground

    /// The walls, the sand, the buildings and everything with a collider are in the way.
    public static bool Free(Vector3 p, float r, bool keepFromPlaces = true)
    {
        float y = GroundUtil.Height(p, float.NaN);
        if (float.IsNaN(y)) return false;
        foreach (var w in Object.FindObjectsByType<BlockoutWalls>(FindObjectsSortMode.None))
        {
            Vector2 o = w.Origin;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f, x = p.x + Mathf.Cos(a) * (r + 0.4f), z = p.z + Mathf.Sin(a) * (r + 0.4f);
                if (w.Cell(Mathf.FloorToInt((x - o.x) / w.cellSize), Mathf.FloorToInt((z - o.y) / w.cellSize))) return false;
                float h = GroundUtil.Height(new Vector3(x, 0f, z), float.NaN);
                if (float.IsNaN(h) || Mathf.Abs(h - y) > 0.55f * Mathf.Max(1f, r)) return false;
            }
        }
        for (int i = 0; i < 5; i++)
        {
            var q = p + (i == 0 ? Vector3.zero : Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * r);
            if (SandField.TryGetSurface(q, out _, out float amount, out _) && amount > 0.02f) return false;
        }
        if (Physics.CheckSphere(new Vector3(p.x, y + 0.35f + r, p.z), r, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        if (!keepFromPlaces) return true;

        foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            float keep = c is OutpostSite s ? Mathf.Max(s.padSize.x, s.padSize.y) * 0.5f + 1.6f : c is HomeBase ? 5.2f : c is ToolPickup || c is WeaponPickup || c is AirCanister ? 2.4f
                       : c is TntRock || c is RoverProject ? 6.5f : c is KeeperRescue ? 4f : c is CrashedShip ? 5f : c is MonsterNest ? 3.6f : c is SandField ? 0f : c is SpawnPad ? 2f : 0f;
            if (keep <= 0f) continue;
            Vector3 d = c.transform.position - p; d.y = 0f;
            if (d.magnitude < keep + r) return false;
        }
        return true;
    }

    static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

    static Vector3 OnGround(Vector3 p, float sink = 0f) { p.y = GroundUtil.Height(p, p.y) - sink; return p; }

    // ------------------------------------------------------------------ oasis

    /// trees stand at the back and on the sides (never between the camera and the player), flowers and bushes everywhere.
    public static GameObject Oasis(Transform parent, string name, Vector3 at, float radius, int seed, int trees = 5, int bushes = 9, string herd = "Herd of Puffs", float grass = 2.6f)
    {
        at = OnGround(at);
        var root = new GameObject("Oasis: " + name);
        Undo.RegisterCreatedObjectUndo(root, "Oasis");
        root.transform.SetParent(parent, false);
        root.transform.position = at;
        var o = root.AddComponent<global::Oasis>();
        o.radius = radius;
        o.fireflies = Mathf.RoundToInt(radius * 2.4f);
        var z = root.AddComponent<BiomeZone>();
        z.biome = GreenBiome();
        z.shape = BiomeZone.Shape.Circle;
        z.radius = radius + 0.4f; z.softness = 1.4f; z.wobble = 1.6f; z.wobbleScale = 0.22f; z.order = 20; z.seed = seed;
        root.AddComponent<FogRevealer>().radius = radius + 1.5f;

        var rnd = new System.Random(seed * 31 + 7);
        float R() => (float)rnd.NextDouble();
        var plants = new GameObject("Plants").transform;
        plants.SetParent(root.transform, false);
        var placed = new List<Vector4>();   // xyz, distance to keep
        int n = 0;
        for (int tries = 0; n < trees && tries < 260; tries++)
        {
            float a = Mathf.Lerp(-12f, 192f, R()) * Mathf.Deg2Rad, d = radius * Mathf.Lerp(0.62f, 1.05f, R());
            var p = OnGround(at + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d));
            if (!Apart(placed, p, 1.9f) || !Free(p, 0.55f)) continue;
            var t = Plant(plants, Trees[(n + seed) % Trees.Length], p, R() * 360f, Mathf.Lerp(0.88f, 1.15f, R()), true);
            if (t == null) continue;
            placed.Add(new Vector4(p.x, p.y, p.z, 1.9f));
            n++;
        }
        int b = 0;
        for (int tries = 0; b < bushes && tries < 300; tries++)
        {
            float a = R() * Mathf.PI * 2f, d = radius * Mathf.Sqrt(Mathf.Lerp(0.12f, 1f, R()));
            var p = OnGround(at + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d));
            if (!Apart(placed, p, 1.05f) || !Free(p, 0.3f)) continue;
            string which = Bushes[(b * 5 + seed) % Bushes.Length];
            if (Mathf.Sin(a) < -0.2f && !which.StartsWith("Flower") && !which.StartsWith("Grass")) which = Bushes[(b % 2) * 2];   // low ones in front
            if (Plant(plants, which, p, R() * 360f, Mathf.Lerp(0.85f, 1.2f, R()), false) == null) continue;
            placed.Add(new Vector4(p.x, p.y, p.z, 1.05f));
            b++;
        }

        var gp = Load<GameObject>(LifeFolder + "/Grass Patch.prefab");
        if (gp != null)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(gp, root.transform);
            g.transform.localPosition = Vector3.zero;
            var gc = g.GetComponent<GrassPatch>();
            gc.radius = radius * 1.02f; gc.density = grass; gc.seed = seed + 1;
            gc.Grow();
        }
        var hp = string.IsNullOrEmpty(herd) ? null : Load<GameObject>(LifeFolder + "/" + herd + ".prefab");
        if (hp != null)
        {
            var h = (GameObject)PrefabUtility.InstantiatePrefab(hp, root.transform);
            h.transform.localPosition = Vector3.zero;
            h.GetComponent<Herd>().radius = radius * 0.8f;
        }
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("[Oasis] " + name + ": " + n + " trees, " + b + " bushes");
        return root;
    }

    static bool Apart(List<Vector4> placed, Vector3 p, float keep)
    {
        foreach (var q in placed)
        {
            float dx = q.x - p.x, dz = q.z - p.z, k = Mathf.Max(keep, q.w);
            if (dx * dx + dz * dz < k * k) return false;
        }
        return true;
    }

    static GameObject Plant(Transform parent, string what, Vector3 p, float yaw, float size, bool solid)
    {
        var part = what.Split('|');
        var pf = Load<GameObject>(Plants + "/" + part[0] + ".prefab");
        if (pf == null)
        {
            foreach (var guid in AssetDatabase.FindAssets(part[0] + " t:Prefab", new[] { "Assets/Art_Environment" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == part[0]) { pf = Load<GameObject>(path); break; }
            }
        }
        if (pf == null) { Debug.LogWarning("[Oasis] no plant " + part[0]); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.transform.position = p - Vector3.up * 0.06f;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * pf.transform.rotation;
        go.transform.localScale = pf.transform.localScale * (float.Parse(part[1], System.Globalization.CultureInfo.InvariantCulture) * size);
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        if (solid)
        {
            // only the trunk is solid
            var trunk = new GameObject("Trunk");
            trunk.transform.SetParent(parent, false);
            trunk.transform.position = p;
            var cc = trunk.AddComponent<CapsuleCollider>();
            cc.radius = 0.32f; cc.height = 2f; cc.center = Vector3.up;
            trunk.transform.SetParent(go.transform, true);
        }
        else foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    static BiomeDef GreenBiome()
    {
        var b = Load<BiomeDef>(Green);
        if (b != null) return b;
        b = ScriptableObject.CreateInstance<BiomeDef>();
        b.groundA = new Color(0.36f, 0.50f, 0.29f);
        b.groundB = new Color(0.31f, 0.45f, 0.28f);
        b.rock = new Color(0.38f, 0.42f, 0.33f);
        b.cliffSide = new Color(0.40f, 0.33f, 0.31f);
        b.cliffTop = new Color(0.58f, 0.74f, 0.42f);
        b.smoothness = 0.55f;
        AssetDatabase.CreateAsset(b, Green);
        return b;
    }

    // ------------------------------------------------------------------ scrap

    /// Throws pieces of scrap on the free ground inside a circle. Returns how many found a place.
    public static int Scrap(Transform parent, Vector3 at, float radius, int small, int medium, int big, int seed, float apart = 1.5f)
    {
        var lists = new[] { new List<GameObject>(), new List<GameObject>(), new List<GameObject>() };
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { ScrapFolder }))
        {
            var pf = Load<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (pf == null || pf.GetComponent<LootDrop>() == null) continue;
            float hp = pf.GetComponent<Health>().maxHP;
            lists[hp <= 8f ? 0 : hp <= 20f ? 1 : 2].Add(pf);
        }
        var rnd = new System.Random(seed * 17 + 3);
        float R() => (float)rnd.NextDouble();
        int made = 0;
        var want = new[] { small, medium, big };
        for (int kind = 2; kind >= 0; kind--)
        {
            if (lists[kind].Count == 0) continue;
            int first = rnd.Next(lists[kind].Count), k = 0;
            for (int tries = 0; k < want[kind] && tries < want[kind] * 30; tries++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Sqrt(R()) * radius;
                var p = OnGround(at + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d));
                float room = kind == 0 ? 0.4f : kind == 1 ? 0.75f : 1.35f;
                if (!Free(p, room)) continue;
                bool near = false;
                foreach (var m in Object.FindObjectsByType<MeleeTarget>(FindObjectsSortMode.None))
                {
                    Vector3 e = m.transform.position - p; e.y = 0f;
                    if (e.magnitude < apart + room) { near = true; break; }
                }
                if (near) continue;
                var pf = lists[kind][(first + k) % lists[kind].Count];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, R() * 360f, 0f));
                Undo.RegisterCreatedObjectUndo(go, "Scrap");
                Physics.SyncTransforms();
                k++; made++;
            }
        }
        EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
        return made;
    }

    // ------------------------------------------------------------------ menu

    static bool Middle(out Vector3 p)
    {
        p = Vector3.zero;
        var v = SceneView.lastActiveSceneView;
        if (v == null) return false;
        p = v.pivot;
        p.y = GroundUtil.Height(p, p.y);
        return true;
    }

    static Transform Folder(string name)
    {
        var kit = GameObject.Find("Level Kit");
        var t = kit != null ? kit.transform.Find(name) : null;
        if (t != null) return t;
        var go = new GameObject(name);
        if (kit != null) go.transform.SetParent(kit.transform, false);
        return go.transform;
    }

    [MenuItem("Tools/AutoMars/Progression/New Oasis (middle of the Scene view)", priority = 40)]
    static void MenuOasis()
    {
        if (Middle(out var p)) Selection.activeGameObject = Oasis(Folder("Life"), "new", p, 6f, Random.Range(1, 999));
    }

    [MenuItem("Tools/AutoMars/Progression/Scatter Scrap (middle of the Scene view, 8 m)", priority = 41)]
    static void MenuScrap()
    {
        if (Middle(out var p)) Debug.Log("[Scrap] " + Scrap(Folder("Scrap"), p, 8f, 6, 3, 1, Random.Range(1, 999)) + " pieces");
    }
}
