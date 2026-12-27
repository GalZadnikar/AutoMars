using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// BUDDY - the player's companion robot (prototype, in the spirit of the helper drone you get when you play
/// Deep Rock Galactic alone). It hovers at the player's shoulder and helps with whatever is nearby:
///   1. an enemy in range: it shoots it;
///   2. a rock / chest (MeleeTarget) near the player: it flies over and cuts it with a beam (the loot pops out as usual);
///   3. sand near the player: it blows it away, the sand goes to the player's counter.
/// Otherwise it follows. It can't be hurt. Everything is a slider, and each job can be switched off.
/// Getting rid of it (SelfDestruct: it spins, sparks and blows up): tap it twice on the screen, stand in its
/// Spawn Pad again (the pad says DESTROY BUDDY), or Debug > BOTS > DESTROY BUDDY.
public class BuddyBot : MonoBehaviour, IPadRemovable
{
    public static BuddyBot Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    public enum Job { Follow, Fight, Mine, Dig, Empty }

    [Header("Follow")]
    [Tooltip("Found automatically")]
    public Transform player;
    [Tooltip("Where it floats, in the player's own space (right, up, forward)")]
    public Vector3 shoulder = new Vector3(1.3f, 2.1f, -0.6f);
    public float moveSpeed = 9f;
    [Tooltip("Lower = it lags behind more")]
    public float smoothTime = 0.25f;
    public float bobHeight = 0.12f;
    [Tooltip("Further than this from the player: it jumps to him")]
    public float teleportDistance = 30f;

    [Header("Fight")]
    public bool fights = true;
    [Tooltip("Enemies this close to the robot are shot (m)")]
    public float attackRange = 9f;
    public float shotsPerSecond = 2f;
    public ShotSpec shot = new ShotSpec { damage = 3f, speed = 26f, color = new Color(0.4f, 1f, 0.75f), radius = 0.1f };

    [Header("Mine (rocks, chests)")]
    public bool mines = true;
    [Tooltip("Only things this close to the player (m)")]
    public float mineRange = 6f;
    public float mineDamage = 2f;
    public float mineHitsPerSecond = 1.6f;
    [Tooltip("Like a pickaxe level: rocks that need more are left alone")]
    public int minePower = 1;
    [Tooltip("It hovers this far from the rock while cutting (m)")]
    public float mineStandOff = 1.6f;

    [Header("Dig (sand)")]
    public bool digs = true;
    [Tooltip("Only sand this close to the player (m)")]
    public float digRange = 5f;
    [Tooltip("How fast it clears sand (the player's suction gun is 1.8)")]
    public float digRate = 0.9f;
    public float digReach = 2.6f;
    public int digPower = 1;

    [Header("Helper of the story (RobotBay switches these on)")]
    [Tooltip("He gets better together with the player's tools: Mine Power = pickaxe level, Dig Power = shovel level, his shots grow with the weapon level")]
    public bool growsWithPlayer;
    [Tooltip("When the player's sand bag is nearly full he empties it; the sand goes straight to the counter")]
    public bool emptiesBag;
    [Range(0.1f, 1f)] public float emptyAt = 0.9f;
    [Tooltip("Sand per second out of the bag")]
    public float emptyPerSecond = 45f;
    [Tooltip("Seconds of rest before he can empty the bag again")]
    public float emptyRest = 30f;
    /// Start where he was put, not at the player's shoulder.
    [System.NonSerialized] public bool startHere;

    [Header("Look")]
    [Tooltip("The part that tilts and bobs. Empty = first child")]
    public Transform model;
    [Tooltip("Where shots and the beam come from. Empty = the model")]
    public Transform eye;
    public Color beamColor = new Color(0.4f, 1f, 0.75f);

    [Header("Destroy")]
    [Tooltip("Tap the buddy on the screen: it asks 'TAP AGAIN TO DESTROY', a second tap blows it up")]
    public bool tapToDestroy = true;
    [Tooltip("How close to the buddy a tap counts (pixels on a 1080 px wide screen)")]
    public float tapRadius = 110f;
    [Tooltip("Seconds the second tap has")]
    public float confirmTime = 2.5f;

    /// What it is doing right now.
    public Job Current { get; private set; }
    /// Busy blowing itself up.
    public bool Dying { get; private set; }

    Vector3 vel;
    float fireT, mineT, scanT, phase, sandBank, puffT;
    Health enemy;
    MeleeTarget rock;
    SandField sand;
    Vector3 sandPoint;
    LineRenderer beam;
    ShotSpec spec;
    float confirmT, pressTime;
    Vector2 pressPos;
    bool pressing, wasDown;
    TextMeshPro confirmLabel;
    static readonly List<RaycastResult> uiHits = new List<RaycastResult>();

    void Awake()
    {
        Instance = this;
        if (model == null && transform.childCount > 0) model = transform.GetChild(0);
        phase = Random.value * 6f;
        var go = new GameObject("Beam");
        go.transform.SetParent(transform, false);
        beam = go.AddComponent<LineRenderer>();
        beam.useWorldSpace = true;
        beam.positionCount = 2;
        beam.material = new Material(Shader.Find("Sprites/Default"));
        beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.enabled = false;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    Vector3 EyePos => eye != null ? eye.position : model != null ? model.position : transform.position;

    void Update()
    {
        if (Dying) return;
        if (player == null)
        {
            var ph = PlayerHealth.Instance;
            if (ph == null) return;
            player = ph.transform;
            if (!startHere) transform.position = Home();
        }
        float dt = Time.deltaTime;
        TapCheck(dt);

        // look for work a few times a second
        restT -= dt;
        scanT -= dt;
        if (scanT <= 0f) { scanT = 0.2f; Scan(); }

        Vector3 goal = Home();
        Vector3 lookAt = player.position + player.forward * 4f;
        bool beamOn = false;
        Vector3 beamTo = Vector3.zero;

        switch (Current)
        {
            case Job.Fight:
                if (enemy == null || !enemy.Targetable) { Current = Job.Follow; break; }
                lookAt = enemy.AimPoint;
                fireT -= dt;
                if (fireT <= 0f && shotsPerSecond > 0f)
                {
                    fireT = 1f / shotsPerSecond;
                    Projectile.Fire(EyePos, enemy, shot, Team.Player, gameObject);
                }
                break;

            case Job.Empty:
            {
                if (bag == null || bag.Stored <= 0.01f) { Current = Job.Follow; break; }
                goal = player.position - player.right * 1.1f + Vector3.up * 1.9f - player.forward * 0.4f;
                lookAt = player.position;
                if (Flat(transform.position, player.position) > 2.4f) break;
                beamOn = true;
                EmptyBag(dt, out beamTo);
                break;
            }

            case Job.Mine:
            {
                if (rock == null || !rock.Alive || Flat(rock.transform.position, player.position) > mineRange + 2f) { rock = null; Current = Job.Follow; break; }
                Vector3 c = rock.Center;
                Vector3 side = transform.position - c; side.y = 0f;
                side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
                goal = c + side * (rock.radius + mineStandOff) + Vector3.up * 0.9f;
                lookAt = c;
                if (Flat(transform.position, c) <= rock.radius + mineStandOff + 0.8f)
                {
                    beamOn = true;
                    beamTo = rock.HitPoint(EyePos);
                    mineT -= dt;
                    if (mineT <= 0f && mineHitsPerSecond > 0f)
                    {
                        mineT = 1f / mineHitsPerSecond;
                        Vector3 dir = c - transform.position; dir.y = 0f;
                        rock.TakeHit(mineDamage, beamTo, dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward, gameObject);
                    }
                }
                break;
            }

            case Job.Dig:
            {
                if (sand == null || sand.IsCleared || sand.Locked || Flat(sandPoint, player.position) > digRange + 2f || sand.AmountAt(sandPoint) < 0.05f) { sand = null; Current = Job.Follow; break; }
                Vector3 side = transform.position - sandPoint; side.y = 0f;
                side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
                Vector3 stand = sandPoint + side * 1.4f;
                stand.y = GroundUtil.Height(stand, player.position.y);
                goal = stand + Vector3.up * 1.5f;
                lookAt = sandPoint;
                if (Flat(transform.position, sandPoint) <= digReach)
                {
                    beamOn = true;
                    beamTo = sandPoint + Vector3.up * 0.3f;
                    float vol = sand.Suck(stand, -side, digReach, 45f, digRate, dt, out float mats, digPower);
                    sandBank += mats;
                    if (sandBank >= 1f && Economy.Instance != null)
                    {
                        int whole = Mathf.FloorToInt(sandBank);
                        sandBank -= whole;
                        Economy.Instance.Add(ResourceKind.Sand, whole);
                    }
                    puffT -= dt;
                    if (vol > 0f && puffT <= 0f) { puffT = 0.25f; CombatFX.SandDig(beamTo, side, sand.ParticleColor, 0.8f); }
                }
                break;
            }
        }

        // fly
        float far = Vector3.Distance(transform.position, player.position);
        if (far > teleportDistance) { transform.position = Home(); vel = Vector3.zero; }
        float floor = GroundUtil.Height(goal, goal.y - 2f) + 0.8f;
        if (goal.y < floor) goal.y = floor;
        goal.y += Mathf.Sin(Time.time * 2.2f + phase) * bobHeight;
        transform.position = Vector3.SmoothDamp(transform.position, goal, ref vel, smoothTime, moveSpeed);

        // face what it works on, lean into the move
        Vector3 to = lookAt - transform.position; to.y = 0f;
        if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 8f * dt);
        if (model != null)
        {
            Vector3 lv = transform.InverseTransformDirection(vel);
            model.localRotation = Quaternion.Slerp(model.localRotation, Quaternion.Euler(Mathf.Clamp(lv.z * 3f, -22f, 22f), 0f, Mathf.Clamp(-lv.x * 3f, -22f, 22f)), 8f * dt);
        }

        beam.enabled = beamOn;
        if (beamOn)
        {
            float w = 0.06f + 0.04f * Mathf.Sin(Time.time * 40f);
            beam.startWidth = w; beam.endWidth = w * 0.5f;
            Color c = beamColor; c.a = 0.9f;
            beam.startColor = c; beam.endColor = Color.Lerp(c, Color.white, 0.5f);
            beam.SetPosition(0, EyePos);
            beam.SetPosition(1, beamTo);
        }
    }

    Vector3 Home()
    {
        Vector3 p = player.position + player.right * shoulder.x + Vector3.up * shoulder.y + player.forward * shoulder.z;
        return p;
    }

    SuctionGun bag;
    float restT, emptied;
    float baseShot = -1f, baseMine = -1f;

    /// He keeps up with the player's tools.
    void Grow()
    {
        if (!growsWithPlayer) return;
        if (baseShot < 0f) { baseShot = shot.damage; baseMine = mineDamage; }
        var tp = ToolProgress.Instance;
        if (tp != null)
        {
            minePower = tp.pickaxeLevel;
            digPower = tp.shovelLevel;
            mineDamage = baseMine * (1f + 0.45f * (tp.pickaxeLevel - 1));
        }
        shot.damage = baseShot * PlayerWeapon.DamageScale;
    }

    bool WantsBag()
    {
        if (!emptiesBag || restT > 0f) return false;
        if (bag == null) bag = FindFirstObjectByType<SuctionGun>(FindObjectsInactive.Include);
        if (bag == null || bag.unlimitedCapacity || bag.Unloading) return false;
        return Current == Job.Empty ? bag.Stored > 0.01f : bag.Fill >= emptyAt;
    }

    /// The sand flies out of the bag to him, and from there to the counter.
    void EmptyBag(float dt, out Vector3 from)
    {
        from = player.position + Vector3.up * 0.8f - player.right * 0.35f;
        float got = bag.TakeOut(emptyPerSecond * dt);
        emptied += got;
        sandBank += got;
        int whole = Mathf.FloorToInt(sandBank + 0.001f);
        if (whole > 0 && Economy.Instance != null) { sandBank -= whole; Economy.Instance.Add(ResourceKind.Sand, whole); }
        puffT -= dt;
        if (puffT <= 0f) { puffT = 0.12f; CombatFX.SandDig(from, (EyePos - from).normalized, new Color(1f, 0.8f, 0.35f), 0.7f); }
        if (bag.Stored > 0.01f) return;
        LootGainText.Add(ResourceKind.Sand, Mathf.RoundToInt(emptied));
        emptied = 0f;
        restT = emptyRest;
        Current = Job.Follow;
    }

    /// Picks the job: an enemy first, then a full bag, then a rock, then sand.
    void Scan()
    {
        Grow();
        if (PlayerHealth.KnockedOut || UIState.Cinematic) { Current = Job.Follow; return; }

        if (fights)
        {
            var e = Targeting.FindNearest(Team.Enemy, transform.position, attackRange, h => h.GetComponent<MeleeTarget>() == null || !h.GetComponent<MeleeTarget>().breakOnDeath);
            if (e != null) { enemy = e; Current = Job.Fight; return; }
        }
        enemy = null;

        if (WantsBag())
        {
            if (Current != Job.Empty) GameToast.Show("BUDDY EMPTIES YOUR BAG", beamColor);
            Current = Job.Empty;
            return;
        }

        if (mines)
        {
            if (rock == null || !rock.Alive)
            {
                rock = null;
                float best = mineRange;
                var all = MeleeTarget.All;
                for (int i = 0; i < all.Count; i++)
                {
                    var t = all[i];
                    if (t == null || !t.Alive || !t.breakOnDeath || t.TooHardFor(minePower)) continue;
                    float d = Flat(t.transform.position, player.position) - t.radius;
                    if (d >= best) continue;
                    if (SandField.BlockedAt(t.transform.position + (player.position - t.transform.position).normalized * (t.radius + 0.35f))) continue;   // still buried
                    best = d; rock = t;
                }
            }
            if (rock != null) { Current = Job.Mine; return; }
        }

        if (digs)
        {
            if (sand == null || sand.AmountAt(sandPoint) < 0.05f)
            {
                sand = null;
                float best = float.MaxValue;
                // probe rings around the player for the nearest sand worth taking
                for (float r = 1f; r <= digRange && sand == null; r += 1f)
                    for (int k = 0; k < 12; k++)
                    {
                        float a = k * Mathf.PI / 6f;
                        Vector3 p = player.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                        if (!SandField.TryGetSurface(p, out float y, out float amt, out var f) || amt < 0.3f || f.Locked || f.hardness > digPower) continue;
                        float d = Flat(p, transform.position);
                        if (d < best) { best = d; sand = f; sandPoint = new Vector3(p.x, y, p.z); }
                    }
            }
            if (sand != null) { Current = Job.Dig; return; }
        }
        Current = Job.Follow;
    }

    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    // ------------------------------------------------------------------ destroy

    /// The Spawn Pad that made it removes it: it blows up.
    public void RemoveByPad() => SelfDestruct();

    /// Spins, throws sparks for a moment and explodes. Gone for good (call a new one from the pad).
    public void SelfDestruct()
    {
        if (Dying) return;
        Dying = true;
        Current = Job.Follow;
        if (beam != null) beam.enabled = false;
        if (confirmLabel != null) confirmLabel.gameObject.SetActive(false);
        StartCoroutine(DestroyRoutine());
    }

    IEnumerator DestroyRoutine()
    {
        const float time = 0.6f;
        Vector3 from = transform.position;
        float spark = 0f;
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = t / time;
            transform.position = from + Vector3.down * (0.6f * k * k) + Random.insideUnitSphere * 0.06f;
            if (model != null) model.localRotation = Quaternion.Euler(25f * k, 1100f * k * k, -25f * k);
            spark -= Time.deltaTime;
            if (spark <= 0f) { spark = 0.09f; CombatFX.Hit(EyePos, Random.onUnitSphere, new Color(1f, 0.75f, 0.3f), 0.7f); }
            yield return null;
        }
        CombatFX.Explode(EyePos, 0.9f, beamColor);
        if (player != null && Vector3.Distance(player.position, transform.position) < 12f) CameraShake.Kick(0.18f, null, 0.2f);
        Destroy(gameObject);
    }

    /// Tap on the buddy: first tap asks, second tap (within Confirm Time) destroys it.
    void TapCheck(float dt)
    {
        if (confirmT > 0f)
        {
            confirmT -= dt;
            ShowConfirm(confirmT > 0f);
        }
        if (!tapToDestroy || UIState.ModalOpen) return;
        var ptr = Pointer.current;
        if (ptr == null) return;
        // press / release tracked here (not wasPressedThisFrame), so a tap is never missed between input updates
        bool down = ptr.press.isPressed;
        bool pressedNow = down && !wasDown, releasedNow = !down && wasDown;
        wasDown = down;
        if (pressedNow) { pressing = true; pressPos = ptr.position.ReadValue(); pressTime = Time.unscaledTime; }
        if (!pressing || !releasedNow) return;
        pressing = false;

        Vector2 pos = ptr.position.ReadValue();
        float px = Mathf.Min(Screen.width, Screen.height) / 1080f;   // UI pixels -> screen pixels
        if ((pos - pressPos).magnitude > 35f * px || Time.unscaledTime - pressTime > 0.45f) return;   // a drag or a hold, not a tap
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 sp = cam.WorldToScreenPoint(model != null ? model.position : transform.position);
        if (sp.z <= 0f || ((Vector2)sp - pos).magnitude > tapRadius * px) return;
        if (OnButton(pos)) return;

        if (confirmT > 0f) { SelfDestruct(); return; }
        confirmT = confirmTime;
        CombatFX.Hit(EyePos, Vector3.up, new Color(1f, 0.35f, 0.3f), 0.7f);
    }

    /// True when the tap was on a HUD button (the full-screen joystick area doesn't count).
    static bool OnButton(Vector2 pos)
    {
        var es = EventSystem.current;
        if (es == null) return false;
        uiHits.Clear();
        es.RaycastAll(new PointerEventData(es) { position = pos }, uiHits);
        foreach (var h in uiHits)
            if (h.gameObject != null && h.gameObject.GetComponentInParent<Selectable>() != null) return true;
        return false;
    }

    void ShowConfirm(bool on)
    {
        if (confirmLabel == null)
        {
            if (!on) return;
            var go = new GameObject("Destroy Confirm");
            go.transform.SetParent(transform, false);
            confirmLabel = go.AddComponent<TextMeshPro>();
            confirmLabel.text = "TAP AGAIN\n<size=80%>TO DESTROY</size>";
            confirmLabel.fontSize = 3.2f;
            confirmLabel.fontStyle = FontStyles.Bold;
            confirmLabel.alignment = TextAlignmentOptions.Center;
            confirmLabel.textWrappingMode = TextWrappingModes.NoWrap;
            confirmLabel.rectTransform.sizeDelta = new Vector2(6f, 2f);
            confirmLabel.color = new Color(1f, 0.45f, 0.38f);
            UIKit.Outlined(confirmLabel);
        }
        confirmLabel.gameObject.SetActive(on);
        if (!on) return;
        confirmLabel.transform.position = EyePos + Vector3.up * 1.1f;
        var cam = Camera.main;
        if (cam != null) confirmLabel.transform.rotation = cam.transform.rotation;
        float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 14f);
        confirmLabel.transform.localScale = Vector3.one * pulse;
    }
}
