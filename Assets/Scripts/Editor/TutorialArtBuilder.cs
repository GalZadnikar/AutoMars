using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// Art made in code for the tutorial (no Blender needed):
///  - the KILN of the brick maker (replaces the plain grey cube): rounded body, orange bands, roof, chimney with
///    rings, two glowing portholes. Rounded meshes are saved under Assets/Models/BrickMaker/Kiln_*.asset.
///  - the DIAMOND (end goal): a cut gem, flat-shaded (Assets/Models/Diamond/Diamond.asset).
///  - icons rendered from models (same renderer as the HUD tool icons): brick, diamond, pump, scorpion, base, brick maker.
/// Tools > AutoMars > Tutorial > Rebuild Kiln + Diamond Meshes rebuilds the mesh assets in place (scene objects keep them).
public static class TutorialArtBuilder
{
    public const string KilnDir = "Assets/Models/BrickMaker";
    public const string DiamondDir = "Assets/Models/Diamond";
    public const string IconDir = "Assets/UI/Mobile";

    [MenuItem("Tools/AutoMars/Tutorial/Rebuild Kiln + Diamond Meshes")]
    public static void RebuildMeshes()
    {
        KilnMeshes();
        DiamondMesh();
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ kiln

    struct Part { public string name, mat; public Vector3 size, pos, rot; public float radius; public int kind; }   // kind 0 rounded box, 1 cylinder
    static readonly Part[] KilnParts =
    {
        new Part { name = "Plinth",      mat = "Trim",   kind = 0, size = new Vector3(2.1f, 0.24f, 1.9f),  pos = new Vector3(0f, 0.02f, -0.03f),  radius = 0.07f },
        new Part { name = "Body",        mat = "Body",   kind = 0, size = new Vector3(1.8f, 1.42f, 1.7f),  pos = new Vector3(0f, 0.85f, -0.03f),  radius = 0.24f },
        new Part { name = "Band Low",    mat = "Accent", kind = 0, size = new Vector3(1.87f, 0.13f, 1.77f), pos = new Vector3(0f, 0.42f, -0.03f),  radius = 0.26f },
        new Part { name = "Band High",   mat = "Accent", kind = 0, size = new Vector3(1.87f, 0.13f, 1.77f), pos = new Vector3(0f, 1.28f, -0.03f),  radius = 0.26f },
        new Part { name = "Roof",        mat = "Trim",   kind = 0, size = new Vector3(1.62f, 0.24f, 1.52f), pos = new Vector3(0f, 1.6f, -0.03f),   radius = 0.11f },
        new Part { name = "Chimney",     mat = "Body",   kind = 1, size = new Vector3(0.42f, 1.55f, 0.42f), pos = new Vector3(-0.42f, 2.38f, 0.3f) },
        new Part { name = "Chimney Ring",mat = "Trim",   kind = 1, size = new Vector3(0.5f, 0.09f, 0.5f),   pos = new Vector3(-0.42f, 2.3f, 0.3f) },
        new Part { name = "Chimney Cap", mat = "Accent", kind = 1, size = new Vector3(0.56f, 0.16f, 0.56f), pos = new Vector3(-0.42f, 3.12f, 0.3f) },
        new Part { name = "Porthole L",  mat = "Trim",   kind = 1, size = new Vector3(0.46f, 0.06f, 0.46f), pos = new Vector3(-0.6f, 0.85f, -0.88f), rot = new Vector3(90f, 0f, 0f) },
        new Part { name = "Porthole R",  mat = "Trim",   kind = 1, size = new Vector3(0.46f, 0.06f, 0.46f), pos = new Vector3(0.6f, 0.85f, -0.88f),  rot = new Vector3(90f, 0f, 0f) },
        new Part { name = "Glow L",      mat = "Glow",   kind = 1, size = new Vector3(0.34f, 0.05f, 0.34f), pos = new Vector3(-0.6f, 0.85f, -0.915f), rot = new Vector3(90f, 0f, 0f) },
        new Part { name = "Glow R",      mat = "Glow",   kind = 1, size = new Vector3(0.34f, 0.05f, 0.34f), pos = new Vector3(0.6f, 0.85f, -0.915f),  rot = new Vector3(90f, 0f, 0f) },
    };

    static void KilnMeshes()
    {
        foreach (var p in KilnParts)
            if (p.kind == 0) SaveMesh(RoundedBox(p.size, p.radius, 4), KilnDir + "/Kiln_" + p.name.Replace(" ", "") + ".asset");
    }

    static Material KilnMat(string key)
    {
        if (key == "Glow") return AssetDatabase.LoadAssetAtPath<Material>(KilnDir + "/BM_Glow.mat");
        string path = KilnDir + "/BM_Kiln_" + key + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        Color c = key == "Body" ? new Color(0.29f, 0.3f, 0.34f) : key == "Accent" ? new Color(0.92f, 0.46f, 0.15f) : new Color(0.56f, 0.58f, 0.63f);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", key == "Accent" ? 0.35f : 0.45f);
        m.SetFloat("_Metallic", key == "Accent" ? 0f : 0.25f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    /// Builds the kiln under `parent` (local metres; its bottom on the parent's origin). Returns the root and the glowing parts.
    public static Transform BuildKiln(Transform parent, out Renderer[] glows)
    {
        KilnMeshes();
        var root = new GameObject("Kiln").transform;
        root.SetParent(parent, false);
        var glowList = new List<Renderer>();
        var cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        foreach (var p in KilnParts)
        {
            var go = new GameObject(p.name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = p.pos;
            go.transform.localRotation = Quaternion.Euler(p.rot);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            if (p.kind == 0) mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(KilnDir + "/Kiln_" + p.name.Replace(" ", "") + ".asset");
            else
            {
                mf.sharedMesh = cyl;   // radius 0.5, height 2
                go.transform.localScale = new Vector3(p.size.x, p.size.y * 0.5f, p.size.z);
            }
            mr.sharedMaterial = KilnMat(p.mat);
            if (p.mat == "Glow") { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; glowList.Add(mr); }
        }
        var smoke = new GameObject("Smoke Point").transform;
        smoke.SetParent(root, false);
        smoke.localPosition = new Vector3(-0.42f, 3.25f, 0.3f);
        glows = glowList.ToArray();
        return root;
    }

    /// A box with rounded edges and corners (smooth normals). arc = segments per quarter round.
    public static Mesh RoundedBox(Vector3 size, float radius, int arc)
    {
        Vector3 h = size * 0.5f;
        float r = Mathf.Min(radius, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) - 0.001f);
        Vector3 inner = h - Vector3.one * r;
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        // samples along one axis of a face: the round part is spread evenly in angle (up to 45 deg on each face)
        float[] Samples(float half, float inr)
        {
            var list = new List<float>();
            for (int k = arc; k >= 1; k--) list.Add(-inr - r * Mathf.Tan(Mathf.Deg2Rad * 45f * k / arc));
            list.Add(-inr);
            if (inr > 0.0005f) list.Add(inr);
            for (int k = 1; k <= arc; k++) list.Add(inr + r * Mathf.Tan(Mathf.Deg2Rad * 45f * k / arc));
            return list.ToArray();
        }
        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        for (int f = 0; f < 6; f++)
        {
            int a = f / 2;
            float sign = f % 2 == 0 ? 1f : -1f;
            Vector3 n = axes[a] * sign, u = axes[(a + 1) % 3], v = axes[(a + 2) % 3];
            float hu = Vector3.Dot(h, u), hv = Vector3.Dot(h, v), hn = Vector3.Dot(h, axes[a]);
            float iu = Vector3.Dot(inner, u), iv = Vector3.Dot(inner, v);
            var su = Samples(hu, iu);
            var sv = Samples(hv, iv);
            int start = verts.Count;
            for (int j = 0; j < sv.Length; j++)
                for (int i = 0; i < su.Length; i++)
                {
                    Vector3 p = n * hn + u * su[i] + v * sv[j];
                    Vector3 c = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 dir = (p - c).sqrMagnitude > 1e-10f ? (p - c).normalized : n;
                    verts.Add(c + dir * r);
                    norms.Add(dir);
                    uvs.Add(new Vector2(i / (su.Length - 1f), j / (sv.Length - 1f)));
                }
            int w = su.Length;
            for (int j = 0; j < sv.Length - 1; j++)
                for (int i = 0; i < w - 1; i++)
                {
                    int i0 = start + j * w + i, i1 = i0 + 1, i2 = i0 + w, i3 = i2 + 1;
                    // winding so that the face looks outwards
                    Vector3 fn = Vector3.Cross(verts[i2] - verts[i0], verts[i1] - verts[i0]);
                    if (Vector3.Dot(fn, n) >= 0f) { tris.Add(i0); tris.Add(i2); tris.Add(i1); tris.Add(i1); tris.Add(i2); tris.Add(i3); }
                    else { tris.Add(i0); tris.Add(i1); tris.Add(i2); tris.Add(i1); tris.Add(i3); tris.Add(i2); }
                }
        }
        var mesh = new Mesh { name = "RoundedBox" };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    // ------------------------------------------------------------------ diamond

    public static Mesh DiamondMesh()
    {
        const int n = 8;
        const float girdle = 0.5f, table = 0.3f, crownY = 0.12f, tableY = 0.34f, tipY = -0.6f;
        var pts = new List<Vector3[]>();
        Vector3 T(int i) { float a = (i % n) * Mathf.PI * 2f / n; return new Vector3(Mathf.Cos(a) * table, tableY, Mathf.Sin(a) * table); }
        Vector3 G(int i) { float a = ((i % n) + 0.5f) * Mathf.PI * 2f / n; return new Vector3(Mathf.Cos(a) * girdle, crownY, Mathf.Sin(a) * girdle); }
        var top = new Vector3(0f, tableY, 0f);
        var tip = new Vector3(0f, tipY, 0f);
        for (int i = 0; i < n; i++)
        {
            pts.Add(new[] { top, T(i), T(i + 1) });          // table
            pts.Add(new[] { T(i), G(i), T(i + 1) });         // star facets
            pts.Add(new[] { T(i + 1), G(i), G(i + 1) });     // upper girdle facets
            pts.Add(new[] { G(i), tip, G(i + 1) });          // pavilion
        }
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var tris = new List<int>();
        Vector3 centre = new Vector3(0f, 0f, 0f);
        foreach (var t in pts)
        {
            Vector3 a = t[0], b = t[1], c = t[2];
            Vector3 nrm = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(nrm, (a + b + c) / 3f - centre) < 0f) { var x = b; b = c; c = x; nrm = -nrm; }
            int s = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(nrm); norms.Add(nrm); norms.Add(nrm);
            tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
        }
        var mesh = new Mesh { name = "Diamond" };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        if (!AssetDatabase.IsValidFolder(DiamondDir)) AssetDatabase.CreateFolder("Assets/Models", "Diamond");
        return SaveMesh(mesh, DiamondDir + "/Diamond.asset");
    }

    public static Material DiamondMaterial()
    {
        string path = DiamondDir + "/Diamond.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", new Color(0.62f, 0.94f, 1f));
        m.SetFloat("_Smoothness", 0.95f);
        m.SetFloat("_Metallic", 0.1f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(0.25f, 0.65f, 1f) * 1.3f);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Mesh SaveMesh(Mesh mesh, string path)
    {
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null)
        {
            EditorUtility.CopySerialized(mesh, old);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(old);
            return old;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // ------------------------------------------------------------------ icons

    /// Renders a model to a transparent HUD icon (same look as the tool icons: dark outline). viewDir = camera direction.
    public static Sprite RenderIcon(GameObject source, string path, Vector3 viewDir, Vector3 up)
    {
        var m = typeof(MobileUIBuilder).GetMethod("RenderModel", BindingFlags.NonPublic | BindingFlags.Static, null,
            new[] { typeof(GameObject), typeof(string), typeof(Vector3), typeof(Vector3) }, null);
        if (m == null) { Debug.LogError("[TutorialArtBuilder] MobileUIBuilder.RenderModel not found"); return null; }
        m.Invoke(null, new object[] { source, path, viewDir.normalized, up });
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
