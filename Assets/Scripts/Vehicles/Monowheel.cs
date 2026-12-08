using System.Collections.Generic;
using UnityEngine;

/// MONOWHEEL - fast transport. The RIDE button on the HUD (MonowheelButton, F on the keyboard) puts the player into
/// the nearest monowheel; one further away than Call Distance rolls up to him first. The same button (GET OFF) puts
/// him down beside it, and it stays parked there.
///
/// While riding he drives faster than he walks, turns like a vehicle (it needs room at speed) and leans into the
/// turns. He has empty hands: no digging, no pickaxe, no shooting, no paying materials into circles, no picking up
/// trash or weapons, no buttons of buildings. Get off to do those. Enemies can still hit him.
/// Knocked out or grabbed by a leech: he is out of it at once.
///
/// The prefab (MonowheelBuilder): root (this, CharacterController) > Lean (tilts in turns) > Model (the pack's monowheel)
/// + Seat (where his hips go) + Grip L / Grip R (where his hands go). Move those three to fit another model.
[DefaultExecutionOrder(20)]
[RequireComponent(typeof(CharacterController))]
public class Monowheel : MonoBehaviour
{
    public static readonly List<Monowheel> All = new List<Monowheel>();
    /// The monowheel the player is in (also while getting in / out). Null = on foot.
    public static Monowheel Ridden { get; private set; }
    /// The player is in a monowheel: empty hands, the walk controller stands still.
    public static bool Riding => Ridden != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); Ridden = null; }

    [Header("Driving")]
    [Tooltip("m/s (walking is 5)")]
    public float topSpeed = 12f;
    public float acceleration = 9f;
    public float braking = 18f;
    [Tooltip("Degrees per second it turns when slow ...")]
    public float turnRate = 300f;
    [Tooltip("... and at top speed")]
    public float turnRateFast = 150f;
    [Tooltip("Share of the speed kept while the stick points far away from where it rolls")]
    [Range(0f, 1f)] public float turnSlowdown = 0.45f;
    [Tooltip("Leans into the turns, degrees at most")]
    public float maxLean = 12f;

    [Header("Getting in / out")]
    [Tooltip("Further than this from the player when RIDE is pressed: it rolls up to him first (m)")]
    public float callDistance = 6f;
    public float hopTime = 0.3f;
    [Tooltip("He lands this far beside it when he gets off (m, from its middle)")]
    public float getOffDistance = 2f;

    [Header("Rider")]
    [Tooltip("Where his hips go (a child of Lean)")]
    public Transform seat;
    [Tooltip("Where his hands go")]
    public Transform gripLeft, gripRight;
    [Tooltip("From the player's feet to what he sits on (m)")]
    public float hipHeight = 0.6f;
    [Tooltip("Bones of the player's legs (thigh, shin), found by name; empty = the legs keep their animation")]
    public string thighLeft = "Foot_1_Left", shinLeft = "Foot_2_Left", thighRight = "Foot_1_Right", shinRight = "Foot_2_Right";

    [Header("Parts")]
    [Tooltip("Tilts in the turns (pivot on the ground)")]
    public Transform lean;
    [Tooltip("Spins as it rolls")]
    public Transform wheel;
    [Tooltip("Small wheels inside that spin faster")]
    public Transform[] rollers;
    [Tooltip("Radius of the wheel in metres (for the spin)")]
    public float wheelRadius = 1.6f;
    [Tooltip("Shown on the RIDE button")]
    public Sprite icon;
    public Color dustColor = new Color(0.78f, 0.72f, 0.66f);

    /// Speed it rolls at (m/s, forward).
    public float Speed { get; private set; }

    enum Mode { None, HopOn, Ride, HopOff }
    Mode mode;
    CharacterController cc;
    Transform rider;
    CharacterController riderCc;
    JoystickPlayerController walk;
    PlayerTools riderTools;
    Transform thighL, shinL, thighR, shinR, armL1, armL2, armR1, armR2;
    Quaternion wheelBase;
    Quaternion[] rollerBase;
    Vector3 hopFrom, hopTo;
    float hopT, hopLen, vy, spin, leanNow, lastYaw, pose, popT = -1f, puff;
    ParticleSystem dust;
    Vector3 leanBaseScale = Vector3.one;

    // ------------------------------------------------------------------ the button

    /// Nothing stops the player from getting in right now (he may be far from every monowheel: it comes to him).
    public static bool CanBoard
    {
        get
        {
            if (Riding || All.Count == 0) return false;
            var ph = PlayerHealth.Instance;
            if (ph == null || PlayerHealth.KnockedOut || EnemyLeech.PlayerHeld || PipeRider.Riding) return false;
            return !UIState.ModalOpen && !UIState.BuildMode && !UIState.Cinematic;
        }
    }

    /// RIDE / GET OFF.
    public static void Toggle()
    {
        if (Ridden != null) { Ridden.GetOff(); return; }
        if (!CanBoard) return;
        var m = Nearest(PlayerHealth.Instance.transform.position);
        if (m != null) m.Board();
    }

    public static Monowheel Nearest(Vector3 p)
    {
        Monowheel best = null;
        float bd = float.MaxValue;
        foreach (var m in All)
        {
            if (m == null || !m.isActiveAndEnabled) continue;
            float d = Flat(m.transform.position - p).sqrMagnitude;
            if (d < bd) { bd = d; best = m; }
        }
        return best;
    }

    // ------------------------------------------------------------------ life

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        if (lean == null) lean = transform.childCount > 0 ? transform.GetChild(0) : transform;
        leanBaseScale = lean.localScale;
        if (wheel != null) wheelBase = wheel.localRotation;
        if (rollers == null) rollers = new Transform[0];
        rollerBase = new Quaternion[rollers.Length];
        for (int i = 0; i < rollers.Length; i++) if (rollers[i] != null) rollerBase[i] = rollers[i].localRotation;
        lastYaw = transform.eulerAngles.y;
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        PlayerHealth.KnockedOutEvent += OnKnockedOut;
        MonowheelButton.Ensure();
    }

    void OnDisable()
    {
        All.Remove(this);
        PlayerHealth.KnockedOutEvent -= OnKnockedOut;
        if (Ridden == this) ThrowOff(true);
    }

    void OnKnockedOut() { if (Ridden == this) ThrowOff(true); }

    void Update()
    {
        float dt = Time.deltaTime;
        if (Ridden == this)
        {
            if (EnemyLeech.PlayerHeld) ThrowOff(false);   // the leech has him now (and his controller)
            else if (rider == null) ThrowOff(false);
        }

        Vector3 before = transform.position;
        float wantSpeed = 0f;
        if (Ridden == this && mode == Mode.Ride) wantSpeed = Steer(dt);
        Speed = Mathf.MoveTowards(Speed, wantSpeed, (wantSpeed > Speed ? acceleration : braking) * dt);
        Roll(dt);
        float moved = Flat(transform.position - before).magnitude;
        if (Speed > 0.5f && dt > 0f && moved / dt < Speed * 0.5f) Speed = Mathf.Lerp(Speed, moved / dt, 0.5f);   // ran into something

        Animate(dt, moved);
        if (Ridden == this) PlaceRider(dt);
    }

    // ------------------------------------------------------------------ driving

    /// Turns toward the stick (camera-relative, like walking) and returns the speed it wants.
    float Steer(float dt)
    {
        bool blocked = UIState.ModalOpen || UIState.BuildMode || UIState.Cinematic || PlayerHealth.KnockedOut;
        Vector2 input = blocked || walk == null ? Vector2.zero : walk.RawInput;
        if (input.magnitude < 0.1f) return 0f;

        Vector3 fwd = Vector3.forward, right = Vector3.right;
        var cam = walk.cameraTransform != null ? walk.cameraTransform : Camera.main != null ? Camera.main.transform : null;
        if (cam != null)
        {
            fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
        }
        Vector3 want = fwd * input.y + right * input.x;
        if (want.sqrMagnitude < 0.0001f) return 0f;
        float rate = Mathf.Lerp(turnRate, turnRateFast, Mathf.Clamp01(Speed / Mathf.Max(0.1f, topSpeed)));
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(want), rate * dt);
        float angle = Vector3.Angle(transform.forward, want);
        float keep = angle > 100f ? 0.15f : Mathf.Lerp(1f, turnSlowdown, angle / 100f);
        return topSpeed * Mathf.Clamp01(input.magnitude) * keep;
    }

    /// Moves it (also when parked: it settles on the ground and coasts to a stop).
    void Roll(float dt)
    {
        if (!cc.enabled) return;
        if (cc.isGrounded && vy < 0f) vy = -2f;
        vy -= 20f * dt;
        Vector3 v = transform.forward * Speed;
        // deep sand is a wall for it
        if (Speed > 0.05f && SandField.All.Count > 0 && !SandField.BlockedAt(transform.position)
            && SandField.BlockedAt(transform.position + transform.forward * (cc.radius + 0.3f))) { Speed = 0f; v = Vector3.zero; }
        v.y = vy;
        if (Ridden == this && PipeTether.Instance != null) v = PipeTether.Instance.ConstrainVelocity(transform.position, v, dt);   // the air pipe to the base
        cc.Move(v * dt);
    }

    // ------------------------------------------------------------------ getting in and out

    void Board()
    {
        var ph = PlayerHealth.Instance;
        if (ph == null || Riding) return;
        rider = ph.transform;
        riderCc = rider.GetComponent<CharacterController>();
        walk = rider.GetComponent<JoystickPlayerController>();
        riderTools = rider.GetComponent<PlayerTools>();
        FindBones();

        // too far: it rolls up to him (pops up under him)
        if (Flat(transform.position - rider.position).magnitude > callDistance)
        {
            Vector3 p = rider.position;
            p.y = GroundUtil.Height(p, p.y) + 0.05f;
            Vector3 f = Flat(rider.forward);
            cc.enabled = false;
            transform.SetPositionAndRotation(p, f.sqrMagnitude > 0.01f ? Quaternion.LookRotation(f) : transform.rotation);
            cc.enabled = true;
            lastYaw = transform.eulerAngles.y;
            Speed = 0f;
            popT = 0f;
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                CombatFX.Hit(p + new Vector3(Mathf.Cos(a), 0.2f, Mathf.Sin(a)) * 1.2f, Vector3.up, dustColor, 1.2f);
            }
        }

        Ridden = this;
        if (riderCc != null) riderCc.enabled = false;
        if (walk != null) walk.Push(Vector3.zero);
        hopFrom = rider.position;
        hopT = 0f;
        hopLen = hopTime + Mathf.Min(0.25f, Flat(transform.position - rider.position).magnitude * 0.04f);
        mode = Mode.HopOn;
    }

    /// Off it, beside it (the camera's side first), when there is room.
    public void GetOff()
    {
        if (Ridden != this || mode == Mode.HopOff || rider == null) return;
        hopFrom = rider.position;
        hopTo = FreeSpot();
        hopT = 0f;
        hopLen = hopTime;
        mode = Mode.HopOff;
    }

    Vector3 FreeSpot()
    {
        Vector3 side = transform.right;
        var cam = Camera.main;
        if (cam != null && Vector3.Dot(side, cam.transform.forward) > 0f) side = -side;   // toward the camera
        Vector3[] dirs = { side, -side, -transform.forward, transform.forward };
        foreach (var d in dirs)
        {
            Vector3 p = transform.position + Flat(d).normalized * getOffDistance;
            p.y = GroundUtil.Height(p, transform.position.y) + 0.05f;
            if (Free(p)) return p;
        }
        Vector3 q = transform.position + side * getOffDistance;
        q.y = GroundUtil.Height(q, transform.position.y) + 0.05f;
        return q;
    }

    bool Free(Vector3 p)
    {
        if (SandField.All.Count > 0 && SandField.BlockedAt(p)) return false;
        float r = riderCc != null ? riderCc.radius : 0.5f;
        float h = riderCc != null ? riderCc.height : 2f;
        var hits = Physics.OverlapCapsule(p + Vector3.up * (r + 0.3f), p + Vector3.up * Mathf.Max(r + 0.3f, h - r), r * 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (var c in hits)
        {
            if (c == cc || c == riderCc || c is TerrainCollider) continue;
            if (c.transform.IsChildOf(transform) || (rider != null && c.transform.IsChildOf(rider))) continue;
            if (c.GetComponentInParent<LowPolyGround>() != null) continue;   // the ground itself
            return false;
        }
        return true;
    }

    /// Out at once (knocked out, a leech, the monowheel switched off). keepCc = give him his controller back here.
    void ThrowOff(bool keepCc)
    {
        if (Ridden != this) return;
        if (rider != null && keepCc)
        {
            if (mode != Mode.HopOff) rider.position = FreeSpot();
            if (riderCc != null) riderCc.enabled = true;
        }
        Ridden = null;
        mode = Mode.None;
        pose = 0f;
    }

    void Landed()
    {
        if (riderCc != null) riderCc.enabled = true;
        if (walk != null) walk.Push(Vector3.zero);
        Ridden = null;
        mode = Mode.None;
        pose = 0f;
    }

    // ------------------------------------------------------------------ the rider

    Vector3 SeatRoot => (seat != null ? seat.position : transform.position + Vector3.up * wheelRadius) - Vector3.up * hipHeight;

    void PlaceRider(float dt)
    {
        if (rider == null) return;
        Quaternion yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        switch (mode)
        {
            case Mode.HopOn:
            {
                hopT += dt / Mathf.Max(0.05f, hopLen);
                float k = Mathf.Clamp01(hopT);
                rider.position = Vector3.Lerp(hopFrom, SeatRoot, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 0.7f);
                rider.rotation = Quaternion.Slerp(rider.rotation, yaw, k);
                pose = k;
                if (k >= 1f) mode = Mode.Ride;
                break;
            }
            case Mode.Ride:
                rider.SetPositionAndRotation(SeatRoot, yaw);
                pose = 1f;
                break;
            case Mode.HopOff:
            {
                hopT += dt / Mathf.Max(0.05f, hopLen);
                float k = Mathf.Clamp01(hopT);
                rider.position = Vector3.Lerp(hopFrom, hopTo, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 0.6f);
                pose = 1f - k;
                if (k >= 1f) Landed();
                break;
            }
        }
    }

    void FindBones()
    {
        thighL = Bone(thighLeft); shinL = Bone(shinLeft); thighR = Bone(thighRight); shinR = Bone(shinRight);
        if (riderTools != null)
        {
            armL1 = riderTools.leftUpperArm; armL2 = riderTools.leftForearm;
            armR1 = riderTools.rightUpperArm; armR2 = riderTools.rightForearm;
        }
    }

    Transform Bone(string boneName)
    {
        if (string.IsNullOrEmpty(boneName) || rider == null) return null;
        foreach (var t in rider.GetComponentsInChildren<Transform>(true)) if (t.name == boneName) return t;
        return null;
    }

    /// After the Animator: sitting legs, hands on the grips (bones point along their Y axis, as PlayerTools uses them).
    void LateUpdate()
    {
        if (Ridden != this || rider == null || pose <= 0f) return;
        Vector3 f = transform.forward, up = Vector3.up;
        Leg(thighL, shinL, f, up);
        Leg(thighR, shinR, f, up);
        if (gripLeft != null) { Aim(armL1, gripLeft.position); Aim(armL2, gripLeft.position); }
        if (gripRight != null) { Aim(armR1, gripRight.position); Aim(armR2, gripRight.position); }
    }

    void Leg(Transform thigh, Transform shin, Vector3 f, Vector3 up)
    {
        if (thigh == null) return;
        float thighLen = shin != null ? Vector3.Distance(thigh.position, shin.position) : 0.28f;
        Vector3 knee = thigh.position + (f * 0.95f + up * 0.12f).normalized * thighLen;
        Aim(thigh, knee);
        if (shin != null) Aim(shin, shin.position + (-up * 0.9f + f * 0.35f).normalized);
    }

    void Aim(Transform bone, Vector3 point)
    {
        if (bone == null) return;
        Vector3 to = point - bone.position;
        if (to.sqrMagnitude < 1e-6f) return;
        Quaternion aimed = Quaternion.FromToRotation(bone.up, to) * bone.rotation;
        bone.rotation = Quaternion.Slerp(bone.rotation, aimed, pose);
    }

    // ------------------------------------------------------------------ the look

    void Animate(float dt, float moved)
    {
        // the wheel rolls with the real ground speed; the small wheels inside turn faster
        spin += moved / Mathf.Max(0.1f, wheelRadius) * Mathf.Rad2Deg;
        if (wheel != null) wheel.localRotation = Quaternion.AngleAxis(spin, Vector3.right) * wheelBase;
        for (int i = 0; i < rollers.Length; i++)
            if (rollers[i] != null) rollers[i].localRotation = Quaternion.AngleAxis(spin * 6f, Vector3.right) * rollerBase[i];

        // lean into the turn (more the faster it goes)
        float yaw = transform.eulerAngles.y;
        float yawRate = dt > 0f ? Mathf.DeltaAngle(lastYaw, yaw) / dt : 0f;
        lastYaw = yaw;
        float want = Mathf.Clamp(-yawRate * Speed * 0.012f, -maxLean, maxLean);
        leanNow = Mathf.Lerp(leanNow, want, 1f - Mathf.Exp(-6f * dt));
        lean.localRotation = Quaternion.Euler(0f, 0f, leanNow);

        // pops up when it rolls up to the player
        if (popT >= 0f)
        {
            popT += dt / 0.3f;
            float k = Mathf.Clamp01(popT);
            lean.localScale = leanBaseScale * (k + 0.15f * Mathf.Sin(k * Mathf.PI));
            if (k >= 1f) { popT = -1f; lean.localScale = leanBaseScale; }
        }

        // dust behind it at speed
        if (dust == null) MakeDust();
        if (dust != null)
        {
            var em = dust.emission;
            em.rateOverTime = Speed > 3f ? Speed * 3f : 0f;
            dust.transform.position = transform.position - transform.forward * (wheelRadius * 0.5f) + Vector3.up * 0.1f;
            dust.transform.rotation = Quaternion.LookRotation(-transform.forward + Vector3.up * 0.6f);
        }
    }

    void MakeDust()
    {
        var go = new GameObject("Dust");
        go.transform.SetParent(transform, false);
        dust = go.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = dust.main;
        m.loop = true;
        m.playOnAwake = false;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        Color a = dustColor; a.a = 0.55f;
        Color b = dustColor; b.a = 0.3f;
        m.startColor = new ParticleSystem.MinMaxGradient(a, b);
        m.gravityModifier = -0.05f;
        m.maxParticles = 80;
        var em = dust.emission;
        em.rateOverTime = 0f;
        var sh = dust.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 25f;
        sh.radius = 0.15f;
        var col = dust.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = dust.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Resources.Load<Material>("FX/ParticleSoft");
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dust.Play();
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, callDistance);
        if (seat != null) { Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(seat.position, 0.12f); }
        if (gripLeft != null) Gizmos.DrawWireSphere(gripLeft.position, 0.06f);
        if (gripRight != null) Gizmos.DrawWireSphere(gripRight.position, 0.06f);
    }
}
