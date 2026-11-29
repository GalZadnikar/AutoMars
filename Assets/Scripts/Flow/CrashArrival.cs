using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;

/// Start of the game scene, right after the space intro (about 5 seconds, no control):
///   1 the white flash of the intro fades out; the ship streaks down from the sky, burning
///   2 it hits the ground short of its resting place, explodes in dust and skids into the pose it has in the scene
///   3 at that first hit the astronaut is thrown out of the wreck (while it still skids) and lands where the Player stands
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

    [Header("2b Crash dressing (no ground rebuild: particles, thrown pieces, dirt lumps)")]
    [Tooltip("Props thrown out of the ship at the first impact (cargo, parts). Each is scaled to Debris Size")]
    public GameObject[] debrisProps;
    [Tooltip("Biggest side of a thrown prop (m), random between x and y")]
    public Vector2 debrisSize = new Vector2(0.55f, 0.9f);
        public float debrisSpeed = 8f;
    [Tooltip("How many thrown pieces trail smoke while they fly")]
    public int smokingPieces = 2;
    [Tooltip("Dirt clods thrown up at the impact (mesh particles)")]
    public int dirtClods = 40;
    [Tooltip("Dirt clumps thrown onto the crater rim and the trench walls. They stay")]
    public int furrowLumps = 12;
    [Tooltip("The ground mesh is dented: crater at the hit, trench with dirt walls along the skid (collider rebuilt once)")]
    public CrashGround groundDent = new CrashGround();
    [Tooltip("Same seed = same layout of the wreckage every time")]
    public int debrisSeed = 7;

    [Header("3 Player")]
    public float ejectDelay = 0.35f;
    public float ejectTime = 1.0f;
    public float ejectHeight = 4.5f;
    [Tooltip("Size of the smoke trail on the player while flying (0 = none)")]
    public float ejectSmoke = 0.7f;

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
    FogRevealer shipEye;
    Color fogColor;
    float fogExplored;
    // crash dressing
    bool dressed, dentBaked;
    Vector3 touchPos, skidDir;
    Transform dressRoot;
    Material groundMat, rockMat;
    readonly List<PopIn> lumps = new List<PopIn>();
    readonly List<float> lumpAlong = new List<float>();   // 0..1 along the skid; <0 = impact ring
    readonly List<DebrisPiece> debris = new List<DebrisPiece>();
    GameObject playerSmoke;
    bool ejecting;

    void Awake()
    {
        bool play = (GameFlow.ArrivingFromIntro || playWhenStartedDirectly) && !DevStart.SkipTutorial;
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
        if (enabled && !done) { PipeTether.Disabled = pipeWasDisabled; if (shipEye != null) shipEye.enabled = true; }
        CrashFX.ExtraHeight = null;   // left mid-way (scene unloaded / play stopped)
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
        // the falling ship would light (and, with the pipe off, remember) a band along its whole flight path
        shipEye = ship.GetComponent<FogRevealer>();
        if (shipEye != null) shipEye.enabled = false;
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
        skidDir = flat;
        float clearance = shipRestPos.y - GroundUtil.Height(shipRestPos, shipRestPos.y - 0.4f);
        touch.y = GroundUtil.Height(touch, shipRestPos.y) + clearance;
        touchPos = touch;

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

        // 2 CRASH (first ground hit) - the astronaut is thrown out right now, while the ship still skids
        s.position = touch;
        Spawn(impactExplosion, touch, 1.6f);
        Spawn(impactDust, touch, 2.2f);
        Dress();
        CameraShake.Kick(crashShake, Vector3.up, 0.35f);
        foreach (var tr in trails) StopEmitting(tr);
        ship.StartDamageFX();
        ejecting = true;
        StartCoroutine(EjectPlayer(touch + Vector3.up * 1.6f));

        Quaternion hitRot = s.rotation;
        float nextDust = 0f, nextDig = 0.25f;
        for (float t = 0f; t < skidTime; t += Time.deltaTime)
        {
            float u = t / skidTime;
            float k = 1f - (1f - u) * (1f - u);   // slows down
            Vector3 pos = Vector3.Lerp(touch, shipRestPos, k);
            pos.y += Mathf.Sin(Mathf.Clamp01(u * 1.8f) * Mathf.PI) * skidHop;
            s.position = pos;
            s.rotation = Quaternion.Slerp(hitRot, shipRestRot, 1f - (1f - u) * (1f - u) * (1f - u));
            PopLumps(k);
            if (k >= nextDig) { groundDent.Apply(k); nextDig += 0.25f; }   // dig the trench in a few steps behind the ship
            if (t >= nextDust)
            {
                Vector3 g = new Vector3(pos.x, GroundUtil.Height(pos, pos.y), pos.z);
                Spawn(skidDust, g, 1.3f);
                // clods sprayed off to the sides, less as it slows down
                Vector3 side = Vector3.Cross(Vector3.up, flat) * (nextDust % 0.24f < 0.12f ? 1f : -1f);
                CrashFX.DirtBurst(g + side * 1.2f, side + flat * 0.4f, groundMat, Mathf.RoundToInt(Mathf.Lerp(8f, 2f, u)), Mathf.Lerp(7f, 3f, u), 0.3f);
                nextDust = t + 0.12f;
            }
            Vector3 focus = Vector3.Lerp(compose, pos, 0.6f);
            if (ejecting) focus = Vector3.Lerp(focus, player.position, 0.35f);   // keep the flying astronaut in frame
            lookAt = Vector3.SmoothDamp(lookAt, focus, ref lookVel, 0.18f);
            AimCamera(0.3f + u * 0.2f, false);
            yield return null;
        }
        s.position = shipRestPos;
        s.rotation = shipRestRot;
        PopLumps(1f);
        FinishDent();
        CameraShake.Kick(crashShake * 0.35f, Vector3.up, 0.2f);

        // wait for the astronaut to land (if the flight is longer than the skid)
        while (ejecting)
        {
            lookAt = Vector3.SmoothDamp(lookAt, Vector3.Lerp(compose, player.position, 0.4f), ref lookVel, 0.2f);
            AimCamera(0.6f, false);
            yield return null;
        }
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

    // 3 PLAYER thrown out of the wreck at the first impact; runs alongside the skid (camera is driven by Run)
    IEnumerator EjectPlayer(Vector3 ejectFrom)
    {
        for (float w = 0f; w < ejectDelay; w += Time.deltaTime) yield return null;
        Vector3 p0 = ship.transform.position + Vector3.up * 1.6f;   // leaves from where the ship is now
        ShowPlayer();
        Spawn(landDust, p0, 1f);
        if (ejectSmoke > 0f) playerSmoke = Attach(smokeTrail, player, new Vector3(0f, 0.9f, 0f), ejectSmoke);
        const float midBody = 0.9f;   // flip around the belly, not the feet
        for (float t = 0f; t < ejectTime; t += Time.deltaTime)
        {
            float u = t / ejectTime;
            Vector3 pos = Vector3.Lerp(p0, playerRestPos, u) + Vector3.up * (4f * ejectHeight * u * (1f - u));
            // blown out of the wreck: faces the ship's resting place and does one backflip,
            // so it lands already facing the right way (no turn at the end)
            float flip = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.85f)) * 360f;
            Quaternion rot = playerRestRot * Quaternion.Euler(-flip, 0f, 0f);
            player.rotation = rot;
            player.position = pos + Vector3.up * midBody - rot * (Vector3.up * midBody);
            yield return null;
        }
        player.position = playerRestPos;
        player.rotation = playerRestRot;
        StopEmitting(playerSmoke); playerSmoke = null;
        Spawn(landDust, playerRestPos, 1.3f);
        CrashFX.DirtBurst(playerRestPos, Vector3.zero, groundMat, 6, 3.5f, 0.2f);
        CameraShake.Kick(0.35f, Vector3.up, 0.15f);
        ejecting = false;
    }

    void Skip()
    {
        if (done) return;
        StopAllCoroutines();
        foreach (var tr in trails) if (tr != null) Destroy(tr);
        trails.Clear();
        ship.transform.SetPositionAndRotation(shipRestPos, shipRestRot);
        ship.StartDamageFX();
        if (playerSmoke != null) { Destroy(playerSmoke); playerSmoke = null; }
        if (!dressed)
        {
            skidDir = new Vector3(-fallFrom.x, 0f, -fallFrom.z).normalized;
            touchPos = shipRestPos - skidDir * skidDistance;
            touchPos.y = GroundUtil.Height(touchPos, shipRestPos.y);
            Dress(false);
        }
        foreach (var d in debris) if (d != null && d.enabled) d.SimulateToRest();
        PopLumps(1f, true);
        FinishDent();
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
        if (shipEye != null) shipEye.enabled = true;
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


    // ---------------------------------------------------------------- crash dressing

    /// First impact: dirt clods fly, wreckage is thrown out, the dirt lumps of the furrow are laid out
    /// (the impact ring pops up now, the ones along the skid as the ship slides past them).
    void Dress(bool effects = true)
    {
        if (dressed) return;
        dressed = true;
        var rnd = new System.Random(debrisSeed);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        var ground = FindFirstObjectByType<LowPolyGround>();
        if (ground != null)
        {
            var mats = ground.GetComponent<MeshRenderer>().sharedMaterials;
            groundMat = mats.Length > 0 ? mats[0] : null;
            rockMat = mats.Length > 1 ? mats[1] : groundMat;
        }
        dressRoot = new GameObject("Crash Site Dressing").transform;
        Vector3 flat = skidDir, side = Vector3.Cross(Vector3.up, flat);
        Vector3 groundTouch = new Vector3(touchPos.x, GroundUtil.Height(touchPos, touchPos.y), touchPos.z);

        // dent the ground: the crater now (hidden by the explosion), the trench step by step during the skid
        if (groundDent != null && groundDent.Begin(groundTouch, flat, Vector3.Distance(new Vector3(groundTouch.x, 0f, groundTouch.z), new Vector3(shipRestPos.x, 0f, shipRestPos.z))))
        {
            groundDent.Apply(effects ? 0f : 1f);
            CrashFX.ExtraHeight = groundDent.FinalOffset;   // pieces landing before the collider is rebuilt
        }

        // furrow: a ring of mounds where it hit, then two rows along the skid (not under the resting ship)
        if (groundMat != null)
            for (int i = 0; i < furrowLumps; i++)
            {
                bool ring = i < furrowLumps / 3;
                Vector3 p; float along, w, h;
                if (ring)
                {
                    float a = R(0f, Mathf.PI * 2f), r = groundDent.craterRadius * R(1f, 1.3f);   // on the crater rim
                    p = groundTouch + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    along = -1f; w = R(0.4f, 0.8f); h = R(0.25f, 0.45f);
                }
                else
                {
                    along = R(0.15f, 0.65f);
                    p = Vector3.Lerp(groundTouch, shipRestPos, along) + side * ((i % 2 == 0 ? 1f : -1f) * groundDent.trenchHalfWidth * R(1.3f, 1.8f)) + flat * R(-0.3f, 0.3f);   // on the trench walls
                    w = R(0.35f, 0.7f); h = R(0.2f, 0.4f);
                }
                var lump = CrashFX.Lump(dressRoot, p, w, h, R(0f, 360f), rnd.NextDouble() < 0.5 ? groundMat : rockMat, i);
                lumps.Add(lump); lumpAlong.Add(along);
                if (ring) lump.Play(!effects);
            }

        if (effects)
        {
            CrashFX.DirtBurst(groundTouch, flat * 0.5f, groundMat, Mathf.RoundToInt(dirtClods * 0.6f), 11f, 0.45f);
            CrashFX.DirtBurst(groundTouch, flat * 0.5f, rockMat, Mathf.RoundToInt(dirtClods * 0.4f), 9f, 0.35f);
        }

        // wreckage: cargo thrown out, mostly to the sides
        var pieces = new List<GameObject>(); var rests = new List<float>();
        if (debrisProps != null)
            foreach (var pf in debrisProps)
            {
                float size = R(debrisSize.x, debrisSize.y);
                var pr = CrashFX.Prop(pf, size);
                if (pr != null) { pieces.Add(pr); rests.Add(size * 0.3f); }
            }
        for (int i = 0; i < pieces.Count; i++)
        {
            pieces[i].transform.SetParent(dressRoot, true);
            Vector3 dir = (flat * R(0.2f, 0.8f) + side * (i % 2 == 0 ? 1f : -1f) * R(0.5f, 1.1f)).normalized;
            Vector3 vel = dir * debrisSpeed * R(0.5f, 1f) + Vector3.up * R(5f, 9f);
            var d = CrashFX.Throw(pieces[i], groundTouch + Vector3.up * 0.8f, vel, rests[i], rnd);
            if (effects && i < smokingPieces)
            {
                var sm = Attach(smokeTrail, d.transform, Vector3.zero, 0.5f / Mathf.Max(0.05f, d.transform.lossyScale.x));
                if (sm != null) sm.name = "Debris Smoke";
            }
            if (effects) d.landed = OnDebrisLanded;
            debris.Add(d);
        }
    }

    void OnDebrisLanded(DebrisPiece d)
    {
        Vector3 g = d.transform.position; g.y = CrashFX.GroundY(g, g.y + 1f);
        Spawn(skidDust, g, 0.6f);
        CrashFX.DirtBurst(g, Vector3.zero, groundMat, 4, 3f, 0.18f);
        var sm = d.transform.Find("Debris Smoke");
        if (sm != null) StopEmitting(sm.gameObject);
    }

    /// Trench fully dug, collider rebuilt once (one short hitch, inside the crash shake).
    void FinishDent()
    {
        if (groundDent == null || !groundDent.Ready || dentBaked) return;
        dentBaked = true;
        groundDent.Apply(1f);
        groundDent.Bake();
        CrashFX.ExtraHeight = null;
    }

    /// Pops the furrow lumps the ship has slid past (k = 0..1 along the skid).
    void PopLumps(float k, bool instant = false)
    {
        for (int i = 0; i < lumps.Count; i++)
        {
            if (lumps[i] == null || lumpAlong[i] > k) continue;
            if (instant || lumps[i].transform.localScale == Vector3.zero) lumps[i].Play(instant);
            lumpAlong[i] = float.MaxValue;   // done
        }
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
