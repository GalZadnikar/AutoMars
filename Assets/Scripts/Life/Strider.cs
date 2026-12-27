using UnityEngine;

/// STRIDER - a tall, gentle grazer on four long legs with moss on its back. It wanders slowly through the green places,
/// lowers its long neck to eat, and looks up when the player comes. It steps over small things; the legs are placed one
/// by one on the real ground. If the player stands still next to it, it likes him.
public class Strider : Critter
{
    static Mesh body, neck, legUp, legLow, hoof;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { body = neck = legUp = legLow = hoof = null; }

    const float Up = 0.95f, Low = 1.0f, BodyHigh = 1.62f, StepLen = 0.62f;
    static readonly Vector3[] Hip = { new Vector3(-0.3f, 0f, 0.48f), new Vector3(0.3f, 0f, 0.48f), new Vector3(-0.3f, 0f, -0.5f), new Vector3(0.3f, 0f, -0.5f) };

    Transform trunk, head;
    readonly Transform[] upper = new Transform[4], lower = new Transform[4], feet = new Transform[4];
    readonly Vector3[] foot = new Vector3[4], stepFrom = new Vector3[4], stepTo = new Vector3[4];
    readonly float[] stepT = { 1f, 1f, 1f, 1f };
    Vector3 goal;
    float speed, eat, nod, liked, bob;
    bool eating;

    protected override void Make()
    {
        if (body == null)
        {
            Color hide = new Color(0.38f, 0.55f, 0.82f), under = new Color(0.86f, 0.88f, 0.95f), dark = new Color(0.22f, 0.32f, 0.55f), moss = new Color(0.42f, 0.74f, 0.32f), ink = new Color(0.08f, 0.07f, 0.12f), horn = new Color(1f, 0.82f, 0.5f);
            var m = new PaintedMesh();
            m.Ball(Vector3.zero, new Vector3(0.92f, 0.78f, 1.45f), hide, under);
            m.Ball(new Vector3(0f, 0.27f, -0.12f), new Vector3(0.72f, 0.4f, 1.05f), moss, new Color(0.25f, 0.5f, 0.25f));
            var rnd = new System.Random(5);
            for (int i = 0; i < 9; i++)
            {
                var p = new Vector3(((float)rnd.NextDouble() - 0.5f) * 0.5f, 0.42f, ((float)rnd.NextDouble() - 0.5f) * 0.8f - 0.1f);
                m.Cone(p, p + new Vector3(((float)rnd.NextDouble() - 0.5f) * 0.16f, 0.2f + (float)rnd.NextDouble() * 0.12f, ((float)rnd.NextDouble() - 0.5f) * 0.16f), 0.045f, 0f, moss, new Color(0.75f, 0.95f, 0.45f), false, 4);
            }
            m.Ball(new Vector3(0.12f, 0.5f, 0.1f), Vector3.one * 0.12f, new Color(1f, 0.6f, 0.85f));
            m.Cone(new Vector3(0f, 0.05f, -0.68f), new Vector3(0f, -0.25f, -0.98f), 0.07f, 0.02f, hide, dark, false, 5);
            m.Ball(new Vector3(0f, -0.28f, -1f), new Vector3(0.13f, 0.18f, 0.13f), dark);
            body = m.Make("Strider Body");

            m = new PaintedMesh();   // its origin is the shoulder
            m.Cone(Vector3.zero, new Vector3(0f, 0.72f, 0.5f), 0.19f, 0.11f, hide, hide, false, 7);
            m.Ball(new Vector3(0f, 0.82f, 0.68f), new Vector3(0.34f, 0.32f, 0.56f), hide, under);
            m.Ball(new Vector3(0f, 0.75f, 0.93f), new Vector3(0.24f, 0.18f, 0.2f), under);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(new Vector3(s * 0.15f, 0.89f, 0.76f), new Vector3(0.09f, 0.14f, 0.13f), Color.white, null, false, 1, true);
                m.Ball(new Vector3(s * 0.182f, 0.89f, 0.785f), new Vector3(0.05f, 0.09f, 0.08f), ink, null, false, 1, true);
                m.Cone(new Vector3(s * 0.09f, 0.95f, 0.55f), new Vector3(s * 0.2f, 1.2f, 0.42f), 0.045f, 0.01f, horn, Color.white, false, 5);
                m.Cone(new Vector3(s * 0.15f, 0.88f, 0.5f), new Vector3(s * 0.38f, 0.86f, 0.4f), 0.06f, 0.015f, dark, hide, false, 4);
            }
            neck = m.Make("Strider Neck");
            legUp = new PaintedMesh().Cone(Vector3.zero, Vector3.up, 0.11f, 0.07f, hide, dark, false, 6).Make("Strider Leg");
            legLow = new PaintedMesh().Cone(Vector3.zero, Vector3.up, 0.07f, 0.045f, dark, dark, false, 6).Make("Strider Shin");
            hoof = new PaintedMesh().Ball(new Vector3(0f, 0.05f, 0.03f), new Vector3(0.22f, 0.14f, 0.28f), horn, new Color(0.7f, 0.5f, 0.3f)).Make("Strider Foot");
        }
        trunk = PaintedMesh.Show(visual, "Body", body);
        head = PaintedMesh.Show(trunk, "Neck", neck);
        head.localPosition = new Vector3(0f, 0.12f, 0.5f);
        for (int i = 0; i < 4; i++)
        {
            upper[i] = PaintedMesh.Show(visual, "Leg", legUp);
            lower[i] = PaintedMesh.Show(visual, "Shin", legLow);
            feet[i] = PaintedMesh.Show(visual, "Foot", hoof);
            foot[i] = stepFrom[i] = stepTo[i] = Ground(Rest(i));
        }
        goal = transform.position;
        eat = Random.Range(1f, 5f);
        eating = true;
        Pose(0f);
    }

    Vector3 Rest(int i)
    {
        Vector3 h = Hip[i] * transform.localScale.x;
        return transform.position + transform.rotation * new Vector3(h.x * 1.25f, 0f, h.z);
    }

    protected override void Live(float dt)
    {
        var p = PlayerHealth.Instance;
        Vector3 toPlayer = p != null ? Flat(p.transform.position - transform.position) : Vector3.one * 99f;
        bool near = toPlayer.magnitude < 4.2f;

        eat -= dt;
        if (eating)
        {
            speed = Mathf.MoveTowards(speed, 0f, dt * 1.2f);
            if (eat <= 0f) { eating = false; if (!PickSpot(2f, 7f, out goal)) goal = home; }
        }
        else
        {
            Vector3 to = Flat(goal - transform.position);
            // it does not walk into the player: it waits for him to pass
            bool inTheWay = near && toPlayer.magnitude < 2.4f && Vector3.Dot(toPlayer.normalized, transform.forward) > 0.3f;
            speed = Mathf.MoveTowards(speed, inTheWay ? 0f : 0.75f, dt * 0.9f);
            if (to.magnitude < 0.6f || !Clear(transform.position + transform.forward * 1.1f)) { eating = true; eat = Random.Range(3f, 8f); }
            else transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 34f * dt);
        }
        transform.position = Ground(transform.position + transform.forward * speed * dt);

        // stands still next to it: it likes him
        var pc = near && p != null ? p.GetComponent<JoystickPlayerController>() : null;
        liked = pc != null && pc.RawInput.magnitude < 0.05f && toPlayer.magnitude < 3f ? liked + dt : Mathf.Min(liked, 0f) + dt * (liked < 0f ? 1f : 0f);
        if (liked > 2.5f) { liked = -8f; Heart(head.position + Vector3.up * 1.3f * transform.localScale.y); }

        Walk(dt);
        Pose(dt);
        // neck: down to the grass while it eats, towards the player when he is near
        float want = near ? -4f : eating && speed < 0.15f ? 96f + Mathf.Sin(Time.time * 4.2f) * 5f : 6f + Mathf.Sin(Time.time * 1.7f) * 4f;
        nod = Mathf.Lerp(nod, want, 1f - Mathf.Exp(-2.6f * dt));
        float side = near ? Mathf.Clamp(Vector3.SignedAngle(transform.forward, toPlayer, Vector3.up), -65f, 65f) : Mathf.Sin(Time.time * 0.6f + home.x) * 12f;
        head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(nod, side * (nod > 40f ? 0.2f : 1f), 0f), 1f - Mathf.Exp(-4f * dt));
    }

    // one foot at a time (diagonal pairs may overlap): a foot that has been left behind swings forward in an arc
    void Walk(float dt)
    {
        float s = transform.localScale.x;
        for (int i = 0; i < 4; i++)
        {
            if (stepT[i] < 1f)
            {
                stepT[i] = Mathf.Min(1f, stepT[i] + dt / 0.38f);
                float k = stepT[i], e = k * k * (3f - 2f * k);
                foot[i] = Vector3.Lerp(stepFrom[i], stepTo[i], e) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.26f * s;
                continue;
            }
            Vector3 rest = Rest(i);
            int partner = 3 - i, side = i ^ 1;
            bool others = stepT[side] < 1f || stepT[partner ^ 1] < 1f;
            float off = Flat(rest - foot[i]).magnitude;
            if (off < StepLen * s * 0.55f || (others && off < StepLen * s * 1.2f)) continue;
            stepT[i] = 0f;
            stepFrom[i] = foot[i];
            stepTo[i] = Ground(rest + transform.forward * Mathf.Min(speed * 0.55f, StepLen * 0.6f * s));
        }
    }

    void Pose(float dt)
    {
        float s = transform.localScale.x;
        float g = 0f;
        for (int i = 0; i < 4; i++) g += foot[i].y * 0.25f;
        bob = Mathf.Sin(Time.time * 3.6f) * 0.035f * Mathf.Clamp01(speed / 0.5f) + Mathf.Sin(Time.time * 1.4f) * 0.012f;
        trunk.position = new Vector3(transform.position.x, g + (BodyHigh + bob) * s, transform.position.z);
        trunk.rotation = transform.rotation * Quaternion.Euler(Mathf.Sin(Time.time * 1.8f) * 1.2f * Mathf.Clamp01(speed), 0f, Mathf.Sin(Time.time * 1.8f + 1f) * 2f * Mathf.Clamp01(speed));
        for (int i = 0; i < 4; i++)
        {
            Vector3 hip = trunk.TransformPoint(Hip[i] + Vector3.down * 0.12f), f = foot[i] + Vector3.up * 0.06f * s;
            Vector3 d = f - hip;
            float a = Up * s, b = Low * s, len = Mathf.Clamp(d.magnitude, 0.2f, (a + b) * 0.995f);
            Vector3 dir = d.normalized;
            // the knee: front legs bend forward, hind legs back
            float cos = Mathf.Clamp((a * a + len * len - b * b) / (2f * a * len), -1f, 1f), sin = Mathf.Sqrt(1f - cos * cos);
            Vector3 bend = Vector3.ProjectOnPlane(transform.forward * (i < 2 ? 1f : -1f), dir).normalized;
            Vector3 knee = hip + dir * (a * cos) + bend * (a * sin);
            Stretch(upper[i], hip, knee, s);
            Stretch(lower[i], knee, f, s);
            feet[i].SetPositionAndRotation(foot[i], transform.rotation);
        }
    }

    static void Stretch(Transform t, Vector3 from, Vector3 to, float s)
    {
        Vector3 d = to - from;
        t.position = from;
        if (d.sqrMagnitude > 1e-6f) t.rotation = Quaternion.FromToRotation(Vector3.up, d);
        t.localScale = new Vector3(1f, d.magnitude / Mathf.Max(0.01f, s), 1f);
    }
}
