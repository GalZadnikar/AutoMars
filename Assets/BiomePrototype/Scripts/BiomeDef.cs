using UnityEngine;

/// BIOME PROTOTYPE - what one kind of ground looks like.
/// Create with: right-click in the Project window > Create > Biome Prototype > Biome.
/// Each triangle of the ground gets a random tone between Colour A and Colour B (low-poly patchwork).
[CreateAssetMenu(menuName = "Biome Prototype/Biome", fileName = "Biome")]
public class BiomeDef : ScriptableObject
{
    public Color groundA = new Color(0.8f, 0.52f, 0.33f);
    public Color groundB = new Color(0.76f, 0.48f, 0.3f);
    [Tooltip("Colour of the small rocks scattered on this ground")]
    public Color rock = new Color(0.55f, 0.34f, 0.21f);

    [Header("Cliff blocks (LowPolyGround > Cliff Blocks)")]
    [Tooltip("Sides of the cliff blocks in this biome: darker and stronger than the ground")]
    public Color cliffSide = new Color(0.66f, 0.40f, 0.33f);
    [Tooltip("Flat tops of the cliff blocks: lighter than the ground, so every cliff has a clear bright edge")]
    public Color cliffTop = new Color(0.97f, 0.86f, 0.74f);

    [Header("Colour Shift (applied on top of the colours above)")]
    [Range(-180f, 180f)] public float hueShift = 0f;
    [Range(0f, 2f)] public float saturation = 1f;
    [Range(0f, 2f)] public float brightness = 1f;

    [Header("Surface")]
    [Tooltip("0 = faceted low-poly ground with loose rocks (wild, hostile areas). 1 = smooth shading and almost no loose rocks (paths, safe and built areas)")]
    [Range(0f, 1f)] public float smoothness = 0f;

    [Header("Hills (extra ups and downs only in this biome, e.g. dunes)")]
    [Tooltip("Height of the hills (m). 0 = none. About 1.5 with the scale below stays walkable")]
    public float hills = 0f;
    [Tooltip("Size of the hills: smaller = wider hills")]
    public float hillScale = 0.06f;
    [Tooltip("1 = round hills, 3 = long ridges (dunes)")]
    [Range(1f, 5f)] public float hillStretch = 1f;
    [Tooltip("Direction the ridges run in (degrees)")]
    [Range(0f, 180f)] public float hillAngle = 30f;
    [Tooltip("0 = soft round hills, 1 = hills with a crest line (dunes)")]
    [Range(0f, 1f)] public float hillCrest = 0.6f;

    public Color GroundA => ColorShift.Apply(groundA, hueShift, saturation, brightness);
    public Color GroundB => ColorShift.Apply(groundB, hueShift, saturation, brightness);
    public Color Rock => ColorShift.Apply(rock, hueShift, saturation, brightness);
    public Color CliffSide => ColorShift.Apply(cliffSide, hueShift, saturation, brightness);
    public Color CliffTop => ColorShift.Apply(cliffTop, hueShift, saturation, brightness);

    /// 0..1 hill shape at a world point (multiply by 'hills' for metres).
    public float HillNoise(float x, float z)
    {
        float a = hillAngle * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        float u = (x * c + z * s) * hillScale / Mathf.Max(1f, hillStretch) + 31.7f;   // along the ridge: stretched
        float v = (-x * s + z * c) * hillScale + 17.3f;
        float p = Mathf.Clamp01(Mathf.PerlinNoise(u, v));
        float crest = 1f - Mathf.Abs(2f * p - 1f);
        crest = 1f - (1f - crest) * (1f - crest);            // round shoulders, the crest line stays
        float soft = Mathf.Clamp01(Mathf.PerlinNoise(u * 0.6f + 7.1f, v * 0.6f + 3.3f));
        return Mathf.Lerp(soft, crest * (0.55f + 0.45f * soft), hillCrest);
    }

#if UNITY_EDITOR
    // changing colours in the inspector updates the ground right away
    void OnValidate() => BiomeZone.NotifyChanged();
#endif
}
