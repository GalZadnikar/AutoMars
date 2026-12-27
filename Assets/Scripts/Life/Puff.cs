using UnityEngine;

/// PUFF - a round little hopper with big eyes. A bunch of them sits around, looks about, hops a bit; when the player or
/// a monster comes near they all bounce away. Stand still next to one for a moment and it gets curious.
public class Puff : Critter
{
    static Mesh body, lids;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { body = null; lids = null; }

    enum State { Sit, Hop }
    State state;
    float t, wait, blinkT, calm, hopTime = 0.4f, hopHigh = 0.45f, land;
    Vector3 from, to, scale = Vector3.one;
    int hopsLeft;
    bool scared;
    Transform eyelids;

    protected override void Make()
    {
        if (body == null)
        {
            Color teal = new Color(0.20f, 0.66f, 0.68f), deep = new Color(0.12f, 0.42f, 0.55f), cream = new Color(0.98f, 0.90f, 0.70f), foot = new Color(0.98f, 0.60f, 0.26f), ink = new Color(0.08f, 0.07f, 0.12f);
            var m = new PaintedMesh();
            m.Ball(new Vector3(0f, 0.31f, 0f), new Vector3(0.64f, 0.58f, 0.62f), teal, deep);
            m.Ball(new Vector3(0f, 0.25f, 0.075f), new Vector3(0.50f, 0.42f, 0.52f), cream, new Color(0.93f, 0.78f, 0.56f));
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(new Vector3(s * 0.135f, 0.42f, 0.235f), new Vector3(0.17f, 0.20f, 0.13f), Color.white, null, false, 1, true);
                m.Ball(new Vector3(s * 0.128f, 0.42f, 0.292f), new Vector3(0.095f, 0.125f, 0.05f), ink, null, false, 1, true);
                m.Ball(new Vector3(s * 0.105f, 0.455f, 0.315f), new Vector3(0.035f, 0.04f, 0.02f), Color.white, null, true);
                m.Ball(new Vector3(s * 0.225f, 0.33f, 0.235f), new Vector3(0.08f, 0.05f, 0.05f), new Color(1f, 0.55f, 0.5f));
                m.Cone(new Vector3(s * 0.10f, 0.56f, 0f), new Vector3(s * 0.19f, 0.80f, -0.05f), 0.022f, 0.012f, deep, teal, false, 5);
                m.Ball(new Vector3(s * 0.195f, 0.82f, -0.05f), Vector3.one * 0.085f, new Color(1f, 0.92f, 0.45f), null, true);
                m.Ball(new Vector3(s * 0.15f, 0.045f, 0.10f), new Vector3(0.17f, 0.10f, 0.26f), foot);
            }
            m.Ball(new Vector3(0f, 0.27f, -0.31f), new Vector3(0.16f, 0.16f, 0.14f), cream);
            body = m.Make("Puff");
            lids = new PaintedMesh()
                .Ball(new Vector3(-0.135f, 0.425f, 0.245f), new Vector3(0.19f, 0.22f, 0.15f), teal).Ball(new Vector3(0.135f, 0.425f, 0.245f), new Vector3(0.19f, 0.22f, 0.15f), teal).Make("Puff Lids");
        }
        PaintedMesh.Show(visual, "Body", body);
        eyelids = PaintedMesh.Show(visual, "Lids", lids, false);
        eyelids.gameObject.SetActive(false);
        wait = Random.Range(0.2f, 2.5f);
        blinkT = Random.Range(0.5f, 4f);
    }

    protected override void Live(float dt)
    {
        blinkT -= dt;
        if (blinkT <= 0f) blinkT = eyelids.gameObject.activeSelf ? Random.Range(1.2f, 4.5f) : 0.11f;
        bool shut = blinkT <= 0.11f && blinkT > 0f && !scared;
        if (eyelids.gameObject.activeSelf != shut) eyelids.gameObject.SetActive(shut);

        if (state == State.Hop) { Hop(dt); return; }

        // sitting: breathes, looks round
        land = Mathf.MoveTowards(land, 0f, dt * 5f);
        float breath = Mathf.Sin(Time.time * 3.2f + home.x) * 0.02f;
        visual.localScale = new Vector3(1f + land * 0.28f - breath, 1f - land * 0.34f + breath, 1f + land * 0.28f - breath);
        Vector3 danger;
        if (Threat(3.4f, out danger))
        {
            var pc = PlayerHealth.Instance != null ? PlayerHealth.Instance.GetComponent<JoystickPlayerController>() : null;
            bool quiet = pc != null && pc.RawInput.magnitude < 0.05f && Flat(danger - pc.transform.position).sqrMagnitude < 0.01f && (Flat(danger - transform.position).magnitude > 1.1f);
            if (quiet)
            {
                // he stands still: it turns to him and gets curious
                Look(danger, dt);
                calm += dt;
                if (calm > 2.2f) { calm = -4f; Heart(transform.position + Vector3.up * 1.2f * transform.localScale.y); land = 0.6f; }
                return;
            }
            scared = true;
            hopsLeft = Random.Range(3, 6);
            Away(danger);
            return;
        }
        calm = Mathf.Max(0f, calm - dt * 0.3f);
        scared = false;
        wait -= dt;
        if (wait > 0f) return;
        Vector3 spot;
        if (Random.value < 0.3f) { wait = Random.Range(0.6f, 2f); transform.rotation *= Quaternion.Euler(0f, Random.Range(-70f, 70f), 0f); land = 0.35f; return; }
        if (PickSpot(0.7f, 1.6f, out spot)) Jump(spot, 0.42f, 0.4f);
        else wait = 1f;
    }

    void Look(Vector3 at, float dt)
    {
        Vector3 d = Flat(at - transform.position);
        if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 300f * dt);
    }

    void Away(Vector3 danger)
    {
        Vector3 d = Flat(transform.position - danger);
        if (d.sqrMagnitude < 0.01f) d = Random.onUnitSphere;
        d = Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f) * d.normalized;
        for (int i = 0; i < 6; i++)
        {
            Vector3 p = transform.position + d * Random.Range(1.3f, 2f);
            if (Clear(p)) { Jump(p, 0.3f, 0.6f); return; }
            d = Quaternion.Euler(0f, 55f, 0f) * d;
        }
        Jump(transform.position, 0.3f, 0.7f);   // cornered: jumps on the spot
    }

    void Jump(Vector3 spot, float time, float high)
    {
        state = State.Hop;
        t = 0f;
        from = transform.position;
        to = Ground(spot);
        hopTime = time * Random.Range(0.9f, 1.15f);
        hopHigh = high * Random.Range(0.85f, 1.2f);
        Vector3 d = Flat(to - from);
        if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
    }

    void Hop(float dt)
    {
        t += dt / hopTime;
        float k = Mathf.Clamp01(t);
        transform.position = Vector3.Lerp(from, to, k) + Vector3.up * (hopHigh * 4f * k * (1f - k));
        float up = Mathf.Cos(k * Mathf.PI);     // stretched on the way up, round at the top, stretched again before it lands
        float s = Mathf.Abs(up) * 0.22f - 0.05f;
        visual.localScale = new Vector3(1f - s * 0.6f, 1f + s, 1f - s * 0.6f);
        visual.localRotation = Quaternion.Euler(-up * 16f, 0f, 0f);
        if (k < 1f) return;
        visual.localRotation = Quaternion.identity;
        land = 1f;
        state = State.Sit;
        Vector3 danger;
        if (scared && hopsLeft-- > 0 && Threat(5.5f, out danger)) { Away(danger); return; }
        wait = scared ? Random.Range(0.8f, 1.6f) : Random.value < 0.45f ? 0.12f : Random.Range(0.8f, 3f);
    }
}
