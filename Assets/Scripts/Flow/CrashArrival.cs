using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;

/// Start of the game scene, right after the space intro (about 5 seconds, no control):
///   1 the white flash of the intro fades out; the ship streaks down from the sky, burning
///   2 it hits the ground short of its resting place, explodes in dust and skids into the pose it has in the scene
///   3 the astronaut is thrown out of the wreck and lands where the Player stands in the scene
///   4 the camera blends to the normal follow camera, the bars slide away, the HUD fades in: control
/// Plays when the scene was loaded by the intro, and (for testing) also when Play is pressed in this scene
/// if `playWhenStartedDirectly` is on. SKIP jumps to the end.
/// Built by Tools > AutoMars > Flow > Setup Crash Site.
public class CrashArrival : MonoBehaviour
{
    /// True from Awake until the player gets control (other scripts wait for it: the ship's FX, its popup).
    public static bool Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; }

    [Tooltip("Also play when Play is pressed in this scene directly (not coming from the intro)")]
    public bool playWhenStartedDirectly = true;

    [Header("Scene")]
    public CrashedShip ship;
    public Transform player;
    [Tooltip("A CinemachineCamera with no Body / Aim: this script moves it. Higher priority than the follow camera")]
    public CinemachineCamera arrivalCamera;
    [Tooltip("The gameplay HUD canvas; hidden during the arrival")]
    public Canvas hudCanvas;

    [Header("1 Fall")]
    [Tooltip("Where the ship comes from, relative to its resting place")]
    public Vector3 fallFrom = new Vector3(-8f, 32f, 48f);
    public float fallTime = 2.0f;
    public float spinSpeed = 420f;

    [Header("2 Crash")]
    public float skidDistance = 7f;
    public float skidTime = 0.85f;
    public float skidHop = 0.8f;
    public float crashShake = 1.6f;

    [Header("3 Player")]
    public float ejectDelay = 0.35f;
    public float ejectTime = 1.0f;
    public float ejectHeight = 4.5f;

    [Header("4 Hand-off")]
    [Tooltip("Arrival camera position relative to the ship's resting place. It looks at the middle between the wreck and where the player lands")]
    public Vector3 cameraOffset = new Vector3(3f, 6.5f, -17f);
    public float blendTime = 1.4f;
    public float holdBeforeBlend = 0.4f;
    [Tooltip("Caption shown from the player's landing until control (empty = none)")]
    [TextArea] public string hint = "Your ship is wrecked!\nGo and check the damage.";
    public Color hintColor = new Color(1f, 0.84f, 0.29f);

    [Header("FX prefabs")]
    public GameObject fireTrail;
    public GameObject smokeTrail;
    public GameObject impactExplosion;
    public GameObject impactDust;
    public GameObject skidDust;
    public GameObject landDust;

    [Header("UI")]
    public TMP_FontAsset font;
    public Material fontMaterial;

    // runtime
    Vector3 shipRestPos, playerRestPos;
    Quaternion shipRestRot, playerRestRot;
    readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    readonly List<GameObject> trails = new List<GameObject>();
    CanvasGroup hud;
    CinemachineBrain brain;
    CinemachineBlendDefinition savedBlend;
    JoystickPlayerController controller;
    CharacterController body;
    Vector3 lookAt, lookVel, compose;
    bool done;
    // systems paused while the arrival plays
    bool pipeWasDisabled, airWasEnabled;
    AirSupply air;
    FogOfWar fog;
    Color fogColor;
    float fogExplored;

    void Awake()
    {
        bool play = GameFlow.ArrivingFromIntro || playWhenStartedDirectly;
        GameFlow.ArrivingFromIntro = false;
        if (ship == null || player == null || arrivalCamera == null) play = false;
        Active = play;
        UIState.Cinematic = play;
        if (!play)
        {
            if (arrivalCamera != null) arrivalCamera.gameObject.SetActive(false);
            enabled = false;
        }
    }

    void OnDestroy()
    {
        if (Active) { Active = false; UIState.Cinematic = false; }
        if (enabled && !done) PipeTether.Disabled = pipeWasDisabled;   // left mid-way (scene unloaded / play stopped)
    }

    void Start()
    {
        CinematicOverlay.SetFont(font, fontMaterial);
        bool fromIntro = CinematicOverlay.FadeAlpha > 0.5f;   // the intro's white flash is still on screen
        if (fromIntro) CinematicOverlay.Fade(Color.white, 0f, GameFlow.IntroSkipped ? 0.35f : 0.9f);
        else { CinematicOverlay.SetFade(Color.black, 1f); CinematicOverlay.Fade(Color.black, 0f, 0.5f); }
        CinematicOverlay.Bars(true, fromIntro ? 0.01f : 0.4f);
        CinematicOverlay.Skip(Skip);

        shipRestPos = ship.transform.position;
        shipRestRot = ship.transform.rotation;
        playerRestPos = player.position;
        Vector3 toShip = shipRestPos - playerRestPos; toShip.y = 0f;
        playerRestRot = toShip.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toShip.normalized, Vector3.up) : player.rotation;

        controller = player.GetComponent<JoystickPlayerController>();
        body = player.GetComponent<CharacterController>();
        if (controller != null) controller.enabled = false;
        if (body != null) body.enabled = false;
        foreach (var r in player.GetComponentsInChildren<Renderer>())
            if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }

        if (hudCanvas != null)
        {
            hud = hudCanvas.GetComponent<CanvasGroup>();
            if (hud == null) hud = hudCanvas.gameObject.AddComponent<CanvasGroup>();
            hud.alpha = 0f; hud.interactable = false; hud.blocksRaycasts = false;
        }

        // the pipe and the air would react to the scripted player moves; the fog of war would black out
        // everything outside the player's sight (the sky included). All three come back at the hand-off.
        pipeWasDisabled = PipeTether.Disabled;
        PipeTether.Disabled = true;
        air = player.GetComponent<AirSupply>();
        if (air != null) { airWasEnabled = air.enabled; air.enabled = false; }
        fog = FogOfWar.Instance;
        if (fog != null)
        {
            fogColor = fog.fogColor; fogExplored = fog.exploredBrightness;
            fog.fogColor = Color.white; fog.exploredBrightness = 1f;   // the fog pass multiplies by white = no fog
        }

        if (Camera.main != null) brain = Camera.main.GetComponent<CinemachineBrain>();
        if (brain != null) savedBlend = brain.DefaultBlend;

        arrivalCamera.gameObject.SetActive(true);
        arrivalCamera.transform.position = shipRestPos + cameraOffset;
        compose = Vector3.Lerp(shipRestPos, playerRestPos, 0.5f) + Vector3.up * 1.8f;
        lookAt = compose + Vector3.up * 5f;   // some sky at the top: the ship comes in from there
        AimCamera(0f, true);

        StartCoroutine(Run());
    }

    // ---------------------------------------------------------------- sequence

    IEnumerator Run()
    {
        Transform s = ship.transform;
        Vector3 from = shipRestPos + fallFrom;
        Vector3 flat = new Vector3(-fallFrom.x, 0f, -fallFrom.z).normalized;   // the way it travels on the ground
        Vector3 touch = shipRestPos - flat * skidDistance;
        float clearance = shipRestPos.y - GroundUtil.Height(shipRestPos, shipRestPos.y - 0.4f);
        touch.y = GroundUtil.Height(touch, shipRestPos.y) + clearance;

        trails.Add(Attach(fireTrail, s, new Vector3(0f, 0.3f, -1.2f), 1.6f));
        trails.Add(Attach(smokeTrail, s, new Vector3(0f, 0.5f, -1.8f), 2f));

        // 1 FALL
        float roll = 0f;
        Vector3 prev = from;
        for (float t = 0f; t < fallTime; t += Time.deltaTime)
        {
            float u = t / fallTime;
            float p = u * 0.4f + u * u * 0.6f;
            Vector3 pos = Vector3.Lerp(from, touch, p) + Vector3.up * Mathf.Sin(p * Mathf.PI) * 3f;
            Vector3 vel = pos - prev; prev = pos;
            s.position = pos;
            roll += spinSpeed * Time.deltaTime;
            if (vel.sqrMagnitude > 0.0001f)
                s.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            lookAt = Vector3.SmoothDamp(lookAt, Vector3.Lerp(compose + Vector3.up * 3f, pos, 0.45f), ref lookVel, 0.15f);
            AimCamera(u * 0.3f, false);
            yield return null;
        }

        // 2 CRASH
        s.position = touch;
        Spawn(impactExplosion, touch, 1.6f);
        Spawn(impactDust, touch, 2.2f);
        CameraShake.Kick(crashShake, Vector3.up, 0.35f);
        foreach (var tr in trails) StopEmitting(tr);
        ship.StartDamageFX();

        Quaternion hitRot = s.rotation;
        float nextDust = 0f;
        for (float t = 0f; t < skidTime; t += Time.deltaTime)
        {
            float u = t / skidTime;
            float k = 1f - (1f - u) * (1f - u);   // slows down
            Vector3 pos = Vector3.Lerp(touch, shipRestPos, k);
            pos.y += Mathf.Sin(Mathf.Clamp01(u * 1.8f) * Mathf.PI) * skidHop;
            s.position = pos;
            s.rotation = Quaternion.Slerp(hitRot, shipRestRot, 1f - (1f - u) * (1f - u) * (1f - u));
            if (t >= nextDust) { Spawn(skidDust, new Vector3(pos.x, GroundUtil.Height(pos, pos.y), pos.z), 1.3f); nextDust = t + 0.12f; }
            lookAt = Vector3.SmoothDamp(lookAt, Vector3.Lerp(compose, pos, 0.6f), ref lookVel, 0.18f);
            AimCamera(0.3f + u * 0.2f, false);
            yield return null;
        }
        s.position = shipRestPos;
        s.rotation = shipRestRot;
        CameraShake.Kick(crashShake * 0.35f, Vector3.up, 0.2f);

        for (float w = 0f; w < ejectDelay; w += Time.deltaTime)
        {
            lookAt = Vector3.SmoothDamp(lookAt, Vector3.Lerp(compose, shipRestPos, 0.4f), ref lookVel, 0.2f);
            AimCamera(0.5f, false);
            yield return null;
        }

        // 3 PLAYER thrown out
        Vector3 ejectFrom = shipRestPos + Vector3.up * 1.6f;
        Vector3 dir = playerRestPos - ejectFrom; dir.y = 0f;
        Quaternion faceAway = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : playerRestRot;
        ShowPlayer();
        Spawn(landDust, ejectFrom, 1f);
        for (float t = 0f; t < ejectTime; t += Time.deltaTime)
        {
            float u = t / ejectTime;
            Vector3 pos = Vector3.Lerp(ejectFrom, playerRestPos, u) + Vector3.up * (4f * ejectHeight * u * (1f - u));
            player.position = pos;
            float flip = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.85f)) * 360f;
            Quaternion air = faceAway * Quaternion.Euler(flip, 0f, 0f);
            player.rotation = Quaternion.Slerp(air, playerRestRot, Mathf.InverseLerp(0.8f, 1f, u));
            lookAt = Vector3.SmoothDamp(lookAt, Vector3.Lerp(compose, pos, 0.4f), ref lookVel, 0.2f);
            AimCamera(0.5f + u * 0.3f, false);
            yield return null;
        }
        player.position = playerRestPos;
        player.rotation = playerRestRot;
        Spawn(landDust, playerRestPos, 1.3f);
        CameraShake.Kick(0.35f, Vector3.up, 0.15f);
        if (!string.IsNullOrEmpty(hint)) CinematicOverlay.Caption(hint, hintColor, holdBeforeBlend + blendTime + 0.6f);

        for (float w = 0f; w < holdBeforeBlend; w += Time.deltaTime)
        {
            lookAt = Vector3.SmoothDamp(lookAt, compose, ref lookVel, 0.25f);
            AimCamera(0.8f, false);
            yield return null;
        }

        // 4 HAND-OFF
        if (brain != null) brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendTime);
        arrivalCamera.enabled = false;
        CinematicOverlay.Bars(false, blendTime * 0.8f);   // the caption stays until its time is up
        CinematicOverlay.Heat(0f);
        CinematicOverlay.Skip(null);
        StartCoroutine(FogBack(blendTime));
        for (float w = 0f; w < blendTime; w += Time.deltaTime) yield return null;
        Finish();
    }

    void Skip()
    {
        if (done) return;
        StopAllCoroutines();
        foreach (var tr in trails) if (tr != null) Destroy(tr);
        trails.Clear();
        ship.transform.SetPositionAndRotation(shipRestPos, shipRestRot);
        ship.StartDamageFX();
        player.SetPositionAndRotation(playerRestPos, playerRestRot);
        ShowPlayer();
        if (brain != null) brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
        arrivalCamera.enabled = false;
        CinematicOverlay.SetFade(Color.black, 1f);
        CinematicOverlay.Fade(Color.black, 0f, 0.4f);
        CinematicOverlay.Clear(0.3f);
        if (!string.IsNullOrEmpty(hint)) CinematicOverlay.Caption(hint, hintColor, 2.6f);
        StartCoroutine(FogBack(0.4f));
        StartCoroutine(FinishNextFrame());
    }

    IEnumerator FinishNextFrame()
    {
        yield return null;
        yield return null;
        Finish();
    }

    void Finish()
    {
        if (done) return;
        done = true;
        if (brain != null) brain.DefaultBlend = savedBlend;
        arrivalCamera.gameObject.SetActive(false);
        if (body != null) body.enabled = true;
        if (controller != null) controller.enabled = true;
        PipeTether.Disabled = pipeWasDisabled;
        if (air != null) air.enabled = airWasEnabled;
        Active = false;
        UIState.Cinematic = false;
        CinematicOverlay.Skip(null);
        if (hud != null) StartCoroutine(FadeHud());
        ship.ShowMarker(true);
    }

    IEnumerator FadeHud()
    {
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.5f)
        {
            hud.alpha = t;
            yield return null;
        }
        hud.alpha = 1f; hud.interactable = true; hud.blocksRaycasts = true;
    }

    // the fog of war closes in while the camera blends to the follow camera
    IEnumerator FogBack(float seconds)
    {
        if (fog == null) yield break;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.01f, seconds))
        {
            float k = t * t * (3f - 2f * t);
            fog.fogColor = Color.Lerp(Color.white, fogColor, k);
            fog.exploredBrightness = Mathf.Lerp(1f, fogExplored, k);
            yield return null;
        }
        fog.fogColor = fogColor;
        fog.exploredBrightness = fogExplored;
    }


    // ---------------------------------------------------------------- helpers

    void ShowPlayer()
    {
        foreach (var r in hiddenRenderers) if (r != null) r.enabled = true;
        hiddenRenderers.Clear();
    }

    // the camera drifts a little towards the crash site over the sequence (push = 0..1)
    // the camera drifts a little towards the crash site over the sequence (push = 0..1)
    void AimCamera(float push, bool snap)
    {
        var t = arrivalCamera.transform;
        Vector3 basePos = shipRestPos + cameraOffset;
        Vector3 pushed = Vector3.Lerp(basePos, compose, push * 0.25f);
        t.position = snap ? pushed : Vector3.Lerp(t.position, pushed, Time.deltaTime * 3f);
        t.rotation = Quaternion.LookRotation(lookAt - t.position, Vector3.up);
    }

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
        if (prefab == null) return null;
        var go = Instantiate(prefab, parent);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var main = ps.main;
            main.loop = true;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            if (em.rateOverDistance.constant < 0.01f) em.rateOverDistance = Mathf.Max(2f, em.rateOverTime.constant * 0.15f);
            if (!ps.isPlaying) ps.Play();
        }
        return go;
    }

    static void StopEmitting(GameObject go)
    {
        if (go == null) return;
        go.transform.SetParent(null, true);
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(go, 5f);
    }
}
