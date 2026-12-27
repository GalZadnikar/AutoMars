using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// PIPE RIDING - next to a built pipe of a pump mission a RIDE button shows over the pipe. Press it: the player
/// hops onto the pipe and slides along it (in the direction he is facing). He comes off when
///   - the button is pressed again (it says JUMP OFF while riding),
///   - the pipe ends, or
///   - the next section is not built or is broken (also when the one under him breaks).
/// He can still shoot while riding. E on the keyboard does the same as the button (editor).
/// Lives on the player; PumpMission adds it when a scene has a pump mission.
[DefaultExecutionOrder(20)]
public class PipeRider : MonoBehaviour
{
    public static PipeRider Instance { get; private set; }
    /// On a pipe (or hopping on / off it): the walk controller stands still meanwhile.
    public static bool Riding => Instance != null && Instance.mode != Mode.None;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Tooltip("The button shows when the player is this close to a built pipe (m, from the pipe's middle line)")]
    public float mountRange = 1.9f;
    [Tooltip("Metres per second on the pipe (walking is 5)")]
    public float rideSpeed = 7.5f;
    public string rideText = "RIDE";
    public string dropText = "JUMP OFF";
    [Tooltip("He lands this far to the side of the pipe")]
    public float dropSide = 1.4f;
    public Vector3 buttonOffset = new Vector3(0f, 1.7f, 0f);
    public Vector3 ridingButtonOffset = new Vector3(0f, 3.3f, 0f);

    enum Mode { None, HopOn, Ride, HopOff }
    Mode mode;
    PumpMission mission, nearMission;
    int index, nearIndex;
    float t, nearT, dir = 1f, k, cooldown;
    Vector3 hopFrom, hopTo;
    CharacterController cc;
    JoystickPlayerController walk;
    WorldButton button;
    TMP_Text buttonLabel;
    Transform anchor;
    ParticleSystem sparks;
    int shown;   // 0 none, 1 RIDE, 2 JUMP OFF

    /// Makes sure the player has a PipeRider (called by every PumpMission).
    public static PipeRider Ensure()
    {
        if (Instance != null) return Instance;
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc == null) return null;
        var r = pc.GetComponent<PipeRider>();
        return r != null ? r : pc.gameObject.AddComponent<PipeRider>();
    }

    void Awake()
    {
        Instance = this;
        cc = GetComponent<CharacterController>();
        walk = GetComponent<JoystickPlayerController>();
        anchor = new GameObject("Pipe Ride Button Anchor").transform;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (anchor != null) Destroy(anchor.gameObject);
        if (button != null) Destroy(button.gameObject);
    }

    void OnDisable()
    {
        if (mode != Mode.None) { mode = Mode.None; if (cc != null) cc.enabled = true; }
        SetButton(0);
    }

    // ------------------------------------------------------------------ every frame

    void Update()
    {
        float dt = Time.deltaTime;
        cooldown -= dt;
        bool blocked = UIState.ModalOpen || UIState.BuildMode || UIState.Cinematic || PlayerHealth.KnockedOut || Monowheel.Riding;

        switch (mode)
        {
            case Mode.None:
                if (blocked || cooldown > 0f || EnemyLeech.PlayerHeld || !FindNear()) { SetButton(0); break; }
                anchor.position = Point(nearMission.sections[nearIndex], nearT);
                SetButton(1);
                if (KeyPressed()) Mount();
                break;

            case Mode.HopOn:
                k += dt / 0.18f;
                if (!Section.Usable) { Drop(); break; }
                Place(Vector3.Lerp(hopFrom, RidePoint(), Mathf.Clamp01(k)) + Vector3.up * (Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * 0.45f));
                if (k >= 1f) { mode = Mode.Ride; if (sparks != null) sparks.Play(); }
                break;

            case Mode.Ride:
                if (EnemyLeech.PlayerHeld) { mode = Mode.None; StopSparks(); SetButton(0); break; }   // the leech has him now
                if (PlayerHealth.KnockedOut || UIState.Cinematic) { Drop(); break; }
                SetButton(2);
                if (KeyPressed()) { Drop(); break; }
                Step(dt);
                break;

            case Mode.HopOff:
                k += dt / 0.26f;
                float e = Mathf.Clamp01(k);
                Place(Vector3.Lerp(hopFrom, hopTo, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.5f));
                if (k >= 1f)
                {
                    mode = Mode.None;
                    cooldown = 0.35f;
                    if (cc != null) cc.enabled = true;
                    if (walk != null) walk.Push(Vector3.zero);
                }
                break;
        }
    }

    PipeSection Section => mission.sections[index];

    static Vector3 Point(PipeSection s, float u) => Vector3.Lerp(s.A, s.B, u);

    /// Where his feet are on the pipe.
    Vector3 RidePoint()
    {
        var s = Section;
        return Point(s, t) + s.transform.up * (s.pipeRadius + 0.02f);
    }

    void Place(Vector3 p) { transform.position = p; }

    // ------------------------------------------------------------------ finding a pipe

    bool FindNear()
    {
        nearMission = null;
        float best = mountRange * mountRange;
        Vector3 me = transform.position;
        foreach (var m in PumpMission.All)
        {
            if (m == null || m.sections == null) continue;
            for (int i = 0; i < m.sections.Length; i++)
            {
                var s = m.sections[i];
                if (s == null || !s.Usable) continue;
                Vector3 a = s.A, ab = s.B - a;
                Vector3 am = me - a;
                ab.y = 0f; am.y = 0f;
                float u = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(am, ab) / ab.sqrMagnitude) : 0f;
                float d = (am - ab * u).sqrMagnitude;
                if (d >= best) continue;
                best = d; nearMission = m; nearIndex = i; nearT = u;
            }
        }
        // where a piece has to be built or repaired right now the button would only hide the price
        if (nearMission != null)
            foreach (var s in nearMission.sections)
            {
                if (s == null || s.Current == PipeSection.State.Built) continue;
                Vector3 d = s.transform.TransformPoint(s.ringOffset) - me; d.y = 0f;
                if (d.sqrMagnitude < 4.5f * 4.5f) return false;
            }
        return nearMission != null;
    }

    // ------------------------------------------------------------------ riding

    void Mount()
    {
        if (nearMission == null || mode != Mode.None) return;
        mission = nearMission;
        index = nearIndex;
        t = nearT;
        var s = Section;
        Vector3 along = s.B - s.A; along.y = 0f;
        dir = Vector3.Dot(transform.forward, along) >= 0f ? 1f : -1f;
        // standing at an end and facing off it: ride the other way instead of dropping at once
        if (Ahead(dir) < 1f && Ahead(-dir) > 1f) dir = -dir;
        hopFrom = transform.position;
        k = 0f;
        mode = Mode.HopOn;
        if (cc != null) cc.enabled = false;
        if (sparks == null) MakeSparks();
        SetButton(2);
    }

    /// Metres of whole pipe ahead in a direction, from where he is (up to a few sections).
    float Ahead(float d)
    {
        float m = (d > 0f ? 1f - t : t) * Section.length;
        for (int i = index + (int)d; i >= 0 && i < mission.sections.Length && m < 6f; i += (int)d)
        {
            var s = mission.sections[i];
            if (s == null || !s.Usable) break;
            m += s.length;
        }
        return m;
    }

    void Step(float dt)
    {
        var s = Section;
        if (s == null || !s.Usable) { Drop(); return; }
        float move = rideSpeed * dt;
        while (move > 0f)
        {
            float left = (dir > 0f ? 1f - t : t) * s.length;
            if (move < left) { t += dir * move / s.length; break; }
            // the end of this section: on to the next one, if it is there and whole
            move -= left;
            t = dir > 0f ? 1f : 0f;
            int next = index + (int)dir;
            var n = next >= 0 && next < mission.sections.Length ? mission.sections[next] : null;
            if (n == null || !n.Usable || (Point(n, dir > 0f ? 0f : 1f) - Point(s, t)).sqrMagnitude > 1f)
            {
                Place(RidePoint());
                Drop();
                return;
            }
            index = next;
            s = n;
            t = dir > 0f ? 0f : 1f;
        }
        Place(RidePoint());
        Vector3 fwd = (s.B - s.A) * dir; fwd.y = 0f;
        if (fwd.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(fwd), 720f * dt);
    }

    /// Off the pipe, to the side (toward the camera when there is room).
    public void Drop()
    {
        if (mode == Mode.None || mode == Mode.HopOff) return;
        StopSparks();
        SetButton(0);
        Vector3 along = mission != null && Section != null ? Section.B - Section.A : transform.forward;
        along.y = 0f;
        Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
        var cam = Camera.main;
        if (cam != null && Vector3.Dot(side, cam.transform.forward) > 0f) side = -side;   // toward the camera
        hopFrom = transform.position;
        hopTo = Land(hopFrom + side * dropSide);
        if (SandField.All.Count > 0 && SandField.BlockedAt(hopTo)) hopTo = Land(hopFrom - side * dropSide);
        k = 0f;
        mode = Mode.HopOff;
    }

    static Vector3 Land(Vector3 p)
    {
        p.y = GroundUtil.Height(p, p.y - 0.8f) + 0.05f;
        return p;
    }

    // ------------------------------------------------------------------ button and sparks

    static bool KeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        return kb != null && kb.eKey.wasPressedThisFrame;
#else
        return false;
#endif
    }

    void SetButton(int want)
    {
        if (want == shown) return;
        if (want != 0 && button == null && !MakeButton()) return;
        shown = want;
        if (button == null) return;
        if (want == 0) { button.Hide(); return; }
        if (buttonLabel != null) buttonLabel.text = want == 1 ? rideText : dropText;
        if (want == 1) button.Show(anchor, buttonOffset, Mount);
        else button.Show(transform, ridingButtonOffset, Drop);
    }

    // the same look as the other world buttons (a copy of BUILD BOTS); a plain one when the scene has none
    bool MakeButton()
    {
        button = WorldButton.MakeKit("RideButton", dropText, out buttonLabel, false);   // (as wide as the longer text)
        if (button != null) return true;
        var pi = GetComponent<PlayerInteractions>();
        GameObject go;
        if (pi != null && pi.factoryButton != null)
        {
            go = Instantiate(pi.factoryButton.gameObject, pi.factoryButton.transform.parent);
            go.name = "RideButton";
            go.SetActive(false);
            button = go.GetComponent<WorldButton>();
            buttonLabel = go.GetComponentInChildren<TMP_Text>(true);
            return button != null;
        }
        var canvas = GameObject.Find("UI Canvas");
        if (canvas == null) return false;
        go = new GameObject("RideButton", typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(canvas.transform, false);
        ((RectTransform)go.transform).sizeDelta = new Vector2(330f, 120f);
        var img = go.AddComponent<Image>();
        img.color = new Color(1f, 0.62f, 0.15f);
        var b = go.AddComponent<Button>();
        b.targetGraphic = img;
        var lg = new GameObject("Label", typeof(RectTransform));
        lg.layer = 5;
        lg.transform.SetParent(go.transform, false);
        var lrt = (RectTransform)lg.transform;
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
        var txt = lg.AddComponent<TextMeshProUGUI>();
        txt.fontSize = 46f;
        txt.fontStyle = FontStyles.Bold;
        txt.alignment = TextAlignmentOptions.Center;
        txt.raycastTarget = false;
        buttonLabel = txt;
        go.SetActive(false);
        button = go.AddComponent<WorldButton>();
        button.button = b;
        return true;
    }

    void MakeSparks()
    {
        var go = new GameObject("Pipe Ride Sparks");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0.05f, -0.15f);
        go.transform.localRotation = Quaternion.Euler(-25f, 180f, 0f);
        sparks = go.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = sparks.main;
        m.loop = true; m.playOnAwake = false;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.55f, 0.2f));
        m.gravityModifier = 1.2f;
        m.maxParticles = 60;
        var em = sparks.emission; em.rateOverTime = 45f;
        var sh = sparks.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 28f; sh.radius = 0.08f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Resources.Load<Material>("FX/ParticleSoft");
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void StopSparks()
    {
        if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
}
