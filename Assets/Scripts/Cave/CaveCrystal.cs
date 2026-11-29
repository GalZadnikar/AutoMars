using UnityEngine;

/// A glowing crystal cluster: the cave's light. Its point light breathes slowly so the cave feels alive.
public class CaveCrystal : MonoBehaviour
{
    public Light glow;
    [Tooltip("How much the light breathes (0.2 = +-20%)")]
    [Range(0f, 0.6f)] public float pulse = 0.15f;
    [Tooltip("Breaths per second")]
    public float pulseSpeed = 0.35f;
    [Tooltip("A small fast shimmer on top")]
    [Range(0f, 0.3f)] public float flicker = 0.04f;

    float baseIntensity, phase;

    void Start()
    {
        if (glow == null) glow = GetComponentInChildren<Light>();
        if (glow != null) baseIntensity = glow.intensity;
        phase = Random.value * 10f;
    }

    void Update()
    {
        if (glow == null) return;
        float t = Time.time * pulseSpeed * Mathf.PI * 2f + phase;
        float k = 1f + pulse * Mathf.Sin(t) + flicker * (Mathf.PerlinNoise(Time.time * 3f, phase) - 0.5f) * 2f;
        glow.intensity = baseIntensity * k;
    }
}
