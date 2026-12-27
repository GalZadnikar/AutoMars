using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// When an outpost is repaired its keeper is not behind the counter: he has to be rescued first.
/// This sits on the spot where he is held (its own scene object: move and turn it freely). Two kinds of trap:
///   SandPile  - he is stuck up to his chest in a sand field (sandField), waving, a red "HELP!" over his head.
///               Dig away part of the sand around him (freeAt of what lies inside freeRadius) and he jumps out.
///   DroneJail - he is locked in a cage; enemy drones hover around it and hold it shut with red beams.
///               Destroy the drones and the cage opens.
/// The goals (GoalBanner, GuideArrow trail, TutorialHand), once the outpost stands and nothing else is on screen:
///   1  the player wonders where the keeper is; the camera flies to him (GoalReveal.PlayAt)
///   2  RESCUE ...      dig him out / destroy the drones (bar)
///   3  UPGRADE THE ... he follows the player; at the outpost he walks round the counter to his place (the real
///                      keeper takes over), the upgrade popup comes up and the hand taps UPGRADE
/// One rescue at a time, never during the tutorial. playRescue off = the keeper is behind his counter as before.
/// Testing: DEBUG > TUTORIAL > NEXT STEP finishes the current rescue goal; BUILD OUTPOSTS repairs every outpost.
public class KeeperRescue : MonoBehaviour
{
    public enum Trap { SandPile, DroneJail }
    public enum Phase { Waiting, Rescue, Escort, Upgrade, Done }

    public static readonly List<KeeperRescue> All = new List<KeeperRescue>();
    /// The rescue whose goals are on screen (null = none).
    public static KeeperRescue Active { get; private set; }
    public static string Status => Active != null && Active.site != null ? Active.site.displayName + ": " + Active.phase : "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); Active = null; }

    [Tooltip("Off = no rescue: the keeper stands behind his counter as soon as the outpost is repaired")]
    public bool playRescue = true;
    [Tooltip("The outpost whose keeper this is")]
    public OutpostSite site;
    public Trap trap = Trap.SandPile;

    [Header("Sand pile")]
    [Tooltip("The sand field he is stuck in")]
    public SandField sandField;
    [Tooltip("The sand around him inside this radius counts (m)")]
    public float freeRadius = 1.3f;
    [Tooltip("Share of that sand that has to be dug away")]
    [Range(0.1f, 1f)] public float freeAt = 0.5f;
    [Tooltip("While stuck he stands this much above the ground (on the sand under him), so head, shoulders and arms show (m)")]
    public float stuckOffset = 0.25f;

    [Header("Drone jail")]
    public int droneCount = 3;
    public float droneHP = 30f;
    public float droneDamage = 3f;
    [Tooltip("Distance from the cage where the drones start (m)")]
    public float droneRing = 3.5f;
    [Tooltip("They patrol inside this circle round the cage (m)")]
    public float droneHomeRadius = 4f;
    [Tooltip("They chase the player at most this far from the cage (m)")]
    public float droneLeash = 14f;
    [Tooltip("They notice the player inside this distance (m)")]
    public float droneDetect = 11f;
    public float cageRadius = 1f;
    public float cageHeight = 2.7f;
    public Color cageColor = new Color(0.27f, 0.29f, 0.33f);
    public Color beamColor = new Color(1f, 0.18f, 0.15f);
    [Tooltip("A beam joins a drone to the cage while it is closer than this (m)")]
    public float beamRange = 9f;

    [Header("Texts")]
    [Tooltip("The player, when the outpost stands empty")]
    public string missingLine = "Where is the shopkeeper?";
    [TextArea] public string revealCaption = "THE SHOPKEEPER IS STUCK IN THE SAND!";
    public string helpText = "HELP!";
    public string rescueGoal = "RESCUE THE SHOPKEEPER";
    [Tooltip("The keeper, when he is free")]
    public string thanksLine = "Thank you! Come, let's go back to my shop.";
    [Tooltip("Empty = UPGRADE THE <what the outpost upgrades>")]
    public string upgradeGoal = "";
    [Tooltip("The keeper, back behind his counter")]
    public string homeLine = "Back in business! Let me upgrade that for you.";
    [Tooltip("The keeper, when he gives the player the tool (the player didn't have it)")]
    public string giftLine = "You don't even have one? Here, take mine!";

    [Header("Rules")]
    [Tooltip("If the player doesn't own the tool this outpost upgrades, the keeper gives it to him")]
    public bool giveToolIfMissing = true;
    [Tooltip("The first upgrade never gets stuck: the missing sand / stone / metal is added")]
    public bool topUpCost = true;
    [Tooltip("On = the rescue ends with the first upgrade at his counter (the hand taps UPGRADE). Off = it ends when he is back behind his counter; paying for the upgrade is a goal of its own (Journey)")]
    public bool endsWithUpgrade = true;
    [Tooltip("Goal while he follows the player home, when the rescue doesn't end with the upgrade")]
    public string escortGoal = "TAKE HIM BACK TO HIS SHOP";
    public int rescueCoins = 10;
    public int upgradeCoins = 10;
    [Tooltip("Seconds after the repair before the rescue starts")]
    public float startDelay = 1.5f;

    [Header("Look")]
    [Tooltip("Goal icon of the rescue (empty = the tutorial's sand / enemy icon)")]
    public Sprite rescueIcon;
    [Tooltip("Goal icon of the upgrade (empty = the tool's icon)")]
    public Sprite upgradeIcon;
    [Tooltip("Lit circle while the camera looks at him (m)")]
    public float revealSight = 5f;
    [Tooltip("Lit circle round the spot while he is held there (m)")]
    public float spotLight = 4f;
    [Tooltip("How far behind the player he walks (m)")]
    public float followDistance = 1.8f;
    [Tooltip("Height of the HELP! sign above his feet (m)")]
    public float helpHeight = 2.75f;
    [Tooltip("Round which end of the counter he walks to his place: -1 left, +1 right (outpost's own X), 0 = the nearer end")]
    public int counterSide;
    [Tooltip("How far from the middle the walk round the counter passes (outpost's own X, m)")]
    public float counterSideX = 1.75f;

    public Phase CurrentPhase => phase;

    Phase phase = Phase.Waiting;
    bool skip, freed, yell;
    float progress;
    Transform player;
    KeeperPuppet puppet;
    PlayerSpeech speech;
    Transform helpLabel;
    Vector3 helpScale;
    FogRevealer spotReveal;

    // sand
    Vector3[] samples;
    float startSand = 1f;
    TMP_Text fieldLabel;
    bool landed;

    // jail
    readonly List<EnemyDrone> drones = new List<EnemyDrone>();
    readonly List<LineRenderer> beams = new List<LineRenderer>();
    Transform cage, cageRoof, emitter;
    Transform[] bars;
    Light cageLight;
    Collider cageWall;
    Material beamMat;
    int killed;

    // ------------------------------------------------------------------ lifecycle

    void Awake()
    {
        if (!playRescue || site == null) { enabled = false; return; }
        if (!All.Contains(this)) All.Add(this);
        site.SetKeeperAway(true);   // before the outpost's Start: the counter stays empty
    }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
        if (player == null) { GiveUp(); return; }
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        All.Remove(this);
        if (Active == this) Active = null;
        if (puppet != null) Destroy(puppet.gameObject);
        if (beamMat != null) Destroy(beamMat);
        if (fieldLabel != null) fieldLabel.enabled = true;
    }

    /// No rescue after all: the keeper is behind his counter.
    void GiveUp()
    {
        if (site != null) site.SetKeeperAway(false);
        enabled = false;
    }

    /// Debug: finishes the current goal of the rescue on screen. False = no rescue is running.
    public static bool SkipStep()
    {
        var a = Active;
        if (a == null || a.phase == Phase.Done || a.phase == Phase.Waiting) return false;
        a.skip = true;
        GameToast.Show("SKIPPED: " + a.site.displayName + " " + a.phase.ToString().ToUpper(), Color.white);
        return true;
    }

    bool Busy()
    {
        return TutorialFlow.Running || (Active != null && Active != this) || GoalReveal.Playing || UIState.Cinematic
            || UIState.ModalOpen || CaveTrip.Busy || CrashArrival.Active || PlayerHealth.KnockedOut
            || AttackDirector.Attacking || MissionCamera.Playing;
    }

    // ------------------------------------------------------------------ the goals

    IEnumerator Run()
    {
        while (site != null && site.state != OutpostState.Built) yield return null;
        if (site == null) yield break;
        yield return new WaitForSeconds(startDelay);   // the repair's confetti and toast first
        while (Busy()) yield return null;
        Active = this;

        // 1 ---- the counter is empty: where is he? The camera shows him
        phase = Phase.Rescue; skip = false;
        SetUpTrap();
        PlayerSpeech.Say(missingLine, 2f);
        for (float t = 0f; t < 1.5f && !skip; t += Time.deltaTime) yield return null;
        if (!skip)
        {
            var shot = GoalReveal.PlayAt(transform, revealCaption, revealSight, Yell);
            if (shot != null) yield return shot;
        }

        // 2 ---- dig him out / destroy the drones
        Sprite rIcon = rescueIcon;
        if (rIcon == null && TutorialFlow.Instance != null) rIcon = trap == Trap.SandPile ? TutorialFlow.Instance.iconSand : TutorialFlow.Instance.iconEnemy;
        if (trap == Trap.DroneJail)
            GoalBanner.Show(rescueGoal, rIcon, () => progress, () => killed + "/" + drones.Count);
        else
            GoalBanner.Show(rescueGoal, rIcon, () => progress);
        GuideArrow.Point(transform, trap == Trap.SandPile ? freeRadius + 1.2f : droneRing + 1.5f);
        while (!freed)
        {
            if (skip) { KillDrones(); Free(); break; }
            if (trap == Trap.SandPile) TickSand(); else TickJail();
            yield return null;
        }
        GuideArrow.Clear();
        yield return new WaitForSeconds(0.5f);
        yield return GoalBanner.Complete(rescueCoins);

        // 3 ---- he follows the player to the outpost and goes round the counter to his place
        phase = Phase.Escort; skip = false;
        while (puppet != null && (!landed || puppet.pose == KeeperPuppet.Pose.Cheer)) yield return null;
        if (puppet != null) puppet.Follow(player, followDistance);
        Sprite uIcon = upgradeIcon != null ? upgradeIcon : OutpostOffer.Icon(site.kind);
        GoalBanner.Show(endsWithUpgrade ? UpgradeTitle : escortGoal, uIcon);
        Vector3 front = site.ToWorld(new Vector3(0f, 0f, -site.padSize.y * 0.5f - 0.6f));
        GuideArrow.Point(front, 1.5f);
        while (!skip && !site.InBuiltZone(player.position, 0.3f)) yield return null;
        GuideArrow.Clear();
        bool home = false;
        if (puppet != null && !skip) puppet.GoTo(PathToCounter(puppet.transform.position), site.keeper.transform.rotation, () => home = true);
        while (!home && !skip && puppet != null) yield return null;
        TakeOver();
        if (!endsWithUpgrade)
        {
            yield return new WaitForSeconds(0.4f);
            yield return GoalBanner.Complete(upgradeCoins);
            phase = Phase.Done;
            if (Active == this) Active = null;
            yield break;
        }

        // 4 ---- the popup is up: the hand taps UPGRADE
        phase = Phase.Upgrade; skip = false;
        int level0 = OutpostOffer.Level(site.kind);
        var op = OutpostPanel.Instance;
        while (OutpostOffer.Level(site.kind) <= level0 && !OutpostOffer.IsMax(site.kind))
        {
            TopUp();
            if (skip) { OutpostOffer.TryUpgrade(site.kind); site.Upgraded(); break; }
            bool popup = op != null && op.Shown == site;
            if (popup) { GuideArrow.Clear(); TutorialHand.ShowTap(op.ButtonRect); }
            else
            {
                if (TutorialHand.Tapping) TutorialHand.Hide();
                GuideArrow.Point(front, 1.2f);
            }
            yield return null;
        }
        TutorialHand.Hide();
        GuideArrow.Clear();
        yield return new WaitForSeconds(0.4f);
        yield return GoalBanner.Complete(upgradeCoins);

        phase = Phase.Done;
        if (Active == this) Active = null;
    }

    string UpgradeTitle => !string.IsNullOrEmpty(upgradeGoal) ? upgradeGoal : "UPGRADE THE " + OutpostOffer.Subject(site.kind);

    /// While the camera looks at him: he waves harder, the sign pulses.
    IEnumerator Yell()
    {
        yell = true;
        if (puppet != null) puppet.yell = true;
        for (float t = 0f; t < 1.3f; t += Time.deltaTime) yield return null;
        yell = false;
        if (puppet != null) puppet.yell = false;
    }

    // ------------------------------------------------------------------ the trap

    void SetUpTrap()
    {
        MakeKeeper();
        if (trap == Trap.SandPile)
        {
            puppet.heightOffset = stuckOffset;
            BuildSamples();
            startSand = SandAround();
            // the field's own % label would sit on top of the HELP! sign (the goal bar shows the digging)
            if (sandField != null && sandField.label != null) { fieldLabel = sandField.label; fieldLabel.enabled = false; }
        }
        else
        {
            BuildCage();
            SpawnDrones();
            puppet.heightOffset = 0.1f;   // on the cage floor
            puppet.helpRaise = 135f;
            puppet.lookRange = 14f;
        }
        puppet.PlaceAt(transform.position, transform.rotation);
        if (spotLight > 0f)
        {
            spotReveal = gameObject.AddComponent<FogRevealer>();
            spotReveal.radius = trap == Trap.DroneJail ? Mathf.Max(spotLight, droneRing + droneHomeRadius * 0.5f) : spotLight;
        }
    }

    /// A copy of the outpost's keeper (the real one waits, switched off, behind the counter).
    void MakeKeeper()
    {
        var src = site.keeper != null ? site.keeper.gameObject : null;
        if (src == null) return;
        var holder = new GameObject("holder");
        holder.SetActive(false);
        var go = Instantiate(src, transform.position, transform.rotation, holder.transform);
        foreach (var k in go.GetComponentsInChildren<OutpostKeeper>(true)) DestroyImmediate(k);
        foreach (var s in go.GetComponentsInChildren<PlayerSpeech>(true)) DestroyImmediate(s);
        go.name = site.displayName + " Keeper (rescue)";
        go.transform.SetParent(null, true);
        go.transform.localScale = src.transform.lossyScale;
        Destroy(holder);

        puppet = go.AddComponent<KeeperPuppet>();
        puppet.pose = KeeperPuppet.Pose.Help;
        var mine = PlayerSpeech.Instance;
        if (mine != null && mine.bubblePrefab != null)
        {
            speech = go.AddComponent<PlayerSpeech>();
            speech.bubblePrefab = mine.bubblePrefab;
            speech.height = 2.25f;
        }
        go.SetActive(true);
        MakeHelpSign(go.transform);   // (TextMeshPro needs an active object to set up its material)
    }

    void MakeHelpSign(Transform keeper)
    {
        var go = new GameObject("HELP Sign");
        go.transform.SetParent(keeper, false);
        float s = Mathf.Max(0.01f, keeper.lossyScale.y);
        float hh = trap == Trap.DroneJail ? Mathf.Max(helpHeight, cageHeight + 1.35f) : helpHeight;
        go.transform.localPosition = Vector3.up * hh / s;
        go.transform.localScale = Vector3.one / s;
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = helpText;
        tmp.fontSize = 7f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.rectTransform.sizeDelta = new Vector2(8f, 2f);
        tmp.color = new Color(1f, 0.22f, 0.18f);
        UIKit.Outlined(tmp);
        tmp.sortingOrder = 25;
        go.AddComponent<Billboard>();
        helpLabel = go.transform;
        helpScale = go.transform.localScale;
    }

    void Update()
    {
        if (helpLabel != null)
        {
            float k = 1f + Mathf.Sin(Time.time * (yell ? 11f : 6f)) * (yell ? 0.16f : 0.08f);
            helpLabel.localScale = helpScale * k * (yell ? 1.3f : 1f);
        }
        UpdateBeams();
    }

    // ------------------------------------------------------------------ sand pile

    void BuildSamples()
    {
        var list = new List<Vector3>();
        float[] radii = { 0.45f, 0.9f, Mathf.Max(1f, freeRadius) };
        int[] counts = { 8, 10, 12 };
        for (int r = 0; r < radii.Length; r++)
            for (int i = 0; i < counts[r]; i++)
            {
                float a = (i + r * 0.5f) / counts[r] * Mathf.PI * 2f;
                list.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radii[r]);
            }
        samples = list.ToArray();
    }

    float SandAround()
    {
        if (sandField == null || !sandField.isActiveAndEnabled || samples == null) return 0f;
        float sum = 0f;
        Vector3 c = transform.position;
        for (int i = 0; i < samples.Length; i++) sum += sandField.AmountAt(c + samples[i]);
        return sum / samples.Length;
    }

    void TickSand()
    {
        float removed = startSand > 0.05f ? 1f - SandAround() / startSand : 1f;
        progress = Mathf.Clamp01(removed / freeAt);
        float near = Flat(player.position - transform.position).magnitude;
        // dug free (the player is close by: he did the digging), or the player has dug his way right up to him
        if ((progress >= 1f && near < 6f) || (removed >= 0.2f && near < freeRadius + 0.4f)) Free();
    }

    // ------------------------------------------------------------------ drone jail

    void BuildCage()
    {
        cage = new GameObject("Cage").transform;
        cage.SetParent(transform, false);
        float r = cageRadius, h = cageHeight;
        Color dark = cageColor * 0.75f; dark.a = 1f;
        Color glow = beamColor * 0.5f; glow.a = 1f;
        EnemyParts.Part(cage, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(r * 2f + 0.45f, 0.05f, r * 2f + 0.45f), dark);
        EnemyParts.Part(cage, PrimitiveType.Cylinder, new Vector3(0f, 0.104f, 0f), new Vector3(r * 2f - 0.1f, 0.004f, r * 2f - 0.1f), glow, true);

        const int N = 12;
        bars = new Transform[N];
        for (int i = 0; i < N; i++)
        {
            float a = i * Mathf.PI * 2f / N;
            var hold = new GameObject("Bar").transform;
            hold.SetParent(cage, false);
            hold.localPosition = new Vector3(Mathf.Cos(a) * r, 0.08f, Mathf.Sin(a) * r);
            EnemyParts.Part(hold, PrimitiveType.Cylinder, new Vector3(0f, h * 0.5f, 0f), new Vector3(0.085f, h * 0.5f, 0.085f), cageColor);
            bars[i] = hold;
        }
        Ring(cage, h * 0.42f, r, dark, N);   // a band round the middle

        // the top is open (the game camera looks down into the cage): a ring, four struts up to a hub, the red emitter on it
        cageRoof = new GameObject("Roof").transform;
        cageRoof.SetParent(cage, false);
        cageRoof.localPosition = new Vector3(0f, h + 0.08f, 0f);
        Ring(cageRoof, 0f, r, dark, N);
        Vector3 hub = new Vector3(0f, 0.6f, 0f);
        for (int i = 0; i < 4; i++)
        {
            float a = (i * 90f + 45f) * Mathf.Deg2Rad;
            Vector3 rim = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            var strut = EnemyParts.Part(cageRoof, PrimitiveType.Cube, (rim + hub) * 0.5f, new Vector3(0.06f, 0.06f, Vector3.Distance(rim, hub)), dark);
            strut.localRotation = Quaternion.LookRotation(hub - rim);
        }
        EnemyParts.Part(cageRoof, PrimitiveType.Cylinder, hub, new Vector3(0.34f, 0.06f, 0.34f), cageColor);
        emitter = EnemyParts.Part(cageRoof, PrimitiveType.Sphere, hub + Vector3.up * 0.2f, Vector3.one * 0.34f, beamColor, true);

        var lg = new GameObject("Red Glow");
        lg.transform.SetParent(cage, false);
        lg.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        cageLight = lg.AddComponent<Light>();
        cageLight.type = LightType.Point;
        cageLight.color = beamColor;
        cageLight.range = r * 3.5f;
        cageLight.intensity = 3f;
        cageLight.shadows = LightShadows.None;

        // the player can't walk through the bars
        var cap = cage.gameObject.AddComponent<CapsuleCollider>();
        cap.center = new Vector3(0f, h * 0.5f, 0f);
        cap.radius = r + 0.08f;
        cap.height = h + 0.2f;
        cageWall = cap;
    }

    /// A ring of short bars joining the cage's bars (n sides) at height y.
    static void Ring(Transform parent, float y, float r, Color c, int n)
    {
        float apothem = r * Mathf.Cos(Mathf.PI / n), side = 2f * r * Mathf.Sin(Mathf.PI / n) + 0.05f;
        for (int i = 0; i < n; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 2f / n;
            var seg = EnemyParts.Part(parent, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * apothem, y, Mathf.Sin(a) * apothem), new Vector3(0.08f, 0.08f, side), c);
            seg.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
        }
    }

    void SpawnDrones()
    {
        var sh = Shader.Find("Sprites/Default");
        if (sh != null) beamMat = new Material(sh);
        for (int i = 0; i < droneCount; i++)
        {
            float a = (i + 0.25f) * 360f / Mathf.Max(1, droneCount);
            Vector3 p = transform.position + Quaternion.Euler(0f, a, 0f) * Vector3.forward * droneRing;
            var d = EnemyDrone.Spawn(p, transform.position);
            if (d == null) continue;
            d.name = "Jail Drone " + (i + 1);
            d.homeRadius = droneHomeRadius;
            d.leashRadius = droneLeash;
            d.detectRange = droneDetect;
            d.loseRange = Mathf.Max(d.loseRange, droneDetect + 5f);
            d.attackRange = Mathf.Min(d.attackRange, droneDetect - 1f);
            d.damage = droneDamage;
            if (d.Health != null) d.Health.SetMax(droneHP);
            drones.Add(d);

            var lr = new GameObject("Beam").AddComponent<LineRenderer>();
            lr.transform.SetParent(transform, false);
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.widthMultiplier = 0.07f;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            if (beamMat != null) lr.sharedMaterial = beamMat;
            lr.enabled = false;
            beams.Add(lr);
        }
    }

    void TickJail()
    {
        killed = 0;
        foreach (var d in drones) if (d == null || d.Health == null || d.Health.IsDead) killed++;
        progress = drones.Count > 0 ? killed / (float)drones.Count : 1f;
        if (killed >= drones.Count) Free();
    }

    void KillDrones()
    {
        foreach (var d in drones)
            if (d != null && d.Health != null && !d.Health.IsDead) { d.Health.invulnerable = false; d.Health.Kill(); }
    }

    void UpdateBeams()
    {
        if (beams.Count == 0 || emitter == null) return;
        Vector3 from = emitter.position;
        for (int i = 0; i < beams.Count; i++)
        {
            var lr = beams[i];
            if (lr == null) continue;
            var d = i < drones.Count ? drones[i] : null;
            bool alive = d != null && d.Health != null && !d.Health.IsDead && !freed;
            Vector3 to = alive ? d.Health.AimPoint : from;
            float dist = Vector3.Distance(from, to);
            bool on = alive && dist < beamRange;
            if (lr.enabled != on) lr.enabled = on;
            if (!on) continue;
            float fade = 1f - Mathf.Clamp01((dist - beamRange * 0.6f) / (beamRange * 0.4f));
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 13f + i * 2.1f);
            Color c = beamColor; c.a = pulse * fade;
            lr.startColor = c;
            lr.endColor = new Color(c.r, c.g * 1.6f, c.b * 1.6f, c.a * 0.8f);
            lr.widthMultiplier = 0.05f + 0.035f * pulse;
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
        }
        if (emitter != null && !freed) emitter.localScale = Vector3.one * (0.34f + 0.05f * Mathf.Sin(Time.time * 9f));
        if (cageLight != null && !freed) cageLight.intensity = 2.4f + 0.8f * Mathf.Sin(Time.time * 7f);
    }

    IEnumerator OpenCage()
    {
        if (cage == null) yield break;
        if (cageWall != null) cageWall.enabled = false;
        foreach (var lr in beams) if (lr != null) lr.enabled = false;
        Vector3 top = cageRoof != null ? cageRoof.position : transform.position + Vector3.up * cageHeight;
        CombatFX.Hit(top, Vector3.up, beamColor, 1.4f);
        OutpostFX.Puff(transform.position + Vector3.up * 0.3f, 1.4f, OutpostFX.Dust, 10);
        Vector3 roof0 = cageRoof != null ? cageRoof.localPosition : Vector3.zero;
        float l0 = cageLight != null ? cageLight.intensity : 0f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.75f)
        {
            if (cage == null) yield break;
            if (bars != null)
                for (int i = 0; i < bars.Length; i++)
                {
                    if (bars[i] == null) continue;
                    float k = Mathf.Clamp01((t - i * 0.03f) / 0.45f);
                    bars[i].localScale = new Vector3(1f, Mathf.Max(0.001f, 1f - k * k), 1f);   // they sink into the floor
                }
            if (cageRoof != null)
            {
                cageRoof.localPosition = roof0 + Vector3.up * (t * 1.6f) + Vector3.right * (t * 0.6f);
                cageRoof.localRotation = Quaternion.Euler(t * 70f, 0f, t * 35f);
                cageRoof.localScale = Vector3.one * Mathf.Max(0.001f, 1f - t * t);
            }
            if (cageLight != null) cageLight.intensity = l0 * (1f - t);
            yield return null;
        }
        OutpostFX.Sparkle(transform.position + Vector3.up * 0.4f, new Color(1f, 0.85f, 0.4f), cageRadius + 0.3f, 26);
        if (cageRoof != null) Destroy(cageRoof.gameObject);
        if (cageLight != null) Destroy(cageLight.gameObject);
        if (bars != null) foreach (var b in bars) if (b != null) Destroy(b.gameObject);
    }

    // ------------------------------------------------------------------ free!

    void Free()
    {
        if (freed) return;
        freed = true;
        progress = 1f;
        if (spotReveal != null) Destroy(spotReveal);
        if (fieldLabel != null) { fieldLabel.enabled = true; fieldLabel = null; }
        if (helpLabel != null) { OutpostFX.Sparkle(helpLabel.position, new Color(1f, 0.35f, 0.3f), 0.4f, 10); Destroy(helpLabel.gameObject); }
        if (puppet == null) { landed = true; return; }

        Vector3 at = puppet.transform.position;
        Vector3 toPlayer = Flat(player.position - at);
        Vector3 dir = toPlayer.sqrMagnitude > 0.04f ? toPlayer.normalized : puppet.transform.forward;
        if (trap == Trap.SandPile)
        {
            Color sand = sandField != null ? sandField.ParticleColor : new Color(0.95f, 0.75f, 0.4f);
            OutpostFX.Puff(at + Vector3.up * 0.9f, 1.3f, sand, 14);
            puppet.heightOffset = 0f;
            puppet.HopTo(at + dir * 0.9f, 1.2f, 0.6f, Landed);
        }
        else
        {
            StartCoroutine(OpenCage());
            StartCoroutine(HopAfter(0.45f, at + dir * (cageRadius + 0.6f), 0.6f, 0.5f));   // once the bars are down
        }
    }

    IEnumerator HopAfter(float wait, Vector3 to, float height, float time)
    {
        yield return new WaitForSeconds(wait);
        if (puppet == null) { landed = true; yield break; }
        puppet.heightOffset = 0f;
        puppet.HopTo(to, height, time, Landed);
    }

    void Landed()
    {
        landed = true;
        if (puppet == null) return;
        OutpostFX.Puff(puppet.transform.position + Vector3.up * 0.15f, 0.8f, OutpostFX.Dust, 6);
        puppet.Cheer(1.4f);
        if (speech != null) speech.SayHere(thanksLine, 2.6f);
    }

    // ------------------------------------------------------------------ home: the real keeper takes over

    /// From where he is round one end of the counter to his place behind it.
    List<Vector3> PathToCounter(Vector3 from)
    {
        var pts = new List<Vector3>();
        Vector3 l = site.ToLocal(from);
        Vector3 spot = site.keeper.transform.position;
        Vector3 spotL = site.ToLocal(spot);
        float side = counterSide != 0 ? Mathf.Sign(counterSide) : (l.x >= 0f ? 1f : -1f);
        float hx = site.padSize.x * 0.5f, hz = site.padSize.y * 0.5f;
        float frontZ = -1.55f;
        bool inFront = l.z < frontZ + 0.2f;
        bool beside = !inFront && Mathf.Abs(l.x) < hx && Mathf.Abs(l.x) > counterSideX - 0.2f && l.z < spotL.z + 0.6f && Mathf.Sign(l.x) == side;
        if (!inFront && !beside)
        {
            // behind or beside the tent: round its outside to the front corner first
            pts.Add(site.ToWorld(new Vector3(side * (hx + 0.6f), 0f, Mathf.Max(l.z, -hz))));
            pts.Add(site.ToWorld(new Vector3(side * (hx + 0.6f), 0f, -hz - 0.4f)));
        }
        if (!beside) pts.Add(site.ToWorld(new Vector3(side * counterSideX, 0f, frontZ)));
        pts.Add(site.ToWorld(new Vector3(side * counterSideX, 0f, spotL.z)));
        pts.Add(spot);
        return pts;
    }

    void TakeOver()
    {
        if (site.keeper == null) { site.SetKeeperAway(false); return; }
        Vector3 at = site.keeper.transform.position;
        if (puppet != null) Destroy(puppet.gameObject);
        puppet = null;
        speech = null;
        site.SetKeeperAway(false);
        site.keeper.Cheer();
        OutpostFX.Sparkle(at + Vector3.up * 1f, site.color, 0.7f, 22);
        OutpostFX.Puff(at + Vector3.up * 0.2f, 0.8f, OutpostFX.Dust, 5);

        string line = homeLine;
        var tools = player.GetComponent<PlayerTools>();
        PlayerTool tool = site.kind == OutpostKind.Shovel ? PlayerTool.Shovel : site.kind == OutpostKind.Pickaxe ? PlayerTool.Pickaxe : PlayerTool.None;
        if (giveToolIfMissing && tools != null && tool != PlayerTool.None && !tools.Has(tool))
        {
            tools.Give(tool);
            GameToast.Show("GOT A " + OutpostOffer.Subject(site.kind), site.color);
            OutpostFX.Sparkle(player.position + Vector3.up * 0.4f, site.color, 0.6f, 24);
            line = giftLine;
        }
        TopUp();

        var mine = PlayerSpeech.Instance;
        if (!string.IsNullOrEmpty(line) && mine != null && mine.bubblePrefab != null)
        {
            var sp = site.keeper.GetComponent<PlayerSpeech>();
            if (sp == null)
            {
                sp = site.keeper.gameObject.AddComponent<PlayerSpeech>();
                sp.bubblePrefab = mine.bubblePrefab;
                sp.height = 2.25f;
            }
            sp.SayHere(line, 2.6f);
        }
    }

    /// The tutorial's first upgrade never gets stuck: what is missing is added.
    void TopUp()
    {
        if (!topUpCost || OutpostOffer.IsMax(site.kind) || OutpostOffer.CanAfford(site.kind)) return;
        var eco = Economy.Instance;
        if (eco == null) return;
        var bill = new List<MaterialCost>();
        OutpostOffer.NextBill(site.kind, bill);
        foreach (var c in bill)
        {
            int miss = c.amount - eco.Get(c.kind);
            if (miss > 0) eco.Add(c.kind, miss);
        }
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void OnDrawGizmos()
    {
        Gizmos.color = trap == Trap.SandPile ? new Color(1f, 0.85f, 0.3f, 0.9f) : new Color(1f, 0.25f, 0.2f, 0.9f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 1f, 0.35f);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 2f);
        Gizmos.DrawLine(transform.position + Vector3.up * 1f, transform.position + Vector3.up * 1f + transform.forward * 0.8f);
#if UNITY_EDITOR
        UnityEditor.Handles.color = Gizmos.color;
        if (trap == Trap.SandPile) UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, freeRadius);
        else
        {
            UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, cageRadius);
            UnityEditor.Handles.DrawWireDisc(transform.position + Vector3.up * cageHeight, Vector3.up, cageRadius);
            UnityEditor.Handles.color = new Color(1f, 0.25f, 0.2f, 0.35f);
            UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, droneRing);
            UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, droneLeash);
        }
#endif
    }
}
