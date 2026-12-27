using System.Collections.Generic;
using UnityEngine;

/// WIGGLER - a fat, striped caterpillar that crawls around slowly, its body following its head in a wave. Harmless and in
/// no hurry; when something comes too close it speeds up a little.
public class Wiggler : Critter
{
    static Mesh head, ringA, ringB, tail;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { head = ringA = ringB = tail = null; }

    const int Rings = 5;
    const float Gap = 0.29f;
    readonly List<Vector3> trail = new List<Vector3>();
    readonly Transform[] parts = new Transform[Rings + 2];
    Vector3 goal;
    float speed, rest, phase;

    protected override void Make()
    {
        if (head == null)
        {
            Color violet = new Color(0.56f, 0.34f, 0.78f), pink = new Color(0.98f, 0.52f, 0.66f), cream = new Color(1f, 0.88f, 0.7f), ink = new Color(0.08f, 0.07f, 0.12f), foot = new Color(0.32f, 0.2f, 0.5f);
            var m = new PaintedMesh();
            m.Ball(new Vector3(0f, 0.23f, 0f), new Vector3(0.46f, 0.44f, 0.44f), pink, new Color(0.85f, 0.36f, 0.55f));
            m.Ball(new Vector3(0f, 0.17f, 0.11f), new Vector3(0.34f, 0.26f, 0.28f), cream);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(new Vector3(s * 0.10f, 0.29f, 0.165f), new Vector3(0.13f, 0.15f, 0.10f), Color.white, null, false, 1, true);
                m.Ball(new Vector3(s * 0.095f, 0.29f, 0.208f), new Vector3(0.07f, 0.09f, 0.04f), ink, null, false, 1, true);
                m.Cone(new Vector3(s * 0.09f, 0.42f, -0.02f), new Vector3(s * 0.17f, 0.62f, 0.05f), 0.02f, 0.01f, violet, pink, false, 5);
                m.Ball(new Vector3(s * 0.175f, 0.635f, 0.052f), Vector3.one * 0.075f, new Color(0.5f, 1f, 0.95f), null, true);
            }
            head = m.Make("Wiggler Head");
            ringA = Ring(violet, new Color(0.4f, 0.22f, 0.62f), foot, 0.44f);
            ringB = Ring(pink, new Color(0.85f, 0.36f, 0.55f), foot, 0.44f);
            tail = new PaintedMesh().Ball(new Vector3(0f, 0.17f, 0f), new Vector3(0.32f, 0.3f, 0.34f), violet).Cone(new Vector3(0f, 0.22f, -0.1f), new Vector3(0f, 0.38f, -0.32f), 0.05f, 0f, new Color(0.5f, 1f, 0.95f), null, true, 5).Make("Wiggler Tail");
        }
        // the parts lie next to each other in the world, not under the animal's own transform
        for (int i = 0; i < parts.Length; i++)
            parts[i] = PaintedMesh.Show(visual, i == 0 ? "Head" : i == parts.Length - 1 ? "Tail" : "Ring", i == 0 ? head : i == parts.Length - 1 ? tail : i % 2 == 1 ? ringA : ringB);
        phase = Random.value * 10f;
        Vector3 back = -transform.forward;
        for (int i = 0; i < 40; i++) trail.Add(Ground(transform.position + back * (i * 0.08f)));
        goal = transform.position;
        Place();
    }

    static Mesh Ring(Color a, Color b, Color foot, float size)
    {
        var m = new PaintedMesh().Ball(new Vector3(0f, 0.2f, 0f), new Vector3(size, size * 0.88f, size * 0.82f), a, b);
        for (int s = -1; s <= 1; s += 2) m.Ball(new Vector3(s * 0.16f, 0.03f, 0f), new Vector3(0.1f, 0.08f, 0.13f), foot);
        return m.Make("Wiggler Ring");
    }

    protected override void Live(float dt)
    {
        Vector3 danger;
        bool scared = Threat(2.2f, out danger);
        float want = scared ? 1.7f : rest > 0f ? 0f : 0.55f;
        rest -= dt;
        speed = Mathf.MoveTowards(speed, want, dt * 2.5f);
        Vector3 to = Flat(goal - transform.position);
        if (to.magnitude < 0.3f || (scared && Vector3.Dot(to, danger - transform.position) > 0f))
        {
            if (!scared && Random.value < 0.4f) rest = Random.Range(1f, 3f);
            if (!PickSpot(1.5f, 4f, out goal)) goal = home;
            if (scared) { Vector3 a = transform.position + Flat(transform.position - danger).normalized * 3f; if (Clear(a)) goal = a; }
            to = Flat(goal - transform.position);
        }
        if (to.sqrMagnitude > 0.01f)
        {
            var look = Quaternion.LookRotation(to) * Quaternion.Euler(0f, Mathf.Sin(Time.time * 1.6f + phase) * 28f, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 130f * dt);
        }
        Vector3 p = transform.position + transform.forward * speed * dt;
        if (Clear(p + transform.forward * 0.3f)) transform.position = Ground(p);
        else { goal = home; transform.rotation *= Quaternion.Euler(0f, 90f * dt, 0f); }

        // the body follows the way the head took
        if ((transform.position - trail[0]).sqrMagnitude > 0.0064f)
        {
            trail.Insert(0, transform.position);
            if (trail.Count > 48) trail.RemoveAt(trail.Count - 1);
        }
        Place();
    }

    void Place()
    {
        float scale = transform.localScale.x;
        for (int i = 0; i < parts.Length; i++)
        {
            float d = i * Gap * scale;
            Vector3 a = Along(d), b = Along(Mathf.Max(0f, d - 0.12f));
            float wave = Mathf.Max(0f, Mathf.Sin(Time.time * 7f - i * 1.15f + phase)) * Mathf.Clamp01(speed / 0.5f);
            parts[i].position = a + Vector3.up * wave * 0.09f * scale;
            Vector3 f = i == 0 ? transform.forward : Flat(b - a);
            if (f.sqrMagnitude > 0.0001f) parts[i].rotation = Quaternion.LookRotation(f);
            float fat = i == 0 ? 1f : 1f + 0.07f * Mathf.Sin(Time.time * 7f - i * 1.15f + phase + 1.5f) * Mathf.Clamp01(speed / 0.5f);
            float taper = i == 0 ? 1f : Mathf.Lerp(1f, 0.78f, (i - 1f) / Rings);
            parts[i].localScale = new Vector3(taper / fat, taper * fat, taper / fat);
        }
    }

    Vector3 Along(float dist)
    {
        Vector3 prev = transform.position;
        for (int i = 0; i < trail.Count; i++)
        {
            float d = (trail[i] - prev).magnitude;
            if (d >= dist && d > 0.0001f) return Vector3.Lerp(prev, trail[i], dist / d);
            dist -= d;
            prev = trail[i];
        }
        return prev;
    }
}
