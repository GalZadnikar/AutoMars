using UnityEngine;

/// The root of a cave scene: where the player arrives and how the cave looks while he is in it.
/// CaveTrip applies the look on the way in and puts the surface's back on the way out.
/// (The cave scene's own Lighting settings are only for looking at it in the editor; keep them the same.)
[DefaultExecutionOrder(-500)]
public class CaveLevel : MonoBehaviour
{
    public static CaveLevel Current { get; private set; }

    public string displayName = "DUST CAVE";
    public Color titleColor = new Color(0.55f, 0.9f, 1f);
    [Tooltip("Where the player stands after coming down (the light shaft / exit)")]
    public Transform spawnPoint;

    [Header("Look (applied while the player is in here)")]
    public Color ambientSky = new Color(0.30f, 0.28f, 0.34f);
    public Color ambientEquator = new Color(0.21f, 0.18f, 0.18f);
    public Color ambientGround = new Color(0.09f, 0.08f, 0.08f);
    public Color fogColor = new Color(0.035f, 0.03f, 0.035f);
    [Tooltip("Fog starts this far from the camera (m)")]
    public float fogStart = 24f;
    [Tooltip("...and is solid here: the far side of the cave fades into the dark")]
    public float fogEnd = 52f;
    [Tooltip("Camera background (keep it like the fog colour)")]
    public Color background = new Color(0.035f, 0.03f, 0.035f);

    [Header("Light circle around the player (a spot light high above him)")]
    [Tooltip("Seen from the game camera it is a steady bright circle on the ground, like the sight circle outside. "
           + "High up so the helmet is not much brighter than the ground (a lamp at head height made a hot spot).")]
    public Color lampColor = new Color(1f, 0.93f, 0.82f);
    public float lampIntensity = 450f;   // URP falls off with distance squared: 16 m up needs a big number
    [Tooltip("Radius of the bright circle on the ground (m)")]
    public float lampRadius = 4.5f;
    [Range(0f, 1f), Tooltip("Soft edge: 0 = hard rim, 1 = fades from the centre")]
    public float lampSoftness = 0.35f;
    public float lampHeight = 16f;

    [Header("Dust in the air (follows the player)")]
    public Material dustMaterial;
    public int dustRate = 30;
    public Color dustColor = new Color(1f, 0.9f, 0.75f, 0.35f);

    public Vector3 SpawnPosition
    {
        get
        {
            Vector3 p = spawnPoint != null ? spawnPoint.position : transform.position;
            p.y = GroundUtil.Height(p, p.y) + 0.05f;
            return p;
        }
    }
    public Quaternion SpawnRotation => Quaternion.Euler(0f, spawnPoint != null ? spawnPoint.eulerAngles.y : 0f, 0f);

    ParticleSystem dust;
    Transform follow;

    void Awake() { Current = this; }

    void OnDestroy() { if (Current == this) Current = null; }

    void Start()
    {
        // The ground built itself while the scene was loading, maybe before its zones (pillars, burrows) were
        // there: build it once more now. Runs before every other Start (sand samples the ground in its Start).
        foreach (var g in FindObjectsByType<LowPolyGround>(FindObjectsSortMode.None))
            if (g.gameObject.scene == gameObject.scene) g.Build();
        GroundUtil.Refresh();
        GroundUtil.MarkChanged();
        if (dustRate > 0) MakeDust();
    }

    void LateUpdate()
    {
        if (dust == null) return;
        if (follow == null && PlayerHealth.Instance != null) follow = PlayerHealth.Instance.transform;
        if (follow != null) dust.transform.position = follow.position + Vector3.up * 2f;
    }

    public void ApplyLook()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSky;
        RenderSettings.ambientEquatorColor = ambientEquator;
        RenderSettings.ambientGroundColor = ambientGround;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogStartDistance = fogStart;
        RenderSettings.fogEndDistance = fogEnd;
        var cam = Camera.main;
        if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = background; }
    }

    /// A spot light straight above the player, pointing down: a steady circle of light that keeps the focus
    /// on him. CaveTrip removes it on the way out.
    public Light AddLamp(Transform player)
    {
        var go = new GameObject("Cave Light Circle");
        go.transform.SetParent(player, false);
        go.transform.localPosition = new Vector3(0f, lampHeight, 0f);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // the player only turns around Y: stays pointing down
        var l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = lampColor;
        l.intensity = lampIntensity;
        l.range = lampHeight * 1.5f;
        float outer = Mathf.Atan(lampRadius / lampHeight) * Mathf.Rad2Deg * 2f;
        l.spotAngle = outer;
        l.innerSpotAngle = outer * (1f - lampSoftness);
        l.shadows = LightShadows.None;
        return l;
    }

    void MakeDust()
    {
        var go = new GameObject("Cave Dust");
        go.transform.SetParent(transform, false);
        dust = go.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
        main.startColor = dustColor;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        main.gravityModifier = 0.002f;
        var em = dust.emission;
        em.rateOverTime = dustRate;
        var sh = dust.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(26f, 5f, 26f);
        var noise = dust.noise;
        noise.enabled = true;
        noise.strength = 0.15f;
        noise.frequency = 0.25f;
        var col = dust.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (dustMaterial != null) r.sharedMaterial = dustMaterial;
        dust.Play();
    }
}
