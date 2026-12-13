using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// MESH CHUNKS - draws one big mesh (the ground, the rock walls) as a grid of smaller pieces, so the camera and
/// the shadow pass only draw the pieces they can see. A phone then draws a few thousand vertices of ground per
/// frame instead of all of it.
/// The big mesh itself stays on this object: the collider, GroundUtil and everything that reads or edits the
/// ground keep using it. Only its MeshRenderer is switched off; the pieces are drawn instead, with its materials.
/// The pieces are made again whenever the big mesh is rebuilt (LowPolyGround.Build and BlockoutWalls.Rebuild call
/// Rebuild() here). Code that only MOVES vertices of the big mesh calls Refresh(...) or RefreshAll().
/// Remove this component to go back to drawing the single mesh.
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class MeshChunks : MonoBehaviour
{
    [Tooltip("Size of one piece (m). Smaller = less is drawn off screen, but more draw calls")]
    public float chunkSize = 20f;
    [Tooltip("Off = the pieces receive shadows but cast none (right for flat ground: the whole ground then stays out of the shadow pass)")]
    public bool castShadows = true;

    class Chunk { public Mesh mesh; public int[] src; public MeshRenderer renderer; }
    class Build { public readonly List<int> src = new List<int>(); public List<int>[] tris; }

    readonly List<Chunk> chunks = new List<Chunk>();
    readonly List<Material> matsNow = new List<Material>(), matsSet = new List<Material>();
    Transform holder;
    Mesh builtFrom;
    int builtVerts;

    public int ChunkCount => chunks.Count;

    void OnEnable() { Rebuild(); }

    void OnDisable()
    {
        Clear();
        var r = GetComponent<MeshRenderer>();
        if (r != null) r.enabled = true;
    }

    void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) Rebuild(); };
#endif
    }

    void Clear()
    {
        for (int i = 0; i < chunks.Count; i++) if (chunks[i].mesh != null) Kill(chunks[i].mesh);
        chunks.Clear();
        if (holder != null) Kill(holder.gameObject);
        holder = null;
        // pieces left over from before a script reload
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i);
            if (c.name == HolderName) Kill(c.gameObject);
        }
        builtFrom = null; builtVerts = 0;
    }

    const string HolderName = "Chunks (drawn instead of the big mesh)";

    static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    /// Cuts the big mesh into pieces again. Call after the big mesh got new triangles.
    public void Rebuild()
    {
        Clear();
        var mf = GetComponent<MeshFilter>(); var mr = GetComponent<MeshRenderer>();
        var mesh = mf != null ? mf.sharedMesh : null;
        if (!isActiveAndEnabled || mr == null || mesh == null || mesh.vertexCount == 0 || !mesh.isReadable)
        {
            if (mr != null) mr.enabled = true;
            return;
        }

        float cs = Mathf.Max(4f, chunkSize);
        var verts = mesh.vertices; var norms = mesh.normals; var uvs = mesh.uv; var cols = mesh.colors32;
        bool hasN = norms != null && norms.Length == verts.Length;
        bool hasUV = uvs != null && uvs.Length == verts.Length;
        bool hasC = cols != null && cols.Length == verts.Length;
        int subs = mesh.subMeshCount;

        var map = new Dictionary<long, Build>();
        var owner = new long[verts.Length]; var slot = new int[verts.Length];
        for (int i = 0; i < owner.Length; i++) owner[i] = long.MinValue;
        for (int s = 0; s < subs; s++)
        {
            var t = mesh.GetTriangles(s);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = verts[t[i]], b = verts[t[i + 1]], c = verts[t[i + 2]];
                int kx = Mathf.FloorToInt((a.x + b.x + c.x) / 3f / cs), kz = Mathf.FloorToInt((a.z + b.z + c.z) / 3f / cs);
                long key = ((long)kx << 32) ^ (uint)kz;
                if (!map.TryGetValue(key, out var bd))
                {
                    bd = new Build { tris = new List<int>[subs] };
                    for (int k = 0; k < subs; k++) bd.tris[k] = new List<int>();
                    map[key] = bd;
                }
                for (int k = 0; k < 3; k++)
                {
                    int vi = t[i + k];
                    if (owner[vi] != key) { owner[vi] = key; slot[vi] = bd.src.Count; bd.src.Add(vi); }
                    bd.tris[s].Add(slot[vi]);
                }
            }
        }

        var hgo = new GameObject(HolderName) { hideFlags = HideFlags.DontSave };
        holder = hgo.transform; holder.SetParent(transform, false);
        mr.GetSharedMaterials(matsSet);
        var mats = matsSet.ToArray();
        foreach (var kv in map)
        {
            var bd = kv.Value; int n = bd.src.Count;
            var v = new Vector3[n];
            for (int i = 0; i < n; i++) v[i] = verts[bd.src[i]];
            var m = new Mesh { name = "Chunk", hideFlags = HideFlags.DontSave, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v);
            if (hasN) { var a = new Vector3[n]; for (int i = 0; i < n; i++) a[i] = norms[bd.src[i]]; m.SetNormals(a); }
            if (hasUV) { var a = new Vector2[n]; for (int i = 0; i < n; i++) a[i] = uvs[bd.src[i]]; m.SetUVs(0, a); }
            if (hasC) { var a = new Color32[n]; for (int i = 0; i < n; i++) a[i] = cols[bd.src[i]]; m.SetColors(a); }
            m.subMeshCount = subs;
            for (int s = 0; s < subs; s++) m.SetTriangles(bd.tris[s], s, false);
            m.RecalculateBounds();

            var go = new GameObject("Chunk") { hideFlags = HideFlags.DontSave, layer = gameObject.layer };
            go.transform.SetParent(holder, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = castShadows ? mr.shadowCastingMode : ShadowCastingMode.Off;
            r.receiveShadows = mr.receiveShadows;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = mr.reflectionProbeUsage;
            chunks.Add(new Chunk { mesh = m, src = bd.src.ToArray(), renderer = r });
        }
        builtFrom = mesh; builtVerts = verts.Length;
        mr.enabled = false;
    }

    /// The big mesh's vertices were moved (same triangles): copies them into every piece.
    public void RefreshAll()
    {
        var mesh = Source();
        if (mesh == null) return;
        Refresh(new Bounds(Vector3.zero, Vector3.one * 1e6f), mesh.vertices, mesh.normals);
    }

    /// Same, but only the pieces that touch 'world', from arrays the caller already holds (no reading back).
    public void Refresh(Bounds world, Vector3[] verts, Vector3[] normals)
    {
        var mesh = Source();
        if (mesh == null || verts == null) return;
        if (verts.Length != builtVerts) { Rebuild(); return; }
        bool hasN = normals != null && normals.Length == verts.Length;
        world.Expand(1f);
        for (int c = 0; c < chunks.Count; c++)
        {
            var ch = chunks[c];
            if (ch.renderer == null || !ch.renderer.bounds.Intersects(world)) continue;
            int n = ch.src.Length;
            var v = new Vector3[n];
            for (int i = 0; i < n; i++) v[i] = verts[ch.src[i]];
            ch.mesh.SetVertices(v);
            if (hasN) { for (int i = 0; i < n; i++) v[i] = normals[ch.src[i]]; ch.mesh.SetNormals(v); }
            ch.mesh.RecalculateBounds();
        }
    }

    Mesh Source()
    {
        var mf = GetComponent<MeshFilter>();
        var mesh = mf != null ? mf.sharedMesh : null;
        if (mesh == null || chunks.Count == 0) return null;
        if (mesh != builtFrom) { Rebuild(); return null; }
        return mesh;
    }

    void LateUpdate()
    {
        // the big mesh's materials can be swapped (BiomeMap does): the pieces follow. No allocations.
        if (chunks.Count == 0) return;
        var mr = GetComponent<MeshRenderer>();
        if (mr.enabled) mr.enabled = false;
        mr.GetSharedMaterials(matsNow);
        bool same = matsNow.Count == matsSet.Count;
        for (int i = 0; same && i < matsNow.Count; i++) same = matsNow[i] == matsSet[i];
        if (same) return;
        matsSet.Clear(); matsSet.AddRange(matsNow);
        var mats = matsSet.ToArray();
        for (int c = 0; c < chunks.Count; c++) if (chunks[c].renderer != null) chunks[c].renderer.sharedMaterials = mats;
    }
}
