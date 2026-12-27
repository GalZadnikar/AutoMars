using System.Collections.Generic;
using UnityEngine;

/// AN OASIS - a green place with trees and grass. The plants make air: inside this circle the player's tank fills up
/// although he is far away from his pipe, he slowly gets healthy again, and monsters of the surprise attacks don't
/// start there. So green on the horizon means: a safe place to catch your breath.
/// A small light circle keeps it visible in the dark from far away.
public class Oasis : MonoBehaviour
{
    public static readonly List<Oasis> All = new List<Oasis>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    [Tooltip("Air and healing inside this circle (m)")]
    public float radius = 7f;
    [Tooltip("HP per second")]
    public float heal = 4f;
    public string foundToast = "OASIS  -  THE PLANTS GIVE YOU AIR";
    public Color color = new Color(0.55f, 1f, 0.6f);
    [Tooltip("Fireflies over the grass")]
    public int fireflies = 14;
    public Color fireflyColor = new Color(0.85f, 1f, 0.55f);

    bool found, inside;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    /// Is this ground point inside an oasis?
    public static bool At(Vector3 p)
    {
        for (int i = 0; i < All.Count; i++)
        {
            var o = All[i];
            if (o == null) continue;
            Vector3 d = p - o.transform.position; d.y = 0f;
            if (d.sqrMagnitude <= o.radius * o.radius) return true;
        }
        return false;
    }

    void Start() { if (fireflies > 0) MakeFireflies(); }

    void Update()
    {
        var p = PlayerHealth.Instance;
        if (p == null || PlayerHealth.KnockedOut) return;
        Vector3 d = p.transform.position - transform.position; d.y = 0f;
        bool now = d.magnitude <= radius;
        if (now && !inside && AirSupply.Instance != null)
        {
            if (!found) { found = true; GameToast.Show(foundToast, color); }
            OutpostFX.Sparkle(p.transform.position + Vector3.up * 0.3f, color, 0.7f, 18);
        }
        inside = now;
        if (inside && !p.Health.IsFull && p.Health.SinceDamaged > 2f) p.Health.Heal(heal * Time.deltaTime);
    }

    void MakeFireflies()
    {
        var go = new GameObject("Fireflies");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 0.9f;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main;
        m.loop = true;
        m.prewarm = true;
        m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
        m.startSpeed = 0f;
        m.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.15f);
        m.startColor = fireflyColor;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = fireflies * 2;
        var em = ps.emission; em.rateOverTime = fireflies / 5.5f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Circle;
        sh.radius = radius * 0.8f;
        sh.rotation = new Vector3(90f, 0f, 0f);
        var no = ps.noise; no.enabled = true; no.strength = 0.7f; no.frequency = 0.35f; no.scrollSpeed = 0.25f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.25f, 0.45f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Resources.Load<Material>("FX/ParticleSoft");
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
