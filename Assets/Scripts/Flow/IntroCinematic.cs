using System.Collections;
using TMPro;
using UnityEngine;

/// The space intro (scene "Intro"). No player control, about 9 seconds, then the game scene.
///
///   1 CRUISE   the ship flies towards the red planet, the camera swings from in front of it to behind it
///   2 IMPACT   an asteroid hits the right side: explosion, flash, shake, the right engine dies
///   3 FALL     the ship tumbles towards the planet, smoking and burning; the planet fills the screen
///   4 ENTRY    orange heat at the screen edges, then a white flash -> the level (GameFlow.GameScene, CrashArrival)
///
/// Everything is driven from here (no Timeline): times, distances and captions are fields below.
/// Built by Tools > AutoMars > Flow > Build Intro Scene.
public class IntroCinematic : MonoBehaviour
{
    [System.Serializable]
    public class CaptionLine
    {
        public float time;
        [TextArea] public string text;
        public Color color = Color.white;
        public float duration = 2.5f;
    }

    [Header("Scene")]
    public Camera cam;
    public Transform ship;
    public Transform planet;
    [Tooltip("Optional: shown behind the ship in the first shot")]
    public Transform station;
    public Transform asteroid;

    [Header("1 Cruise")]
    public float cruiseTime = 3.4f;
    public float cruiseSpeed = 14f;
    [Tooltip("Camera angle around the ship at the start / end of the cruise (0 = right behind, 90 = right side, 180 = in front)")]
    public float camAngleStart = 125f, camAngleEnd = 18f;
    public float camDistance = 11f, camHeight = 2.6f;

    [Header("2 Impact")]
    [Tooltip("The asteroid shows up this long before it hits")]
    public float asteroidLead = 1.15f;
    public float asteroidSpin = 160f;
    public float impactShake = 0.7f;

    [Header("3 Fall")]
    public float fallTime = 3.9f;
    [Tooltip("Where on the planet the dive ends, in degrees up from the side facing the ship (bigger = more grazing, more horizon)")]
    public float entryAngle = 38f;
    [Tooltip("How far the hit throws the ship sideways before it turns towards the planet")]
    public float knockAmount = 26f;
    public float rollSpeed = 320f;
    [Tooltip("Height above the planet surface where the dive path ends (in planet radii). Below 0 = inside the planet: the white flash covers the last part, so the ship gets really close first")]
    public float endHeight = -0.15f;
    [Tooltip("The white flash starts when the ship is this close to the surface (world units)")]
    public float flashAltitude = 9f;

    [Header("4 Entry")]
    public float heatTime = 1.5f;
    public float flashTime = 0.65f;

    [Header("Captions")]
    public CaptionLine[] captions =
    {
        new CaptionLine { time = 0.5f, text = "Supply ship ARES-7.\nFinal approach to the Red Planet...", color = Color.white, duration = 2.8f },
        new CaptionLine { time = 3.45f, text = "WARNING! ASTEROID IMPACT!", color = new Color(1f, 0.32f, 0.25f), duration = 1.6f },
        new CaptionLine { time = 5.2f, text = "Engines failing... we're going down!", color = new Color(1f, 0.72f, 0.3f), duration = 2.2f },
    };

    [Header("FX prefabs")]
    public GameObject impactExplosion;
    public GameObject impactDebris;
    public GameObject impactSparks;
    public GameObject smokeTrail;
    public GameObject fireTrail;
    public GameObject engineSparks;
    public GameObject entryFire;
    [Tooltip("Particle material for the space dust that streaks past the camera")]
    public Material dustMaterial;

    [Header("UI")]
    public TMP_FontAsset font;
    public Material fontMaterial;

    // runtime
    float planetRadius = 60f;
    Vector3 start, cruiseDir, hitPoint, fallCtrl, fallEnd, knockDir, shipRight;
    float shake, rumble;
    bool finishing;
    ParticleSystem leftEngine, rightEngine;
    Transform heatShield;
    float roll;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        CinematicOverlay.SetFont(font, fontMaterial);
        CinematicOverlay.SetFade(Color.black, 1f);
        CinematicOverlay.Fade(Color.black, 0f, 0.8f);
        CinematicOverlay.Bars(true, 0.01f);
        CinematicOverlay.Skip(() => Finish(true));

        var pr = planet != null ? planet.GetComponentInChildren<Renderer>() : null;
        if (pr != null) planetRadius = pr.bounds.extents.x;

        start = ship.position;
        Vector3 toPlanet = (planet.position - start).normalized;
        // fly at the planet's upper half, so the dive ends on a slope with the horizon in view
        Vector3 aim = planet.position + Vector3.up * planetRadius * 0.55f;
        cruiseDir = (aim - start).normalized;
        hitPoint = start + cruiseDir * cruiseSpeed * cruiseTime;
        shipRight = Vector3.Cross(Vector3.up, cruiseDir).normalized;
        knockDir = (-shipRight * 0.85f - Vector3.up * 0.25f).normalized;

        // the dive ends above a point on the planet, rotated up from the side facing the hit point
        Vector3 facing = (hitPoint - planet.position).normalized;
        Vector3 axis = Vector3.Cross(facing, Vector3.up).normalized;
        Vector3 n = Quaternion.AngleAxis(-entryAngle, axis) * facing;
        if (Vector3.Dot(n, Vector3.up) < Vector3.Dot(facing, Vector3.up)) n = Quaternion.AngleAxis(entryAngle, axis) * facing;
        fallEnd = planet.position + n * planetRadius * (1f + endHeight);
        fallCtrl = hitPoint + knockDir * knockAmount + (fallEnd - hitPoint) * 0.25f;

        ship.rotation = Quaternion.LookRotation(cruiseDir, Vector3.up);
        FindEngines();
        if (asteroid != null) asteroid.gameObject.SetActive(false);
        if (station != null)
            station.position = start - cruiseDir * 70f - shipRight * 22f - Vector3.up * 10f;

        MakeSpaceDust();
        StartCoroutine(Run());
        StartCoroutine(Captions());
    }

    void FindEngines()
    {
        foreach (var ps in ship.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (ps.transform.parent == null) continue;
            float x = ship.InverseTransformPoint(ps.transform.position).x;
            if (x > 0.1f) rightEngine = ps; else if (x < -0.1f) leftEngine = ps;
        }
    }

    IEnumerator Captions()
    {
        float t0 = Time.time;
        foreach (var c in captions)
        {
            while (Time.time - t0 < c.time) yield return null;
            if (finishing) yield break;
            CinematicOverlay.Caption(c.text, c.color, c.duration);
        }
    }

    // ---------------------------------------------------------------- sequence

    IEnumerator Run()
    {
        // 1 CRUISE (the asteroid starts flying in during the last part)
        bool asteroidOut = false;
        Vector3 astFrom = hitPoint + shipRight * 38f + cruiseDir * 22f + Vector3.up * 7f;
        Vector3 astTo = hitPoint + shipRight * 1.6f + Vector3.up * 0.3f;
        for (float t = 0f; t < cruiseTime; t += Time.deltaTime)
        {
            if (finishing) yield break;
            float u = t / cruiseTime;
            ship.position = start + cruiseDir * cruiseSpeed * t;
            ship.rotation = Quaternion.LookRotation(cruiseDir, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.3f) * 4f);

            float k = Ease(u);
            float ang = Mathf.Lerp(camAngleStart, camAngleEnd, k) * Mathf.Deg2Rad;
            Vector3 off = (-cruiseDir * Mathf.Cos(ang) + shipRight * Mathf.Sin(ang)) * camDistance + Vector3.up * camHeight;
            // look a bit ahead of the ship only once the camera is behind it: portrait is narrow, and looking
            // ahead from the side pushes the ship out of the frame
            float behind = Mathf.Max(0f, Mathf.Cos(ang));
            Vector3 look = ship.position + cruiseDir * (18f * k * behind * behind);
            PlaceCamera(ship.position + off, look, Vector3.up);

            if (asteroid != null && t >= cruiseTime - asteroidLead)
            {
                if (!asteroidOut) { asteroid.gameObject.SetActive(true); asteroidOut = true; }
                float a = Mathf.InverseLerp(cruiseTime - asteroidLead, cruiseTime, t);
                asteroid.position = Vector3.Lerp(astFrom, astTo, a * a * 0.4f + a * 0.6f);
                asteroid.Rotate(new Vector3(0.6f, 1f, 0.3f), asteroidSpin * Time.deltaTime, Space.Self);
            }
            yield return null;
        }

        // 2 IMPACT
        Vector3 hitAt = hitPoint + shipRight * 1.4f;
        if (asteroid != null) asteroid.gameObject.SetActive(false);
        Spawn(impactExplosion, hitAt, 1.7f);
        Spawn(impactDebris, hitAt, 1.3f);
        Spawn(impactSparks, hitAt, 1.8f);
        shake = impactShake;
        CinematicOverlay.SetFade(Color.white, 0.75f);
        CinematicOverlay.Fade(Color.white, 0f, 0.25f);
        if (rightEngine != null) rightEngine.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Transform rightMount = rightEngine != null ? rightEngine.transform.parent : ship;
        Attach(engineSparks, rightMount, Vector3.zero, 1f);
        Attach(fireTrail, rightMount, new Vector3(0f, 0.2f, -0.4f), 1.1f);
        Attach(smokeTrail, rightMount, new Vector3(0f, 0.3f, -0.8f), 1.4f);
        Attach(smokeTrail, ship, new Vector3(-0.4f, 0.6f, 0.3f), 1.0f);

        // 3 FALL + 4 ENTRY
        // runs until the white flash is complete; the flash starts close to the surface (or late in the fall)
        float flashT = -1f;
        for (float t = 0f; t < fallTime * 1.5f; t += Time.deltaTime)
        {
            if (finishing) yield break;
            float u = Mathf.Min(1f, t / fallTime);
            float p = u * 0.5f + u * u * 0.5f;   // accelerating
            Vector3 pos = Bezier(hitPoint, fallCtrl, fallEnd, p);
            Vector3 tan = BezierTangent(hitPoint, fallCtrl, fallEnd, p).normalized;
            ship.position = pos;
            Vector3 radial = (pos - planet.position).normalized;
            float altitude = Vector3.Distance(pos, planet.position) - planetRadius;

            float spin = Mathf.Lerp(rollSpeed, rollSpeed * 0.55f, u);
            roll += spin * Time.deltaTime;
            Quaternion wobble = Quaternion.Euler(Mathf.Sin(t * 5.1f) * 9f, Mathf.Sin(t * 3.7f) * 12f, roll);
            ship.rotation = Quaternion.LookRotation(tan, radial) * wobble;

            // chase camera, levelled to the planet surface (radial up) so the horizon stays flat;
            // towards the end it tips down so the ground fills the screen under the curved horizon
            float back = Mathf.Lerp(9f, 6.5f, u), up = Mathf.Lerp(3.2f, 2.2f, u);
            Vector3 camUp = Vector3.Slerp(Vector3.up, radial, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.6f)));
            Vector3 side = Vector3.Cross(camUp, tan).normalized;
            Vector3 cpos = pos - tan * back + Vector3.ProjectOnPlane(camUp, tan).normalized * up + side * Mathf.Lerp(1.5f, 0.4f, u);
            Vector3 look = pos + tan * Mathf.Lerp(4f, 10f, u) - radial * Mathf.Lerp(0f, 3.5f, u * u);
            PlaceCamera(cpos, look, camUp);
            cam.fieldOfView = Mathf.Lerp(55f, 66f, u * u);

            rumble = Mathf.Lerp(0.04f, 0.24f, u * u);
            float left = fallTime - t;
            if (left < heatTime || altitude < flashAltitude * 4f)
            {
                CinematicOverlay.Heat(Mathf.Max(Mathf.InverseLerp(heatTime, 0.2f, left), Mathf.InverseLerp(flashAltitude * 4f, flashAltitude, altitude)) * 0.9f);
                if (heatShield == null) heatShield = MakeHeatShield();
            }
            if (heatShield != null)
            {
                heatShield.position = pos + tan * 1.5f;
                heatShield.rotation = Quaternion.LookRotation(radial, -tan);   // local up (where flames rise) points backwards
            }
            if (flashT < 0f && (t >= fallTime || altitude < flashAltitude))
            {
                flashT = 0f;
                CinematicOverlay.Fade(Color.white, 1f, flashTime);
            }
            if (flashT >= 0f)
            {
                flashT += Time.deltaTime;
                if (flashT >= flashTime) break;
            }
            yield return null;
        }
        Finish(false);
    }

    void Finish(bool skipped)
    {
        if (finishing && skipped) return;
        finishing = true;
        StartCoroutine(FinishRoutine(skipped));
    }

    IEnumerator FinishRoutine(bool skipped)
    {
        CinematicOverlay.Skip(null);
        CinematicOverlay.ClearCaption();
        if (skipped || CinematicOverlay.FadeAlpha < 0.99f)
        {
            CinematicOverlay.Fade(Color.white, 1f, skipped ? 0.3f : 0.15f);
            float w = skipped ? 0.32f : 0.17f;
            while (w > 0f) { w -= Time.unscaledDeltaTime; yield return null; }
        }
        CinematicOverlay.Heat(0f, true);   // the screen is white now: drop the glow before the next scene shows
        GameFlow.LoadGameFromIntro(skipped);
    }

    // ---------------------------------------------------------------- helpers

    void LateUpdate()
    {
        // shake on top of wherever the sequence put the camera this frame
        shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 1.1f);
        float a = shake + rumble;
        if (a <= 0f || cam == null) return;
        float t = Time.time * 22f;
        Vector3 o = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * 2f * a;
        cam.transform.position += cam.transform.rotation * o * 0.6f;
        cam.transform.rotation *= Quaternion.Euler(o.y * 2.2f, o.x * 2.2f, (Mathf.PerlinNoise(t * 0.7f, 5f) - 0.5f) * 5f * a);
    }

    void PlaceCamera(Vector3 pos, Vector3 look, Vector3 up)
    {
        cam.transform.position = pos;
        cam.transform.rotation = Quaternion.LookRotation(look - pos, up);
    }

    static float Ease(float u) => u * u * (3f - 2f * u);

    static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float s = 1f - t;
        return s * s * a + 2f * s * t * b + t * t * c;
    }

    static Vector3 BezierTangent(Vector3 a, Vector3 b, Vector3 c, float t)
        => 2f * (1f - t) * (b - a) + 2f * t * (c - b);

    static GameObject Spawn(GameObject prefab, Vector3 pos, float scale)
    {
        if (prefab == null) return null;
        var go = Instantiate(prefab, pos, Quaternion.identity);
        go.transform.localScale *= scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        Destroy(go, 6f);
        return go;
    }

    static GameObject Attach(GameObject prefab, Transform parent, Vector3 localPos, float scale)
    {
        if (prefab == null || parent == null) return null;
        var go = Instantiate(prefab, parent);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true;
            // the ship moves fast: emit by distance too, so the trail stays one continuous line
            var em = ps.emission;
            if (em.rateOverDistance.constant < 0.01f) em.rateOverDistance = Mathf.Max(2f, em.rateOverTime.constant * 0.15f);
            if (!ps.isPlaying) ps.Play();
        }
        return go;
    }

    Transform MakeHeatShield()
    {
        if (entryFire == null) return null;
        var go = Instantiate(entryFire);
        go.name = "Entry Fire";
        go.transform.localScale = Vector3.one * 1.1f;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
        }
        return go.transform;
    }

    // tiny specks around the camera that streak past while it flies (the skybox alone never moves)
    void MakeSpaceDust()
    {
        if (dustMaterial == null) return;
        var go = new GameObject("Space Dust");
        go.transform.SetParent(cam.transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, 30f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 2.2f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        main.startColor = new Color(0.85f, 0.9f, 1f, 0.75f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 600;
        var em = ps.emission;
        em.rateOverTime = 180f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(40f, 60f, 60f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.cameraVelocityScale = 0.06f;
        r.lengthScale = 1f;
        r.velocityScale = 0f;
        r.sharedMaterial = dustMaterial;
        ps.Play();
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if (ship == null || planet == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(ship.position, planet.position);
    }
#endif
}
