using System.Collections.Generic;
using UnityEngine;

/// The effects of the crystals: splinters that fly when one is hit, and the small stars that twinkle on them.
/// One particle system per colour for the whole game; a hit only throws a few more particles in, nothing is created.
public static class CrystalFX
{
    static readonly Dictionary<string, ParticleSystem> splinters = new Dictionary<string, ParticleSystem>();
    static ParticleSystem stars;
    static Material starMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { splinters.Clear(); stars = null; starMat = null; }

    /// Splinters fly out of a crystal. up = where most of them go.
    public static void Burst(Vector3 at, Vector3 up, string colour, Color light, float size, int count)
    {
        var ps = Splinters(colour);
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = (up.normalized * 0.9f + Random.insideUnitSphere).normalized;
            var e = new ParticleSystem.EmitParams
            {
                position = at + Random.insideUnitSphere * (0.22f * size),
                velocity = dir * Random.Range(3f, 7.5f) * Mathf.Sqrt(Mathf.Max(0.3f, size)) + Vector3.up * 1.6f,
                startSize = Random.Range(0.16f, 0.42f) * size,
                startLifetime = Random.Range(0.5f, 0.95f),
                rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)),
                angularVelocity3D = new Vector3(Random.Range(-600f, 600f), Random.Range(-600f, 600f), Random.Range(-600f, 600f)),
                startColor = Color.white,
            };
            ps.Emit(e, 1);
        }
        for (int i = 0; i < 2 + count / 5; i++) Twinkle(at + Random.insideUnitSphere * (0.7f * size), light, Random.Range(0.5f, 1.1f) * size);
    }

    /// A little star lights up and is gone.
    public static void Twinkle(Vector3 at, Color light, float size)
    {
        if (stars == null) MakeStars();
        var e = new ParticleSystem.EmitParams
        {
            position = at,
            velocity = Vector3.zero,
            startSize = size,
            startLifetime = Random.Range(0.35f, 0.6f),
            rotation = Random.Range(-20f, 20f),
            angularVelocity = Random.Range(-60f, 60f),
            startColor = Color.Lerp(light, Color.white, 0.6f),
        };
        stars.Emit(e, 1);
    }

    static ParticleSystem Make(string name, int max, out ParticleSystemRenderer r)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        var ps = go.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = true; m.playOnAwake = true; m.maxParticles = max;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startSpeed = 0f;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.enabled = false;
        r = go.GetComponent<ParticleSystemRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static ParticleSystem Splinters(string colour)
    {
        if (splinters.TryGetValue(colour, out var ps) && ps != null) return ps;
        ps = Make("Crystal Splinters (" + colour + ")", 160, out var r);
        var m = ps.main;
        m.gravityModifier = 2.1f;
        m.startRotation3D = true;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
        var sol = ps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 0.9f), new Keyframe(1f, 0f)));
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = CrystalMesh.Splinter();
        r.sharedMaterial = CrystalMesh.Mat(colour);
        r.enableGPUInstancing = false;
        r.alignment = ParticleSystemRenderSpace.World;
        ps.gameObject.SetActive(true);
        ps.Play();
        return splinters[colour] = ps;
    }

    static void MakeStars()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Star", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, w = (y + 0.5f) / n * 2f - 1f, d = Mathf.Sqrt(u * u + w * w);
                float a = Mathf.Exp(-Mathf.Abs(u * w) * 70f) * Mathf.Pow(Mathf.Clamp01(1f - d), 1.5f);
                px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a * 1.5f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        starMat = new Material(Shader.Find("Sprites/Default")) { name = "Crystal Star", mainTexture = tex, hideFlags = HideFlags.DontSave };
        stars = Make("Crystal Stars", 60, out var r);
        var sol = stars.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0f)));
        var rot = stars.rotationOverLifetime; rot.enabled = true;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = starMat;
        r.sortingOrder = 5;
        r.maxParticleSize = 1f;
        stars.gameObject.SetActive(true);
        stars.Play();
    }
}
