using System.Collections.Generic;
using UnityEngine;

/// Samples the LowPolyGround height, ignoring everything else in the scene.
/// Several grounds can be loaded at once (the surface + a cave scene far away, see CaveTrip):
/// a query uses the one under the point.
public static class GroundUtil
{
    static readonly List<Collider> grounds = new List<Collider>();
    static bool dirty = true;

    /// Bumps when the ground mesh changes (building leveling) so height caches can reset.
    public static int Version { get; private set; }
    public static void MarkChanged() => Version++;

    /// A ground was enabled / disabled / loaded (LowPolyGround calls this): look them up again.
    public static void Refresh() { dirty = true; Version++; }

    static List<Collider> Grounds
    {
        get
        {
            if (!dirty)
                for (int i = 0; i < grounds.Count; i++)
                    if (grounds[i] == null) { dirty = true; break; }
            if (dirty)
            {
                dirty = false;
                grounds.Clear();
                foreach (var g in Object.FindObjectsByType<LowPolyGround>(FindObjectsSortMode.None))
                {
                    var c = g.GetComponent<Collider>();
                    if (c != null) grounds.Add(c);
                }
            }
            return grounds;
        }
    }

    public static float Height(Vector3 p, float fallback)
    {
        var list = Grounds;
        var ray = new Ray(new Vector3(p.x, 200f, p.z), Vector3.down);
        for (int i = 0; i < list.Count; i++)
        {
            var g = list[i];
            if (g != null && g.enabled && g.Raycast(ray, out var hit, 400f)) return hit.point.y;
        }
        return fallback;
    }

    /// Where a ray (e.g. from the camera through the screen) hits the ground.
    public static bool Raycast(Ray ray, out Vector3 point)
    {
        var list = Grounds;
        float best = float.MaxValue;
        point = default;
        for (int i = 0; i < list.Count; i++)
        {
            var g = list[i];
            if (g != null && g.enabled && g.Raycast(ray, out var hit, 2000f) && hit.distance < best) { best = hit.distance; point = hit.point; }
        }
        if (best < float.MaxValue) return true;
        var plane = new Plane(Vector3.up, Vector3.zero);   // flat fallback
        if (plane.Raycast(ray, out float d)) { point = ray.GetPoint(d); return true; }
        return false;
    }
}
