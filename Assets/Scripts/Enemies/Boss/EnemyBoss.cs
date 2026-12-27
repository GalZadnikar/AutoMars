using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// BOSS - the big Alien Arachnoid (model: Swearsoft Alien Arachnoid Drone).
///
/// It fights in PATTERNS. Every phase has a fixed list of moves that it plays in order and then repeats, so the player
/// can learn it ("slam, claw, charge, then it rests"). When its HP falls to the next phase's share it roars and
/// switches to that phase's pattern (faster, new moves). Every move is read the same way:
///   1. the TELL: the body glows in the move's own colour and takes a pose (crouch, rear up, scrape, shiver ...);
///   2. the MARKER: the ground shows where it will hurt and fills up;
///   3. the HIT: lands the moment the marker is full. Nothing hurts without a full marker.
/// Most patterns end with EXPOSED (it sits down, glows cyan and takes double damage), so learning the pattern
/// tells the player when to dodge and when to go in.
///
/// Two prefabs use this script (Tools > AutoMars > Bosses > Build Boss Prefabs):
///   RAVAGER - stays in your face: Slam, Claw Sweep, Charge (lure it into a pillar: it is stunned), Brood.
///   ORACLE  - keeps its distance: Acid Trail / Ring / Line, Red Pulse (get away), Blue Pulse (get close), Burrow.
[RequireComponent(typeof(Health))]
[RequireComponent(typeof(MeleeTarget))]
[RequireComponent(typeof(CharacterController))]
public class EnemyBoss : MonoBehaviour, IPadRemovable
{
    public static readonly List<EnemyBoss> All = new List<EnemyBoss>();
    /// Resources paths of the two variants.
    public static readonly string[] Prefabs = { "Enemies/Boss Ravager", "Enemies/Boss Oracle" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); lastPuddleTick.Clear(); }

    public enum Move { Slam, Claw, Charge, AcidTrail, AcidRing, AcidLine, RedPulse, BluePulse, Burrow, Brood, Exposed }
    public enum Style { Chaser, Keeper }
    public enum State { Asleep, Waking, Fighting, Returning, Dead }

    [Serializable]
    public class Phase
    {
        public string name = "PHASE 1";
        [Tooltip("Starts when the boss's HP falls to this share (1 = from the start)")]
        [Range(0f, 1f)] public float startsAt = 1f;
        [Tooltip("The moves in order. The list repeats until the next phase starts")]
        public Move[] pattern = { Move.Slam, Move.Claw, Move.Charge, Move.Exposed };
        [Tooltip("Higher = shorter wind-ups and pauses (1 = the times set under Moves)")]
        public float tempo = 1f;
        [Tooltip("Spiders that crawl out when this phase starts")]
        public int spidersOnStart;
    }

    [Serializable]
    public class SlamSettings
    {
        [Tooltip("Crouch, rear up ... the circle fills in this time")] public float windUp = 1.1f;
        public float radius = 4.6f;
        public float damage = 18f;
        public float push = 9f;
        public float recover = 0.8f;
    }

    [Serializable]
    public class ClawSettings
    {
        public float windUp = 0.8f;
        public float range = 5.2f;
        [Tooltip("Width of the sweep in degrees")] public float arc = 150f;
        public float damage = 14f;
        public float push = 7f;
        [Tooltip("Stops turning this many seconds before the blow (so the player can get behind it)")] public float aimLock = 0.3f;
        public float recover = 0.6f;
    }

    [Serializable]
    public class ChargeSettings
    {
        [Tooltip("Scrapes and turns after the player, the lane follows")] public float aim = 1.1f;
        [Tooltip("The lane stops turning and flashes: last moment to step aside")] public float lockTime = 0.35f;
        public float speed = 15f;
        public float length = 18f;
        public float width = 2.8f;
        public float damage = 24f;
        public float push = 13f;
        [Tooltip("Seconds it is stunned (x2 damage) after running into a pillar or a rock")] public float crashStun = 2.8f;
        public float recover = 0.7f;
    }

    [Serializable]
    public class AcidSettings
    {
        [Tooltip("Seconds from the marker to the splash")] public float windUp = 1f;
        [Tooltip("Seconds a blob is in the air (part of the wind-up)")] public float flight = 0.55f;
        public float blobRadius = 1.5f;
        public float damage = 10f;
        [Tooltip("ACID TRAIL: blobs at the player one after the other (keep moving)")] public int trailShots = 6;
        public float trailInterval = 0.38f;
        [Tooltip("ACID RING: blobs in a ring around the player (the middle is safe: stand still)")] public int ringShots = 8;
        public float ringRadius = 3.2f;
        [Tooltip("ACID LINE: a row from the boss through the player, landing from near to far (step sideways)")] public int lineShots = 8;
        public float lineSpacing = 1.9f;
        public float lineInterval = 0.1f;
        [Tooltip("Seconds a puddle stays (0 = no puddles)")] public float puddleTime = 3.5f;
        public float puddleDps = 6f;
        public float recover = 0.5f;
    }

    [Serializable]
    public class PulseSettings
    {
        [Tooltip("The glow (red = get away, blue = get close) starts at once ...")] public float windUp = 1.7f;
        [Tooltip("... the ground marker only after this share of the wind-up")] [Range(0f, 1f)] public float markerAt = 0.45f;
        [Tooltip("RED PULSE hurts everything within this radius")] public float redRadius = 5.5f;
        [Tooltip("BLUE PULSE hurts everything from here ...")] public float blueSafeRadius = 4f;
        [Tooltip("... out to here")] public float blueOuterRadius = 15f;
        public float damage = 22f;
        public float push = 10f;
        public float recover = 0.6f;
    }

    [Serializable]
    public class BurrowSettings
    {
        [Tooltip("Seconds it takes to dig in")] public float dive = 0.7f;
        [Tooltip("Seconds the dust trail follows the player under the ground")] public float hunt = 1.6f;
        public float huntSpeed = 7f;
        [Tooltip("Seconds the circle shows where it comes up")] public float mark = 0.9f;
        public float radius = 3.2f;
        public float damage = 20f;
        public float push = 11f;
        public float recover = 0.9f;
    }

    [Serializable]
    public class BroodSettings
    {
        public float windUp = 1.2f;
        [Tooltip("Spiders per BROOD")] public int count = 2;
        [Tooltip("Never more spiders than this alive")] public int maxAlive = 4;
        [Tooltip("They crawl out this far from the boss")] public float spread = 4.5f;
    }

    [Serializable]
    public class ExposedSettings
    {
        public float time = 3.2f;
        [Tooltip("Damage multiplier while exposed / stunned")] public float damageTaken = 2f;
    }

    [Header("Boss")]
    public string bossName = "ARACHNOID BOSS";
    [Tooltip("Chaser: stays in the player's face. Keeper: keeps its distance (Keep Range) and circles")]
    public Style style = Style.Chaser;
    [Tooltip("Shows each move's name and what to do under the boss bar. Off = read the tells only")]
    public bool showMoveNames = true;
    public Phase[] phases = { new Phase() };

    [Header("Arena")]
    [Tooltip("Wakes up when the player is this close")]
    public float wakeRange = 13f;
    [Tooltip("Never leaves this circle around where it was placed")]
    public float arenaRadius = 15f;
    [Tooltip("The player this far from its home for 2 s (or knocked out): it walks back, heals and sleeps")]
    public float leashRadius = 22f;
    [Tooltip("How much of its health it gets back then (1 = all). Less, and every try brings him nearer")]
    [Range(0f, 1f)] public float healOnReset = 0.4f;

    [Header("Movement")]
    public float moveSpeed = 3.2f;
    public float turnSpeed = 200f;
    [Tooltip("Between moves it keeps the player between these distances (min, max)")]
    public Vector2 keepRange = new Vector2(2.5f, 4.5f);
    [Tooltip("Seconds between two moves (divided by the phase tempo)")]
    public float pause = 0.8f;
    [Tooltip("Ground speed of the walk clip at animation speed 1 (so the feet don't slide)")]
    public float walkClipSpeed = 1.8f;

    [Header("Moves")]
    public SlamSettings slam = new SlamSettings();
    public ClawSettings claw = new ClawSettings();
    public ChargeSettings charge = new ChargeSettings();
    public AcidSettings acid = new AcidSettings();
    public PulseSettings pulse = new PulseSettings();
    public BurrowSettings burrow = new BurrowSettings();
    public BroodSettings brood = new BroodSettings();
    public ExposedSettings exposed = new ExposedSettings();

    [Header("Look")]
    [Tooltip("Colour of the ground markers")]
    public Color dangerColor = new Color(1f, 0.28f, 0.12f);
    public Color acidColor = new Color(0.55f, 1f, 0.2f);
    public Color gooColor = new Color(0.55f, 0.9f, 0.25f);
    public Color dustColor = new Color(0.72f, 0.66f, 0.6f);
    [Tooltip("Brightest glow of the tells")]
    public float glowStrength = 2f;

    [Header("Phases + death")]
    [Tooltip("Seconds it can't be hurt while it roars into the next phase")]
    public float phaseShiftTime = 1.8f;
    public float corpseTime = 2.5f;
    public float sinkTime = 1.6f;
    [Tooltip("Testing: seconds until it comes back at its home after dying (0 = it stays dead and is removed)")]
    public float respawnDelay = 0f;

    // the tell colours: one per move, the same in every phase
    public static readonly Color TellSlam = new Color(1f, 0.5f, 0.1f);
    public static readonly Color TellClaw = new Color(1f, 0.85f, 0.2f);
    public static readonly Color TellCharge = new Color(1f, 0.12f, 0.08f);
    public static readonly Color TellAcid = new Color(0.45f, 1f, 0.2f);
    public static readonly Color TellRed = new Color(1f, 0.08f, 0.2f);
    public static readonly Color TellBlue = new Color(0.2f, 0.55f, 1f);
    public static readonly Color TellBurrow = new Color(0.9f, 0.6f, 0.3f);
    public static readonly Color TellBrood = new Color(0.75f, 0.3f, 1f);
    public static readonly Color TellExposed = new Color(0.3f, 1f, 1f);

    static readonly string[] MoveNames = { "SLAM", "CLAW SWEEP", "CHARGE", "ACID TRAIL", "ACID RING", "ACID LINE", "RED PULSE", "BLUE PULSE", "BURROW", "BROOD", "EXPOSED" };
    static readonly string[] MoveHints =
    {
        "get out of the circle", "get behind it", "step aside - lure it into a pillar", "keep moving",
        "stand still in the middle", "step sideways", "get away from it", "get close to it", "run out of the circle",
        "spiders!", "hit it now: x2 damage",
    };

    public static Color TellColor(Move m)
    {
        switch (m)
        {
            case Move.Slam: return TellSlam;
            case Move.Claw: return TellClaw;
            case Move.Charge: return TellCharge;
            case Move.AcidTrail: case Move.AcidRing: case Move.AcidLine: return TellAcid;
            case Move.RedPulse: return TellRed;
            case Move.BluePulse: return TellBlue;
            case Move.Burrow: return TellBurrow;
            case Move.Brood: return TellBrood;
            default: return TellExposed;
        }
    }

    public State Current { get; private set; } = State.Asleep;
    public Health Health { get; private set; }
    public int PhaseIndex { get; private set; }
    public string PhaseName => phases != null && phases.Length > 0 ? phases[Mathf.Clamp(PhaseIndex, 0, phases.Length - 1)].name : "";
    /// Exposed or stunned: takes more damage.
    public bool IsExposed => Health != null && Health.damageTakenScale > 1.01f;
    /// Can't be hurt right now (phase change, under the ground).
    public bool IsShielded => Health != null && Health.invulnerable;
    /// The move it is doing ("" between moves).
    public string MoveName { get; private set; } = "";
    public Color MoveColor { get; private set; } = Color.white;
    /// Name + hint, ready for the boss bar (empty with Show Move Names off).
    public string BarText { get; private set; } = "";
    public Vector3 Home => home;
    /// Testing: what the last charge ran into.
    public string LastCrash { get; private set; } = "";
    /// Testing: after PlayMoveNow it stands and waits instead of going on with its pattern.
    [NonSerialized] public bool holdAfterTestMove;
    public int SpidersAlive => adds.Count;
    /// Where the acid comes out.
    public Vector3 Mouth => head != null ? head.position + transform.forward * 0.35f * Scale
                                         : transform.position + Vector3.up * 2.6f * Scale + transform.forward * 0.6f;

    static readonly int IdleId = Animator.StringToHash("Idle");
    static readonly int WalkId = Animator.StringToHash("Walk");
    static readonly int AttackId = Animator.StringToHash("Attack");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly List<Health> units = new List<Health>();
    static readonly Dictionary<Health, float> lastPuddleTick = new Dictionary<Health, float>();
    static readonly Predicate<EnemySpider> DeadAdd = a => a == null || a.Health == null || a.Health.IsDead;

    MeleeTarget melee;
    CharacterController cc;
    Animator anim;
    Transform visual, pose, model, head;
    Renderer[] renderers;
    Material glowMat;
    Vector3 home, drive, poseBasePos;
    Quaternion poseBaseRot;
    Vector3 poseBaseScale;
    float vy, leashT, flinch, Scale = 1f;
    int step, animNow;
    bool dashing, crashed, atWall, burrowed;
    Vector3 dashDir;
    readonly HashSet<Health> dashHit = new HashSet<Health>();
    readonly List<EnemySpider> adds = new List<EnemySpider>();
    Coroutine brain;

    // pose: current and target (lift m, pitch / yaw / roll degrees, squash)
    float cLift, cPitch, cYaw, cRoll, cSquash;
    float tLift, tPitch, tYaw, tRoll, tSquash, poseSharp = 8f;
    Color glowNow, glowTarget;
    float glowPulse;

    /// Puts boss variant 0 (Ravager) or 1 (Oracle) on the ground at `pos`, facing `face` if given.
    public static EnemyBoss Spawn(int variant, Vector3 pos, Vector3? face = null)
    {
        string path = Prefabs[Mathf.Clamp(variant, 0, Prefabs.Length - 1)];
        var prefab = Resources.Load<GameObject>(path);
        if (prefab == null) { Debug.LogWarning("[EnemyBoss] prefab missing: Resources/" + path + " (Tools > AutoMars > Bosses > Build Boss Prefabs)"); return null; }
        pos.y = GroundUtil.Height(pos, pos.y) + 0.05f;
        Quaternion rot = Quaternion.identity;
        if (face.HasValue) { Vector3 d = face.Value - pos; d.y = 0f; if (d.sqrMagnitude > 0.01f) rot = Quaternion.LookRotation(d); }
        var inst = Instantiate(prefab, pos, rot);
        inst.name = prefab.name;
        return inst.GetComponent<EnemyBoss>();
    }

    void Awake()
    {
        Health = GetComponent<Health>();
        melee = GetComponent<MeleeTarget>();
        cc = GetComponent<CharacterController>();
        anim = GetComponentInChildren<Animator>();
        if (anim != null) anim.applyRootMotion = false;
        visual = melee.visual != null ? melee.visual : transform.childCount > 0 ? transform.GetChild(0) : transform;
        pose = visual.Find("Pose");
        if (pose == null) pose = visual;
        model = pose.childCount > 0 ? pose.GetChild(0) : pose;
        Scale = model.lossyScale.x;
        poseBasePos = pose.localPosition;
        poseBaseRot = pose.localRotation;
        poseBaseScale = pose.localScale;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (t.name.EndsWith("Head")) { head = t; break; }

        // one material for this boss, so its glow is its own
        renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0 && renderers[0].sharedMaterial != null)
        {
            glowMat = new Material(renderers[0].sharedMaterial) { name = name + " (glow)" };
            glowMat.EnableKeyword("_EMISSION");
            glowMat.SetColor(EmissionId, Color.black);
            foreach (var r in renderers) r.sharedMaterial = glowMat;
        }

        melee.breakOnDeath = false;   // the death is played here
        melee.respawnDelay = 0f;
        Health.OnDamaged += OnDamaged;
        Health.OnDied += OnDied;
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void OnDestroy()
    {
        if (Health != null) { Health.OnDamaged -= OnDamaged; Health.OnDied -= OnDied; }
        BossTelegraph.CancelAll(this);
        BossSpit.CancelAll(this);
        BossBar.Hide(this);
        if (glowMat != null) Destroy(glowMat);
    }

    IEnumerator Start()
    {
        home = transform.position;
        Play(IdleId, 0.8f, 0f);
        yield return null;   // after Health is set up, so the fog hides it too
        if (GetComponent<FogHideable>() == null)
        {
            var fh = gameObject.AddComponent<FogHideable>();
            fh.hide = FogHideable.Mode.WhenNotVisible;
        }
    }

    // ------------------------------------------------------------------ brain

    void Update()
    {
        float dt = Time.deltaTime;
        UpdatePose(dt);
        UpdateGlow(dt);
        if (Current == State.Dead) return;
        adds.RemoveAll(DeadAdd);

        switch (Current)
        {
            case State.Asleep:
                drive = Vector3.zero;
                Play(IdleId, 0.8f);
                if (PlayerValid && PlanarDist(PlayerPos, transform.position) <= wakeRange && PlanarDist(PlayerPos, home) <= leashRadius) Wake();
                break;

            case State.Returning:
            {
                Vector3 to = Flat(home - transform.position);
                if (to.magnitude < 1f) { drive = Vector3.zero; Current = State.Asleep; break; }
                Turn(to, turnSpeed);
                drive = transform.forward * moveSpeed;
                PlayWalk(moveSpeed);
                if (PlayerValid && PlanarDist(PlayerPos, transform.position) <= wakeRange * 0.7f && PlanarDist(PlayerPos, home) <= leashRadius) Wake();
                break;
            }

            case State.Waking:
            case State.Fighting:
                if (!PlayerValid || PlanarDist(PlayerPos, home) > leashRadius)
                {
                    leashT += dt;
                    if (leashT > 2f) ResetBoss();
                }
                else leashT = 0f;
                break;
        }
        Drive(drive, dt);
    }

    void Wake()
    {
        if (Current != State.Asleep && Current != State.Returning) return;
        StopBrain();
        brain = StartCoroutine(Fight(true));
    }

    /// Stops the fight coroutine and every move running inside it.
    void StopBrain()
    {
        StopAllCoroutines();
        brain = null;
    }

    IEnumerator Fight(bool roar)
    {
        Current = State.Waking;
        leashT = 0f;
        BossBar.Show(this);
        if (roar) yield return Roar();
        Current = State.Fighting;
        while (true)
        {
            int want = PhaseFor(Health.Fraction);
            if (want > PhaseIndex) { PhaseIndex = want; step = 0; yield return PhaseShift(); }
            yield return Between(pause / Tempo);
            var pattern = Pattern;
            Move m = pattern[step % pattern.Length];
            step++;
            yield return RunMove(m);
        }
    }

    IEnumerator RunMove(Move m)
    {
        switch (m)
        {
            case Move.Slam: yield return DoSlam(); break;
            case Move.Claw: yield return DoClaw(); break;
            case Move.Charge: yield return DoCharge(); break;
            case Move.AcidTrail: yield return DoAcidTrail(); break;
            case Move.AcidRing: yield return DoAcidRing(); break;
            case Move.AcidLine: yield return DoAcidLine(); break;
            case Move.RedPulse: yield return DoPulse(true); break;
            case Move.BluePulse: yield return DoPulse(false); break;
            case Move.Burrow: yield return DoBurrow(); break;
            case Move.Brood: yield return DoBrood(); break;
            default: yield return BeExposed(exposed.time / Mathf.Sqrt(Tempo), Move.Exposed); break;
        }
        SetMove(null);
    }

    /// Testing: drops what it is doing and does this move now, then goes on with its pattern.
    public void PlayMoveNow(Move m)
    {
        if (Current == State.Dead) return;
        StopBrain();
        CleanupMove();
        BossBar.Show(this);
        brain = StartCoroutine(TestMove(m));
    }

    IEnumerator TestMove(Move m)
    {
        Current = State.Fighting;
        leashT = 0f;
        yield return RunMove(m);
        while (holdAfterTestMove)
        {
            drive = Vector3.zero;
            Play(IdleId, 0.8f);
            yield return null;
        }
        brain = StartCoroutine(Fight(false));
    }

    float Tempo => phases != null && phases.Length > 0 ? Mathf.Max(0.2f, phases[Mathf.Clamp(PhaseIndex, 0, phases.Length - 1)].tempo) : 1f;

    Move[] Pattern
    {
        get
        {
            if (phases == null || phases.Length == 0) return new[] { Move.Slam };
            var p = phases[Mathf.Clamp(PhaseIndex, 0, phases.Length - 1)].pattern;
            return p != null && p.Length > 0 ? p : new[] { Move.Slam };
        }
    }

    int PhaseFor(float frac)
    {
        int best = 0;
        if (phases == null) return 0;
        for (int i = 0; i < phases.Length; i++)
            if (frac <= phases[i].startsAt + 0.0001f) best = Mathf.Max(best, i);
        return best;
    }

    // ------------------------------------------------------------------ between moves

    IEnumerator Roar()
    {
        SetMove(null);
        Play(AttackId, 0.7f, 0.1f, true);
        bool shook = false;
        const float time = 1.4f;
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = Mathf.Sin(t / time * Mathf.PI);
            if (PlayerValid) Turn(Flat(PlayerPos - transform.position), turnSpeed);
            PoseTo(0.6f * k, -18f * k, 0f, Mathf.Sin(t * 38f) * 2f * k, 0f, 10f);
            Glow(TellBrood, glowStrength * k, 4f);
            if (!shook && t > time * 0.45f) { shook = true; ShakeNear(transform.position, 0.35f); }
            yield return null;
        }
        Calm();
    }

    IEnumerator PhaseShift()
    {
        var ph = phases[PhaseIndex];
        SetMoveRaw(ph.name, "new pattern", TellBrood);
        Health.invulnerable = true;
        Play(AttackId, 0.6f, 0.1f, true);
        bool blasted = false;
        float time = Mathf.Max(0.5f, phaseShiftTime);
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = t / time, s = Mathf.Sin(k * Mathf.PI);
            drive = Vector3.zero;
            PoseTo(0.9f * s, -24f * s, 0f, Mathf.Sin(t * 40f) * 3f * s, 0f, 10f);
            Glow(Color.Lerp(TellBrood, Color.white, 0.35f), glowStrength * 1.3f, 5f);
            if (!blasted && k >= 0.55f)
            {
                blasted = true;
                // shoves everyone back (no damage) and calls its brood
                Vector3 c = transform.position;
                Hurt(gameObject, p => PlanarDist(p, c) <= 7f, 0f, c, 8f, 0.5f, null, false);
                Ring(c, 3.5f, 10, Color.Lerp(TellBrood, Color.white, 0.4f), 1.4f);
                ShakeNear(c, 0.5f);
                SpawnSpiders(ph.spidersOnStart);
            }
            yield return null;
        }
        Health.invulnerable = false;
        Calm();
        yield return Hold(0.3f);
    }

    IEnumerator Between(float time)
    {
        SetMove(null);
        float side = Random.value < 0.5f ? -1f : 1f;
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            if (!PlayerValid) { drive = Vector3.zero; Play(IdleId, 0.8f); yield return null; continue; }
            Vector3 to = Flat(PlayerPos - transform.position);
            float d = to.magnitude;
            Vector3 dir = d > 0.01f ? to / d : transform.forward;
            Turn(to, turnSpeed);
            Vector3 want = Vector3.zero;
            if (d > keepRange.y) want = dir * moveSpeed;
            else if (style == Style.Keeper && d < keepRange.x) want = -dir * moveSpeed * 0.85f;      // backs off
            else if (style == Style.Keeper) want = Vector3.Cross(Vector3.up, dir) * side * moveSpeed * 0.45f;   // circles the player
            drive = Vector3.MoveTowards(drive, want, 12f * Time.deltaTime);
            if (drive.magnitude > 0.25f) PlayWalk(drive.magnitude); else Play(IdleId, 1f);
            yield return null;
        }
        drive = Vector3.zero;
    }

    IEnumerator Approach(float within, float maxTime)
    {
        for (float t = 0f; t < maxTime; t += Time.deltaTime)
        {
            if (!PlayerValid) break;
            Vector3 to = Flat(PlayerPos - transform.position);
            if (to.magnitude <= within) break;
            Turn(to, turnSpeed);
            float speed = moveSpeed * 1.2f * (Vector3.Angle(transform.forward, to) > 60f ? 0.3f : 1f);
            drive = transform.forward * speed;
            PlayWalk(speed);
            yield return null;
        }
        drive = Vector3.zero;
    }

    IEnumerator Hold(float time)
    {
        for (float t = 0f; t < time; t += Time.deltaTime) { drive = Vector3.zero; yield return null; }
    }

    IEnumerator Recover(float time)
    {
        Calm();
        Play(IdleId, 0.8f);
        yield return Hold(time);
    }

    void Calm()
    {
        PoseNeutral(5f);
        Glow(Color.black, 0f);
    }

    // ------------------------------------------------------------------ moves

    IEnumerator DoSlam()
    {
        var s = slam;
        float tp = Tempo;
        SetMove(Move.Slam);
        Glow(TellSlam, glowStrength * 0.4f);
        yield return Approach(s.radius * 0.7f, 2f);
        Vector3 c = transform.position;
        var tg = BossTelegraph.Disc(this, c, s.radius, dangerColor);
        float wind = s.windUp / tp;
        Play(IdleId, 0.5f);
        for (float t = 0f; t < wind; t += Time.deltaTime)
        {
            float k = t / wind;
            tg.progress = k;
            if (k < 0.55f) PoseTo(-0.35f * (k / 0.55f), 4f * k, 0f, 0f, 0.08f, 10f);
            else { float u = (k - 0.55f) / 0.45f; PoseTo(Mathf.Lerp(-0.35f, 1f, u), Mathf.Lerp(2f, -16f, u), 0f, 0f, -0.06f, 12f); }
            Glow(TellSlam, glowStrength * (0.4f + 0.8f * k));
            yield return null;
        }
        PoseTo(-0.2f, 8f, 0f, 0f, 0.15f, 45f);
        Play(AttackId, 1.6f, 0.05f, true);
        tg.Hit();
        Hurt(gameObject, p => PlanarDist(p, c) <= s.radius + 0.35f, s.damage, c, s.push, 0.5f);
        Ring(c, s.radius * 0.85f, 10, dustColor, 1.3f);
        CombatFX.Hit(c + Vector3.up * 0.3f, Vector3.up, dustColor, 2.4f);
        ShakeNear(c, 0.45f);
        yield return Recover(s.recover / tp);
    }

    IEnumerator DoClaw()
    {
        var s = claw;
        float tp = Tempo;
        SetMove(Move.Claw);
        Glow(TellClaw, glowStrength * 0.4f);
        yield return Approach(s.range * 0.65f, 2f);
        var tg = BossTelegraph.Cone(this, transform.position, transform.forward, s.range, s.arc, dangerColor);
        float wind = s.windUp / tp;
        bool swung = false;
        Play(IdleId, 0.6f);
        for (float t = 0f; t < wind; t += Time.deltaTime)
        {
            float k = t / wind;
            if (wind - t > s.aimLock / tp && PlayerValid) Turn(Flat(PlayerPos - transform.position), turnSpeed * 0.7f);
            tg.Place(transform.position, transform.forward);
            tg.progress = k;
            PoseTo(0.1f, -6f * k, -38f * k, 0f, 0f, 12f);   // pulls its arms back
            Glow(TellClaw, glowStrength * (0.4f + 0.8f * k));
            if (!swung && k > 0.72f) { swung = true; Play(AttackId, 2f, 0.05f, true); }
            yield return null;
        }
        PoseTo(0.05f, 6f, 46f, 0f, 0f, 40f);   // the sweep
        tg.Hit();
        Vector3 c = transform.position, f = transform.forward, right = transform.right;
        float half = s.arc * 0.5f;
        Hurt(gameObject, p => { Vector3 d = Flat(p - c); return d.magnitude <= s.range + 0.35f && Vector3.Angle(f, d) <= half + 6f; },
             s.damage, c, s.push, 0.45f, p => (Flat(p - c).normalized + right * 0.8f).normalized);
        for (int i = 0; i < 5; i++)
        {
            Vector3 d = Quaternion.AngleAxis(Mathf.Lerp(-half, half, i / 4f), Vector3.up) * f;
            CombatFX.Hit(c + d * s.range * 0.8f + Vector3.up * 0.3f, Vector3.up, dustColor, 1.1f);
        }
        ShakeNear(c, 0.25f);
        yield return Recover(s.recover / tp);
    }

    IEnumerator DoCharge()
    {
        var s = charge;
        float tp = Tempo;
        SetMove(Move.Charge);
        float len = LaneLength(transform.forward, s.length);
        var tg = BossTelegraph.Lane(this, transform.position, transform.forward, len, s.width, dangerColor);
        float aim = s.aim / tp, lockT = s.lockTime / tp, puff = 0f;
        for (float t = 0f; t < aim + lockT; t += Time.deltaTime)
        {
            bool locked = t >= aim;
            if (!locked && PlayerValid) Turn(Flat(PlayerPos - transform.position), turnSpeed * 0.85f);
            len = LaneLength(transform.forward, s.length);
            tg.SetLane(len, s.width);
            tg.Place(transform.position, transform.forward);
            tg.progress = locked ? Mathf.Lerp(0.7f, 1f, (t - aim) / Mathf.Max(0.01f, lockT)) : 0.7f * t / aim;
            Play(WalkId, 2.6f);   // scrapes in place
            PoseTo(-0.3f, 9f, 0f, Mathf.Sin(t * 40f) * (locked ? 3f : 1.5f), 0.05f, 14f);
            Glow(TellCharge, glowStrength * (locked ? 1.3f : 0.7f), locked ? 9f : 3f);
            puff -= Time.deltaTime;
            if (puff <= 0f)
            {
                puff = 0.14f;
                CombatFX.Hit(transform.position - transform.forward * 1.2f * Scale + Vector3.up * 0.15f, -transform.forward + Vector3.up, dustColor, 0.9f);
            }
            yield return null;
        }
        tg.Hit();

        // the run
        dashDir = transform.forward;
        Vector3 start = transform.position, last = start;
        dashing = true;
        crashed = false;
        dashHit.Clear();
        IgnoreUnits(true);
        PoseTo(-0.05f, 12f, 0f, 0f, 0f, 20f);
        Glow(TellCharge, glowStrength);
        float stuck = 0f, maxTime = len / Mathf.Max(1f, s.speed) + 0.5f;
        puff = 0f;
        for (float t = 0f; t < maxTime; t += Time.deltaTime)
        {
            drive = dashDir * s.speed;
            Play(WalkId, s.speed / Mathf.Max(0.1f, walkClipSpeed));
            yield return null;   // Update moves it
            float moved = Flat(transform.position - last).magnitude;
            last = transform.position;
            DashHits(s);
            if (crashed) break;
            if (moved < s.speed * Time.deltaTime * 0.25f && !atWall) { stuck += Time.deltaTime; if (stuck > 0.08f) { crashed = true; LastCrash = "(stuck)"; break; } }
            else stuck = 0f;
            if (Flat(transform.position - start).magnitude >= len) break;
            puff -= Time.deltaTime;
            if (puff <= 0f) { puff = 0.06f; CombatFX.Hit(transform.position + Vector3.up * 0.2f, -dashDir + Vector3.up, dustColor, 1f); }
        }
        drive = Vector3.zero;
        dashing = false;
        IgnoreUnits(false);
        if (crashed) { yield return Crash(); yield break; }

        // skids to a stop
        for (float t = 0f; t < 0.3f; t += Time.deltaTime)
        {
            drive = dashDir * s.speed * 0.5f * (1f - t / 0.3f);
            yield return null;
        }
        drive = Vector3.zero;
        yield return Recover(s.recover / tp);
    }

    IEnumerator Crash()
    {
        Vector3 front = transform.position + transform.forward * 1.4f * Scale + Vector3.up * 1f;
        CombatFX.Explode(front, 1.2f, dustColor);
        CombatFX.Hit(front, -transform.forward, dustColor, 2.2f);
        ShakeNear(transform.position, 0.7f);
        PoseTo(-0.4f, -14f, 0f, 10f, 0.12f, 30f);   // bounces off
        yield return Hold(0.2f);
        yield return BeExposed(charge.crashStun, null, "STUNNED");
    }

    IEnumerator BeExposed(float time, Move? m, string label = null)
    {
        if (label != null) SetMoveRaw(label, MoveHints[(int)Move.Exposed], TellExposed);
        else SetMove(Move.Exposed);
        Health.damageTakenScale = Mathf.Max(1f, exposed.damageTaken);
        Play(IdleId, 0.35f);
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            drive = Vector3.zero;
            PoseTo(-0.55f, 10f, 0f, Mathf.Sin(t * 2.6f) * 6f, 0.1f, 4f);
            Glow(TellExposed, glowStrength * 0.9f, 1.6f);
            yield return null;
        }
        Health.damageTakenScale = 1f;
        Calm();
    }

    IEnumerator DoAcidTrail()
    {
        var s = acid;
        float tp = Tempo;
        SetMove(Move.AcidTrail);
        yield return Inhale(0.4f / tp, 0.2f);
        for (int i = 0; i < s.trailShots; i++)
        {
            if (PlayerValid) Spit(PlayerPos, s.windUp / tp);
            Play(AttackId, 1.8f, 0.05f, true);
            PoseTo(0.2f, -10f, 0f, 0f, 0f, 25f);
            Glow(TellAcid, glowStrength);
            float w = s.trailInterval / tp;
            for (float t = 0f; t < w; t += Time.deltaTime)
            {
                drive = Vector3.zero;
                if (PlayerValid) Turn(Flat(PlayerPos - transform.position), turnSpeed);
                PoseTo(0.1f, 2f, 0f, 0f, 0f, 10f);
                yield return null;
            }
        }
        yield return Hold(s.windUp / tp * 0.6f);
        yield return Recover(s.recover / tp);
    }

    IEnumerator DoAcidRing()
    {
        var s = acid;
        float tp = Tempo;
        SetMove(Move.AcidRing);
        yield return Inhale(0.5f / tp, 0.45f);
        Vector3 c = PlayerValid ? PlayerPos : transform.position + transform.forward * 5f;
        float wind = s.windUp * 1.3f / tp, offset = Random.value * 360f;
        Play(AttackId, 1.2f, 0.05f, true);
        PoseTo(0.5f, -14f, 0f, 0f, 0f, 20f);
        int n = Mathf.Max(3, s.ringShots);
        for (int i = 0; i < n; i++)
        {
            float a = (offset + i * 360f / n) * Mathf.Deg2Rad;
            Spit(c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * s.ringRadius, wind + i * 0.02f);
        }
        yield return Hold(wind);
        yield return Recover(s.recover / tp);
    }

    IEnumerator DoAcidLine()
    {
        var s = acid;
        float tp = Tempo;
        SetMove(Move.AcidLine);
        yield return Inhale(0.4f / tp, 0.25f);
        Vector3 dir = PlayerValid ? Flat(PlayerPos - transform.position) : transform.forward;
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
        Vector3 start = transform.position + dir * (cc.radius + 1.2f);
        Play(AttackId, 1.4f, 0.05f, true);
        PoseTo(0.3f, -8f, 0f, 0f, 0f, 20f);
        int n = Mathf.Max(2, s.lineShots);
        for (int i = 0; i < n; i++) Spit(start + dir * s.lineSpacing * i, (s.windUp + i * s.lineInterval) / tp);
        yield return Hold((s.windUp + n * s.lineInterval) / tp * 0.8f);
        yield return Recover(s.recover / tp);
    }

    /// Turns to the player, rears its head up and glows green: the acid tell.
    IEnumerator Inhale(float time, float rear)
    {
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = t / time;
            drive = Vector3.zero;
            if (PlayerValid) Turn(Flat(PlayerPos - transform.position), turnSpeed);
            PoseTo(rear * k, -12f * k, 0f, 0f, -0.05f * k, 10f);
            Glow(TellAcid, glowStrength * (0.3f + 0.7f * k));
            Play(IdleId, 0.8f);
            yield return null;
        }
    }

    void Spit(Vector3 target, float windUp)
    {
        var s = acid;
        target = ClampArena(target, 0.5f);
        BossSpit.Launch(this, target, windUp, Mathf.Min(s.flight, windUp * 0.8f), s.blobRadius, s.damage, s.puddleTime, s.puddleDps, acidColor);
    }

    IEnumerator DoPulse(bool red)
    {
        var s = pulse;
        float tp = Tempo;
        SetMove(red ? Move.RedPulse : Move.BluePulse);
        Color tell = red ? TellRed : TellBlue;
        float wind = s.windUp / tp;
        BossTelegraph tg = null;
        Vector3 c = transform.position;
        Play(IdleId, 0.5f);
        for (float t = 0f; t < wind; t += Time.deltaTime)
        {
            float k = t / wind;
            drive = Vector3.zero;
            if (tg == null && k >= s.markerAt) tg = PulseMarker(red, c, s);
            if (tg != null) tg.progress = (k - s.markerAt) / Mathf.Max(0.01f, 1f - s.markerAt);
            PoseTo(0.15f + 0.45f * k, -6f * k, 0f, Mathf.Sin(t * 30f) * 2f * k, -0.05f * k, 8f);
            Glow(tell, glowStrength * (0.5f + 1.1f * k), 2f + 6f * k);
            yield return null;
        }
        if (tg == null) tg = PulseMarker(red, c, s);
        tg.Hit();
        Play(AttackId, 1.4f, 0.05f, true);
        PoseTo(-0.2f, 6f, 0f, 0f, 0.12f, 40f);
        if (red)
        {
            Hurt(gameObject, p => PlanarDist(p, c) <= s.redRadius + 0.35f, s.damage, c, s.push, 0.5f);
            CombatFX.Explode(c + Vector3.up * 1.2f, 1.6f, tell);
            Ring(c, s.redRadius * 0.9f, 12, tell, 1.3f);
        }
        else
        {
            // the middle is safe: only what is further than Blue Safe Radius gets hit (and pulled in a bit)
            Hurt(gameObject, p => { float d = PlanarDist(p, c); return d > s.blueSafeRadius && d <= s.blueOuterRadius + 0.5f; },
                 s.damage, c, s.push * 0.6f, 0.5f, p => -Flat(p - c).normalized);
            for (int i = 0; i < 14; i++)
            {
                float a = Random.value * Mathf.PI * 2f, r = Mathf.Lerp(s.blueSafeRadius + 1f, s.blueOuterRadius, Random.value);
                CombatFX.Hit(c + new Vector3(Mathf.Sin(a), 0.3f, Mathf.Cos(a)) * r, Vector3.up, tell, 1.6f);
            }
            Ring(c, s.blueSafeRadius + 0.6f, 12, tell, 1.1f);
        }
        ShakeNear(c, 0.4f);
        yield return Recover(s.recover / tp);
    }

    BossTelegraph PulseMarker(bool red, Vector3 c, PulseSettings s) =>
        red ? BossTelegraph.Disc(this, c, s.redRadius, dangerColor)
            : BossTelegraph.Ring(this, c, s.blueSafeRadius, Mathf.Min(s.blueOuterRadius, arenaRadius + 2f), dangerColor);

    IEnumerator DoBurrow()
    {
        var s = burrow;
        float tp = Tempo;
        SetMove(Move.Burrow);
        float dive = s.dive / tp, puff = 0f;
        Play(WalkId, 3f);
        for (float t = 0f; t < dive; t += Time.deltaTime)
        {
            float k = t / dive;
            drive = Vector3.zero;
            PoseTo(-5f * k * k, 14f * k, 0f, Mathf.Sin(t * 35f) * 4f, 0f, 30f);
            Glow(TellBurrow, glowStrength * (0.5f + k));
            puff -= Time.deltaTime;
            if (puff <= 0f) { puff = 0.07f; CombatFX.SandDig(transform.position + Random.insideUnitSphere * 1.2f * Scale, Random.onUnitSphere + Vector3.up, dustColor, 1.2f); }
            if (k > 0.5f && !burrowed) GoUnder(true);
            yield return null;
        }
        if (!burrowed) GoUnder(true);
        SetPoseNow(-5f, 14f, 0f, 0f, 0f);

        // under the ground: a dust trail goes after the player
        Vector3 under = transform.position;
        float hunt = s.hunt / tp;
        for (float t = 0f; t < hunt; t += Time.deltaTime)
        {
            if (PlayerValid) under = Vector3.MoveTowards(under, new Vector3(PlayerPos.x, under.y, PlayerPos.z), s.huntSpeed * Time.deltaTime);
            under = ClampArena(under, 1.5f);
            puff -= Time.deltaTime;
            if (puff <= 0f) { puff = 0.08f; CombatFX.SandDig(Ground(under) + Vector3.up * 0.1f, Vector3.up, dustColor, 1f); }
            yield return null;
        }

        // the circle where it comes up
        var tg = BossTelegraph.Disc(this, under, s.radius, dangerColor);
        float mark = s.mark / tp;
        for (float t = 0f; t < mark; t += Time.deltaTime)
        {
            tg.progress = t / mark;
            puff -= Time.deltaTime;
            if (puff <= 0f) { puff = 0.1f; CombatFX.SandDig(Ground(under) + Random.insideUnitSphere * s.radius * 0.6f, Vector3.up, dustColor, 1.1f); }
            yield return null;
        }

        // up!
        transform.position = Ground(under) + Vector3.up * 0.05f;
        if (PlayerValid) { Vector3 look = Flat(PlayerPos - under); if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look); }
        GoUnder(false);
        SetPoseNow(-2.5f, -10f, 0f, 0f, 0f);
        PoseTo(0.6f, -14f, 0f, 0f, 0f, 22f);
        Play(AttackId, 1.6f, 0.05f, true);
        tg.Hit();
        Hurt(gameObject, p => PlanarDist(p, under) <= s.radius + 0.35f, s.damage, under, s.push, 0.6f);
        CombatFX.Explode(Ground(under) + Vector3.up * 0.6f, 1.3f, dustColor);
        Ring(under, s.radius * 0.8f, 10, dustColor, 1.4f);
        ShakeNear(under, 0.55f);
        yield return Hold(0.25f);
        yield return Recover(s.recover / tp);
    }

    /// Under the ground it can't be hurt, targeted or hit with the pickaxe, and the player can walk over the spot.
    void GoUnder(bool under)
    {
        burrowed = under;
        Health.targetable = !under;
        Health.invulnerable = under;
        melee.enabled = !under;
        cc.enabled = !under;
    }

    IEnumerator DoBrood()
    {
        var s = brood;
        float tp = Tempo;
        SetMove(Move.Brood);
        int n = Mathf.Min(s.count, s.maxAlive - adds.Count);
        var spots = new List<Vector3>();
        for (int i = 0; i < n; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            spots.Add(ClampArena(transform.position + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * s.spread, 2f));
        }
        float wind = s.windUp / tp, puff = 0f;
        for (float t = 0f; t < wind; t += Time.deltaTime)
        {
            float k = t / wind;
            drive = Vector3.zero;
            PoseTo(0.5f * k, -20f * k, 0f, Mathf.Sin(t * 25f) * 2f, 0f, 8f);
            Glow(TellBrood, glowStrength * (0.4f + k), 3f);
            puff -= Time.deltaTime;
            if (puff <= 0f)
            {
                puff = 0.12f;
                foreach (var p in spots) CombatFX.SandDig(Ground(p) + Vector3.up * 0.1f, Vector3.up, dustColor, 0.6f + k);
            }
            yield return null;
        }
        Play(AttackId, 1.2f, 0.05f, true);
        foreach (var p in spots) SpawnSpider(p);
        ShakeNear(transform.position, 0.3f);
        yield return Recover(0.6f / tp);
    }

    void SpawnSpiders(int count)
    {
        for (int i = 0; i < count; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            SpawnSpider(ClampArena(transform.position + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * brood.spread, 2f));
        }
    }

    void SpawnSpider(Vector3 p)
    {
        var sp = EnemySpider.Spawn(p);
        if (sp == null) return;
        sp.respawnDelay = 0f;
        adds.Add(sp);
        CombatFX.Hit(Ground(p) + Vector3.up * 0.4f, Vector3.up, dustColor, 1.8f);
    }

    void KillAdds()
    {
        foreach (var a in adds) if (a != null && a.Health != null && !a.Health.IsDead) a.Health.Kill(gameObject);
        adds.Clear();
    }

    // ------------------------------------------------------------------ the charge

    /// How far it can run along `dir` before it leaves the arena.
    float LaneLength(Vector3 dir, float max)
    {
        Vector3 o = Flat(transform.position - home);
        float r = Mathf.Max(1f, arenaRadius - cc.radius);
        float b = Vector3.Dot(o, dir), c = o.sqrMagnitude - r * r;
        float disc = b * b - c;
        float d = disc > 0f ? -b + Mathf.Sqrt(disc) : 0f;
        return Mathf.Clamp(d, 3f, max);
    }

    /// Runs over every player-team unit in its way (once per charge).
    void DashHits(ChargeSettings s)
    {
        units.Clear();
        units.AddRange(Health.All(Team.Player));
        Vector3 c = transform.position;
        Vector3 right = Vector3.Cross(Vector3.up, dashDir);
        foreach (var h in units)
        {
            if (!CanHurt(h) || dashHit.Contains(h)) continue;
            Vector3 d = Flat(h.transform.position - c);
            float along = Vector3.Dot(d, dashDir), side = Vector3.Dot(d, right);
            if (along < -cc.radius || along > cc.radius + 1f || Mathf.Abs(side) > s.width * 0.5f + 0.35f) continue;
            dashHit.Add(h);
            float sign = Mathf.Abs(side) < 0.05f ? (Random.value < 0.5f ? -1f : 1f) : Mathf.Sign(side);
            HurtUnit(gameObject, h, s.damage, (right * sign * 0.85f + dashDir * 0.5f).normalized, s.push, 0.6f, true);
        }
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (!dashing || crashed) return;
        if (Mathf.Abs(hit.normal.y) > 0.55f) return;                           // the ground
        if (Vector3.Dot(Flat(-hit.normal).normalized, dashDir) < 0.3f) return;  // only brushed along it
        var h = hit.collider.GetComponentInParent<Health>();
        if (h != null && h.team == Team.Player) return;
        crashed = true;
        LastCrash = hit.collider.name;
        if (h != null && !h.IsDead) h.Damage(40f, gameObject);   // a rock in the way is smashed
    }

    /// The boss runs through the player during a charge (instead of stopping at him).
    void IgnoreUnits(bool ignore)
    {
        if (cc == null || !cc.enabled || !cc.gameObject.activeInHierarchy) return;
        foreach (var h in Health.All(Team.Player))
        {
            if (h == null) continue;
            foreach (var c in h.GetComponentsInChildren<Collider>())
                if (c != null && c != cc && c.enabled && c.gameObject.activeInHierarchy) Physics.IgnoreCollision(cc, c, ignore);
        }
    }

    // ------------------------------------------------------------------ getting hit, reset, death

    void OnDamaged(float amount, GameObject source)
    {
        if (Current == State.Dead) return;
        Vector3 dir = source != null ? Flat(transform.position - source.transform.position) : -transform.forward;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : -transform.forward;
        CombatFX.Hit(Health.AimPoint - dir * 0.8f * Scale, -dir + Vector3.up * 0.6f, IsExposed ? TellExposed : gooColor, IsExposed ? 1.5f : 1.1f);
        flinch = Mathf.Min(0.12f, flinch + 0.05f);
        if (Current == State.Asleep || Current == State.Returning) Wake();
    }

    void OnDied() => Die();

    /// Stops the fight: walks home, heals, sleeps (the player left the arena or was knocked out).
    void ResetBoss()
    {
        StopBrain();
        CleanupMove();
        KillAdds();
        if (!Health.IsDead) Health.Heal(Health.maxHP * healOnReset);
        BossBar.Hide(this);
        leashT = 0f;
        PhaseIndex = 0;
        step = 0;
        Current = State.Returning;
    }

    /// Ends whatever move was going on: markers, acid, the charge, burrowing, shields.
    void CleanupMove()
    {
        BossTelegraph.CancelAll(this);
        BossSpit.CancelAll(this);
        if (dashing) { IgnoreUnits(false); dashing = false; }
        if (burrowed) GoUnder(false);
        if (Health != null) { Health.invulnerable = false; Health.damageTakenScale = 1f; }
        drive = Vector3.zero;
        SetMove(null);
        Calm();
    }

    /// The Spawn Pad that made it removes it: it digs away.
    public void RemoveByPad()
    {
        StopBrain();
        CleanupMove();
        KillAdds();
        BossBar.Hide(this);
        CombatFX.Explode(transform.position + Vector3.up, 1.3f, dustColor);
        Destroy(gameObject);
    }

    void Die()
    {
        if (Current == State.Dead) return;
        StopBrain();
        CleanupMove();
        Current = State.Dead;
        KillAdds();
        BossBar.Defeated(this);
        cc.enabled = false;
        GameToast.Show(bossName + " DEFEATED", new Color(1f, 0.82f, 0.35f));
        StartCoroutine(DeathRoutine());
    }

    IEnumerator DeathRoutine()
    {
        Play(IdleId, 0.15f, 0.1f);
        float fx = 0f;
        const float shake = 1.6f;
        for (float t = 0f; t < shake; t += Time.deltaTime)
        {
            float k = t / shake;
            PoseTo(-0.5f * k, 6f * k, 0f, Mathf.Sin(t * 45f) * 5f * (1f - k) + 20f * k, 0f, 12f);
            Glow(Color.Lerp(TellRed, Color.white, Mathf.PingPong(t * 6f, 1f)), glowStrength * (1f - 0.5f * k));
            fx -= Time.deltaTime;
            if (fx <= 0f)
            {
                fx = 0.18f;
                CombatFX.Hit(Health.AimPoint + Random.insideUnitSphere * 1.3f * Scale, Random.onUnitSphere, gooColor, 1.6f);
            }
            yield return null;
        }
        CombatFX.Explode(Health.AimPoint, 2.2f, gooColor);
        CombatFX.MeleeHit(Health.AimPoint, Vector3.up, gooColor, 2.4f);
        ShakeNear(transform.position, 0.8f);
        PoseTo(-0.9f, 4f, 0f, 70f, 0.05f, 6f);   // keels over
        Glow(Color.black, 0f);
        yield return new WaitForSeconds(0.5f);
        if (anim != null) anim.speed = 0f;
        yield return new WaitForSeconds(corpseTime);

        Vector3 from = transform.position;
        for (float t = 0f; t < sinkTime; t += Time.deltaTime)
        {
            float k = t / sinkTime;
            transform.position = from + Vector3.down * (3f * k * k);
            yield return null;
        }
        if (respawnDelay <= 0f) { Destroy(gameObject); yield break; }

        visual.gameObject.SetActive(false);
        yield return new WaitForSeconds(respawnDelay);
        Revive();
    }

    /// Back alive and asleep at its home (the test respawn).
    public void Revive()
    {
        StopAllCoroutines();
        Vector3 p = home;
        p.y = GroundUtil.Height(p, home.y) + 0.05f;
        transform.position = p;
        visual.gameObject.SetActive(true);
        melee.Revive();
        if (Health.IsDead) Health.HealFull();
        cc.enabled = true;
        vy = 0f;
        PhaseIndex = 0;
        step = 0;
        if (anim != null) anim.speed = 1f;
        animNow = 0;
        SetPoseNow(-3f, 0f, 0f, 0f, 0f);
        PoseNeutral(6f);
        Current = State.Asleep;
        CombatFX.Hit(p + Vector3.up * 0.3f, Vector3.up, dustColor, 2f);
    }

    // ------------------------------------------------------------------ hurting the player side

    /// Damages every targetable player-team unit (the player, bots, combat drones) whose position is `inside`,
    /// pushes it away from `from` (or along pushDir) and kicks the camera if it is the player. Returns how many.
    public static int Hurt(GameObject source, Func<Vector3, bool> inside, float damage, Vector3 from, float push, float shake,
                           Func<Vector3, Vector3> pushDir = null, bool fx = true)
    {
        units.Clear();
        units.AddRange(Health.All(Team.Player));
        int n = 0;
        foreach (var h in units)
        {
            if (!CanHurt(h)) continue;
            Vector3 p = h.transform.position;
            if (!inside(p)) continue;
            Vector3 dir = pushDir != null ? pushDir(p) : Flat(p - from);
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
            HurtUnit(source, h, damage, dir, push, shake, fx);
            n++;
        }
        return n;
    }

    public static int HurtCircle(GameObject source, Vector3 c, float radius, float damage, float push, float shake, bool fx)
        => Hurt(source, p => PlanarDist(p, c) <= radius + 0.35f, damage, c, push, shake, null, fx);

    /// Acid puddles: a unit standing in several puddles at once is still only hurt once per `every` seconds.
    public static void HurtPuddle(GameObject source, Vector3 c, float radius, float damage, float every)
    {
        units.Clear();
        units.AddRange(Health.All(Team.Player));
        foreach (var h in units)
        {
            if (!CanHurt(h) || PlanarDist(h.transform.position, c) > radius + 0.35f) continue;
            if (lastPuddleTick.TryGetValue(h, out float t) && Time.time - t < every * 0.9f) continue;
            lastPuddleTick[h] = Time.time;
            h.Damage(damage, source);
        }
    }

    static void HurtUnit(GameObject source, Health h, float damage, Vector3 dir, float push, float shake, bool fx)
    {
        if (damage > 0f) h.Damage(damage, source);
        if (fx && damage > 0f) CombatFX.Hit(h.AimPoint - dir * 0.3f, -dir, new Color(1f, 0.3f, 0.2f), 1.5f);
        var pc = h.GetComponent<JoystickPlayerController>();
        if (pc != null)
        {
            if (push > 0f) pc.Push(dir * push);
            if (shake > 0f) CameraShake.Kick(shake, null, 0.25f);
        }
    }

    static bool CanHurt(Health h)
    {
        if (h == null || !h.Targetable) return false;
        return !(PlayerHealth.KnockedOut && PlayerHealth.Instance != null && h == PlayerHealth.Instance.Health);
    }

    // ------------------------------------------------------------------ helpers

    static bool PlayerValid => PlayerHealth.Instance != null && !PlayerHealth.KnockedOut && PlayerHealth.Instance.isActiveAndEnabled;
    static Vector3 PlayerPos => PlayerHealth.Instance.transform.position;

    void SetMove(Move? m)
    {
        if (m == null) { SetMoveRaw("", "", Color.white); return; }
        int i = (int)m.Value;
        SetMoveRaw(MoveNames[i], MoveHints[i], TellColor(m.Value));
    }

    void SetMoveRaw(string moveName, string hint, Color color)
    {
        MoveName = moveName;
        MoveColor = color;
        if (string.IsNullOrEmpty(moveName) || !showMoveNames) { BarText = ""; return; }
        BarText = "<color=#" + ColorUtility.ToHtmlStringRGB(Color.Lerp(color, Color.white, 0.25f)) + ">" + moveName + "</color>"
                + (string.IsNullOrEmpty(hint) ? "" : "  <size=78%><color=#FFFFFFCC>" + hint + "</color></size>");
    }

    void Drive(Vector3 planar, float dt)
    {
        atWall = false;
        if (!cc.enabled) return;
        if (cc.isGrounded && vy < 0f) vy = -2f;
        vy -= 20f * dt;
        // the arena is a wall
        Vector3 off = Flat(transform.position + planar * dt - home);
        float max = arenaRadius - cc.radius * 0.5f;
        if (off.magnitude > max)
        {
            Vector3 n = off.normalized;
            float outward = Vector3.Dot(planar, n);
            if (outward > 0f) { planar -= n * outward; atWall = true; }
        }
        // deep sand too
        if (planar.sqrMagnitude > 0.0001f && SandField.All.Count > 0 && !SandField.BlockedAt(transform.position)
            && SandField.BlockedAt(transform.position + planar.normalized * (cc.radius + 0.25f))) planar = Vector3.zero;
        Vector3 v = planar;
        v.y = vy;
        cc.Move(v * dt);
    }

    Vector3 ClampArena(Vector3 p, float margin)
    {
        Vector3 off = Flat(p - home);
        float max = Mathf.Max(0.5f, arenaRadius - margin);
        if (off.magnitude > max) { off = off.normalized * max; p.x = home.x + off.x; p.z = home.z + off.z; }
        return p;
    }

    static Vector3 Ground(Vector3 p) { p.y = GroundUtil.Height(p, p.y); return p; }
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    static float PlanarDist(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    void Turn(Vector3 to, float speed)
    {
        to.y = 0f;
        if (to.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), speed * Time.deltaTime);
    }

    void PlayWalk(float speed) => Play(WalkId, speed / Mathf.Max(0.05f, walkClipSpeed));

    void Play(int state, float speed, float fade = 0.15f, bool restart = false)
    {
        if (anim == null) return;
        anim.speed = Mathf.Clamp(speed, 0.05f, 4f);
        if (animNow == state && !restart) return;
        animNow = state;
        anim.CrossFadeInFixedTime(state, fade, 0, 0f);
    }

    void Ring(Vector3 c, float r, int n, Color color, float size)
    {
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            CombatFX.Hit(Ground(c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r) + Vector3.up * 0.2f, Vector3.up, color, size);
        }
    }

    static void ShakeNear(Vector3 p, float strength)
    {
        if (!PlayerValid) return;
        float d = PlanarDist(PlayerPos, p);
        if (d < 25f) CameraShake.Kick(strength * Mathf.Lerp(1f, 0.3f, d / 25f), null, 0.3f);
    }

    // ------------------------------------------------------------------ pose + glow (the tells)

    void PoseTo(float lift, float pitch, float yaw, float roll, float squash, float sharp)
    {
        tLift = lift; tPitch = pitch; tYaw = yaw; tRoll = roll; tSquash = squash; poseSharp = sharp;
    }

    void PoseNeutral(float sharp) => PoseTo(0f, 0f, 0f, 0f, 0f, sharp);

    void SetPoseNow(float lift, float pitch, float yaw, float roll, float squash)
    {
        cLift = tLift = lift; cPitch = tPitch = pitch; cYaw = tYaw = yaw; cRoll = tRoll = roll; cSquash = tSquash = squash;
    }

    void UpdatePose(float dt)
    {
        if (pose == null) return;
        float k = 1f - Mathf.Exp(-poseSharp * dt);
        cLift = Mathf.Lerp(cLift, tLift, k);
        cPitch = Mathf.Lerp(cPitch, tPitch, k);
        cYaw = Mathf.Lerp(cYaw, tYaw, k);
        cRoll = Mathf.Lerp(cRoll, tRoll, k);
        cSquash = Mathf.Lerp(cSquash, tSquash, k);
        flinch = Mathf.MoveTowards(flinch, 0f, dt * 0.6f);
        pose.localPosition = poseBasePos + Vector3.up * cLift;
        pose.localRotation = poseBaseRot * Quaternion.Euler(cPitch, cYaw, cRoll);
        float sq = cSquash + flinch;
        pose.localScale = Vector3.Scale(poseBaseScale, new Vector3(1f + sq * 0.5f, 1f - sq, 1f + sq * 0.5f));
    }

    void Glow(Color c, float intensity, float pulse = 0f)
    {
        glowTarget = c * intensity;
        glowPulse = pulse;
    }

    void UpdateGlow(float dt)
    {
        if (glowMat == null) return;
        glowNow = Color.Lerp(glowNow, glowTarget, 1f - Mathf.Exp(-10f * dt));
        Color g = glowNow;
        if (glowPulse > 0f) g *= 0.55f + 0.45f * Mathf.Sin(Time.time * glowPulse * Mathf.PI * 2f);
        g.a = 1f;
        glowMat.SetColor(EmissionId, g);
    }

    void OnDrawGizmosSelected()
    {
        Vector3 c = Application.isPlaying ? home : transform.position;
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, wakeRange);
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(c, arenaRadius);
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.35f);
        Gizmos.DrawWireSphere(c, leashRadius);
    }
}
