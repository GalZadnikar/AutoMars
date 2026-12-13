using System.Collections.Generic;
using UnityEngine;

/// Dents the LowPolyGround mesh at the crash: a crater where the ship hits and a trench with raised edges
/// along the skid. Mobile friendly: only the vertices near the crash are touched, normals are recomputed only
/// for their triangles (the ground is flat shaded, every triangle has its own 3 vertices), and the collider is
/// rebuilt once (Bake), during the crash shake. Nothing is regenerated.
[System.Serializable]
public class CrashGround
{
    [Tooltip("Crater at the first impact: radius (m)")]
    public float craterRadius = 3.2f;
    [Tooltip("How deep the crater is in the middle (m)")]
    public float craterDepth = 1.0f;
    [Tooltip("Height of the pushed-up ring around the crater (m)")]
    public float craterRim = 0.4f;
    [Tooltip("Width of the crater rim (m). Wider = softer, easier to walk over")]
    public float craterRimWidth = 1.6f;
    [Tooltip("Half width of the trench along the skid (m)")]
    public float trenchHalfWidth = 1.6f;
    [Tooltip("Depth of the trench (m); it gets shallower towards the resting ship")]
    public float trenchDepth = 0.55f;
    [Tooltip("Height of the dirt walls pushed up on both sides of the trench (m)")]
    public float bermHeight = 0.35f;
    [Tooltip("Width of the trench walls (m). Wider = softer, easier to walk over")]
    public float bermWidth = 1.5f;
    [Tooltip("Part of the skid the trench covers (it fades out before the resting ship)")]
    [Range(0.2f, 1f)] public float trenchLength = 0.8f;

    Mesh mesh;
    MeshCollider collider;
    MeshChunks chunks;      // the ground is drawn in pieces: the ones at the crash take the moved vertices
    Bounds dent;
    Transform tr;
    Vector3[] verts, normals;
    readonly List<int> idx = new List<int>();           // touched vertices
    readonly List<Vector3> orig = new List<Vector3>();   // their original local positions
    readonly List<float> craterOff = new List<float>(), trenchOff = new List<float>(), along = new List<float>();
    readonly List<int> tris = new List<int>();          // first vertex of every touched triangle
    Vector3 touch, dir, side;
    float length;

    public bool Ready => mesh != null;

    /// Finds the touched vertices. touch = ground point of the first hit, dir = skid direction (flat), length = skid length.
    public bool Begin(Vector3 touchPoint, Vector3 skidDir, float skidLength)
    {
        var ground = Object.FindFirstObjectByType<LowPolyGround>();
        if (ground == null) return false;
        var mf = ground.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return false;
        mesh = mf.sharedMesh;
        collider = ground.GetComponent<MeshCollider>();
        chunks = ground.GetComponent<MeshChunks>();
        dent = new Bounds(touchPoint, Vector3.zero);
        tr = ground.transform;
        touch = touchPoint; dir = skidDir.normalized; side = Vector3.Cross(Vector3.up, dir); length = Mathf.Max(0.5f, skidLength);

        verts = mesh.vertices;
        normals = mesh.normals;
        var triSet = new HashSet<int>();
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 w = tr.TransformPoint(verts[i]);
            Parts(w.x, w.z, out float c, out float t, out float a);
            if (Mathf.Abs(c) + Mathf.Abs(t) < 0.004f) continue;
            idx.Add(i); orig.Add(verts[i]);
            dent.Encapsulate(w);
            craterOff.Add(c); trenchOff.Add(t); along.Add(a);
            triSet.Add(i / 3 * 3);
        }
        tris.AddRange(triSet);
        return true;
    }

    void Parts(float x, float z, out float crater, out float trench, out float along01)
    {
        float rx = x - touch.x, rz = z - touch.z;
        float r = Mathf.Sqrt(rx * rx + rz * rz);
        crater = 0f;
        if (r < craterRadius + craterRimWidth * 2f)
        {
            float rim = (r - craterRadius) / Mathf.Max(0.2f, craterRimWidth * 0.5f);
            crater = -craterDepth * (1f - Smooth(r / craterRadius)) + craterRim * Mathf.Exp(-rim * rim);
        }
        float s = rx * dir.x + rz * dir.z, l = Mathf.Abs(rx * side.x + rz * side.z);
        along01 = s / length;
        trench = 0f;
        float L = length * trenchLength;
        if (s > -1f && s < L && l < trenchHalfWidth + bermWidth * 2f)
        {
            // starts at the crater rim (inside the crater the two shapes would add up to a wall too steep to walk)
            float fadeIn = Smooth((r - craterRadius * 0.8f) / Mathf.Max(0.5f, craterRimWidth));
            float fadeOut = 1f - Smooth((s - L * 0.4f) / (L * 0.6f));
            float berm = (l - trenchHalfWidth - bermWidth * 0.35f) / Mathf.Max(0.2f, bermWidth * 0.5f);
            trench = (-trenchDepth * (1f - Smooth(l / trenchHalfWidth)) + bermHeight * Mathf.Exp(-berm * berm)) * fadeIn * fadeOut;
        }
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    /// Height change at a world point once everything is dug (for things placed before Bake).
    public float FinalOffset(float x, float z)
    {
        Parts(x, z, out float c, out float t, out _);
        return c + t;
    }

    /// Digs the crater and the trench up to 'upTo' (0..1 along the skid). Updates the mesh, not the collider.
    public void Apply(float upTo)
    {
        if (mesh == null) return;
        Vector3 up = tr.InverseTransformVector(Vector3.up);
        for (int k = 0; k < idx.Count; k++)
        {
            float m = upTo >= 1f ? 1f : Mathf.Clamp01((upTo - along[k]) / 0.12f + 1f);
            verts[idx[k]] = orig[k] + up * (craterOff[k] + trenchOff[k] * m);
        }
        foreach (int t in tris)
        {
            Vector3 a = verts[t], b = verts[t + 1], c = verts[t + 2];
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            normals[t] = normals[t + 1] = normals[t + 2] = n;
        }
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.RecalculateBounds();
        if (chunks != null) chunks.Refresh(dent, verts, normals);
    }

    /// Rebuilds the ground collider once, so walking and GroundUtil.Height see the dent.
    public void Bake()
    {
        if (mesh == null) return;
        if (collider != null) { collider.sharedMesh = null; collider.sharedMesh = mesh; }
        GroundUtil.MarkChanged();
    }
}
