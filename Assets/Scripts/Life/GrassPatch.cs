using System.Collections.Generic;
using UnityEngine;

/// A PATCH OF GRASS - tufts of low-poly blades inside a circle, standing on the ground, swaying in the wind and bending
/// away from the player's feet. One mesh per patch, made from the numbers below when the scene loads (nothing is saved,
/// so the scene file stays small). No grass grows on rock walls, under deep sand or inside things with a collider.
/// Change a number and it grows again at once in the editor.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class GrassPatch : MonoBehaviour
{
    public float radius = 7f;
    [Tooltip("Tufts per square metre in the middle of the patch (fewer towards the edge)")]
    [Range(0.2f, 8f)] public float density = 3f;
    [Tooltip("Bare spots: 0 = a closed carpet, 1 = only islands of grass")]
    [Range(0f, 1f)] public float gaps = 0.35f;
    public Vector2 height = new Vector2(0.22f, 0.5f);
    public float bladeWidth = 0.085f;
    [Range(3, 9)] public int blades = 5;
    public int seed = 1;

    [Header("Colours")]
    public Color root = new Color(0.10f, 0.30f, 0.20f);
    public Color tip = new Color(0.55f, 0.85f, 0.32f);
    [Tooltip("Some tufts lean to this colour")]
    public Color otherTip = new Color(0.25f, 0.78f, 0.62f);
    [Tooltip("Small flowers: share of the tufts, and their colours")]
    [Range(0f, 0.3f)] public float flowers = 0.05f;
    public Color flowerA = new Color(1f, 0.55f, 0.85f), flowerB = new Color(1f, 0.92f, 0.5f);

    Mesh mesh;
    static readonly int FeetId = Shader.PropertyToID("_GrassFeet");
    static int feetFrame = -1;

    void OnEnable() { LowPolyGround.Rebuilt += Grow; Grow(); }
    void OnDisable() { LowPolyGround.Rebuilt -= Grow; }
    void OnDestroy() { if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); } }

#if UNITY_EDITOR
    void OnValidate() { UnityEditor.EditorApplication.delayCall += () => { if (this != null && isActiveAndEnabled) Grow(); }; }
#endif

    void Update()
    {
        // where the player walks: once per frame, for all patches
        if (!Application.isPlaying || feetFrame == Time.frameCount) return;
        feetFrame = Time.frameCount;
        var p = PlayerHealth.Instance;
        Vector3 f = p != null ? p.transform.position : Vector3.zero;
        Shader.SetGlobalVector(FeetId, new Vector4(f.x, f.y, f.z, p != null ? 1.25f : 0f));
    }

    [ContextMenu("Grow Again")]
    public void Grow()
    {
        if (mesh == null) mesh = new Mesh { name = "Grass", hideFlags = HideFlags.DontSave };
        var v = new List<Vector3>();
        var c = new List<Color32>();
        var t = new List<int>();
        var rnd = new System.Random(seed * 7919 + 13);
        float R() => (float)rnd.NextDouble();
        Vector3 at = transform.position;
        var walls = FindObjectsByType<BlockoutWalls>(FindObjectsSortMode.None);
        int tufts = Mathf.Min(4000, Mathf.RoundToInt(Mathf.PI * radius * radius * density));
        Matrix4x4 local = transform.worldToLocalMatrix;

        for (int i = 0; i < tufts; i++)
        {
            float d = Mathf.Sqrt(R()), a = R() * Mathf.PI * 2f;
            float x = at.x + Mathf.Cos(a) * d * radius, z = at.z + Mathf.Sin(a) * d * radius;
            float keep = R(), noise = Mathf.PerlinNoise(x * 0.33f + seed * 3.1f, z * 0.33f + seed * 1.7f);
            if (keep < d * d * d) continue;                         // thinner towards the edge
            if (noise < gaps * 0.75f) continue;                     // bare spots
            var p = new Vector3(x, at.y, z);
            float y = GroundUtil.Height(p, float.NaN);
            if (float.IsNaN(y) || Blocked(walls, x, z)) continue;
            p.y = y;
            if (SandField.All.Count > 0 && SandField.TryGetSurface(p, out _, out float amt, out _) && amt > 0.03f) continue;
            if (Physics.CheckSphere(p + Vector3.up * 0.55f, 0.18f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;

            bool flower = R() < flowers;
            float h = Mathf.Lerp(height.x, height.y, R() * 0.6f + noise * 0.55f) * Mathf.Lerp(1f, 0.6f, d * d);
            Color top = Color.Lerp(tip, otherTip, Mathf.Clamp01((Mathf.PerlinNoise(x * 0.12f + 40f, z * 0.12f + seed) - 0.35f) * 2.2f));
            top = Color.Lerp(top, Color.white, R() * 0.1f);
            int n = blades + (R() < 0.4f ? 1 : 0);
            for (int b = 0; b < n; b++)
            {
                float yaw = (b + R() * 0.7f) / n * Mathf.PI * 2f, lean = Mathf.Lerp(0.12f, 0.55f, R());
                Vector3 dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)), side = new Vector3(-dir.z, 0f, dir.x);
                float bh = h * Mathf.Lerp(0.65f, 1.1f, R()), w = bladeWidth * Mathf.Lerp(0.7f, 1.2f, R());
                Vector3 foot = p + dir * 0.05f - Vector3.up * 0.03f;
                Vector3 mid = foot + Vector3.up * bh * 0.55f + dir * bh * lean * 0.35f;
                Vector3 end = foot + Vector3.up * bh + dir * bh * lean;
                Color32 cr = Paint(root, 0f), cm = Paint(Color.Lerp(root, top, 0.65f), 0.45f), ct = Paint(top, 1f);
                int s = v.Count;
                Add(foot - side * w * 0.5f, cr); Add(foot + side * w * 0.5f, cr);
                Add(mid - side * w * 0.42f, cm); Add(mid + side * w * 0.42f, cm);
                Add(end, ct);
                t.Add(s); t.Add(s + 2); t.Add(s + 1);
                t.Add(s + 1); t.Add(s + 2); t.Add(s + 3);
                t.Add(s + 2); t.Add(s + 4); t.Add(s + 3);
            }
            if (flower)
            {
                // a stalk with a small four-leaf head
                Color fc = R() < 0.5f ? flowerA : flowerB;
                Vector3 head = p + Vector3.up * (h * 1.25f + 0.08f);
                float r = Mathf.Lerp(0.07f, 0.12f, R());
                int s = v.Count;
                Add(p - Vector3.right * 0.015f, Paint(root, 0f)); Add(p + Vector3.right * 0.015f, Paint(root, 0f)); Add(head, Paint(top, 1f));
                t.Add(s); t.Add(s + 2); t.Add(s + 1);
                for (int k = 0; k < 4; k++)
                {
                    float ya = k * Mathf.PI * 0.5f + 0.4f;
                    Vector3 o = new Vector3(Mathf.Cos(ya), 0.25f, Mathf.Sin(ya)) * r, sd = new Vector3(-Mathf.Sin(ya), 0f, Mathf.Cos(ya)) * r * 0.55f;
                    s = v.Count;
                    Add(head, Paint(Color.Lerp(fc, Color.white, 0.5f), 1f)); Add(head + o * 0.7f + sd, Paint(fc, 1f)); Add(head + o * 1.35f, Paint(fc, 1f)); Add(head + o * 0.7f - sd, Paint(fc, 1f));
                    t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3);
                }
            }
        }

        mesh.Clear();
        mesh.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(v);
        mesh.SetColors(c);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        var bounds = mesh.bounds; bounds.Expand(1f); mesh.bounds = bounds;
        GetComponent<MeshFilter>().sharedMesh = mesh;
        var mr = GetComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        void Add(Vector3 p, Color32 col) { v.Add(local.MultiplyPoint3x4(p)); c.Add(col); }
    }

    /// Vertex colours are not converted by Unity: the project works in linear space.
    static Color32 Paint(Color c, float move)
    {
        c = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
        c.a = move;
        return c;
    }

    static bool Blocked(BlockoutWalls[] walls, float x, float z)
    {
        foreach (var w in walls)
        {
            if (w == null) continue;
            Vector2 o = w.Origin;
            for (int i = 0; i < 4; i++)
            {
                float ox = i % 2 == 0 ? 0.35f : -0.35f, oz = i < 2 ? 0.35f : -0.35f;
                if (w.Cell(Mathf.FloorToInt((x + ox - o.x) / w.cellSize), Mathf.FloorToInt((z + oz - o.y) / w.cellSize))) return true;
            }
        }
        return false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = tip;
        const int n = 40;
        Vector3 prev = transform.position + Vector3.right * radius;
        for (int i = 1; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
