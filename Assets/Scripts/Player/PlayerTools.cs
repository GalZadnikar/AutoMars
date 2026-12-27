using UnityEngine;

public enum PlayerTool { Pickaxe, Gun, Shovel, Weapon, None }

/// What the player holds: the pickaxe (rocks), or his sand tool - the shovel (stage 1) or the suction gun (later).
/// Only one is out at a time.
///  - `sandTool` is the progression state: which tool he owns for sand.
///  - Auto switch (default): the pickaxe comes out next to something to smash, the sand tool next to sand; what he can
///    reach comes first, then what is nearer. Away from both, the last tool stays in the hands.
///  - The weapon (weapon slot, PlayerWeapon) comes out when an enemy is near; that wins over the other tools.
///  - Toggle() / Equip() switch by hand (for a button); that turns auto switching off until SetAuto(true).
/// While the gun is out both arms are pointed at it after the Animator has run, so it is held in the hands
/// and stays steady in front of the body while the legs keep their idle / run animation.
public class PlayerTools : MonoBehaviour
{
    public PlayerTool tool = PlayerTool.Pickaxe;
    [Tooltip("The tool used on sand: Shovel at the start of the game, Gun once it is unlocked")]
    public PlayerTool sandTool = PlayerTool.Gun;
    public bool autoSwitch = true;

    [Header("Owned")]
    [Tooltip("Off = the player has no pickaxe yet (no tile in the HUD, never in the hands)")]
    public bool hasPickaxe = true;
    [Tooltip("Off = the player has no sand tool (shovel / suction gun) yet. A ToolPickup gives it")]
    public bool hasSandTool = true;
    /// A tool was given or taken away.
    public event System.Action OwnedChanged;
    [Tooltip("The pickaxe comes out this far before a melee target is in reach (m)")]
    public float pickaxeNear = 2.5f;
    [Tooltip("The gun comes out this far before sand is in its range (m)")]
    public float gunNear = 1.5f;
    [Tooltip("The shovel comes out this far before sand is in its reach (m)")]
    public float shovelNear = 2f;
    [Tooltip("The weapon comes out this far before an enemy is in its range (m)")]
    [UnityEngine.Serialization.FormerlySerializedAs("pistolNear")] public float weaponNear = 1.5f;
    [Tooltip("Shortest time between two automatic switches (s)")]
    public float minSwitchTime = 0.35f;

    [Header("Parts")]
    public GameObject pickaxe;
    public GameObject shovelModel;
    public SuctionGun gun;
    [Tooltip("The weapon slot (optional)")]
    public PlayerWeapon weapon;
    public Transform rightUpperArm, rightForearm, leftUpperArm, leftForearm;

    [Header("Gun hold")]
    [Tooltip("Where the right / left hand goes, in the gun's own space")]
    public Vector3 rightGrip = new Vector3(0.12f, 0f, -0.2f);
    public Vector3 leftGrip = new Vector3(-0.12f, -0.02f, -0.1f);
    [Tooltip("Seconds the arms take to move onto / off the gun")]
    public float holdBlendTime = 0.15f;

    PlayerMelee melee;
    PlayerShovel shovel;
    float hold, sinceSwitch = 99f;
    PlayerTool beforeRide;
    bool stowed;

    void Awake()
    {
        pc = GetComponent<JoystickPlayerController>();
        melee = GetComponent<PlayerMelee>();
        shovel = GetComponent<PlayerShovel>();
        if (weapon == null) weapon = GetComponent<PlayerWeapon>();
        if (gun == null) gun = FindFirstObjectByType<SuctionGun>();
        if (!Has(tool)) tool = Fallback();
        Apply();
    }

    public void Equip(PlayerTool t) { if (!Has(t)) return; autoSwitch = false; Set(t); }
    public void Toggle() => Equip(tool == PlayerTool.Pickaxe ? sandTool : PlayerTool.Pickaxe);
    public void SetAuto(bool on) => autoSwitch = on;

    /// Does the player own this tool? (None = empty hands, always possible.)
    public bool Has(PlayerTool t)
    {
        switch (t)
        {
            case PlayerTool.Pickaxe: return hasPickaxe;
            case PlayerTool.Weapon: return HasWeapon;
            case PlayerTool.None: return true;
            default: return hasSandTool;
        }
    }

    /// What he holds when the tool in his hands is not his (any more): the weapon first, then the pickaxe, then the sand tool.
    PlayerTool Fallback()
    {
        if (HasWeapon) return PlayerTool.Weapon;
        if (hasPickaxe) return PlayerTool.Pickaxe;
        return hasSandTool ? sandTool : PlayerTool.None;
    }

    /// The player gets a tool (a ToolPickup): from now on he owns it, and it goes straight into his hands.
    public void Give(PlayerTool t)
    {
        if (t == PlayerTool.None || t == PlayerTool.Weapon) return;
        if (t == PlayerTool.Pickaxe) hasPickaxe = true;
        else { hasSandTool = true; sandTool = t; }
        Set(t);
        OwnedChanged?.Invoke();
    }

    /// The player loses a tool (a level that starts without it). If it was in his hands he takes the next one he owns.
    public void Take(PlayerTool t)
    {
        if (t == PlayerTool.None || t == PlayerTool.Weapon) return;
        if (t == PlayerTool.Pickaxe) hasPickaxe = false;
        else hasSandTool = false;
        if (!Has(tool)) Set(Fallback());
        OwnedChanged?.Invoke();
    }

    /// Progression: which tool the player has for sand. If he is holding the old one it is swapped right away.
    public void SetSandTool(PlayerTool t)
    {
        if (t == PlayerTool.Pickaxe) return;
        sandTool = t;
        if (tool == PlayerTool.Gun || tool == PlayerTool.Shovel) Set(t);
    }

    void Set(PlayerTool t)
    {
        if (tool == t) return;
        tool = t;
        sinceSwitch = 0f;
        Apply();
    }

    void Apply()
    {
        if (pickaxe != null && pickaxe.activeSelf != (tool == PlayerTool.Pickaxe)) pickaxe.SetActive(tool == PlayerTool.Pickaxe);
        if (shovelModel != null && shovelModel.activeSelf != (tool == PlayerTool.Shovel)) shovelModel.SetActive(tool == PlayerTool.Shovel);
        if (gun != null) gun.Holstered = tool != PlayerTool.Gun;
        if (melee != null && melee.enabled != (tool == PlayerTool.Pickaxe)) melee.enabled = tool == PlayerTool.Pickaxe;
        if (shovel != null && shovel.enabled != (tool == PlayerTool.Shovel)) shovel.enabled = tool == PlayerTool.Shovel;
        if (weapon != null) weapon.SetInHands(tool == PlayerTool.Weapon);
    }

    void Update()
    {
        sinceSwitch += Time.deltaTime;
        // in a monowheel: empty hands (no digging, mining or shooting) until he gets off
        if (Monowheel.Riding)
        {
            if (!stowed) { stowed = true; beforeRide = tool; }
            Set(PlayerTool.None);
            Apply();
            return;
        }
        if (stowed)
        {
            stowed = false;
            if (!autoSwitch && Has(beforeRide)) Set(beforeRide);   // a tool picked by hand comes back; auto switching picks by itself
        }
        if (autoSwitch)
        {
            if (!Has(tool) || (tool == PlayerTool.None && Fallback() != PlayerTool.None)) Set(Fallback());
            else if (tool != PlayerTool.Pickaxe && tool != PlayerTool.Weapon && tool != PlayerTool.None && tool != sandTool) Set(sandTool);   // holding a sand tool he no longer uses
            else if (sinceSwitch >= minSwitchTime) Choose();
        }
        Apply();   // also keeps a gun that was (re)built later in the right state
        // tough sand shows its lock while the sand tool he owns is too weak for it
        SandField.ToolPower = sandTool == PlayerTool.Gun ? (gun != null ? gun.power : 0) : (shovel != null ? shovel.power : 0);
    }

    bool HasWeapon => weapon != null && weapon.Owned && weapon.isActiveAndEnabled;

    /// An enemy the weapon could shoot is close (rocks are not targetable, so they don't count).
    bool EnemyNear()
    {
        return HasWeapon && Targeting.FindNearest(Team.Enemy, transform.position, weapon.Range + weaponNear) != null;
    }

    /// Which tool fits what is around him: what he can reach right now comes first, then what is nearer.
    /// (There is scrap everywhere. A piece three metres away must not take the shovel out of his hands while he stands
    /// in front of sand, and one that lies next to a sand wall must not keep him from walking into it.)
    void Choose()
    {
        if (EnemyNear()) { Set(PlayerTool.Weapon); return; }
        bool shovelling = sandTool == PlayerTool.Shovel;
        bool sandOk = hasSandTool && (shovelling ? shovel != null : gun != null) && !(gun != null && gun.IsFull);
        float reach = !sandOk ? 0f : shovelling ? shovel.reach : gun.range;
        if (Time.time >= lookAgain)
        {
            lookAgain = Time.time + 0.1f;
            sandAway = sandOk ? SandDistance(reach + (shovelling ? shovelNear : gunNear)) : Far;
        }
        float rockAway = Far, hardAway = Far;
        if (hasPickaxe && melee != null) RockDistance(out rockAway, out hardAway);
        bool sand = sandOk && sandAway <= reach * 0.8f;

        // walking into sand: the sand tool, or he would only bump into it
        bool walking = pc != null && pc.RawInput.magnitude > pc.deadZone;
        if (sand && walking && SandField.BlockedAt(transform.position + transform.forward * 0.95f)) { Set(sandTool); return; }
        if (melee != null && rockAway <= melee.range) { Set(PlayerTool.Pickaxe); return; }
        if (sand) { Set(sandTool); return; }
        if (melee != null && hardAway <= melee.range) { Set(PlayerTool.Pickaxe); return; }   // too hard: he tries, and sees which level it needs

        // nothing in reach yet: get ready for the nearer one (what he holds stays a little longer)
        float r = melee != null && rockAway <= melee.range + pickaxeNear ? rockAway - (tool == PlayerTool.Pickaxe ? 0.5f : 0f) : Far;
        float s = sandAway < Far ? sandAway - (tool == sandTool ? 0.5f : 0f) : Far;
        if (r < Far && r <= s) Set(PlayerTool.Pickaxe);
        else if (s < Far) Set(sandTool);
    }

    const float Far = 900f;
    static readonly float[] Rings = { 0.3f, 0.7f, 1.1f, 1.5f, 2.1f, 2.8f, 3.6f, 4.6f, 6f };
    JoystickPlayerController pc;
    float sandAway = Far, lookAgain;

    /// Metres to the edge of the nearest thing to smash (hard = one that needs a better pickaxe). One still behind sand
    /// from here doesn't count (buried, or the sand between him and it not dug yet): it can't be hit, and a buried rock
    /// used to pull the pickaxe out over the sand around it.
    /// (The sand right under a rock can never be dug - SandField marks it hidden - so the near side is what is tested.)
    void RockDistance(out float best, out float hard)
    {
        best = hard = Far;
        var all = MeleeTarget.Near(transform.position);
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if (t == null || !t.Alive) continue;
            Vector3 d = t.transform.position - transform.position; d.y = 0f;
            float e = d.magnitude - t.radius;
            bool tooHard = t.TooHardFor(melee.power);
            if (e > melee.range + pickaxeNear || e >= (tooHard ? hard : best)) continue;
            if (d.sqrMagnitude > 0.0001f && SandField.BlockedAt(t.transform.position - d.normalized * (t.radius + 0.35f))) continue;
            if (tooHard) hard = e; else best = e;
        }
    }

    /// Metres to the nearest sand that is really there (a field that is half dug out is not sand all over).
    float SandDistance(float max)
    {
        Vector3 p = transform.position;
        float best = Far;
        for (int i = 0; i < SandField.All.Count; i++)
        {
            var f = SandField.All[i];
            if (f == null || f.IsCleared || f.DistanceTo(p) > max) continue;
            for (int k = 0; k < Rings.Length && Rings[k] <= max && Rings[k] < best; k++)
                for (int a = 0; a < 12; a++)
                {
                    float w = a * Mathf.PI / 6f;
                    if (f.AmountAt(new Vector3(p.x + Mathf.Cos(w) * Rings[k], p.y, p.z + Mathf.Sin(w) * Rings[k])) <= 0.2f) continue;
                    best = Rings[k];
                    break;
                }
        }
        return best;
    }

    // after the Animator: point the arms at the gun
    void LateUpdate()
    {
        Transform g = gun != null ? gun.GunTransform : null;
        bool holding = tool == PlayerTool.Gun && g != null && g.gameObject.activeInHierarchy;
        hold = Mathf.MoveTowards(hold, holding ? 1f : 0f, holdBlendTime > 0f ? Time.deltaTime / holdBlendTime : 1f);
        if (hold <= 0f || g == null) return;
        Aim(rightUpperArm, rightForearm, g.TransformPoint(rightGrip));
        Aim(leftUpperArm, leftForearm, g.TransformPoint(leftGrip));
    }

    /// Straight arm from the shoulder to the point (the bones' Y axis runs along the arm).
    void Aim(Transform upper, Transform fore, Vector3 point)
    {
        if (upper == null) return;
        Point(upper, point);
        if (fore != null) Point(fore, point);
    }

    void Point(Transform bone, Vector3 point)
    {
        Vector3 to = point - bone.position;
        if (to.sqrMagnitude < 1e-6f) return;
        Quaternion aimed = Quaternion.FromToRotation(bone.up, to) * bone.rotation;
        bone.rotation = Quaternion.Slerp(bone.rotation, aimed, hold);
    }
}
