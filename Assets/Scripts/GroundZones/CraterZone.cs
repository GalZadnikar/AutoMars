using UnityEngine;

/// A local crater: sunken floor, a wall up to a raised rim, the rim slopes back down outside.
/// Small and soft (wall = radius) = a shallow bowl, e.g. around a crash site.
/// Deep with a short wall = a cliff the player can't climb; give it an open side to walk out.
public class CraterZone : GroundZone
{
    [Header("Crater")]
    [Tooltip("Distance from the centre to the top of the rim (m)")]
    public float radius = 6f;
    [Tooltip("How far the floor sinks below the ground around it (m)")]
    public float depth = 1f;
    [Tooltip("How high the rim rises above the ground around it (m)")]
    public float rimHeight = 0.5f;
    [Tooltip("Width of the inner wall, floor to rim top (m). Small = steep cliff, = radius = round bowl.")]
    public float wall = 4f;
    [Tooltip("Width of the outer slope, rim top down to the ground (m)")]
    public float rimWidth = 3f;

    public override float Reach => radius + Mathf.Max(rimWidth, openWidth > 0f ? rampLength : 0f) + Mathf.Abs(wobble) + 0.5f;
    public override float MaxSlope => SlopeDeg(depth + rimHeight, Mathf.Min(wall, radius));

    public override float Offset(float wx, float wz, out float level)
    {
        level = 0f;
        Vector2 p = ToLocal(wx, wz);
        float r = p.magnitude + WobbleAt(wx, wz);
        if (r > Reach) return 0f;

        float w = Mathf.Clamp(wall, 0.1f, radius);
        float inner = radius - w;

        // closed side: floor -> wall -> rim top -> outer slope -> ground
        float closed;
        if (r <= inner) closed = -depth;
        else if (r <= radius) closed = Mathf.Lerp(-depth, rimHeight, Smooth((r - inner) / w));
        else closed = rimHeight * (1f - Smooth((r - radius) / Mathf.Max(0.1f, rimWidth)));

        // open side: no rim, the floor ramps up to the ground
        float open = -depth * (1f - Smooth((r - inner) / Mathf.Max(0.5f, rampLength)));

        level = 1f - Smooth((r - inner) / Mathf.Max(0.5f, w * 0.5f));   // only the floor is levelled
        return Mathf.Lerp(closed, open, Open(p));
    }
}
