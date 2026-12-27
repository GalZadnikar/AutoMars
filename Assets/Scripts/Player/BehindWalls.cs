using System.Collections.Generic;
using UnityEngine;

/// Shows the player as a soft shape when a cliff, a tree or a roof stands between him and the camera.
/// It draws his body a second time with the shader AutoMars/Behind Walls (material Resources/World/Behind Walls), only
/// where he is hidden. ToolProgress puts it on the player by itself; it also works on any other figure.
public class BehindWalls : MonoBehaviour
{
    [Tooltip("On = only the body (the skinned mesh). Off = every part, for figures made of single meshes")]
    public bool bodyOnly = true;
    [Tooltip("Parts with these words in their name are left out (tools, effects)")]
    public string[] skip = { "Sand Bag", "Marker", "Glow", "Trail", "Ring" };
    readonly List<GameObject> made = new List<GameObject>();

    void Start()
    {
        var mat = Resources.Load<Material>("World/Behind Walls");
        if (mat == null) return;
        foreach (var r in GetComponentsInChildren<Renderer>(false))
        {
            if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
            if ((bodyOnly && !(r is SkinnedMeshRenderer)) || Skipped(r.transform)) continue;
            var go = new GameObject("Behind Walls") { layer = r.gameObject.layer };
            go.transform.SetParent(r.transform, false);
            Renderer copy = null;
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer s)
            {
                mesh = s.sharedMesh;
                var c = go.AddComponent<SkinnedMeshRenderer>();
                c.sharedMesh = mesh; c.bones = s.bones; c.rootBone = s.rootBone; c.localBounds = s.localBounds;
                copy = c;
            }
            else
            {
                var f = r.GetComponent<MeshFilter>();
                mesh = f != null ? f.sharedMesh : null;
                if (mesh == null || r.GetComponent<TMPro.TextMeshPro>() != null) { Destroy(go); continue; }
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                copy = go.AddComponent<MeshRenderer>();
            }
            if (mesh == null) { Destroy(go); continue; }
            var mats = new Material[mesh.subMeshCount];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            copy.sharedMaterials = mats;
            copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            copy.receiveShadows = false;
            copy.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            copy.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            made.Add(go);
        }
    }

    bool Skipped(Transform t)
    {
        for (; t != null && t != transform; t = t.parent)
            foreach (var w in skip) if (t.name.Contains(w)) return true;
        return false;
    }

    void OnDestroy() { foreach (var g in made) if (g != null) Destroy(g); }
}
