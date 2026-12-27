using UnityEngine;

/// An enemy on fire (ray gun): it takes damage a few times a second until the fire goes out. Being hit again keeps it going.
/// The flames are a small particle system made in code.
public class Burning : MonoBehaviour
{
    const float Tick = 0.4f;

    Health hp;
    GameObject source;
    float perSecond, left, tickT;
    ParticleSystem fire;

    public static void Light(Health h, float perSecond, float seconds, GameObject source)
    {
        if (h == null || h.IsDead) return;
        var b = h.GetComponent<Burning>();
        if (b == null)
        {
            b = h.gameObject.AddComponent<Burning>();
            b.hp = h;
            b.tickT = Tick;
            b.MakeFire();
        }
        b.perSecond = Mathf.Max(b.perSecond, perSecond);
        b.left = Mathf.Max(b.left, seconds);
        b.source = source;
        if (b.fire != null && !b.fire.isEmitting) b.fire.Play();
    }

    void Update()
    {
        if (hp == null || hp.IsDead || left <= 0f)
        {
            if (fire != null)
            {
                fire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                fire.transform.SetParent(null, true);
                Destroy(fire.gameObject, 1f);
            }
            Destroy(this);
            return;
        }
        left -= Time.deltaTime;
        tickT -= Time.deltaTime;
        if (tickT > 0f) return;
        tickT = Tick;
        float done = hp.Damage(perSecond * Tick, null);
        if (done > 0f)
        {
            DamageNumber.Stacks = true;
            DamageNumber.Hit(hp, done, HitGrade.Normal, hp.IsDead);
            DamageNumber.Stacks = false;
        }
    }

    void MakeFire()
    {
        var go = new GameObject("Fire");
        go.transform.SetParent(transform, false);
        go.transform.position = hp.AimPoint;
        fire = go.AddComponent<ParticleSystem>();
        fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = fire.main;
        m.loop = true;
        m.playOnAwake = false;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.5f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.2f, 0.95f), new Color(1f, 0.35f, 0.1f, 0.9f));
        m.gravityModifier = -0.35f;
        m.maxParticles = 40;
        var em = fire.emission; em.rateOverTime = 26f;
        var sh = fire.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = Mathf.Max(0.2f, hp.hitRadius * 0.6f);
        var sz = fire.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0f)));
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = Resources.Load<Material>("FX/ParticleSoft");
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fire.Play();
    }
}
