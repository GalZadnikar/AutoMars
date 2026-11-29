using UnityEngine;

/// Shows the player where to go:
///  - a trail of chevrons on the ground from the player towards the target. The chevrons keep flowing towards the
///    target (like a conveyor), so the way is easy to follow; the trail ends a bit before the target and fades
///    out when the player is close
///  - a ring on the ground and a bobbing 'V' marker over the target itself
///  - the same point as a yellow diamond on the minimap (Minimap.Goal)
///
///   GuideArrow.Point(ship.transform, 4f);   // 4 = "arrived" radius: the trail fades out inside it
///   GuideArrow.Clear();
/// Needs no setup: it creates itself the first time it is used.
public class GuideArrow : MonoBehaviour
{
    static GuideArrow instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    public static Color Colour = new Color(1f, 0.84f, 0.29f);
    /// Where the trail starts, in front of the player (m).
    public static float Ahead = 1.2f;
    /// Distance between two chevrons (m).
    public static float Spacing = 1.05f;
    /// Longest trail (m); past that the trail just ends (the marker over the target still shows the way).
    public static float MaxLength = 13f;
    /// How fast the chevrons flow towards the target (m/s).
    public static float FlowSpeed = 1.8f;
    /// Height of the bobbing 'V' marker over the target (m).
    public static float MarkerHeight = 2.6f;

    const int Pool = 14, RingSegments = 40;

    Transform player, target, trailRoot, beaconRoot;
    bool on, hadTarget;
    Vector3 point;
    float radius = 1.5f, alpha, ringRadius = -1f, flow;
    LineRenderer[] chevrons;
    LineRenderer ring, beam;

    public static void Point(Transform target, float arriveRadius = 1.5f)
    {
        if (target == null) { Clear(); return; }
        if (overriding) { Keep(target, target.position, arriveRadius); return; }
        Get().Set(target, target.position, arriveRadius);
    }

    public static void Point(Vector3 worldPoint, float arriveRadius = 1.5f)
    {
        if (overriding) { Keep(null, worldPoint, arriveRadius); return; }
        Get().Set(null, worldPoint, arriveRadius);
    }

    public static void Clear()
    {
        if (overriding) { keptOn = false; return; }
        Minimap.Goal = null;
        if (instance != null) instance.on = false;
    }

    // ---- override: something else (a cave) owns the arrow for a while; the tutorial's Point / Clear calls
    // are remembered meanwhile and put back by EndOverride.
    static bool overriding, keptOn;
    static Transform keptTarget;
    static Vector3 keptPoint;
    static float keptRadius;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOverride() { overriding = false; keptOn = false; keptTarget = null; }

    public static bool Overriding => overriding;

    /// Take the arrow over: point at `target` (null = show nothing).
    public static void Override(Transform target, float arriveRadius = 1.5f)
    {
        if (!overriding)
        {
            keptOn = instance != null && instance.on;
            if (keptOn) { keptTarget = instance.target; keptPoint = instance.point; keptRadius = instance.radius; }
            overriding = true;
        }
        if (target == null) { Minimap.Goal = null; if (instance != null) instance.on = false; }
        else Get().Set(target, target.position, arriveRadius);
    }

    /// Give the arrow back to whoever used it before (shows what they asked for meanwhile).
    public static void EndOverride()
    {
        if (!overriding) return;
        overriding = false;
        if (keptOn && (keptTarget != null || keptPoint != Vector3.zero)) Get().Set(keptTarget, keptTarget != null ? keptTarget.position : keptPoint, keptRadius);
        else Clear();
    }

    static void Keep(Transform t, Vector3 p, float r) { keptOn = true; keptTarget = t; keptPoint = p; keptRadius = r; }

    static GuideArrow Get()
    {
        if (instance == null) instance = new GameObject("Guide Arrow").AddComponent<GuideArrow>();
        return instance;
    }

    void Set(Transform t, Vector3 p, float r)
    {
        target = t;
        hadTarget = t != null;
        point = p;
        radius = Mathf.Max(0.3f, r);
        on = true;
    }

    void OnDestroy()
    {
        if (instance == this) { instance = null; Minimap.Goal = null; }
    }

    void Build()
    {
        var mat = Resources.Load<Material>("FX/ParticleSolid");
        trailRoot = new GameObject("Trail").transform;
        trailRoot.SetParent(transform, false);
        chevrons = new LineRenderer[Pool];
        for (int i = 0; i < Pool; i++)
        {
            var go = new GameObject("Chevron " + i);
            go.transform.SetParent(trailRoot, false);
            var lr = Line(go, mat, 0.15f);
            lr.useWorldSpace = false;
            lr.positionCount = 3;
            lr.SetPosition(0, new Vector3(-0.38f, -0.28f, 0f));
            lr.SetPosition(1, Vector3.zero);
            lr.SetPosition(2, new Vector3(0.38f, -0.28f, 0f));
            lr.alignment = LineAlignment.TransformZ;
            chevrons[i] = lr;
        }

        beaconRoot = new GameObject("Beacon").transform;
        beaconRoot.SetParent(transform, false);
        var rgo = new GameObject("Ring");
        rgo.transform.SetParent(beaconRoot, false);
        rgo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        ring = Line(rgo, mat, 0.1f);
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.positionCount = RingSegments;
        ring.alignment = LineAlignment.TransformZ;

        var bgo = new GameObject("Marker");
        bgo.transform.SetParent(beaconRoot, false);
        beam = Line(bgo, mat, 0.16f);
        beam.useWorldSpace = true;   // a 'V' that faces the camera, bobbing over the target
        beam.positionCount = 3;
    }

    static LineRenderer Line(GameObject go, Material mat, float width)
    {
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.widthMultiplier = width;
        lr.numCornerVertices = 2;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    void LateUpdate()
    {
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        if (on && hadTarget && target == null) on = false;   // the target is gone (picked up, destroyed)
        alpha = Mathf.MoveTowards(alpha, on ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        if (alpha <= 0.001f)
        {
            if (trailRoot != null && trailRoot.gameObject.activeSelf) { trailRoot.gameObject.SetActive(false); beaconRoot.gameObject.SetActive(false); }
            return;
        }
        if (trailRoot == null) Build();

        if (target != null) point = target.position;
        if (on) Minimap.Goal = point;
        Vector3 to = point - player.position; to.y = 0f;
        float dist = to.magnitude;
        Vector3 dir = dist > 0.01f ? to / dist : player.forward;

        // the trail: hidden in cinematic parts, fades out as he arrives
        float a = alpha * Mathf.Clamp01((dist - radius) / 1.5f) * (UIState.Cinematic || PlayerHealth.KnockedOut ? 0f : 1f);
        bool showTrail = a > 0.01f;
        if (trailRoot.gameObject.activeSelf != showTrail) trailRoot.gameObject.SetActive(showTrail);
        if (showTrail)
        {
            flow = Mathf.Repeat(flow + Time.deltaTime * FlowSpeed, Spacing);
            float end = Mathf.Min(MaxLength, dist - Mathf.Max(0.6f, radius * 0.7f));   // stops short of the target
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);   // lies flat, points along dir
            for (int i = 0; i < Pool; i++)
            {
                var lr = chevrons[i];
                float d = Ahead + flow + i * Spacing;
                // fade in at the player, fade out at the end of the trail
                float k = Mathf.Clamp01((d - Ahead) / 0.7f) * Mathf.Clamp01((end - d) / 1.2f);
                if (k <= 0.01f) { if (lr.enabled) lr.enabled = false; continue; }
                if (!lr.enabled) lr.enabled = true;
                Vector3 p = player.position + dir * d;
                p.y = GroundUtil.Height(p, player.position.y) + 0.12f;
                lr.transform.SetPositionAndRotation(p, rot);
                // a soft wave of light runs along with them
                float glow = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f - d * 2.2f);
                Color c = Colour; c.a = a * k * glow;
                lr.startColor = lr.endColor = c;
            }
        }

        // beacon at the target
        if (!beaconRoot.gameObject.activeSelf) beaconRoot.gameObject.SetActive(true);
        Vector3 g = point;
        g.y = GroundUtil.Height(g, point.y) + 0.1f;
        beaconRoot.position = g;
        float r = Mathf.Clamp(radius, 0.8f, 3f);
        if (!Mathf.Approximately(r, ringRadius))
        {
            ringRadius = r;
            for (int i = 0; i < RingSegments; i++)
            {
                float ang = i * Mathf.PI * 2f / RingSegments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f) * r);
            }
        }
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
        Color rc = Colour; rc.a = alpha * Mathf.Lerp(0.5f, 0.95f, pulse);
        ring.startColor = ring.endColor = rc;
        ring.transform.localScale = Vector3.one * (1f + 0.06f * pulse);
        var cam = Camera.main;
        Vector3 right = cam != null ? cam.transform.right : Vector3.right, up = cam != null ? cam.transform.up : Vector3.up;
        Vector3 tip = g + Vector3.up * (MarkerHeight + 0.25f * Mathf.Abs(Mathf.Sin(Time.time * 3.5f)));
        beam.SetPosition(0, tip + right * 0.4f + up * 0.45f);
        beam.SetPosition(1, tip);
        beam.SetPosition(2, tip - right * 0.4f + up * 0.45f);
        Color mc = Colour; mc.a = alpha;
        beam.startColor = beam.endColor = mc;
    }
}
