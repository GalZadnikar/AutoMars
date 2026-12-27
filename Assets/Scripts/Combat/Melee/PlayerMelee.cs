using UnityEngine;

/// Auto melee: when a MeleeTarget is in reach and the joystick is released, the player turns to it and
/// swings left / right / left ... (Animator states "Attack_L" and "Attack_R").
/// The damage is NOT dealt when the swing starts: the clips carry an Animation Event (MeleeHit) on the contact
/// frame, and everything that makes the hit feel good (flash, sparks, number, hit-stop) fires from there.
[RequireComponent(typeof(Animator))]
public class PlayerMelee : MonoBehaviour
{
    /// True while the player is facing / swinging at a target (the suction gun's auto-aim stays out of the way).
    public static bool Engaged { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Engaged = false; }

    [Header("Attack")]
    public float damage = 3f;
    [Tooltip("Reach from the player's centre to the edge of the target")]
    public float range = 1.5f;
    [Tooltip("Swing animation speed (1 = normal). A good upgrade stat.")]
    public float attackSpeed = 1f;
    [Tooltip("Seconds into a swing when the next one may start (lower = tighter combo)")]
    public float comboTime = 0.42f;
    [Tooltip("Blend time into each swing")]
    public float crossFade = 0.07f;
    [Tooltip("How fast the player turns to face the target (degrees per second)")]
    public float turnSpeed = 900f;
    [Tooltip("Swings only start when facing the target within this angle")]
    public float faceAngle = 50f;

    [Header("Target above the pickaxe's level")]
    [Tooltip("Pickaxe level (set by ToolProgress). A target whose Required Level is higher can't be damaged: the pickaxe bounces off")]
    public int power = 1;
    [Tooltip("Seconds into a bounced swing when the next try may start (longer than a normal swing: try, clank, try ...)")]
    public float failComboTime = 0.85f;
    [Tooltip("Seconds the swing freezes when the pickaxe bounces off")]
    public float failHitStop = 0.07f;
    [Tooltip("Camera kick when the pickaxe bounces off")]
    public float failShake = 0.1f;
    [Tooltip("He stops after this many bounces and waits until the player moves again (0 = he never stops trying)")]
    public int failTries = 2;

    
[Header("Area hit")]
    [Tooltip("One swing damages every target in reach, not only the one the player faces")]
    public bool hitAllInReach = true;
    [Tooltip("Extra reach for the other targets, on top of Range")]
    public float areaExtraRange = 0.4f;
    [Tooltip("Width of the area in degrees, centred on where the player faces (360 = all around)")]
    [Range(0f, 360f)] public float areaArc = 360f;

    [Header("Hit feel")]
    [Tooltip("Seconds the swing freezes on contact")]
    public float hitStop = 0.05f;
    [Tooltip("Longer freeze on the hit that destroys the target")]
    public float killHitStop = 0.12f;
    [Tooltip("Camera kick on contact (0 = none)")]
    public float hitShake = 0.12f;
    [Tooltip("Camera kick on the hit that destroys the target")]
    public float killShake = 0.3f;

    [Header("Weapon")]
    [Tooltip("End of the weapon: sparks appear where this meets the target")]
    public Transform weaponTip;
    [Tooltip("Swing trail, only emits during the fast part of the swing")]
    public TrailRenderer trail;

    public MeleeTarget Target => target;

    static readonly int AttackL = Animator.StringToHash("Attack_L");
    static readonly int AttackR = Animator.StringToHash("Attack_R");
    static readonly int AttackFail = Animator.StringToHash("Attack_Fail");
    static readonly int AttackSpeedId = Animator.StringToHash("AttackSpeed");

    Animator anim;
    JoystickPlayerController pc;
    MeleeTarget target;
    MeleeTarget triedOn;
    bool swinging, hasSpeedParam, failSwing, hasFailState;
    int swingIndex, bounces;
    float swingT, stopT;

    void Awake()
    {
        anim = GetComponent<Animator>();
        pc = GetComponent<JoystickPlayerController>();
        foreach (var p in anim.parameters)
            if (p.nameHash == AttackSpeedId) hasSpeedParam = true;
        hasFailState = anim.HasState(0, AttackFail);
        if (trail != null) trail.emitting = false;
    }

    void OnDisable()
    {
        Engaged = false;
        swinging = false;
        stopT = 0f;
        if (anim != null) anim.speed = 1f;
        if (trail != null) trail.emitting = false;
    }

void Update()
    {
        // hit-stop runs on unscaled time, so the debug game-speed button doesn't stretch it
        if (stopT > 0f)
        {
            stopT -= Time.unscaledDeltaTime;
            if (stopT <= 0f) anim.speed = 1f;
        }
        if (hasSpeedParam) anim.SetFloat(AttackSpeedId, attackSpeed);

        bool blocked = UIState.ModalOpen || UIState.BuildMode || PlayerHealth.KnockedOut || EnemyLeech.PlayerHeld;
        bool moving = pc != null && pc.RawInput.magnitude > pc.deadZone;
        target = blocked ? null : FindTarget();

        // a target above the pickaxe's level: he tries a few times (the pickaxe bounces off), then leaves it alone until he walks again
        if (moving || target != triedOn) { bounces = 0; triedOn = target; }
        bool tooHard = target != null && target.TooHardFor(power);
        bool gaveUp = tooHard && failTries > 0 && bounces >= failTries;
        Engaged = target != null && !moving && !gaveUp;

        if (swinging)
        {
            swingT += Time.deltaTime * anim.speed * attackSpeed;
            if (swingT >= (failSwing ? failComboTime : comboTime)) swinging = false;   // the next swing may start now
        }

        if (!Engaged)
        {
            // walking away: the Animator leaves the swing by itself (Attack -> Run), just stop the trail
            if (moving && trail != null) trail.emitting = false;
            if (moving) swinging = false;
            return;
        }

        // turn to the target
        Vector3 to = target.transform.position - transform.position; to.y = 0f;
        float angle = 0f;
        if (to.sqrMagnitude > 0.0001f)
        {
            var look = Quaternion.LookRotation(to);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
            angle = Quaternion.Angle(transform.rotation, look);
        }

        if (!swinging && angle <= faceAngle) StartSwing(tooHard);
    }

void StartSwing(bool tooHard)
    {
        // too hard a target: the overhead chop that bounces back (Attack_Fail); otherwise left / right / left ...
        failSwing = tooHard && hasFailState;
        if (failSwing) anim.CrossFadeInFixedTime(AttackFail, crossFade, 0, 0f);
        else
        {
            anim.CrossFadeInFixedTime(swingIndex == 0 ? AttackL : AttackR, crossFade, 0, 0f);
            swingIndex = 1 - swingIndex;
        }
        swingT = 0f;
        swinging = true;
    }

MeleeTarget FindTarget()
    {
        // keep the current one a little longer than the reach, so it doesn't flicker at the edge
        bool keep = target != null && target.Alive && EdgeDistance(target) <= range + 0.4f;
        if (keep && !target.TooHardFor(power)) return target;
        // something he can break always wins over something above the pickaxe's level
        MeleeTarget best = null, bestHard = null;
        float bestD = range, bestHardD = range;
        var all = MeleeTarget.Near(transform.position);
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if (t == null || !t.Alive) continue;
            float d = EdgeDistance(t);
            if (t.TooHardFor(power)) { if (d <= bestHardD) { bestHardD = d; bestHard = t; } }
            else if (d <= bestD) { bestD = d; best = t; }
        }
        if (best != null) return best;
        return keep ? target : bestHard;
    }

    float EdgeDistance(MeleeTarget t)
    {
        Vector3 d = t.transform.position - transform.position; d.y = 0f;
        return d.magnitude - t.radius;
    }

    // ------------------------------------------------------------------ animation events (on the swing clips)

    /// Contact frame of a swing.
public void MeleeHit()
    {
        if (!enabled) return;   // the shovel uses the same clips
        if (target == null || !target.Alive) return;
        if (EdgeDistance(target) > range + 0.6f) return;
        Vector3 tip = weaponTip != null ? weaponTip.position : transform.position + Vector3.up * 1.2f + transform.forward * 0.8f;
        if (target.TooHardFor(power)) { Bounce(target, tip); return; }
        bool killed = HitOne(target, tip);

        if (hitAllInReach)
        {
            // everything else standing in reach takes the same blow (backwards: a broken target may leave the list)
            Vector3 chest = transform.position + Vector3.up * 1f;
            var all = MeleeTarget.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (i >= all.Count) continue;
                var t = all[i];
                if (t == null || t == target || !t.Alive) continue;
                if (t.TooHardFor(power)) continue;   // above the pickaxe's level: the side of the swing does nothing to it
                if (EdgeDistance(t) > range + areaExtraRange) continue;
                if (areaArc < 360f)
                {
                    Vector3 to = t.transform.position - transform.position; to.y = 0f;
                    if (to.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, to) > areaArc * 0.5f) continue;
                }
                killed |= HitOne(t, chest);
            }
        }

        // one freeze per swing, however many things it hit
        CameraShake.Kick(killed ? killShake : hitShake);
        float stop = killed ? killHitStop : hitStop;
        if (stop > 0f)
        {
            anim.speed = 0f;
            stopT = stop;
        }
    }

    /// The pickaxe is below the target's level: no damage. The target flashes and shows its 'LVL n NEEDED' tag,
    /// sparks fly, and the swing clip (Attack_Fail) throws the pickaxe back.
    void Bounce(MeleeTarget t, Vector3 from)
    {
        Vector3 dir = t.transform.position - transform.position; dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
        var tp = ToolProgress.Instance;
        t.Deflect(t.HitPoint(from), dir, tp != null ? tp.Icon(ToolKind.Pickaxe) : null);
        bounces++;
        CameraShake.Kick(failShake);
        if (trail != null) trail.emitting = false;
        if (failHitStop > 0f)
        {
            anim.speed = 0f;
            stopT = failHitStop;
        }
    }

    bool HitOne(MeleeTarget t, Vector3 from)
    {
        Vector3 dir = t.transform.position - transform.position; dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
        return t.TakeHit(damage, t.HitPoint(from), dir, gameObject);
    }

    /// 1 at the start of the fast part of a swing, 0 after the follow-through.
    public void MeleeTrail(int on)
    {
        if (!enabled) return;
        if (trail != null) trail.emitting = on != 0;
    }
}
