using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// Builds the two mission prefabs of the Level Kit (Assets/LevelKit/Prefabs/Missions):
///   Pump Mission - a pump, a row of pipe sections and a well head (PumpMission + PipeSections);
///   TNT Rock     - a giant rock with a charge on it and a detonator (TntRock).
/// The models are simple shapes in the kit's materials: swap the children called "Model" for real models later.
/// Tools > AutoMars > Level Kit > Rebuild Mission Prefabs.
public static class MissionKitBuilder
{
    public const string Folder = LevelKitGUI.KitFolder + "/Missions";
    public const string PumpPath = Folder + "/Pump Mission.prefab";
    public const string TntPath = Folder + "/TNT Rock.prefab";
    const string StonePath = LevelKitGUI.KitFolder + "/Rocks and Loot/Stone.prefab";

    [MenuItem("Tools/AutoMars/Level Kit/Rebuild Mission Prefabs", priority = 23)]
    static void Menu() { Debug.Log(Build()); }

    public static bool Missing => AssetDatabase.LoadAssetAtPath<GameObject>(PumpPath) == null || AssetDatabase.LoadAssetAtPath<GameObject>(TntPath) == null;

    public static string Build()
    {
        Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();
        BuildPump();
        BuildTnt();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "Mission prefabs: " + PumpPath + ", " + TntPath;
    }

    // ------------------------------------------------------------------ materials and parts

    static Material Mat(string name, Color c, float smooth, float metal = 0f, Color? emission = null)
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
        m.SetFloat("_Metallic", metal);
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

    static Transform Group(Transform parent, string name, Vector3 pos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        return go.transform;
    }

    /// A pipe along the local Z axis from z0 to z1 at height h.
    static Transform Tube(Transform parent, string name, float z0, float z1, float h, float radius, Material mat)
        => Part(parent, PrimitiveType.Cylinder, name, new Vector3(0f, h, (z0 + z1) * 0.5f), new Vector3(radius * 2f, Mathf.Abs(z1 - z0) * 0.5f, radius * 2f), new Vector3(90f, 0f, 0f), mat);

    // ------------------------------------------------------------------ pump mission

    const float PipeH = 0.55f, PipeR = 0.3f;

    static void BuildPump()
    {
        var body = Mat("Pump Body", new Color(0.86f, 0.62f, 0.16f), 0.45f, 0.1f);
        var dark = Mat("Pump Dark", new Color(0.16f, 0.17f, 0.2f), 0.5f, 0.3f);
        var steel = Mat("Pump Steel", new Color(0.62f, 0.65f, 0.7f), 0.65f, 0.6f);
        var pipe = Mat("Pipe", new Color(0.9f, 0.72f, 0.2f), 0.5f, 0.2f);
        var lamp = Mat("Mission Lamp", new Color(0.35f, 0.36f, 0.4f), 0.7f, 0f, Color.black);

        var root = new GameObject("Pump Mission");
        var mission = root.AddComponent<PumpMission>();

        // ---- the machine: stands there from the start
        var machine = Group(root.transform, "Pump", Vector3.zero);
        var model = Group(machine, "Model", Vector3.zero);
        Part(model, PrimitiveType.Cube, "Base", new Vector3(0f, 0.12f, 0f), new Vector3(2.7f, 0.24f, 2.7f), Vector3.zero, dark);
        Part(model, PrimitiveType.Cylinder, "Tank", new Vector3(0f, 1.2f, 0f), new Vector3(1.8f, 0.98f, 1.8f), Vector3.zero, body);
        Part(model, PrimitiveType.Sphere, "Dome", new Vector3(0f, 2.18f, 0f), new Vector3(1.8f, 0.8f, 1.8f), Vector3.zero, body);
        var band = Part(model, PrimitiveType.Cylinder, "Lamp Band", new Vector3(0f, 1.75f, 0f), new Vector3(1.87f, 0.07f, 1.87f), Vector3.zero, lamp);
        Part(model, PrimitiveType.Cylinder, "Band Low", new Vector3(0f, 0.5f, 0f), new Vector3(1.9f, 0.06f, 1.9f), Vector3.zero, dark);
        Part(model, PrimitiveType.Cylinder, "Piston Guide", new Vector3(0f, 2.75f, 0f), new Vector3(0.5f, 0.3f, 0.5f), Vector3.zero, dark);
        var piston = Group(model, "Piston", new Vector3(0f, 2.95f, 0f));
        Part(piston, PrimitiveType.Cylinder, "Rod", new Vector3(0f, 0.2f, 0f), new Vector3(0.2f, 0.4f, 0.2f), Vector3.zero, steel);
        Part(piston, PrimitiveType.Cylinder, "Head", new Vector3(0f, 0.65f, 0f), new Vector3(0.75f, 0.1f, 0.75f), Vector3.zero, dark);
        // a flywheel on the side: turns while it works
        var wheel = Group(model, "Flywheel", new Vector3(-1.02f, 1.15f, 0f));
        wheel.localEulerAngles = new Vector3(0f, 0f, 90f);
        Part(wheel, PrimitiveType.Cylinder, "Rim", Vector3.zero, new Vector3(1.1f, 0.07f, 1.1f), Vector3.zero, dark);
        Part(wheel, PrimitiveType.Cube, "Spoke A", new Vector3(0f, 0.08f, 0f), new Vector3(1f, 0.05f, 0.16f), Vector3.zero, steel);
        Part(wheel, PrimitiveType.Cube, "Spoke B", new Vector3(0f, 0.08f, 0f), new Vector3(0.16f, 0.05f, 1f), Vector3.zero, steel);
        // the outlet the pipeline starts from
        Tube(model, "Outlet", 0.7f, 1.3f, PipeH, PipeR, pipe);
        Tube(model, "Outlet Flange", 1.2f, 1.32f, PipeH, PipeR * 1.4f, dark);
        var beacon = Part(model, PrimitiveType.Sphere, "Beacon", new Vector3(0.85f, 2.35f, -0.55f), Vector3.one * 0.34f, Vector3.zero, lamp);
        Part(model, PrimitiveType.Cylinder, "Beacon Post", new Vector3(0.85f, 1.95f, -0.55f), new Vector3(0.08f, 0.3f, 0.08f), Vector3.zero, dark);
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? -1.15f : 1.15f, z = i < 2 ? -1.15f : 1.15f;
            Part(model, PrimitiveType.Cube, "Foot", new Vector3(x, 0.3f, z), new Vector3(0.22f, 0.6f, 0.22f), Vector3.zero, dark);
        }
        var col = machine.gameObject.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 1.4f, 0f); col.radius = 1.15f; col.height = 3f;
        var anchor = Group(root.transform, "Label Anchor", new Vector3(0f, 4.6f, 0f));

        mission.piston = piston;
        mission.spinner = wheel;
        mission.lamps = new[] { band.GetComponent<Renderer>(), beacon.GetComponent<Renderer>() };
        mission.labelAnchor = anchor;

        // ---- the pipeline: 4 pipes and the well head, with a bend in it
        var line = Group(root.transform, "Pipeline", Vector3.zero);
        float[] yaw = { 0f, 0f, 0f, 30f, 30f };
        float[] len = { 4f, 4f, 4f, 4f, 3f };
        var sections = new List<PipeSection>();
        Vector3 cursor = new Vector3(0f, 0f, 1.3f);
        for (int i = 0; i < yaw.Length; i++)
        {
            bool well = i == yaw.Length - 1;
            Quaternion rot = Quaternion.Euler(0f, yaw[i], 0f);
            Vector3 dir = rot * Vector3.forward;
            var go = new GameObject(well ? "Well Head" : "Pipe " + (i + 1));
            go.transform.SetParent(line, false);
            go.transform.localPosition = cursor + dir * (len[i] * 0.5f);
            go.transform.localRotation = rot;
            cursor += dir * len[i];

            var hp = go.AddComponent<Health>();
            hp.team = Team.Player; hp.maxHP = 60f; hp.aimHeight = PipeH; hp.hitRadius = 0.9f; hp.targetable = false; hp.invulnerable = true;
            hp.barHeight = 1.7f; hp.barWidth = 1.6f;
            var s = go.AddComponent<PipeSection>();
            s.length = len[i]; s.pipeHeight = PipeH; s.pipeRadius = PipeR; s.maxHP = 60f;
            s.displayName = well ? "WELL HEAD" : "PIPE";
            s.cost = well
                ? new List<MaterialCost> { new MaterialCost(ResourceKind.Stone, 5), new MaterialCost(ResourceKind.Bricks, 3) }
                : new List<MaterialCost> { new MaterialCost(ResourceKind.Stone, 5) };
            var m = Group(go.transform, "Model", Vector3.zero);
            float h = len[i] * 0.5f;
            if (!well)
            {
                Tube(m, "Pipe", -h, h, PipeH, PipeR, pipe);
                Part(m, PrimitiveType.Sphere, "Joint A", new Vector3(0f, PipeH, -h), Vector3.one * (PipeR * 2.15f), Vector3.zero, pipe);
                Part(m, PrimitiveType.Sphere, "Joint B", new Vector3(0f, PipeH, h), Vector3.one * (PipeR * 2.15f), Vector3.zero, pipe);
                Tube(m, "Flange A", -h + 0.04f, -h + 0.18f, PipeH, PipeR * 1.4f, dark);
                Tube(m, "Flange B", h - 0.18f, h - 0.04f, PipeH, PipeR * 1.4f, dark);
                Tube(m, "Ring", -0.07f, 0.07f, PipeH, PipeR * 1.18f, steel);
                foreach (float z in new[] { -h * 0.5f, h * 0.5f })
                {
                    Part(m, PrimitiveType.Cube, "Leg", new Vector3(0f, PipeH * 0.5f - 0.1f, z), new Vector3(0.16f, PipeH - 0.1f, 0.16f), Vector3.zero, dark);
                    Part(m, PrimitiveType.Cube, "Foot", new Vector3(0f, 0.04f, z), new Vector3(0.7f, 0.08f, 0.3f), Vector3.zero, dark);
                }
            }
            else
            {
                // the pipe turns down into a collar bolted to the ground
                float e = h - 0.55f;
                Tube(m, "Pipe", -h, e, PipeH, PipeR, pipe);
                Part(m, PrimitiveType.Sphere, "Joint A", new Vector3(0f, PipeH, -h), Vector3.one * (PipeR * 2.15f), Vector3.zero, pipe);
                Tube(m, "Flange A", -h + 0.04f, -h + 0.18f, PipeH, PipeR * 1.4f, dark);
                Part(m, PrimitiveType.Sphere, "Elbow", new Vector3(0f, PipeH, e), Vector3.one * (PipeR * 2.5f), Vector3.zero, pipe);
                Part(m, PrimitiveType.Cylinder, "Down Pipe", new Vector3(0f, PipeH * 0.5f, e), new Vector3(PipeR * 2f, PipeH * 0.5f, PipeR * 2f), Vector3.zero, pipe);
                Part(m, PrimitiveType.Cylinder, "Collar", new Vector3(0f, 0.09f, e), new Vector3(1.7f, 0.09f, 1.7f), Vector3.zero, dark);
                Part(m, PrimitiveType.Cylinder, "Collar Top", new Vector3(0f, 0.22f, e), new Vector3(1.05f, 0.05f, 1.05f), Vector3.zero, steel);
                for (int b = 0; b < 6; b++)
                {
                    float a = b * Mathf.PI / 3f;
                    Part(m, PrimitiveType.Cylinder, "Bolt", new Vector3(Mathf.Cos(a) * 0.68f, 0.2f, e + Mathf.Sin(a) * 0.68f), new Vector3(0.14f, 0.05f, 0.14f), Vector3.zero, steel);
                }
                Part(m, PrimitiveType.Cylinder, "Valve Stem", new Vector3(0f, PipeH + 0.5f, e), new Vector3(0.1f, 0.2f, 0.1f), Vector3.zero, steel);
                Part(m, PrimitiveType.Cylinder, "Valve Wheel", new Vector3(0f, PipeH + 0.72f, e), new Vector3(0.7f, 0.04f, 0.7f), Vector3.zero, Mat("Pump Valve", new Color(0.8f, 0.2f, 0.16f), 0.5f));
                Part(m, PrimitiveType.Cube, "Leg", new Vector3(0f, PipeH * 0.5f - 0.1f, -h * 0.4f), new Vector3(0.16f, PipeH - 0.1f, 0.16f), Vector3.zero, dark);
                Part(m, PrimitiveType.Cube, "Foot", new Vector3(0f, 0.04f, -h * 0.4f), new Vector3(0.7f, 0.08f, 0.3f), Vector3.zero, dark);
            }
            s.model = m;
            sections.Add(s);
        }
        mission.sections = sections.ToArray();

        PrefabUtility.SaveAsPrefabAsset(root, PumpPath);
        Object.DestroyImmediate(root);
    }

    // ------------------------------------------------------------------ TNT rock

    static void BuildTnt()
    {
        var red = Mat("TNT Red", new Color(0.82f, 0.16f, 0.12f), 0.35f);
        var dark = Mat("Pump Dark", new Color(0.16f, 0.17f, 0.2f), 0.5f, 0.3f);
        var steel = Mat("Pump Steel", new Color(0.62f, 0.65f, 0.7f), 0.65f, 0.6f);
        var yellow = Mat("Detonator Yellow", new Color(0.95f, 0.78f, 0.15f), 0.4f);
        var lamp = Mat("Mission Lamp", new Color(0.35f, 0.36f, 0.4f), 0.7f, 0f, Color.black);

        var root = new GameObject("TNT Rock");
        var tr = root.AddComponent<TntRock>();

        // ---- the rock: the kit stone's mesh, a lot bigger
        var rock = new GameObject("Rock");
        rock.transform.SetParent(root.transform, false);
        Mesh mesh = null;
        Material[] rockMats = null;
        var stone = AssetDatabase.LoadAssetAtPath<GameObject>(StonePath);
        if (stone != null)
        {
            var smf = stone.GetComponentInChildren<MeshFilter>(true);
            if (smf != null) { mesh = smf.sharedMesh; rockMats = smf.GetComponent<Renderer>().sharedMaterials; }
        }
        Vector3 scale;
        if (mesh != null)
        {
            scale = new Vector3(0.82f, 2.5f, 0.66f);
            rock.AddComponent<MeshFilter>().sharedMesh = mesh;
            rock.AddComponent<MeshRenderer>().sharedMaterials = rockMats;
            var b = mesh.bounds;
            rock.transform.localScale = scale;
            rock.transform.localPosition = new Vector3(-b.center.x * scale.x, -b.min.y * scale.y - 0.25f, -b.center.z * scale.z);
            rock.AddComponent<BoxCollider>();   // fits the mesh
        }
        else
        {
            // no kit stone: a grey ball
            scale = new Vector3(5f, 4.4f, 5f);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(ball.GetComponent<Collider>());
            rock.AddComponent<MeshFilter>().sharedMesh = ball.GetComponent<MeshFilter>().sharedMesh;
            rock.AddComponent<MeshRenderer>().sharedMaterial = Mat("Mission Rock", new Color(0.5f, 0.45f, 0.42f), 0.1f);
            Object.DestroyImmediate(ball);
            rock.transform.localScale = scale;
            rock.transform.localPosition = new Vector3(0f, 1.9f, 0f);
            rock.AddComponent<SphereCollider>();
        }

        // where the charge sits: on the rock's face toward the camera (south), about chest height
        Vector3 face = new Vector3(0f, 1.25f, -2.6f);
        Vector3 normal = Vector3.back;
        var probe = rock.AddComponent<MeshCollider>();
        probe.sharedMesh = rock.GetComponent<MeshFilter>().sharedMesh;
        Physics.SyncTransforms();
        if (probe.Raycast(new Ray(new Vector3(0f, 1.25f, -12f), Vector3.forward), out var hit, 30f))
        {
            face = hit.point;
            normal = hit.normal; normal.y = 0f;
            normal = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.back;
        }
        Object.DestroyImmediate(probe);

        var tnt = Group(root.transform, "TNT", face + normal * 0.2f);
        tnt.localRotation = Quaternion.LookRotation(-normal, Vector3.up);   // its back to the rock
        var tm = Group(tnt, "Model", Vector3.zero);
        Vector3[] sticks = { new Vector3(0f, -0.12f, 0f), new Vector3(0f, 0.12f, 0f), new Vector3(0f, 0f, -0.2f), new Vector3(0f, -0.24f, -0.2f), new Vector3(0f, 0.24f, -0.2f) };
        foreach (var p in sticks)
        {
            Part(tm, PrimitiveType.Cylinder, "Stick", p, new Vector3(0.23f, 0.42f, 0.23f), new Vector3(0f, 0f, 90f), red);
            Part(tm, PrimitiveType.Cylinder, "Cap", p + new Vector3(0.43f, 0f, 0f), new Vector3(0.12f, 0.03f, 0.12f), new Vector3(0f, 0f, 90f), dark);
        }
        Part(tm, PrimitiveType.Cube, "Strap A", new Vector3(-0.22f, 0f, -0.1f), new Vector3(0.07f, 0.78f, 0.5f), Vector3.zero, dark);
        Part(tm, PrimitiveType.Cube, "Strap B", new Vector3(0.22f, 0f, -0.1f), new Vector3(0.07f, 0.78f, 0.5f), Vector3.zero, dark);
        Part(tm, PrimitiveType.Cube, "Timer", new Vector3(0f, 0f, -0.36f), new Vector3(0.3f, 0.22f, 0.1f), Vector3.zero, steel);
        var tl = Part(tm, PrimitiveType.Sphere, "Timer Lamp", new Vector3(0f, 0.02f, -0.43f), Vector3.one * 0.12f, Vector3.zero, lamp);
        var fuseStart = Group(tnt, "Fuse Start", new Vector3(0.1f, -0.1f, -0.42f));

        // ---- the detonator: a box with a T handle. Move it anywhere.
        var det = Group(root.transform, "Detonator", new Vector3(-13f, 0f, -5f));
        var dm = Group(det, "Model", Vector3.zero);
        Part(dm, PrimitiveType.Cube, "Box", new Vector3(0f, 0.3f, 0f), new Vector3(0.8f, 0.6f, 0.6f), Vector3.zero, yellow);
        Part(dm, PrimitiveType.Cube, "Base", new Vector3(0f, 0.04f, 0f), new Vector3(1f, 0.08f, 0.8f), Vector3.zero, dark);
        Part(dm, PrimitiveType.Cube, "Stripe", new Vector3(0f, 0.3f, 0f), new Vector3(0.82f, 0.14f, 0.62f), Vector3.zero, dark);
        Part(dm, PrimitiveType.Cylinder, "Sleeve", new Vector3(0f, 0.66f, 0f), new Vector3(0.2f, 0.06f, 0.2f), Vector3.zero, dark);
        var plunger = Group(dm, "Plunger", new Vector3(0f, 0.6f, 0f));
        Part(plunger, PrimitiveType.Cylinder, "Rod", new Vector3(0f, 0.3f, 0f), new Vector3(0.09f, 0.3f, 0.09f), Vector3.zero, steel);
        Part(plunger, PrimitiveType.Cylinder, "Handle", new Vector3(0f, 0.62f, 0f), new Vector3(0.12f, 0.32f, 0.12f), new Vector3(0f, 0f, 90f), red);
        var dl = Part(dm, PrimitiveType.Sphere, "Lamp", new Vector3(0.28f, 0.64f, -0.18f), Vector3.one * 0.14f, Vector3.zero, lamp);
        var fusePoint = Group(det, "Fuse Point", new Vector3(-0.42f, 0.3f, 0f));
        var dc = det.gameObject.AddComponent<BoxCollider>();
        dc.center = new Vector3(0f, 0.35f, 0f); dc.size = new Vector3(0.8f, 0.7f, 0.6f);

        tr.rock = rock.transform;
        tr.tnt = tnt;
        tr.fuseStart = fuseStart;
        tr.detonator = det;
        tr.plunger = plunger;
        tr.fusePoint = fusePoint;
        tr.lamps = new[] { tl.GetComponent<Renderer>(), dl.GetComponent<Renderer>() };
        tr.ringOffset = new Vector3(face.x, 0f, face.z - 1.9f);

        PrefabUtility.SaveAsPrefabAsset(root, TntPath);
        Object.DestroyImmediate(root);
    }
}
