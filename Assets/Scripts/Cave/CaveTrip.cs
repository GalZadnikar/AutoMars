using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// Going down into a cave and back up.
///
/// The cave is its own scene (Assets/Scenes/Cave.unity, made by Tools > AutoMars > Cave > Build Cave Scene).
/// It is loaded ADDITIVELY next to the surface scene and lies far away from it (CaveLevel at z = 600), so the
/// surface keeps everything it has: inventory, tool levels, base, piles, tutorial. (No save system yet, so a
/// normal scene switch would throw all of that away.) While the player is in the cave:
///  - the surface's sun is off; the cave's own lights and volume take over,
///  - ambient light, fog and the camera background come from the CaveLevel,
///  - fog of war, the pipe and the air countdown are off, the tutorial's guide arrow is taken over,
///  - a light circle from above follows the player.
/// Leaving puts all of it back, unloads the cave scene (every visit starts fresh) and puts the player at the
/// entrance's exit point. Anything spawned in the cave (wave enemies) is moved into the cave scene so it goes too.
///
/// The way in / out is a rope: the player hops into the hole and slides down a rope into the cave's light shaft;
/// to leave he shoots the rope up the shaft and is pulled out, popping out of the hole on the surface.
public static class CaveTrip
{
    public const string DefaultScene = "Cave";

    public static bool InCave { get; private set; }
    /// Moving in or out (portals and the debug buttons wait).
    public static bool Busy { get; private set; }
    public static CaveLevel Level { get; private set; }
    public static Scene CaveScene { get; private set; }
    /// The player picked up the cave's diamond on this visit (lost if he is knocked out before getting out).
    public static bool HasDiamond;
    /// Gems paid for getting out with the diamond.
    public static int DiamondReward = 15;

    public static event Action Entered, Exited;
    /// The player climbed out with the diamond (not knocked out on the way).
    public static event Action DiamondSecured;
    /// Off = no gems for the diamond: a listener of DiamondSecured hands out its own reward (the ship's power crystal).
    public static bool PaysGems = true;

    static Runner runner;
    static Saved saved;
    static CavePortal entrance;
    static LineRenderer rope;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        InCave = false; Busy = false; Level = null; CaveScene = default; HasDiamond = false;
        Entered = null; Exited = null; DiamondSecured = null; PaysGems = true; runner = null; saved = null; entrance = null; rope = null;
    }

    /// Go into the cave. `from` = the entrance (the player hops into it and comes back out of it);
    /// null = no animation, come back out where he stands now (debug button).
    public static void Enter(CavePortal from, string scene = DefaultScene)
    {
        if (InCave || Busy) return;
        entrance = from;
        Run().StartCoroutine(EnterRoutine(string.IsNullOrEmpty(scene) ? DefaultScene : scene));
    }

    /// Back to the surface. `shaft` = the cave exit he climbs out of (rope animation); null = just fade (debug).
    public static void Exit(CavePortal shaft = null)
    {
        if (!InCave || Busy) return;
        Run().StartCoroutine(ExitRoutine(shaft, false));
    }

    // ------------------------------------------------------------------ in

    static IEnumerator EnterRoutine(string sceneName)
    {
        Busy = true;
        UIState.Cinematic = true;
        var player = Player();

        if (player != null && entrance != null) yield return HopInto(player, entrance.transform.position);
        else
        {
            CinematicOverlay.Fade(Color.black, 1f, 0.35f);
            yield return new WaitForSecondsRealtime(0.4f);
        }

        var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
        if (op == null)
        {
            Debug.LogError("[CaveTrip] can't load scene '" + sceneName + "' (is it in Build Settings?)");
            if (player != null) Freeze(player, false);
            CinematicOverlay.Fade(Color.black, 0f, 0.3f);
            UIState.Cinematic = false; Busy = false;
            yield break;
        }
        while (!op.isDone) yield return null;
        yield return null;   // let the cave's Start() run (CaveLevel rebuilds its ground, sand samples it)

        CaveScene = SceneManager.GetSceneByName(sceneName);
        Level = CaveLevel.Current;
        if (Level == null) Debug.LogWarning("[CaveTrip] the cave scene has no CaveLevel");
        HasDiamond = false;

        saved = new Saved();
        saved.returnPos = player != null ? player.position : Vector3.zero;
        saved.returnRot = player != null ? player.rotation : Quaternion.identity;

        // the surface's sun(s) off: the cave has its own
        foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.enabled && l.type == LightType.Directional && l.gameObject.scene != CaveScene) { l.enabled = false; saved.lights.Add(l); }

        saved.fog = FogOfWar.Instance;
        if (saved.fog != null) saved.fog.enabled = false;   // also lets FogHideable show everything
        saved.pipeWasDisabled = PipeTether.Disabled;
        PipeTether.Disabled = true;
        saved.air = AirSupply.Instance;
        if (saved.air != null) { saved.airWasEnabled = saved.air.enabled; saved.air.enabled = false; }
        GuideArrow.Override(null);   // no tutorial trail in here

        saved.SaveRender();
        if (Level != null) Level.ApplyLook();

        if (player != null)
        {
            Vector3 from = player.position;
            Vector3 to = Level != null ? Level.SpawnPosition : from;
            Quaternion rot = Level != null ? Level.SpawnRotation : player.rotation;
            float drop = Level != null ? 5f : 0f;
            Teleport(player, to + Vector3.up * drop, rot);
            Freeze(player, true);
            WarpCameras(player, to - from);
            if (Level != null) saved.lamp = Level.AddLamp(player);
            yield return null;
            CinematicOverlay.Fade(Color.black, 0f, 0.5f);
            if (drop > 0f) yield return RopeDown(player, to, drop);
            Freeze(player, false);
            Teleport(player, to, rot);
        }
        else
        {
            yield return null;
            CinematicOverlay.Fade(Color.black, 0f, 0.5f);
        }

        InCave = true;
        Entered?.Invoke();
        PlayerHealth.Respawned -= OnRespawned;
        PlayerHealth.Respawned += OnRespawned;

        UIState.Cinematic = false;
        if (Level != null && !string.IsNullOrEmpty(Level.displayName))
            GameToast.Show(Level.displayName, Level.titleColor);
        yield return new WaitForSecondsRealtime(0.4f);
        Busy = false;
    }

    // ------------------------------------------------------------------ out

    /// Knocked out in the cave: PlayerHealth already put him at the base, so just leave (no teleport).
    static void OnRespawned()
    {
        if (InCave && !Busy) Run().StartCoroutine(ExitRoutine(null, true));
    }

    static IEnumerator ExitRoutine(CavePortal shaft, bool knockedOut)
    {
        Busy = true;
        UIState.Cinematic = true;
        PlayerHealth.Respawned -= OnRespawned;
        var player = Player();

        if (knockedOut) CinematicOverlay.SetFade(Color.black, 1f);
        else if (player != null && shaft != null) yield return ClimbOut(player, shaft);
        else
        {
            CinematicOverlay.Fade(Color.black, 1f, 0.35f);
            yield return new WaitForSecondsRealtime(0.4f);
        }

        bool popOut = false;
        Vector3 hole = Vector3.zero, outAt = Vector3.zero;
        GuideArrow.EndOverride();
        if (saved != null)
        {
            foreach (var l in saved.lights) if (l != null) l.enabled = true;
            if (saved.fog != null) saved.fog.enabled = true;
            PipeTether.Disabled = saved.pipeWasDisabled;
            if (saved.air != null) { saved.air.enabled = saved.airWasEnabled; saved.air.Refill(); }
            saved.RestoreRender();
            if (saved.lamp != null) UnityEngine.Object.Destroy(saved.lamp.gameObject);

            if (player != null && !knockedOut)
            {
                Vector3 from = player.position;
                outAt = entrance != null ? entrance.ExitPosition : saved.returnPos;
                outAt.y = GroundUtil.Height(outAt, outAt.y) + 0.05f;
                Quaternion rot = entrance != null ? entrance.ExitRotation : saved.returnRot;
                Vector3 to = outAt;
                if (entrance != null)
                {
                    popOut = true;
                    hole = entrance.transform.position;
                    hole.y = GroundUtil.Height(hole, hole.y);
                    to = hole + Vector3.down * 1.2f;
                }
                Teleport(player, to, rot);
                if (popOut) Freeze(player, true);
                WarpCameras(player, outAt - from);
            }
        }

        if (CaveScene.IsValid() && CaveScene.isLoaded)
        {
            var op = SceneManager.UnloadSceneAsync(CaveScene);
            if (op != null) while (!op.isDone) yield return null;
        }
        GroundUtil.Refresh();

        bool diamond = HasDiamond;
        HasDiamond = false;
        InCave = false;
        Level = null;
        CaveScene = default;
        saved = null;
        Exited?.Invoke();

        yield return null;
        CinematicOverlay.Fade(Color.black, 0f, 0.5f);
        if (popOut && player != null) yield return PopOut(player, hole, outAt);
        if (player != null) { Freeze(player, false); if (popOut) Teleport(player, outAt, player.rotation); }
        UIState.Cinematic = false;

        if (diamond && !knockedOut)
        {
            if (PaysGems)
            {
                if (Economy.Instance != null) Economy.Instance.Add(ResourceKind.Gems, DiamondReward);
                GameToast.Show("DIAMOND SECURED!  +" + DiamondReward + " GEMS", new Color(1f, 0.5f, 0.95f));
            }
            DiamondSecured?.Invoke();
        }
        else if (diamond) GameToast.Show(PaysGems ? "THE DIAMOND WAS LOST IN THE CAVE" : "THE CORE IS STILL IN THE CAVE", new Color(1f, 0.45f, 0.35f));
        yield return new WaitForSecondsRealtime(0.4f);
        Busy = false;
    }

    // ------------------------------------------------------------------ rope moves

    /// Surface: a hop into the hole, sinking into it while the screen goes black.
    static IEnumerator HopInto(Transform player, Vector3 hole)
    {
        Freeze(player, true);
        Vector3 a = player.position;
        hole.y = GroundUtil.Height(hole, hole.y);
        Vector3 b = hole + Vector3.down * 1.6f;
        Vector3 look = hole - a; look.y = 0f;
        if (look.sqrMagnitude > 0.01f) player.rotation = Quaternion.LookRotation(look);
        const float T = 0.55f;
        bool fading = false;
        for (float t = 0f; t < 1f; t += Time.deltaTime / T)
        {
            float e = t * t;
            player.position = Vector3.Lerp(a, b, e) + Vector3.up * Mathf.Sin(Mathf.Clamp01(t * 1.4f) * Mathf.PI) * 0.9f;
            if (!fading && t > 0.25f) { fading = true; CinematicOverlay.Fade(Color.black, 1f, 0.3f); }
            yield return null;
        }
        player.position = b;
        yield return new WaitForSecondsRealtime(0.15f);
    }

    /// Cave: slides down the rope into the light shaft.
    static IEnumerator RopeDown(Transform player, Vector3 ground, float drop)
    {
        Vector3 top = ground + Vector3.up * 14f;
        var r = Rope();
        const float T = 0.7f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / T)
        {
            float e = 1f - (1f - t) * (1f - t);   // slows down at the bottom
            player.position = ground + Vector3.up * drop * (1f - e);
            SetRope(r, Hand(player), top);
            yield return null;
        }
        player.position = ground;
        CombatFX.Hit(ground + Vector3.up * 0.1f, Vector3.up, new Color(0.5f, 0.45f, 0.42f), 0.9f);
        // the rope is pulled back up
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.3f)
        {
            SetRope(r, Vector3.Lerp(Hand(player), top, t * t), top);
            yield return null;
        }
        r.enabled = false;
    }

    /// Cave: shoots the rope up the shaft, hooks it, and is pulled up out of sight while the screen goes black.
    static IEnumerator ClimbOut(Transform player, CavePortal shaft)
    {
        Freeze(player, true);
        Vector3 c = shaft.transform.position;
        Vector3 start = player.position;
        Vector3 top = new Vector3(start.x, c.y + 14f, start.z);
        var r = Rope();
        // shoot
        CombatFX.Muzzle(Hand(player), Vector3.up, new Color(1f, 0.85f, 0.5f));
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
        {
            SetRope(r, Hand(player), Vector3.Lerp(Hand(player), top, 1f - (1f - t) * (1f - t)));
            yield return null;
        }
        SetRope(r, Hand(player), top);
        CameraShake.Kick(0.12f, null, 0.15f);
        yield return new WaitForSeconds(0.18f);
        // pulled up
        const float T = 1.2f;
        bool fading = false;
        for (float t = 0f; t < 1f; t += Time.deltaTime / T)
        {
            float y = 10f * t * t;
            float sway = Mathf.Sin(t * 9f) * 0.12f * (1f - t);
            player.position = start + new Vector3(sway, y, 0f);
            SetRope(r, Hand(player), top);
            if (!fading && t > 0.5f) { fading = true; CinematicOverlay.Fade(Color.black, 1f, 0.35f); }
            yield return null;
        }
        r.enabled = false;
        yield return new WaitForSecondsRealtime(0.1f);
    }

    /// Surface: pops out of the hole and lands at the exit point.
    static IEnumerator PopOut(Transform player, Vector3 hole, Vector3 land)
    {
        Vector3 a = hole + Vector3.down * 1.2f;
        Vector3 look = land - hole; look.y = 0f;
        if (look.sqrMagnitude > 0.01f) player.rotation = Quaternion.LookRotation(look);
        const float T = 0.6f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / T)
        {
            player.position = Vector3.Lerp(a, land, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 2f;
            yield return null;
        }
        player.position = land;
        CombatFX.Hit(land + Vector3.up * 0.1f, Vector3.up, new Color(0.8f, 0.62f, 0.45f), 0.9f);
    }

    static Vector3 Hand(Transform player) => player.position + Vector3.up * 1.5f + player.forward * 0.15f;

    static LineRenderer Rope()
    {
        if (rope == null)
        {
            var go = new GameObject("Cave Rope");
            go.transform.SetParent(Run().transform, false);
            rope = go.AddComponent<LineRenderer>();
            rope.useWorldSpace = true;
            rope.positionCount = 2;
            rope.widthMultiplier = 0.06f;
            rope.numCapVertices = 2;
            rope.shadowCastingMode = ShadowCastingMode.Off;
            rope.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            rope.startColor = rope.endColor = new Color(0.85f, 0.72f, 0.5f);
        }
        rope.enabled = true;
        return rope;
    }

    static void SetRope(LineRenderer r, Vector3 a, Vector3 b) { r.SetPosition(0, a); r.SetPosition(1, b); }

    /// No walking, no gravity while a rope move runs.
    static void Freeze(Transform player, bool on)
    {
        var jc = player.GetComponent<JoystickPlayerController>();
        if (jc != null) jc.enabled = !on;
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = !on;
    }

    // ------------------------------------------------------------------ helpers

    static Transform Player()
    {
        if (PlayerHealth.Instance != null) return PlayerHealth.Instance.transform;
        var go = GameObject.FindWithTag("Player");
        return go != null ? go.transform : null;
    }

    static void Teleport(Transform player, Vector3 pos, Quaternion rot)
    {
        var cc = player.GetComponent<CharacterController>();
        bool ccOn = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false;
        player.position = pos;
        if (cc != null) cc.enabled = ccOn;
        player.rotation = rot;
    }

    /// The follow camera jumps with the player instead of flying 600 m.
    static void WarpCameras(Transform target, Vector3 delta)
    {
        foreach (var vc in UnityEngine.Object.FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            vc.OnTargetObjectWarped(target, delta);
            vc.PreviousStateIsValid = false;
        }
    }

    static Runner Run()
    {
        if (runner == null)
        {
            var go = new GameObject("[CaveTrip]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            runner = go.AddComponent<Runner>();
        }
        return runner;
    }

    class Runner : MonoBehaviour
    {
        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        /// A whole new game scene was loaded (e.g. PLAY INTRO) while in the cave: forget the trip.
        void OnSceneLoaded(Scene s, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            StopAllCoroutines();
            if (rope != null) rope.enabled = false;
            if (InCave || Busy) { InCave = false; Busy = false; Level = null; CaveScene = default; saved = null; HasDiamond = false; UIState.Cinematic = false; }
            GuideArrow.EndOverride();
            PlayerHealth.Respawned -= OnRespawned;
        }
    }

    /// What the cave changed on the surface, to put back on the way out.
    class Saved
    {
        public readonly List<Light> lights = new List<Light>();
        public FogOfWar fog;
        public bool pipeWasDisabled;
        public AirSupply air;
        public bool airWasEnabled;
        public Light lamp;
        public Vector3 returnPos;
        public Quaternion returnRot;

        AmbientMode ambientMode;
        Color ambientSky, ambientEquator, ambientGround, ambientLight;
        float ambientIntensity;
        bool fogOn;
        FogMode fogMode;
        Color fogColor;
        float fogDensity, fogStart, fogEnd;
        Camera cam;
        CameraClearFlags clear;
        Color background;

        public void SaveRender()
        {
            ambientMode = RenderSettings.ambientMode;
            ambientSky = RenderSettings.ambientSkyColor;
            ambientEquator = RenderSettings.ambientEquatorColor;
            ambientGround = RenderSettings.ambientGroundColor;
            ambientLight = RenderSettings.ambientLight;
            ambientIntensity = RenderSettings.ambientIntensity;
            fogOn = RenderSettings.fog;
            fogMode = RenderSettings.fogMode;
            fogColor = RenderSettings.fogColor;
            fogDensity = RenderSettings.fogDensity;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
            cam = Camera.main;
            if (cam != null) { clear = cam.clearFlags; background = cam.backgroundColor; }
        }

        public void RestoreRender()
        {
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            RenderSettings.ambientGroundColor = ambientGround;
            RenderSettings.ambientLight = ambientLight;
            RenderSettings.ambientIntensity = ambientIntensity;
            RenderSettings.fog = fogOn;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            if (cam != null) { cam.clearFlags = clear; cam.backgroundColor = background; }
        }
    }
}
