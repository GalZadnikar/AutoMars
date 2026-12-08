using System.Collections.Generic;
using UnityEngine;

/// Raises (plateau) or lowers (pit) an area of the ground by a set height.
/// A short edge with a big height = a cliff the player can't climb; give it an open side for a ramp.
/// Flatten 1 = the area is level at (ground height at the object) + height.
public class HeightZone : GroundZone
{
    public enum Shape { Circle, Box, Polygon, Path }

    [Header("Area")]
    public Shape shape = Shape.Circle;
    [Tooltip("Height of the area above the ground around it (m). Negative = a pit.")]
    public float height = 3f;
    [Tooltip("Width of the slope at the border (m). Small = steep cliff.")]
    public float edge = 1.5f;

    [Header("Shape")]
    public float radius = 8f;
    public Vector2 boxSize = new Vector2(12f, 8f);
    public float boxCornerRadius = 2f;
    [Tooltip("Path shape: width of the strip along the points (m), e.g. a riverbed or a ridge")]
    public float pathWidth = 6f;
    [Tooltip("Polygon / Path points, relative to this object (drag them in the Scene view)")]
    public List<Vector3> points = new List<Vector3> { new Vector3(-6f, 0f, -4f), new Vector3(-5f, 0f, 5f), new Vector3(6f, 0f, 4f), new Vector3(5f, 0f, -5f) };

    public override float MaxSlope => SlopeDeg(height, edge);

    public override float Reach
    {
        get
        {
            float r;
            switch (shape)
            {
                case Shape.Circle: r = radius; break;
                case Shape.Box: r = boxSize.magnitude * 0.5f; break;
                default: r = 0f; foreach (var pt in points) r = Mathf.Max(r, new Vector2(pt.x, pt.z).magnitude); if (shape == Shape.Path) r += pathWidth * 0.5f; break;
            }
            return r + Mathf.Max(edge, openWidth > 0f ? rampLength : 0f) + Mathf.Abs(wobble) + 0.5f;
        }
    }

    /// Distance to the border (m): negative inside, positive outside.
    public float SignedDistance(Vector2 p)
    {
        switch (shape)
        {
            case Shape.Circle: return p.magnitude - radius;
            case Shape.Box:
            {
                float r = Mathf.Clamp(boxCornerRadius, 0f, Mathf.Min(boxSize.x, boxSize.y) * 0.5f);
                Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - (boxSize * 0.5f - Vector2.one * r);
                return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
            }
            case Shape.Path:
            {
                int n = points.Count;
                if (n == 0) return float.MaxValue;
                float d = n == 1 ? (p - new Vector2(points[0].x, points[0].z)).magnitude : float.MaxValue;
                for (int i = 0; i + 1 < n; i++)
                {
                    Vector2 a = new Vector2(points[i].x, points[i].z), b = new Vector2(points[i + 1].x, points[i + 1].z);
                    Vector2 ab = b - a;
                    float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                    d = Mathf.Min(d, (p - (a + ab * t)).magnitude);
                }
                return d - pathWidth * 0.5f;
            }
            default:
            {
                int n = points.Count;
                if (n < 3) return float.MaxValue;
                float d = float.MaxValue; bool inside = false;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    Vector2 a = new Vector2(points[i].x, points[i].z), b = new Vector2(points[j].x, points[j].z);
                    Vector2 ab = b - a;
                    float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                    d = Mathf.Min(d, (p - (a + ab * t)).magnitude);
                    if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                }
                return inside ? -d : d;
            }
        }
    }

    public override float Offset(float wx, float wz, out float level)
    {
        level = 0f;
        Vector2 p = ToLocal(wx, wz);
        if (p.sqrMagnitude > Reach * Reach) return 0f;
        float sd = SignedDistance(p) + WobbleAt(wx, wz);

        // the slope sits just inside the border, so the outline is where the cliff meets the ground
        float e = Mathf.Max(0.1f, Mathf.Lerp(edge, rampLength, Open(p)));
        float inside = 1f - Smooth((sd + e) / e);
        level = inside;
        return height * inside;
    }
}
