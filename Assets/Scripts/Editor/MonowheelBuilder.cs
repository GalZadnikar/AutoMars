using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Builds the monowheels (models: Assets/Monowheels, four variants) and puts them into Test_Scene.
///   Tools > AutoMars > Vehicles > Build Monowheel Prefabs - URP materials (the pack's are built-in Standard = pink),
///       a button picture per variant, prefabs in Assets/LevelKit/Prefabs/Vehicles (Level Kit palette: Vehicles)
///   Tools > AutoMars > Vehicles > Add Monowheels to Test_Scene - the four parked in a row east of the start
public static class MonowheelBuilder
{
    const string Pack = "Assets/Monowheels/";
    const string Folder = "Assets/Vehicles/Monowheel";
    public const string PrefabFolder = "Assets/LevelKit/Prefabs/Vehicles";

    /// Seat and grips are measured on the pack model (scale 1, from the wheel's middle, +Z = front).
    struct Variant
    {
        public string name, file;
        public float scale, radius;
        public Vector3 seat, grip;
    }

    static readonly Variant[] Variants =
    {
        // big enough for the astronaut's helmet: the ring must clear his head above the seat
        new Variant { name = "Monowheel Military", file = "militaryMonoWheel", scale = 0.9f, radius = 2.195f, seat = new Vector3(0f, 0.08f, -0.7f), grip = new Vector3(0.24f, 0.62f, 0.36f) },
        new Variant { name = "Monowheel Neon", file = "neonMonoWheel", scale = 0.85f, radius = 2.25f, seat = new Vector3(0f, 0.05f, -0.6f), grip = new Vector3(0.24f, 0.72f, 0.8f) },
        new Variant { name = "Monowheel Luxury", file = "luxuryMonoWheel", scale = 0.9f, radius = 2.195f, seat = new Vector3(0f, 0f, -0.65f), grip = new Vector3(0.22f, 0.45f, 0.12f) },
        new Variant { name = "Monowheel Simple", file = "simpleMonoWheel", scale = 0.68f, radius = 2.135f, seat = new Vector3(0f, -0.68f, -0.5f), grip = new Vector3(0.24f, 0.28f, 0.62f) },
    };

    public static bool Missing => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + Variants[0].name + ".prefab") == null;

    [MenuItem("Tools/AutoMars/Vehicles/Build Monowheel Prefabs (overwrites them)", priority = 50)]
    static void MenuBuild() => Debug.Log(Build());

    [MenuItem("Tools/AutoMars/Vehicles/Add Monowheels to Test_Scene (keeps hand edits)", priority = 51)]
    static void MenuScene() => Debug.Log(AddToTestScene());

    // ------------------------------------------------------------------ prefabs

    public static string Build()
    {
        MakeFolder(Folder + "/Materials");
        MakeFolder(Folder + "/Icons");
        MakeFolder(PrefabFolder);
        var mats = Materials();
        var log = new List<string>();
        foreach (var v in Variants)
        {
            var icon = Icon(v, mats);
            MakePrefab(v, mats, icon);
            log.Add(v.name);
        }
        AssetDatabase.SaveAssets();
        return "Monowheels built: " + string.Join(", ", log);
    }

    /// URP copies of the pack's materials, by the original's name.
    static Dictionary<string, Material> Materials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var map = new Dictionary<string, Material>();
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Pack + "textureAndMaterials" }))
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            string path = Folder + "/Materials/Monowheel " + src.name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.SetColor("_BaseColor", src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            m.SetTexture("_BaseMap", src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null);
            m.SetFloat("_Metallic", src.HasProperty("_Metallic") ? src.GetFloat("_Metallic") : 0f);
            m.SetFloat("_Smoothness", src.HasProperty("_Glossiness") ? src.GetFloat("_Glossiness") : 0.5f);
            if (src.IsKeywordEnabled("_EMISSION"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", src.GetColor("_EmissionColor"));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(m);
            map[src.name] = m;
        }
        return map;
    }

    static void Swap(GameObject go, Dictionary<string, Material> mats)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
                if (ms[i] != null && mats.TryGetValue(ms[i].name, out var m)) ms[i] = m;
            r.sharedMaterials = ms;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
    }

    static void MakePrefab(Variant v, Dictionary<string, Material> mats, Sprite icon)
    {
        var root = new GameObject(v.name);
        var cc = root.AddComponent<CharacterController>();
        float diameter = v.radius * 2f * v.scale;
        cc.radius = 0.95f;
        cc.height = Mathf.Max(cc.radius * 2f + 0.1f, diameter * 0.92f);
        cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
        cc.slopeLimit = 40f;
        cc.stepOffset = 0.35f;
        cc.skinWidth = 0.08f;

        var lean = new GameObject("Lean").transform;
        lean.SetParent(root.transform, false);
        lean.localPosition = new Vector3(0f, -cc.skinWidth, 0f);   // the controller floats by its skin width: the wheel touches the ground

        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Pack + "prefabs/" + v.file + ".prefab"));
        model.name = "Model";
        model.transform.SetParent(lean, false);
        model.transform.localPosition = new Vector3(0f, v.radius * v.scale, 0f);   // the pack's pivot is the wheel's middle
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one * v.scale;
        Swap(model, mats);

        Transform Anchor(string n, Vector3 p)
        {
            var t = new GameObject(n).transform;
            t.SetParent(lean, false);
            t.localPosition = new Vector3(p.x * v.scale, (v.radius + p.y) * v.scale, p.z * v.scale);
            return t;
        }
        var seat = Anchor("Seat", v.seat);
        var gripL = Anchor("Grip L", new Vector3(-v.grip.x, v.grip.y, v.grip.z));
        var gripR = Anchor("Grip R", v.grip);

        var mw = root.AddComponent<Monowheel>();
        mw.lean = lean;
        mw.seat = seat;
        mw.gripLeft = gripL;
        mw.gripRight = gripR;
        mw.wheel = model.transform.Find("wheel");
        var rollers = new List<Transform>();
        foreach (Transform c in model.transform) if (c.name.EndsWith("Roller")) rollers.Add(c);
        mw.rollers = rollers.ToArray();
        mw.wheelRadius = v.radius * v.scale;
        mw.icon = icon;
        mw.hipHeight = 0.6f;

        PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + v.name + ".prefab");
        Object.DestroyImmediate(root);
    }

    /// A picture of the monowheel for the RIDE button (rendered here, background keyed out).
    static Sprite Icon(Variant v, Dictionary<string, Material> mats)
    {
        const int size = 256;
        string path = Folder + "/Icons/" + v.name + ".png";
        var scene = EditorSceneManager.NewPreviewScene();
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Pack + "prefabs/" + v.file + ".prefab"), scene);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Swap(model, mats);
        model.transform.rotation = Quaternion.Euler(0f, -55f, 0f);

        var lightGo = new GameObject("Light");
        SceneManager.MoveGameObjectToScene(lightGo, scene);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.5f;
        lightGo.transform.rotation = Quaternion.Euler(35f, -30f, 0f);

        var camGo = new GameObject("Camera");
        SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene;
        cam.orthographic = true;
        cam.orthographicSize = v.radius * 1.08f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(1f, 0f, 1f, 1f);
        camGo.transform.position = new Vector3(0f, 1.2f, -10f);
        camGo.transform.LookAt(Vector3.zero);
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 50f;

        var rtex = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rtex;
        cam.Render();
        RenderTexture.active = rtex;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        RenderTexture.active = null;
        cam.targetTexture = null;
        rtex.Release();
        EditorSceneManager.ClosePreviewScene(scene);

        // magenta background -> transparent (soft edge)
        var px = tex.GetPixels();
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i];
            float key = Mathf.Min(c.r, c.b) - c.g;   // 1 on pure magenta
            float a = Mathf.Clamp01(1f - (key - 0.35f) / 0.45f);
            if (a < 1f)
            {
                // pull the magenta out of the edge pixels
                float m = Mathf.Min(c.r, c.b) - c.g * 0.5f;
                c.r = Mathf.Clamp01(c.r - m * (1f - a));
                c.b = Mathf.Clamp01(c.b - m * (1f - a));
            }
            c.a = a;
            px[i] = c;
        }
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static void MakeFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        MakeFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ------------------------------------------------------------------ Test_Scene

    /// Opens Test_Scene as it is and parks the four monowheels east of the start (again: the old ones are replaced).
    public static string AddToTestScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != LevelSceneBuilder.TestScene) scene = EditorSceneManager.OpenScene(LevelSceneBuilder.TestScene, OpenSceneMode.Single);
        var kit = Object.FindFirstObjectByType<LevelKit>(FindObjectsInactive.Include);
        if (kit == null) return "Test_Scene has no Level Kit object: rebuild the test scene first";
        AddTo(kit);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "Monowheels added to " + LevelSceneBuilder.TestScene;
    }

    public static void AddTo(LevelKit kit)
    {
        if (Missing) Build();
        var old = kit.transform.Find("Vehicles");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var group = kit.Group("Vehicles");
        for (int i = 0; i < Variants.Length; i++)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + Variants[i].name + ".prefab");
            if (asset == null) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.transform.SetParent(group, false);
            Vector3 p = new Vector3(9f + i * 3.5f, 0f, -12f);
            p.y = GroundUtil.Height(p, 0f) + 0.05f;
            go.transform.SetPositionAndRotation(p, Quaternion.identity);
        }
        Label(group, "MONOWHEELS\n<size=60%>RIDE (bottom right, or F): into the nearest one, it comes to you if it is far\n" +
                     "GET OFF to dig, mine, shoot or pay: no tools while riding</size>", new Vector3(14.25f, 0f, -16.5f));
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
