using System.Collections.Generic;
using UnityEngine;

/// SAND HOLE - a circle with no sand in it. Put it on (or half on) a Sand Field: where the circle is, the field
/// has no sand, so a rock, a chest, a building or a path can stand in the middle of the sand.
/// Move it or change the radius in the editor and the sand follows. Several holes can overlap.
/// It only shapes the sand when the field is built (in the editor and at the start of the game), not while playing.
[ExecuteAlways]
[DefaultExecutionOrder(-50)]
public class SandHole : MonoBehaviour
{
    public static readonly List<SandHole> All = new List<SandHole>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    [Tooltip("No sand inside this circle (m)")]
    public float radius = 2.5f;
    [Tooltip("The sand comes back to full height over this distance outside the circle (m)")]
    public float softEdge = 0.6f;

    Vector3 builtPos;
    float builtRadius = -1f, builtSoft = -1f;
    double nextRefresh;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); Refresh(); }
    void OnDisable() { All.Remove(this); Refresh(); }
    void Start() { if (Application.isPlaying) Refresh(); }

    /// How much of the sand is left at a world point (0 = inside a hole, 1 = untouched).
    public static float Keep(float wx, float wz)
    {
        float k = 1f;
        for (int i = 0; i < All.Count; i++)
        {
            var h = All[i];
            if (h == null) continue;
            Vector3 p = h.transform.position;
            float d = Mathf.Sqrt((wx - p.x) * (wx - p.x) + (wz - p.z) * (wz - p.z));
            k = Mathf.Min(k, Mathf.Clamp01((d - h.radius) / Mathf.Max(0.01f, h.softEdge)));
            if (k <= 0f) return 0f;
        }
        return k;
    }

#if UNITY_EDITOR
    void OnValidate() { nextRefresh = 0; }

    void Update()
    {
        if (Application.isPlaying) return;
        if (transform.position == builtPos && radius == builtRadius && softEdge == builtSoft) return;
        // dragging: rebuild the sand a few times a second, not every frame
        if (UnityEditor.EditorApplication.timeSinceStartup < nextRefresh) return;
        nextRefresh = UnityEditor.EditorApplication.timeSinceStartup + 0.12;
        Refresh();
    }
#endif

    /// Rebuilds the sand fields this circle touches (now and where it was before).
    public void Refresh()
    {
        Vector3 was = builtPos; float wasR = builtRadius;
        builtPos = transform.position; builtRadius = radius; builtSoft = softEdge;
        var fields = new List<SandField>(SandField.All);
        foreach (var f in fields)
        {
            if (f == null || !f.isActiveAndEnabled) continue;
            if (Application.isPlaying && f.Progress > 0.0001f) continue;   // already dug into: leave it alone
            float reach = f.size.magnitude * 0.5f + softEdge + 1f;
            bool near = Flat(f.transform.position, builtPos) < reach + radius || (wasR >= 0f && Flat(f.transform.position, was) < reach + wasR);
            if (near) f.Build();
        }
    }

    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.9f);
        Circle(radius);
        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.35f);
        Circle(radius + softEdge);
    }

    void Circle(float r)
    {
        const int n = 40;
        Vector3 c = transform.position + Vector3.up * 0.3f;
        Vector3 prev = c + Vector3.right * r;
        for (int i = 1; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 p = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
