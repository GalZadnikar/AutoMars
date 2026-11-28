using UnityEngine;

/// One-shot effects of the upgrade outposts, built in code like PileClearFX (materials from Resources/FX):
/// cartoon dust balls, confetti for a finished repair, a sparkle column for an upgrade.
public static class OutpostFX
{
    static Material soft, solid;
    static Mesh cube;

    static Material Soft => soft != null ? soft : (soft = Resources.Load<Material>("FX/ParticleSoft"));
    static Material Solid => solid != null ? solid : (solid = Resources.Load<Material>("FX/ParticleSolid"));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { soft = null; solid = null; cube = null; }

    public static readonly Color Dust = new Color(1f, 0.96f, 0.9f, 0.9f);

    /// Round dust balls popping outwards and shrinking away. size = rough radius of the cloud (m).
    public static void Puff(Vector3 pos, float size, Color color, int count = 8)
    {
        var ps = Make("Outpost Puff", pos, 1.2f, Soft);
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(size * 0.8f, size * 2.2f);
        m.startSize = new ParticleSystem.MinMaxCurve(size * 0.45f, size * 0.9f);
        m.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.5f));
        m.gravityModifier = -0.06f;
        var em = ps.emission;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 60)) });
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = size * 0.35f;
        var lim = ps.limitVelocityOverLifetime;
        lim.enabled = true; lim.limit = 0.5f; lim.dampen = 0.2f;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.22f, 1f), new Keyframe(1f, 0f)));
        ps.Play();
        Object.Destroy(ps.gameObject, 2f);
    }

    /// Coloured paper bits thrown up, fluttering down.
    public static void Confetti(Vector3 pos, float size, int count = 70)
    {
        var ps = Make("Outpost Confetti", pos, 3f, Solid != null ? Solid : Soft);
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(5f, 9.5f);
        m.startSize3D = true;
        m.startSizeX = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
        m.startSizeY = new ParticleSystem.MinMaxCurve(0.015f, 0.03f);
        m.startSizeZ = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
        m.startRotation3D = true;
        m.startRotationX = m.startRotationY = m.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.gravityModifier = 1.1f;
        m.maxParticles = 300;
        var g = new Gradient();
        g.SetKeys(new[]
        {
            new GradientColorKey(new Color(1f, 0.3f, 0.35f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.25f), 0.25f),
            new GradientColorKey(new Color(0.35f, 0.9f, 0.45f), 0.5f), new GradientColorKey(new Color(0.3f, 0.65f, 1f), 0.75f),
            new GradientColorKey(new Color(0.95f, 0.5f, 1f), 1f),
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        var em = ps.emission;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 250)) });
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 38f; sh.radius = size * 0.5f; sh.rotation = new Vector3(-90f, 0f, 0f);
        var lim = ps.limitVelocityOverLifetime;
        lim.enabled = true; lim.limit = 2.2f; lim.dampen = 0.07f;
        var rot = ps.rotationOverLifetime;
        rot.enabled = true; rot.separateAxes = true;
        rot.x = rot.y = rot.z = new ParticleSystem.MinMaxCurve(-7f, 7f);
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        r.mesh = cube;
        ps.Play();
        Object.Destroy(ps.gameObject, 3.5f);
    }

    /// Bright points rising in a column (an upgrade was bought, a ruin was found).
    public static void Sparkle(Vector3 pos, Color color, float radius = 0.7f, int count = 26)
    {
        var ps = Make("Outpost Sparkle", pos, 1.4f, Soft);
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
        m.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.7f));
        m.gravityModifier = 0.15f;
        var em = ps.emission;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 100)) });
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 12f; sh.radius = radius; sh.rotation = new Vector3(-90f, 0f, 0f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ps.Play();
        Object.Destroy(ps.gameObject, 2.2f);
    }

    static ParticleSystem Make(string name, Vector3 pos, float duration, Material mat)
    {
        var go = new GameObject(name);
        go.transform.position = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main;
        m.duration = duration;
        m.loop = false;
        m.playOnAwake = false;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 120;
        var em = ps.emission;
        em.rateOverTime = 0f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }
}
