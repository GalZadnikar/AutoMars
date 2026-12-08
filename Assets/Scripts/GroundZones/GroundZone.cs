using System;
using System.Collections.Generic;
using UnityEngine;

/// Base for local ground shapes (CraterZone, HeightZone). LowPolyGround adds every active zone
/// into its mesh + collider when it builds. Move / rotate the object to move the zone;
/// the open side points along the object's blue arrow (+Z).
[ExecuteAlways]
public abstract class GroundZone : MonoBehaviour
{
    /// A zone changed in the editor: LowPolyGround rebuilds.
    public static event Action Changed;
    public static void NotifyChanged() => Changed?.Invoke();

    [Header("Open side (points along the object's blue arrow)")]
    [Tooltip("Width of the open side in degrees. 0 = closed all round.")]
    [Range(0f, 270f)] public float openWidth = 0f;
    [Tooltip("Length of the ramp on the open side (m). Long = gentle walk out.")]
    public float rampLength = 8f;

    [Header("Walls")]
    [Tooltip("On = the steep walls of this zone are covered with big blocks with light tops (only when the ground has Cliff Blocks on). Off = the natural folded wall, like before")]
    public bool blockWalls = true;

    [Header("Look")]
    [Tooltip("0..1: level the ground inside, so the floor / top is flat at a known height")]
    [Range(0f, 1f)] public float flatten = 0f;
    [Tooltip("How far the outline wobbles in and out (m)")]
    public float wobble = 1f;
    [Tooltip("Size of the wobbles: smaller = longer, lazier curves")]
    public float wobbleScale = 0.15f;
    public int seed = 0;

    /// Height added to the ground at a world point, and how much of the inside to level there (0..1).
    public abstract float Offset(float wx, float wz, out float level);

    /// Furthest distance from the object that can be affected (m), for a quick skip.
    public abstract float Reach { get; }

    /// Worst slope of the wall (degrees), shown in the inspector. Above 45 the player can't walk up.
    public abstract float MaxSlope { get; }

    protected virtual void OnEnable() => NotifyChanged();
    protected virtual void OnDisable() => NotifyChanged();
    protected virtual void OnValidate() => NotifyChanged();

    void Update()
    {
        if (!Application.isPlaying && transform.hasChanged)
        {
            transform.hasChanged = false;
            NotifyChanged();
        }
    }

    // ---------------------------------------------------------------- helpers

    protected Vector2 ToLocal(float wx, float wz)
    {
        Vector3 d = Quaternion.Euler(0f, -transform.eulerAngles.y, 0f) * (new Vector3(wx, 0f, wz) - transform.position);
        return new Vector2(d.x, d.z);
    }

    protected float WobbleAt(float wx, float wz) => wobble <= 0f ? 0f :
        (Mathf.PerlinNoise(wx * wobbleScale + seed * 13.7f + 100f, wz * wobbleScale + seed * 7.3f + 100f) - 0.5f) * 2f * wobble;

    /// 1 in the middle of the open side, 0 outside it (soft over the outer quarter of its width).
    protected float Open(Vector2 local)
    {
        if (openWidth <= 0f || local.sqrMagnitude < 1e-4f) return 0f;
        float ang = Mathf.Abs(Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg);   // 0 = straight ahead (+Z)
        float half = openWidth * 0.5f, soft = Mathf.Max(5f, half * 0.5f);
        return 1f - Smooth(Mathf.Clamp01((ang - (half - soft)) / soft));
    }

    protected static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    /// Steepest point of a smoothstep rise of 'h' metres over 'w' metres.
    protected static float SlopeDeg(float h, float w) => Mathf.Atan(1.5f * Mathf.Abs(h) / Mathf.Max(0.05f, w)) * Mathf.Rad2Deg;
}
