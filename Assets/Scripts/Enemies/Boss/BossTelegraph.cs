using System.Collections.Generic;
using UnityEngine;

/// Ground marker of a boss attack. It shows WHERE it will hurt (a faint area with a bright edge) and WHEN (the fill
/// grows, and the attack lands the moment it is full). Shapes:
///   Disc   - everything within a radius;
///   Ring   - between two radii (the middle is safe);
///   Cone   - in front, a slice of a circle;
///   Lane   - a straight strip in front (the charge);
///   Puddle - an acid puddle that stays for a while (no fill).
/// The owner moves it (Place), sets Progress every frame and calls Hit() (a bright flash, then it fades) or Cancel().
/// A marker whose owner is destroyed fades out by itself.
public class BossTelegraph : MonoBehaviour
{
    public enum Shape { Disc, Ring, Cone, Lane, Puddle }

    static readonly List<BossTelegraph> live = new List<BossTelegraph>();
    static Material mat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live.Clear(); mat = null; }

    const float Edge = 0.14f;
    const int Segments = 56;
    const float FlashTime = 0.1f;

    public Shape shape;
    public Color color = new Color(1f, 0.28f, 0.12f);
    /// 0..1: how full it is; the attack lands at 1.
    [Range(0f, 1f)] public float progress;

    Object owner;
    bool hasOwner;
    float a, b;   // Disc / Puddle: radius, - | Ring: inner, outer | Cone: range, arc (deg) | Lane: length, width
    MeshFilter areaF, edgeF, fillF;
    float age, endT = -1f, endTime = 1f, builtFill = -1f;
    bool flashing;
    readonly Color32[] lastTint = new Color32[3];
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<int> tris = new List<int>();
    readonly List<Color32> cols = new List<Color32>();

    public static int LiveCount => live.Count;

    public static BossTelegraph Disc(Object owner, Vector3 centre, float radius, Color c) => Make(owner, Shape.Disc, centre, Vector3.forward, radius, 0f, c);
    public static BossTelegraph Ring(Object owner, Vector3 centre, float inner, float outer, Color c) => Make(owner, Shape.Ring, centre, Vector3.forward, inner, outer, c);
    public static BossTelegraph Cone(Object owner, Vector3 apex, Vector3 dir, float range, float arcDegrees, Color c) => Make(owner, Shape.Cone, apex, dir, range, arcDegrees, c);
    public static BossTelegraph Lane(Object owner, Vector3 start, Vector3 dir, float length, float width, Color c) => Make(owner, Shape.Lane, start, dir, length, width, c);
    public static BossTelegraph Puddle(Object owner, Vector3 centre, float radius, Color c) => Make(owner, Shape.Puddle, centre, Vector3.forward, radius, 0f, c);

    static BossTelegraph Make(Object owner, Shape s, Vector3 pos, Vector3 dir, float a, float b, Color c)
    {
        var go = new GameObject("Boss Marker (" + s + ")");
        var t = go.AddComponent<BossTelegraph>();
        t.owner = owner;
        t.hasOwner = owner != null;
        t.shape = s;
        t.a = a;
        t.b = b;
        t.color = c;
        t.areaF = t.Part("Area", 0f);
        t.fillF = t.Part("Fill", 0.008f);
        t.edgeF = t.Part("Edge", 0.016f);
        t.BuildStatic();
        t.Place(pos, dir);
        live.Add(t);
        t.Tint(true);
        return t;
    }

    /// Does this spot lie in a danger marker (or nearer to one than `margin`)? `away` = the shortest way out of it.
    /// seen = only markers that have been there for this share of their time already (0.2 = somebody needs a moment to react).
    public static bool Danger(Vector3 p, float margin, out Vector3 away, float seen = 0f)
    {
        away = Vector3.zero;
        for (int i = 0; i < live.Count; i++)
        {
            var t = live[i];
            if (t == null || t.endT >= 0f || (t.shape != Shape.Puddle && t.progress < seen)) continue;
            Vector3 d = p - t.transform.position; d.y = 0f;
            float r = d.magnitude;
            Vector3 n = r > 0.05f ? d / r : t.transform.right;
            switch (t.shape)
            {
                case Shape.Disc:
                case Shape.Puddle:
                    if (r > t.a + margin) continue;
                    away = n;
                    return true;
                case Shape.Ring:
                    if (r < t.a - margin || r > t.b + margin) continue;
                    away = r - t.a < t.b - r ? -n : n;
                    return true;
                case Shape.Cone:
                {
                    if (r > t.a + margin) continue;
                    float angle = Vector3.SignedAngle(t.transform.forward, n, Vector3.up), left = t.b * 0.5f - Mathf.Abs(angle);
                    if (left < -Mathf.Rad2Deg * margin / Mathf.Max(0.5f, r)) continue;
                    away = t.a - r < r * Mathf.Deg2Rad * left ? n : Vector3.Cross(Vector3.up, n) * (angle >= 0f ? 1f : -1f);
                    return true;
                }
                case Shape.Lane:
                {
                    float along = Vector3.Dot(d, t.transform.forward), across = Vector3.Dot(d, t.transform.right);
                    if (along < -margin || along > t.a + margin || Mathf.Abs(across) > t.b * 0.5f + margin) continue;
                    away = t.transform.right * (across >= 0f ? 1f : -1f);
                    return true;
                }
            }
        }
        return false;
    }

    /// Fades out every marker of this owner (it died, was reset or removed).
    public static void CancelAll(Object owner)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var t = live[i];
            if (t != null && ReferenceEquals(t.owner, owner)) t.Cancel();
        }
    }

    static Material Mat
    {
        get
        {
            if (mat == null)
            {
                mat = Resources.Load<Material>("BossFX/Boss Telegraph");
                if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
            }
            return mat;
        }
    }

    MeshFilter Part(string partName, float height)
    {
        var go = new GameObject(partName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * height;
        var mf = go.AddComponent<MeshFilter>();
        var mesh = new Mesh { name = "Boss Marker " + partName };
        mesh.MarkDynamic();
        mf.sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return mf;
    }

    /// Moves it to a spot on the ground, pointing along `dir` (Cone and Lane).
    public void Place(Vector3 pos, Vector3 dir)
    {
        pos.y = GroundUtil.Height(pos, pos.y) + 0.07f;
        transform.position = pos;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(dir);
    }

    /// Lane only: new length / width (the charge lane gets shorter near the arena edge).
    public void SetLane(float length, float width)
    {
        if (Mathf.Abs(length - a) < 0.2f && Mathf.Abs(width - b) < 0.05f) return;
        a = length;
        b = width;
        BuildStatic();
        builtFill = -1f;
    }

    /// The attack lands: a bright flash, then it fades out.
    public void Hit()
    {
        if (endT >= 0f && flashing) return;
        progress = 1f;
        BuildFill(1f);
        builtFill = 1f;
        flashing = true;
        endTime = endT = 0.35f;
    }

    /// Fades out quickly without a flash.
    public void Cancel()
    {
        if (endT >= 0f) return;
        endTime = endT = 0.15f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        if (endT < 0f && hasOwner && owner == null) Cancel();   // its boss is gone
        if (endT >= 0f)
        {
            endT -= dt;
            if (endT <= 0f) { Destroy(gameObject); return; }
        }
        if (shape != Shape.Puddle && Mathf.Abs(progress - builtFill) > 0.004f)
        {
            BuildFill(progress);
            builtFill = progress;
        }
        Tint(false);
    }

    void OnDestroy()
    {
        live.Remove(this);
        if (areaF != null) Destroy(areaF.sharedMesh);
        if (edgeF != null) Destroy(edgeF.sharedMesh);
        if (fillF != null) Destroy(fillF.sharedMesh);
    }

    // ------------------------------------------------------------------ colours

    void Tint(bool force)
    {
        float fadeIn = Mathf.Clamp01(age / 0.12f);
        float fade = endT >= 0f ? Mathf.Clamp01(endT / endTime) : 1f;
        float flash = flashing && endT >= 0f ? Mathf.Clamp01((endT - (endTime - FlashTime)) / FlashTime) : 0f;
        float k = fadeIn * fade;
        bool puddle = shape == Shape.Puddle;
        float pulse = puddle ? 0.85f + 0.15f * Mathf.Sin(age * 5f) : 1f;
        Paint(0, areaF, Color.Lerp(color, Color.white, flash * 0.5f), (puddle ? 0.42f * pulse : 0.16f + 0.5f * flash) * k, force);
        Paint(1, edgeF, Color.Lerp(color, Color.white, 0.25f + flash * 0.5f), (puddle ? 0.55f : 0.9f) * k, force);
        Paint(2, fillF, Color.Lerp(color, Color.white, flash * 0.6f), (0.34f + 0.14f * progress + 0.5f * flash) * k, force);
    }

    void Paint(int i, MeshFilter f, Color c, float alpha, bool force)
    {
        c.a = Mathf.Clamp01(alpha);
        Color32 c32 = c, l = lastTint[i];
        var m = f.sharedMesh;
        // a rebuilt mesh already has lastTint in it (Set), so nothing to do when the colour didn't change
        if (!force && c32.r == l.r && c32.g == l.g && c32.b == l.b && c32.a == l.a) return;
        lastTint[i] = c32;
        cols.Clear();
        for (int v = 0; v < m.vertexCount; v++) cols.Add(c32);
        m.SetColors(cols);
    }

    // ------------------------------------------------------------------ meshes

    void BuildStatic()
    {
        verts.Clear(); tris.Clear();
        switch (shape)
        {
            case Shape.Disc: case Shape.Puddle: Band(0f, a, -180f, 180f); break;
            case Shape.Ring: Band(a, b, -180f, 180f); break;
            case Shape.Cone: Band(0f, a, -b * 0.5f, b * 0.5f); break;
            case Shape.Lane: Rect(-b * 0.5f, b * 0.5f, 0f, a); break;
        }
        Set(areaF.sharedMesh, 0);

        verts.Clear(); tris.Clear();
        switch (shape)
        {
            case Shape.Disc: case Shape.Puddle: Band(a - Edge, a, -180f, 180f); break;
            case Shape.Ring: Band(a, a + Edge, -180f, 180f); Band(b - Edge, b, -180f, 180f); break;
            case Shape.Cone:
                Band(a - Edge, a, -b * 0.5f, b * 0.5f);
                Line(Vector3.zero, Dir(-b * 0.5f) * a);
                Line(Vector3.zero, Dir(b * 0.5f) * a);
                break;
            case Shape.Lane:
                float w = b * 0.5f;
                Rect(-w, -w + Edge, 0f, a);
                Rect(w - Edge, w, 0f, a);
                Rect(-w, w, a - Edge, a);
                break;
        }
        Set(edgeF.sharedMesh, 1);
    }

    void BuildFill(float p)
    {
        verts.Clear(); tris.Clear();
        p = Mathf.Clamp01(p);
        if (p > 0.001f)
        {
            switch (shape)
            {
                case Shape.Disc: Band(0f, a * p, -180f, 180f); break;
                case Shape.Ring: Band(Mathf.Lerp(b, a, p), b, -180f, 180f); break;   // grows inward from the outside
                case Shape.Cone: Band(0f, a * p, -b * 0.5f, b * 0.5f); break;
                case Shape.Lane: Rect(-b * 0.5f, b * 0.5f, 0f, a * p); break;
            }
        }
        Set(fillF.sharedMesh, 2);
    }

    void Set(Mesh m, int tint)
    {
        m.Clear();
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        cols.Clear();
        for (int i = 0; i < verts.Count; i++) cols.Add(lastTint[tint]);
        m.SetColors(cols);
        m.RecalculateBounds();
    }

    static Vector3 Dir(float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
    }

    void Band(float r0, float r1, float d0, float d1)
    {
        r0 = Mathf.Max(0f, r0);
        if (r1 <= r0) return;
        int seg = Mathf.Max(4, Mathf.CeilToInt(Segments * (d1 - d0) / 360f));
        int start = verts.Count;
        for (int i = 0; i <= seg; i++)
        {
            Vector3 d = Dir(Mathf.Lerp(d0, d1, i / (float)seg));
            verts.Add(d * r0);
            verts.Add(d * r1);
        }
        for (int i = 0; i < seg; i++)
        {
            int k = start + i * 2;
            tris.Add(k); tris.Add(k + 1); tris.Add(k + 3);
            tris.Add(k); tris.Add(k + 3); tris.Add(k + 2);
        }
    }

    void Rect(float x0, float x1, float z0, float z1)
    {
        if (z1 <= z0 || x1 <= x0) return;
        int k = verts.Count;
        verts.Add(new Vector3(x0, 0f, z0)); verts.Add(new Vector3(x0, 0f, z1));
        verts.Add(new Vector3(x1, 0f, z1)); verts.Add(new Vector3(x1, 0f, z0));
        tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
        tris.Add(k); tris.Add(k + 2); tris.Add(k + 3);
    }

    void Line(Vector3 p0, Vector3 p1)
    {
        Vector3 along = p1 - p0;
        if (along.sqrMagnitude < 0.0001f) return;
        Vector3 side = Vector3.Cross(Vector3.up, along.normalized) * (Edge * 0.5f);
        int k = verts.Count;
        verts.Add(p0 - side); verts.Add(p1 - side); verts.Add(p1 + side); verts.Add(p0 + side);
        tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
        tris.Add(k); tris.Add(k + 2); tris.Add(k + 3);
    }
}
