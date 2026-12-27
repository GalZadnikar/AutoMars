using System.Collections.Generic;
using UnityEngine;

/// Joins the parts of a small model made in code into one mesh per material, so it costs 2-3 draw calls instead of 15.
public static class MeshJoin
{
    /// All MeshRenderers under `root` (except the ones under `keep`) become one object per material; the parts are removed.
    /// Returns the meshes it made: whoever owns the model destroys them with it.
    public static List<Mesh> ByMaterial(Transform root, params Transform[] keep)
    {
        var made = new List<Mesh>();
        var groups = new Dictionary<Material, List<CombineInstance>>();
        var parts = new List<GameObject>();
        var toRoot = root.worldToLocalMatrix;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var f = r.GetComponent<MeshFilter>();
            if (f == null || f.sharedMesh == null || r.sharedMaterial == null || f.sharedMesh.subMeshCount != 1 || Kept(r.transform, root, keep)) continue;
            if (!groups.TryGetValue(r.sharedMaterial, out var list)) groups[r.sharedMaterial] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = f.sharedMesh, transform = toRoot * r.transform.localToWorldMatrix });
            parts.Add(r.gameObject);
        }
        foreach (var g in groups)
        {
            var m = new Mesh { name = root.name + " (" + g.Key.name + ")", hideFlags = HideFlags.DontSave };
            m.CombineMeshes(g.Value.ToArray(), true, true);
            var go = new GameObject(g.Key.name) { layer = root.gameObject.layer };
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = g.Key;
            made.Add(m);
        }
        foreach (var p in parts) Object.Destroy(p);
        return made;
    }

    static bool Kept(Transform t, Transform root, Transform[] keep)
    {
        if (keep == null) return false;
        for (; t != null && t != root; t = t.parent)
            foreach (var k in keep) if (k != null && t == k) return true;
        return false;
    }
}
