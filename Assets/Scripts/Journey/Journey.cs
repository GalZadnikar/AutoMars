using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// THE JOURNEY - what the player does after the tutorial, goal by goal, until he drives off with the rover.
/// The whole progression is the Goals list in the inspector: change the order, the texts, the amounts, add or remove
/// goals; nothing about it is fixed in code. One goal at a time is on the goal card, the trail on the ground points at
/// the next thing to do. When something is missing for it (sand for an upgrade, metal for the wheels) the card says so,
/// counts it and the trail leads to the nearest place to get it.
/// Everything looks at the real state of the world: whatever the player has already done on his own counts, and its goal
/// is ticked off at once when its turn comes.
/// Keeper rescues, the cave, attacks and camera shots have the screen to themselves; the Journey steps back meanwhile.
/// Testing: DEBUG > JOURNEY (or TUTORIAL > NEXT STEP), and Start At below begins further on as if everything before was done.
public class Journey : MonoBehaviour
{
    public enum Kind
    {
        [InspectorName("Repair building (Thing = its plot)")] RepairBuilding,
        [InspectorName("Rescue keeper (Thing = the rescue)")] RescueKeeper,
        [InspectorName("Upgrade to level (Shop + Amount)")] Upgrade,
        [InspectorName("Base pipe level (Amount)")] BaseLevel,
        [InspectorName("Own materials (Material + Amount)")] Own,
        [InspectorName("Smash things (Material they give + Amount)")] Smash,
        [InspectorName("Make metal at the smelter (Amount)")] MakeMetal,
        [InspectorName("Take a tool (Thing = the pickup)")] TakeTool,
        [InspectorName("Take a weapon (Thing = the pickup)")] TakeWeapon,
        [InspectorName("Go somewhere (Thing = the place, Amount = metres)")] GoTo,
        [InspectorName("Survive an attack (Attack Name)")] SurviveAttack,
        [InspectorName("Destroy a nest (Thing)")] DestroyNest,
        [InspectorName("Pump mission (Thing)")] Pump,
        [InspectorName("Blow up the rock (Thing = TNT Rock)")] BlastRock,
        [InspectorName("Get the core out of the cave (Thing = entrance)")] CaveCore,
        [InspectorName("Kill the boss (Thing)")] KillBoss,
        [InspectorName("Look at the rover")] ReadRover,
        [InspectorName("Put a part into the rover (Rover Part)")] RoverPart,
        [InspectorName("Drive off")] DriveOff,
    }

    [Serializable]
    public class Goal
    {
        [Tooltip("Only for you, in this list")]
        public string name = "Goal";
        public Kind kind;
        [Tooltip("Text on the goal card. Empty = a text that fits the kind")]
        public string title = "";
        public Sprite icon;
        [Tooltip("The object in the scene this is about (see the kind)")]
        public Transform thing;
        public OutpostKind shop = OutpostKind.Shovel;
        public ResourceKind material = ResourceKind.Scrap;
        public int amount = 1;
        public string attackName = "";
        public string roverPart = "";
        [Tooltip("Take a weapon: which one, when there is no Thing because an attack drops it")]
        public WeaponDef weapon;

        [Header("Story")]
        [Tooltip("Small text over the card from here on (THE STATION). Empty = stays as it was")]
        public string chapter = "";
        [Tooltip("The camera flies here first (empty = no shot)")]
        public Transform shot;
        public string shotCaption = "";
        [Tooltip("Lit circle there during the shot (m)")]
        public float shotSight = 6f;
        [Tooltip("The player says this when it starts")]
        public string line = "";
        [Tooltip("... and this when it is done")]
        public string doneLine = "";

        [Header("When it is done")]
        public int coins = 10;
        [Tooltip("This part of the rover goes into his bag")]
        public string givesPart = "";
        [Tooltip("Surprise attacks up to this number may come from now on (0 = no change)")]
        public int threat;
        [Tooltip("Switched on when this goal starts / when it is done")]
        public GameObject[] onAtStart, onAtEnd;
    }

    public static Journey Instance { get; private set; }
    /// Goal number i was finished.
    public static event Action<int> GoalDone;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; GoalDone = null; }

    [Tooltip("Testing: start as if everything before this goal was already done (0 = from the beginning, 5 = at goal 5)")]
    public int startAt;
    [Tooltip("Seconds after the tutorial before the first goal")]
    public float startDelay = 2f;
    [Tooltip("The trail leads to the nearest sand / scrap / stone when something has to be collected")]
    public bool showWhereToFarm = true;
    public List<Goal> goals = new List<Goal>();

    /// Index of the goal that is on now (goals.Count = all done, -1 = not started).
    public int Index { get; private set; } = -1;
    public Goal Current => Index >= 0 && Index < goals.Count ? goals[Index] : null;
    public bool Finished => Index >= goals.Count;

    // what a goal needs at runtime
    class Task
    {
        public Func<bool> done = () => false;
        public Func<string> title = () => "";
        public Func<Transform> target = () => null;
        public Func<float> progress, radius = () => 2f;
        public Func<string> text;
        /// True = it shows nothing itself right now (another system has its own goal card for it).
        public Func<bool> silent = () => false;
        public Action start, end, skip;
    }

    Transform player, farmSpot;
    PlayerTools tools;
    string chapter = "";
    bool skip, roverRead;
    int smashed, metalTaken;
    ResourceKind smashKind;
    float farmAt;
    ResourceKind farmKind;
    readonly List<MaterialCost> bill = new List<MaterialCost>();

    // ------------------------------------------------------------------ lifecycle

    void Awake()
    {
        Instance = this;
        farmSpot = new GameObject("Farm Spot").transform;
        farmSpot.SetParent(transform, false);
    }

    void OnEnable()
    {
        MeleeTarget.Smashed += OnSmashed;
        Smelter.Taken += OnMetal;
        RoverPanel.Read += OnRead;
    }

    void OnDisable()
    {
        MeleeTarget.Smashed -= OnSmashed;
        Smelter.Taken -= OnMetal;
        RoverPanel.Read -= OnRead;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }
    void OnRead() => roverRead = true;
    void OnMetal(int n) => metalTaken += n;
    void OnSmashed(MeleeTarget t) { if (Yields(t, smashKind)) smashed++; }

    // which weapon each pickup of a goal holds when the game starts (he may take it, and leave his old one there, long
    // before it is its turn)
    readonly Dictionary<Goal, WeaponDef> holds = new Dictionary<Goal, WeaponDef>();

    IEnumerator Start()
    {
        foreach (var g in goals)
        {
            if (g.kind != Kind.TakeWeapon || g.thing == null) continue;
            var wp = g.thing.GetComponent<WeaponPickup>();
            if (wp != null && wp.weapon != null) holds[g] = wp.weapon;
        }
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc == null) yield break;
        player = pc.transform;
        tools = pc.GetComponent<PlayerTools>();
        yield return null;
        while (TutorialFlow.Running || CrashArrival.Active) yield return null;
        yield return new WaitForSeconds(startDelay);

        GoalBanner.LabelFor = () => AttackDirector.Attacking ? AttackDirector.Label : KeeperRescue.Active != null ? "RESCUE" : CaveTrip.InCave ? "THE CAVE" : chapter;
        GoalBanner.RewardFor = () => AttackDirector.Attacking ? (AttackDirector.Current != null ? AttackDirector.Current.coins : 0)
                                   : KeeperRescue.Active != null ? 0 : Current != null ? Current.coins : 0;

        // testing: everything before Start At is done for him
        for (int i = 0; i < Mathf.Min(startAt, goals.Count); i++)
        {
            Index = i;
            if (!string.IsNullOrEmpty(goals[i].chapter)) chapter = goals[i].chapter;
            SwitchOn(goals[i].onAtStart);
            var t = Make(goals[i]);
            bool rescue = goals[i].kind == Kind.RescueKeeper;   // (has several steps, each takes a moment)
            for (int tries = 0; tries < (rescue ? 60 : 12) && !t.done(); tries++) { t.skip?.Invoke(); yield return rescue ? new WaitForSeconds(0.12f) : null; }
            Reward(goals[i], false);
            yield return null;
        }

        for (int i = Mathf.Clamp(startAt, 0, goals.Count); i < goals.Count; i++)
        {
            Index = i;
            yield return Run(goals[i], i);
            GoalDone?.Invoke(i);
        }
        Index = goals.Count;
        chapter = "";
        GuideArrow.Clear();
        GoalBanner.Hide();
    }

    /// Somebody else has the screen right now: a rescue, the cave, an attack, a camera shot, the drive.
    public static bool Blocked()
    {
        if (KeeperRescue.Active != null || CaveTrip.InCave || CaveTrip.Busy || AttackDirector.Attacking || MissionCamera.Playing || GoalReveal.Playing) return true;
        return RoverProject.Instance != null && RoverProject.Instance.Driving;
    }

    IEnumerator Run(Goal g, int number)
    {
        if (!string.IsNullOrEmpty(g.chapter)) chapter = g.chapter;
        SwitchOn(g.onAtStart);
        skip = false;
        smashed = 0; metalTaken = 0;
        smashKind = g.material;
        var t = Make(g);
        if (t.done())
        {
            // he has done it already: only the reward and what it switches on
            yield return Finish(g, t, false);
            yield break;
        }

        while (Blocked() || UIState.Cinematic || UIState.ModalOpen || PlayerHealth.KnockedOut) yield return null;
        if (g.shot != null)
        {
            var there = g.shot.GetComponentInParent<BaseDiscovery>();
            if (there != null) there.Glimpse();   // a base he has not found yet would not be drawn
            var shot = GoalReveal.PlayAt(g.shot, g.shotCaption, g.shotSight);
            if (shot != null) yield return shot;
        }
        if (!string.IsNullOrEmpty(g.line)) PlayerSpeech.Say(g.line, 2.6f);
        t.start?.Invoke();

        bool showing = false;
        string shownTitle = null;
        Transform shownTarget = null;
        while (!t.done())
        {
            if (skip) { t.skip?.Invoke(); yield return null; if (t.done()) break; skip = false; }
            if (Blocked() || t.silent())
            {
                if (showing)
                {
                    showing = false; shownTitle = null; shownTarget = null;
                    if (CaveTrip.InCave || CaveTrip.Busy || (t.silent() && !AttackDirector.Attacking && KeeperRescue.Active == null)) { GoalBanner.Hide(); GuideArrow.Clear(); }
                    if (AttackDirector.Attacking) GuideArrow.Clear();
                }
            }
            else if (!UIState.Cinematic)
            {
                bool full = BagStops();
                string title = full ? "BAG FULL  -  EMPTY IT" : t.title();
                var target = full ? EmptySpot(g) : t.target();
                if (!showing || title != shownTitle)
                {
                    if (full) GoalBanner.Show(title, UIKitTheme.Get() != null ? UIKitTheme.Get().Of(ResourceKind.Sand) : null, () => bag != null ? bag.Fill : 1f, () => bag != null ? Mathf.FloorToInt(bag.Stored) + " / " + bag.capacity : "");
                    else GoalBanner.Show(title, IconFor(g), t.progress, t.text);
                    shownTitle = title;
                }
                if (!showing || target != shownTarget)
                {
                    // at the smelter he has to stand right on the small circle
                    var smelter = Smelter.Instance;
                    bool small = smelter != null && target != null && (target == smelter.pad || target == smelter.input);
                    if (target != null) GuideArrow.Point(target, full ? 2f : small ? 1f : t.radius()); else GuideArrow.Clear();
                    shownTarget = target;
                }
                showing = true;
            }
            yield return null;
        }
        GuideArrow.Clear();
        yield return Finish(g, t, true, showing);
    }

    IEnumerator Finish(Goal g, Task t, bool played, bool showing = false)
    {
        t.end?.Invoke();
        while (Blocked() || UIState.Cinematic) yield return null;
        if (played && !t.silent())
        {
            if (!showing) GoalBanner.Show(t.title(), IconFor(g), t.progress, t.text);
            var c = GoalBanner.Complete(g.coins);
            if (c != null) yield return c;
        }
        else if (g.coins > 0) CoinFly.BurstWorld(player.position + Vector3.up * 1.5f, g.coins, 5);
        Reward(g, played);
        if (played && !string.IsNullOrEmpty(g.doneLine)) { PlayerSpeech.Say(g.doneLine, 2.6f); yield return new WaitForSeconds(0.8f); }
    }

    void Reward(Goal g, bool toast)
    {
        SwitchOn(g.onAtEnd);
        if (g.threat > 0 && AttackDirector.Instance != null) AttackDirector.Instance.threat = Mathf.Max(AttackDirector.Instance.threat, g.threat);
        var r = RoverProject.Instance;
        if (!string.IsNullOrEmpty(g.givesPart) && r != null)
        {
            int i = r.IndexOf(g.givesPart);
            if (i >= 0 && !r.Has(i))
            {
                r.Give(i);
                if (toast) GameToast.Show("ROVER PART: " + r.parts[i].name, r.partColor);
            }
        }
    }

    static void SwitchOn(GameObject[] list)
    {
        if (list == null) return;
        foreach (var o in list) if (o != null && !o.activeSelf) o.SetActive(true);
    }

    /// Debug: finishes the goal that is on (does what the player would have done).
    public static bool SkipGoal()
    {
        var j = Instance;
        if (j == null || j.Current == null || TutorialFlow.Running) return false;
        if (AttackDirector.Attacking) { AttackDirector.EndNow(); return true; }
        if (KeeperRescue.SkipStep()) return true;
        j.skip = true;
        GameToast.Show("SKIPPED: " + j.Current.name.ToUpperInvariant(), Color.white);
        return true;
    }

    // ------------------------------------------------------------------ the kinds of goals

    Task Make(Goal g)
    {
        var t = new Task();
        Func<string, string> named = fallback => string.IsNullOrEmpty(g.title) ? fallback : g.title;
        var rover = RoverProject.Instance;
        switch (g.kind)
        {
            case Kind.RepairBuilding:
            {
                var s = Get<OutpostSite>(g);
                if (s == null) { t.done = () => true; break; }
                Func<bool> can = () => { s.RepairBill(bill); return Bill.CanPay(bill); };
                t.done = () => s.state == OutpostState.Built;
                t.title = () => s.state == OutpostState.Buried ? "DIG OUT THE " + s.displayName
                              : s.state == OutpostState.Ruin && !can() ? GetTitle("THE " + s.displayName) : named("REPAIR THE " + s.displayName);
                t.progress = () => s.state == OutpostState.Buried ? (s.sandCover != null ? s.sandCover.Progress : 1f)
                                 : s.state == OutpostState.Ruin ? (can() ? 1f : BillProgress()) : s.RepairProgress;
                t.text = () => s.state == OutpostState.Ruin ? (can() ? "READY" : MissingText()) : s.state == OutpostState.Repairing ? "REPAIRING" : s.sandCover != null ? Mathf.FloorToInt(s.sandCover.Progress * 100f) + "%" : "";
                t.target = () => s.state == OutpostState.Ruin && !can() ? GetSpot() : s.transform;
                t.radius = () => s.state == OutpostState.Ruin && !can() ? 2.2f : 1.4f;
                t.skip = () => s.CompleteNow();
                break;
            }
            case Kind.RescueKeeper:
            {
                var k = Get<KeeperRescue>(g);
                if (k == null) { t.done = () => true; break; }
                t.silent = () => true;   // the rescue has its own goals
                t.done = () => !k.enabled || !k.playRescue || k.CurrentPhase == KeeperRescue.Phase.Done;
                t.skip = () => KeeperRescue.SkipStep();
                break;
            }
            case Kind.Upgrade:
            {
                Func<bool> can = () => { OutpostOffer.NextBill(g.shop, bill); return Bill.CanPay(bill); };
                t.done = () => OutpostOffer.Level(g.shop) >= g.amount || OutpostOffer.IsMax(g.shop);
                t.title = () => can() ? named("UPGRADE THE " + OutpostOffer.Subject(g.shop)) : GetTitle("THE " + OutpostOffer.Subject(g.shop));
                t.progress = () => can() ? 1f : BillProgress();
                t.text = () => can() ? "READY" : MissingText();
                t.target = () =>
                {
                    if (!can()) return GetSpot();
                    var s = OutpostSite.Find(g.shop);
                    return s != null ? Front(s) : null;
                };
                t.radius = () => can() ? 1.1f : 2.2f;
                t.skip = () =>
                {
                    if (g.shop == OutpostKind.Shovel || g.shop == OutpostKind.Pickaxe) ToolProgress.Instance.SetLevel(g.shop == OutpostKind.Shovel ? ToolKind.Shovel : ToolKind.Pickaxe, g.amount);
                    else if (g.shop == OutpostKind.Weapon) WeaponProgress.Instance.SetLevel(g.amount);
                    else if (PlayerUpgrades.Instance != null) PlayerUpgrades.Instance.Upgrades.DevSetLevel(g.amount);
                };
                break;
            }
            case Kind.BaseLevel:
            {
                var p = BaseUpgradePanel.Instance;
                Func<BrickMaker> maker = () => { foreach (var m in BrickMaker.All) if (m != null && m.isActiveAndEnabled) return m; return null; };
                Func<int> need = () => p != null ? Mathf.Max(1, p.NextCost) : 1;
                Func<int> have = () => Economy.Instance != null ? Economy.Instance.bricks : 0;
                Func<int> coming = () => maker() != null ? maker().Coming : 0;
                Func<int> sandLeft = () => maker() != null ? Mathf.Max(0, (need() - have() - coming()) * maker().sandPerBrick) : 0;
                // 0 = upgrade, 1 = pick the bricks up, 2 = wait for them, 3 = sand into the machine, 4 = dig sand
                Func<int> stage = () =>
                {
                    if (have() >= need()) return 0;
                    var m = maker();
                    if (m == null) return 4;
                    if (sandLeft() <= 0) return m.Busy && m.PadCount < need() - have() ? 2 : 1;
                    return Have(ResourceKind.Sand) >= sandLeft() || (bag != null && bag.IsFull) ? 3 : 4;
                };
                t.done = () => PipeTether.Instance == null || PipeTether.Instance.level >= g.amount || PipeTether.Instance.IsMaxLevel;
                t.title = () => { int s = stage(); return s == 0 ? named("UPGRADE THE BASE") : s == 1 ? "PICK UP THE BRICKS" : s == 2 ? "THE BRICKS ARE COMING ..." : s == 3 ? "PUT SAND INTO THE BRICK MAKER" : "GET SAND FOR BRICKS"; };
                t.progress = () => stage() == 4 ? Have(ResourceKind.Sand) / (float)Mathf.Max(1, sandLeft()) : have() / (float)need();
                t.text = () => stage() == 4 ? Have(ResourceKind.Sand) + " / " + sandLeft() : Mathf.Min(have(), need()) + " / " + need();
                t.target = () =>
                {
                    var m = maker();
                    switch (stage())
                    {
                        case 0: return PipeTether.Instance != null ? PipeTether.Instance.transform : NearestBase();
                        case 1: case 2: return m.padCenter != null ? m.padCenter : m.transform;
                        case 3: return m.sandInput != null ? m.sandInput : m.transform;
                        default: return Farm(ResourceKind.Sand);
                    }
                };
                t.radius = () => { int s = stage(); return s == 0 ? 2.4f : s == 3 ? 0.8f : s == 4 ? 2.2f : 1.2f; };
                t.skip = () => { if (PipeTether.Instance != null) PipeTether.Instance.SetLevel(g.amount); };
                break;
            }
            case Kind.Own:
            {
                Func<int> have = () => Have(g.material);
                t.done = () => have() >= g.amount;
                t.title = () => named("COLLECT " + Economy.Name(g.material));
                t.progress = () => have() / (float)Mathf.Max(1, g.amount);
                t.text = () => Mathf.Min(have(), g.amount) + " / " + g.amount;
                t.target = () => Farm(g.material);
                t.radius = () => 3f;
                t.skip = () => { if (Economy.Instance != null) Economy.Instance.Add(g.material, Mathf.Max(0, g.amount - have())); };
                break;
            }
            case Kind.Smash:
                t.done = () => smashed >= g.amount;
                t.title = () => named("SMASH THE " + Economy.Name(g.material));
                t.progress = () => smashed / (float)Mathf.Max(1, g.amount);
                t.text = () => Mathf.Min(smashed, g.amount) + " / " + g.amount;
                t.target = () => Farm(g.material);
                t.radius = () => 2.2f;
                t.skip = () => { smashed = g.amount; if (Economy.Instance != null) Economy.Instance.Add(g.material, g.amount * 2); };
                break;

            case Kind.MakeMetal:
            {
                t.done = () => metalTaken >= g.amount;
                t.title = () => Smelter.Instance == null ? named("MAKE METAL") : MeltTitle(NextForMetal(g.amount - metalTaken), "SMASH MORE SCRAP");
                t.progress = () => metalTaken / (float)Mathf.Max(1, g.amount);
                t.text = () => Mathf.Min(metalTaken, g.amount) + " / " + g.amount;
                t.target = () =>
                {
                    var s = Smelter.Instance;
                    if (s == null) return null;
                    var next = NextForMetal(g.amount - metalTaken);
                    return next == Melt.Collect ? Farm(ResourceKind.Scrap) : next == Melt.Fill ? s.input : s.pad;
                };
                t.radius = () => 1f;
                t.skip = () => { metalTaken = g.amount; if (Economy.Instance != null) Economy.Instance.Add(ResourceKind.Metal, g.amount); };
                break;
            }
            case Kind.TakeTool:
            {
                var p = Get<ToolPickup>(g);
                PlayerTool tool = p != null ? p.tool : PlayerTool.Pickaxe;
                string toolName = p != null ? p.displayName : "PICKAXE";
                t.done = () => tools == null || tools.Has(tool);
                t.title = () => named("TAKE THE " + toolName);
                t.target = () => p != null ? p.transform : null;
                t.radius = () => 0.8f;
                t.skip = () => { tools.Give(tool); if (p != null) Destroy(p.gameObject); };
                break;
            }
            case Kind.TakeWeapon:
            {
                var p = Get<WeaponPickup>(g);
                WeaponDef def = g.weapon;
                if (def == null && !holds.TryGetValue(g, out def) && p != null) def = p.weapon;
                // the pickup that holds this weapon now: its own one, one that an attack or a boss has dropped, or the place
                // where he has swapped it for another one long before it was its turn
                bool none = false;
                float look = 0f;
                Func<WeaponPickup> find = () =>
                {
                    if (p != null && p.weapon == def) return p;
                    if (def == null || Time.time < look) return null;
                    look = Time.time + 0.6f;
                    p = null;
                    float bd = float.MaxValue;
                    foreach (var x in FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None))
                    {
                        float d = Flat(x.transform.position - player.position);
                        if (x.weapon == def && d < bd) { bd = d; p = x; }
                    }
                    none = p == null;
                    return p;
                };
                find();
                Func<bool> has = () => { var pw = PlayerWeapon.Instance; return pw == null || def == null || pw.SlotWeapon(0) == def || pw.SlotWeapon(1) == def; };
                bool got = false;
                Action<WeaponDef> on = w => { if (w == def) got = true; };
                t.start = () => WeaponPickup.Taken += on;
                t.end = () => WeaponPickup.Taken -= on;
                t.done = () => got || has() || (find() == null && none);
                t.title = () => named("TAKE THE " + (def != null ? def.displayName : "WEAPON"));
                t.target = () => { var x = find(); return x != null ? x.transform : null; };
                t.radius = () => 0.8f;
                t.skip = () => { if (PlayerWeapon.Instance != null && def != null) PlayerWeapon.Instance.Give(def); if (p != null && p.weapon == def) Destroy(p.gameObject); got = true; };
                break;
            }
            case Kind.GoTo:
            {
                float r = Mathf.Max(1f, g.amount);
                bool been = false;
                float far = 1f;
                Func<float> dist = () => g.thing != null ? Flat(player.position - g.thing.position) : 0f;
                t.start = () => far = Mathf.Max(1f, dist() - r);
                t.done = () => been || (been = dist() <= r);
                t.title = () => named("GO THERE");
                t.progress = () => 1f - Mathf.Clamp01((dist() - r) / far);
                t.text = () => Mathf.RoundToInt(dist()) + " m";
                t.target = () => g.thing;
                t.radius = () => Mathf.Min(r, 3f);
                t.skip = () => been = true;
                break;
            }
            case Kind.SurviveAttack:
            {
                bool beaten = false, armed = false;   // (it must not start before the goal listens for its end)
                float next = 0f;
                Action<AttackDirector.Attack> on = a => { if (string.Equals(a.name, g.attackName, StringComparison.OrdinalIgnoreCase)) beaten = true; };
                // the attack has its own goal card; off the pipe he is told to come back first
                t.silent = () => beaten || AttackDirector.Attacking || AirSupply.Instance == null || !AirSupply.Instance.Outside;
                t.title = () => "GET BACK TO THE PIPE";
                t.target = () => NearestBase();
                t.start = () => { AttackDirector.Beaten += on; armed = true; };
                t.end = () => AttackDirector.Beaten -= on;
                t.done = () =>
                {
                    if (beaten || AttackDirector.Instance == null || AttackDirector.Instance.Find(g.attackName) == null) return true;
                    // it starts as soon as the player is ready for it: on his feet, on the pipe, nothing else going on
                    if (armed && Time.time > next && Index >= 0 && Current == g && !Blocked() && !UIState.Cinematic && !UIState.ModalOpen && !PlayerHealth.KnockedOut
                        && (AirSupply.Instance == null || !AirSupply.Instance.Outside))
                    {
                        next = Time.time + 1f;
                        AttackDirector.StartAttack(g.attackName);
                    }
                    return false;
                };
                t.skip = () => { beaten = true; AttackDirector.EndNow(); };
                break;
            }
            case Kind.DestroyNest:
            {
                var n = Get<MonsterNest>(g);
                bool gone = false;
                Action<MonsterNest> on = x => { if (n == null || x == n) gone = true; };
                t.start = () => MonsterNest.Destroyed += on;
                t.end = () => MonsterNest.Destroyed -= on;
                t.done = () => gone || n == null || !n.Alive;   // (he may have found it before it was its turn)
                t.title = () => named("DESTROY THE NEST");
                t.target = () => n != null ? n.transform : null;
                t.radius = () => 5f;
                t.skip = () => { gone = true; if (n != null) n.GetComponent<Health>().Kill(); };
                break;
            }
            case Kind.Pump:
            {
                var p = Get<PumpMission>(g);
                if (p == null) { t.done = () => true; break; }
                t.done = () => p.Current == PumpMission.Phase.Done;
                // What he can pay he builds at once. When he can't pay the next piece, the trail lets him get everything for
                // the whole rest of the pipe before it leads back: one long walk instead of one for every piece.
                bool fetch = false, canNow = true;
                float canAt = 0f;
                int seen = -1;
                Func<bool> can = () =>
                {
                    int stage = (int)p.Current * 100 + p.BuiltCount;   // (looked at again at once when a piece stands or the pump starts)
                    if (Time.time < canAt && stage == seen) return canNow;
                    canAt = Time.time + 0.2f;
                    seen = stage;
                    bill.Clear();
                    if (p.Current != PumpMission.Phase.Building && p.Current != PumpMission.Phase.Stopped) return canNow = true;
                    PipeBill(p, false);
                    bool next = Bill.CanPay(bill);
                    if (p.Current == PumpMission.Phase.Stopped) return canNow = next;
                    if (!next) fetch = true;
                    if (!fetch) return canNow = true;
                    PipeBill(p, true);
                    canNow = Bill.CanPay(bill);
                    if (canNow) fetch = false;
                    return canNow;
                };
                t.title = () => p.Current == PumpMission.Phase.Building ? can() ? named("BUILD THE PIPELINE") : GetTitle("THE PIPE")
                              : p.Current == PumpMission.Phase.Stopped ? "REPAIR THE PIPE" : "DEFEND THE PIPE";
                // pieces of pipe that stand; while metal is missing for the next one: the metal
                Func<bool> building = () => p.Current == PumpMission.Phase.Building && p.sections != null && p.sections.Length > 0;
                t.progress = () => !building() ? p.Progress : can() ? p.BuiltCount / (float)p.sections.Length : BillProgress();
                t.text = () => !building() ? Mathf.CeilToInt(p.SecondsLeft) + " s" : can() ? p.BuiltCount + " / " + p.sections.Length : MissingText();
                t.target = () => can() ? NextRing(p) : GetSpot();
                t.radius = () => can() ? (p.Current == PumpMission.Phase.Working ? 6f : 0.9f) : 2.2f;
                t.skip = () => p.FinishNow();
                break;
            }
            case Kind.BlastRock:
            {
                var r = Get<TntRock>(g);
                if (r == null) { t.done = () => true; break; }
                Func<bool> can = () => { bill.Clear(); foreach (var c in r.cost) Bill.Add(bill, c.kind, c.amount); return Bill.CanPay(bill); };
                t.done = () => r.Current == TntRock.Phase.Done;
                t.title = () => r.Current != TntRock.Phase.NeedsCharge ? "TAKE THE FUSE TO THE DETONATOR" : can() ? named("BLOW UP THE ROCK") : GetTitle("THE TNT");
                t.progress = () => r.Current != TntRock.Phase.NeedsCharge ? 1f : can() ? 1f : BillProgress();
                t.text = () => r.Current != TntRock.Phase.NeedsCharge ? "ARMED" : can() ? "READY" : MissingText();
                t.target = () => r.Current != TntRock.Phase.NeedsCharge ? r.detonator : can() ? RingOf(r) : GetSpot();
                t.radius = () => r.Current != TntRock.Phase.NeedsCharge ? 1.5f : can() ? 0.9f : 2.2f;
                t.skip = () => r.BlowNow();
                break;
            }
            case Kind.CaveCore:
            {
                int part = rover != null ? rover.IndexOf(string.IsNullOrEmpty(g.roverPart) ? "POWER CORE" : g.roverPart) : -1;
                t.done = () => rover == null || rover.Has(part);
                t.title = () => named("GET THE CORE OUT OF THE CAVE");
                t.target = () => g.thing;
                t.radius = () => 1.5f;
                t.skip = () => { if (rover != null) rover.Give(part); };
                break;
            }
            case Kind.KillBoss:
            {
                var b = Get<EnemyBoss>(g);
                t.done = () => b == null || b.Current == EnemyBoss.State.Dead || (b.Health != null && b.Health.IsDead);
                t.title = () => named("KILL THE " + (b != null ? b.bossName : "BOSS"));
                t.progress = () => b != null && b.Health != null ? 1f - b.Health.Fraction : 1f;
                t.target = () => b != null ? b.transform : null;
                t.radius = () => 9f;
                t.skip = () => { if (b != null && b.Health != null) b.Health.Kill(); };
                break;
            }
            case Kind.ReadRover:
                roverRead = false;
                t.done = () => roverRead || rover == null;
                t.title = () => named("CHECK THE ROVER");
                t.target = () => rover != null ? rover.transform : null;
                t.radius = () => 3f;
                t.skip = () => roverRead = true;
                break;

            case Kind.RoverPart:
            {
                if (rover == null) { t.done = () => true; break; }
                int i = rover.IndexOf(g.roverPart);
                if (i < 0) { t.done = () => true; break; }
                var part = rover.parts[i];
                Func<bool> can = () => { bill.Clear(); bill.AddRange(part.cost); return part.carried || Bill.CanPay(bill); };
                t.done = () => part.installed;
                t.title = () => can() ? named("FIT THE " + part.name) : GetTitle("THE " + part.name);
                t.progress = () => can() ? 1f : BillProgress();
                t.text = () => can() ? "READY" : MissingText();
                t.target = () => can() ? rover.transform : GetSpot();
                t.radius = () => 3f;
                t.skip = () => rover.Install(i, true);
                break;
            }
            case Kind.DriveOff:
                t.done = () => rover == null || rover.Gone;
                t.title = () => named("DRIVE OUT OF HERE");
                t.target = () => rover != null ? rover.transform : null;
                t.radius = () => 3f;
                t.skip = () => { if (rover != null) rover.Drive(); };
                break;
        }
        return t;
    }

    // ------------------------------------------------------------------ helpers

    static T Get<T>(Goal g) where T : Component => g.thing != null ? g.thing.GetComponentInChildren<T>(true) : null;

    SuctionGun bag;
    bool bagStop;
    /// He wanted to dig but the bag is full: from then on emptying it comes first.
    bool BagStops()
    {
        int n = InBag;   // (finds the bag)
        if (bag == null || !bag.IsFull) return bagStop = false;
        if (Time.time - SuctionGun.RefusedAt < 1f) bagStop = true;
        return bagStop;
    }
    /// Where the bag is emptied: the base, or the brick maker while bricks are what he is after.
    Transform EmptySpot(Goal g)
    {
        if (g.kind == Kind.BaseLevel)
            foreach (var m in BrickMaker.All) if (m != null && m.isActiveAndEnabled && m.sandInput != null) return m.sandInput;
        return NearestBase();
    }
    /// Sand in his bag that he has not unloaded at the base yet.
    int InBag
    {
        get
        {
            if (bag == null) bag = FindFirstObjectByType<SuctionGun>(FindObjectsInactive.Include);
            return bag != null ? Mathf.FloorToInt(bag.StoredMaterials * bag.materialMultiplier + 0.02f) : 0;
        }
    }
    /// What he has of it, the bag included.
    int Have(ResourceKind k) => (Economy.Instance != null ? Economy.Instance.Get(k) : 0) + (k == ResourceKind.Sand ? InBag : 0);

    /// The first thing on the bill he has not enough of (sand that only has to be unloaded comes last).
    MaterialCost missing
    {
        get
        {
            foreach (var c in bill) if (c != null && Have(c.kind) < c.amount) return c;
            return Bill.FirstMissing(bill);
        }
    }
    /// He has everything, only the sand is still in his bag.
    bool OnlyUnload
    {
        get { foreach (var c in bill) if (c != null && Have(c.kind) < c.amount) return false; return bill.Count > 0; }
    }
    string GetTitle(string what)
    {
        if (OnlyUnload) return "BRING THE SAND TO THE BASE";
        string s = "GET " + MissingName() + " FOR " + what;
        return MissingKind() == ResourceKind.Metal && Smelter.Instance != null ? MeltTitle(NextForMetal(MetalShort), s) : s;
    }
    Transform GetSpot() => OnlyUnload ? NearestBase() : Farm(MissingKind());
    float BillProgress()
    {
        var m = missing;   // the bar says the same as the text on it: how much of the missing material he has
        return m != null ? Mathf.Clamp01(Have(m.kind) / (float)Mathf.Max(1, m.amount)) : 1f;
    }

    Transform ringSpot;
    Transform Spot(Vector3 p)
    {
        if (ringSpot == null) { ringSpot = new GameObject("Ring Spot").transform; ringSpot.SetParent(transform, false); }
        p.y = GroundUtil.Height(p, p.y);
        ringSpot.position = p;
        return ringSpot;
    }
    Transform RingOf(TntRock r) => Spot(r.transform.TransformPoint(r.ringOffset));
    /// The price of the next piece of pipe, or of all that are still missing; without what he has paid already. The metal
    /// comes first, it is the long way; the rest he finds on the way back.
    void PipeBill(PumpMission p, bool all)
    {
        bill.Clear();
        for (int pass = 0; pass < 2; pass++)
            foreach (var s in p.sections)
            {
                if (s == null || s.Current == PipeSection.State.Built) continue;
                foreach (var c in s.Current == PipeSection.State.Broken ? s.RepairCost() : s.cost)
                {
                    if ((c.kind == ResourceKind.Metal) != (pass == 0)) continue;
                    int left = s.Ring != null && s.Ring.IsOpen ? s.Ring.LeftOf(c.kind) : c.amount;
                    MaterialCost line = null;
                    foreach (var b in bill) if (b.kind == c.kind) line = b;
                    if (line != null) line.amount += left; else Bill.Add(bill, c.kind, left);
                }
                if (!all) break;
            }
    }
    /// The next piece of pipe that wants to be built or repaired; the pump itself while it works.
    Transform NextRing(PumpMission p)
    {
        if (p.Current != PumpMission.Phase.Working && p.sections != null)
        {
            PipeSection best = null; float bd = float.MaxValue;
            foreach (var s in p.sections)
            {
                if (s == null || s.Current == PipeSection.State.Built) continue;
                float d = Flat(s.transform.position - player.position);
                if (d < bd) { bd = d; best = s; }
            }
            if (best != null) return Spot(best.transform.TransformPoint(best.ringOffset));
        }
        return p.transform;
    }

    /// Places where his pipe does not reach count as further away than they are; so does the very edge of the ring, where
    /// the pipe pulls him back.
    /// And so do places where monsters live: the trail rather leads to a quiet one.
    static float Effort(Vector3 q)
    {
        float o = Outside(q), e = o > 0f ? 5f + o * 3f : 0f;
        foreach (var h in Health.All(Team.Enemy))
            if (h != null && h.Targetable && Flat(h.transform.position - q) < 8f) e += EnemyTraits.KindOf(h) == EnemyClass.Armoured ? 12f : 4f;
        return e;
    }

    /// How far he has to walk to something: round the walls where the way is known, as the crow flies (and a bit more)
    /// where it is not. What no way leads to (behind a wall, behind sand too hard for him) counts as very far.
    /// around = metres next to it a free spot is looked for (a rock or a dune itself can't be stood on).
    float WayTo(Vector3 q, int around)
    {
        float line = Flat(q - player.position);
        if (line > 36f) return line * 1.25f + 8f;
        int best = -1;
        for (int r = 1; r <= around && best < 0; r++)
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI * 0.25f;
                int w = WalkMap.Distance(q + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                if (w >= 0 && (best < 0 || w < best)) best = w;
            }
        if (best >= 0) return Mathf.Max(line, best);
        return WalkMap.Ready ? line + 40f : line;
    }

    /// Metres outside the reach of the pipes and the oases (0 = he can breathe there).
    static float Outside(Vector3 q)
    {
        var pipe = PipeTether.Instance;
        if (pipe == null || pipe.IsPumped || Oasis.At(q)) return 0f;
        float best = float.MaxValue;
        foreach (var h in HomeBase.All) if (h != null && BaseDiscovery.Known(h)) best = Mathf.Min(best, Flat(h.transform.position - q) - pipe.RangeOf(h.transform) + 1f);
        foreach (var o in Oasis.All) if (o != null) best = Mathf.Min(best, Flat(o.transform.position - q) - o.radius);
        return best == float.MaxValue ? 0f : Mathf.Max(0f, best);
    }
    string MissingName() { var m = missing; return m != null ? Economy.Name(m.kind) : "MATERIALS"; }
    ResourceKind MissingKind() { var m = missing; return m != null ? m.kind : ResourceKind.Sand; }
    string MissingText()
    {
        var m = missing;
        if (m == null) return "READY";
        return Mathf.Min(Have(m.kind), m.amount) + " / " + m.amount;
    }

    Sprite IconFor(Goal g)
    {
        // while something has to be collected for it, the card shows that material
        var m = g.kind == Kind.Upgrade || g.kind == Kind.RoverPart || g.kind == Kind.BlastRock || g.kind == Kind.Pump || (g.kind == Kind.RepairBuilding && Get<OutpostSite>(g) != null && Get<OutpostSite>(g).state == OutpostState.Ruin) ? missing : null;
        var th = UIKitTheme.Get();
        if (m != null && th != null) return th.Of(m.kind);
        if (g.icon != null) return g.icon;
        if (th != null && (g.kind == Kind.Own || g.kind == Kind.Smash)) return th.Of(g.material);
        if (g.kind == Kind.Upgrade) return OutpostOffer.Icon(g.shop);
        return null;
    }

    Transform front;
    Transform Front(OutpostSite s)
    {
        if (front == null) { front = new GameObject("Shop Front").transform; front.SetParent(transform, false); }
        front.position = s.ToWorld(new Vector3(0f, 0f, -s.padSize.y * 0.5f + 0.1f));   // well inside its zone, so the popup opens
        return front;
    }

    Transform NearestBase()
    {
        Transform best = null; float bd = float.MaxValue;
        foreach (var h in HomeBase.All)
        {
            if (h == null || !BaseDiscovery.Known(h)) continue;
            float d = (h.transform.position - player.position).sqrMagnitude;
            if (d < bd) { bd = d; best = h.transform; }
        }
        return best;
    }

    static Transform BrickSpot()
    {
        foreach (var b in BrickMaker.All)
        {
            if (b == null || !b.isActiveAndEnabled) continue;
            return b.PadCount > 0 ? b.padCenter : b.sandInput != null ? b.sandInput : b.transform;
        }
        return null;
    }

    static bool Yields(MeleeTarget t, ResourceKind k)
    {
        if (t == null || !t.breakOnDeath) return false;
        if (k == ResourceKind.Stone && t.stoneYield > 0) return true;
        var l = t.GetComponent<LootDrop>();
        if (l == null) return false;
        foreach (var x in l.loot) if (x != null && x.kind == k) return true;
        return false;
    }

    // ------------------------------------------------------------------ metal: scrap -> smelter -> bars

    enum Melt { Collect, Fill, Wait, Take }
    [Tooltip("Metal: he collects this much scrap (or all that is still needed) before the trail leads to the smelter. Far away from it more: the walk has to be worth it")]
    public int scrapLoad = 12;
    Melt melt;
    float meltAt;
    bool farmNone;

    /// Bars he still needs for the bill of the goal.
    int MetalShort { get { var m = missing; return m != null && m.kind == ResourceKind.Metal ? Mathf.Max(1, m.amount - Have(ResourceKind.Metal)) : 1; } }

    /// The next step on the way to `lack` more bars. A load worth the walk first; the bars when there are enough of them,
    /// or when he is at the smelter anyway. So the trail does not send him to and fro for every single piece.
    Melt NextForMetal(int lack)
    {
        var s = Smelter.Instance;
        if (s == null || s.input == null) return Melt.Collect;
        if (Time.time < meltAt && Time.time > meltAt - 1f) return melt;
        meltAt = Time.time + 0.25f;
        int scrap = Economy.Instance != null ? Economy.Instance.scrap : 0, per = Mathf.Max(1, s.scrapPerMetal);
        float away = Flat(s.input.position - player.position);
        bool near = away < 5f;
        int still = lack - s.Coming;                                  // bars that are not even in the melt yet
        int worth = s.Made == 0 ? per : Mathf.Max(per, scrapLoad) + Mathf.RoundToInt(Mathf.Max(0f, away - 12f) * 0.6f);   // the very first one is small: he sees what comes out
        int load = Mathf.Min(still * per - s.Held % per, worth);
        if (s.OnPad >= lack || (near && s.OnPad > 0 && !s.Working)) melt = Melt.Take;
        else if (still <= 0) melt = Melt.Wait;
        else if (scrap > 0 && (scrap >= load || (near && scrap >= per))) melt = Melt.Fill;
        else
        {
            melt = Melt.Collect;
            if (Farm(ResourceKind.Scrap) == null) melt = scrap >= per ? Melt.Fill : s.OnPad > 0 ? Melt.Take : Melt.Collect;   // nothing left to smash around here
        }
        return melt;
    }

    static string MeltTitle(Melt m, string collect) => m == Melt.Take ? "PICK UP THE METAL" : m == Melt.Fill ? "PUT SCRAP INTO THE SMELTER" : m == Melt.Wait ? "THE METAL IS MELTING ..." : collect;

    /// The nearest place where this material can be had right now (null = the trail stays away).
    Transform Farm(ResourceKind k)
    {
        if (!showWhereToFarm) return null;
        if (k == ResourceKind.Metal)
        {
            var s = Smelter.Instance;
            if (s == null) return null;
            var next = NextForMetal(MetalShort);
            if (next != Melt.Collect) return next == Melt.Fill ? s.input : s.pad;
            k = ResourceKind.Scrap;
        }
        if (k == ResourceKind.Bricks) return BrickSpot();
        if (Time.time < farmAt && farmKind == k) return farmNone ? null : farmSpot;
        farmAt = Time.time + 1.3f;
        farmKind = k;
        Vector3 p = player.position;
        float best = float.MaxValue;
        Vector3 at = Vector3.zero;
        if (k == ResourceKind.Sand)
        {
            int power = ToolProgress.Instance != null ? ToolProgress.Instance.shovelLevel : 1;
            foreach (var f in SandField.All)
            {
                if (f == null || f.IsCleared || !f.isActiveAndEnabled || f.hardness > power || f.DistanceTo(p) > best) continue;
                // the nearest spot in it that still has sand
                float mine = best; Vector3 spot = Vector3.zero;
                for (int ix = 0; ix < 9; ix++)
                    for (int iz = 0; iz < 9; iz++)
                    {
                        Vector3 q = f.transform.TransformPoint(new Vector3(((ix + 0.5f) / 9f - 0.5f) * f.size.x, 0f, ((iz + 0.5f) / 9f - 0.5f) * f.size.y));
                        float d = Flat(q - p);
                        if (d >= mine || f.AmountAt(q) <= 0.35f) continue;
                        d += Effort(q);
                        if (d < mine) { mine = d; spot = q; }
                    }
                if (mine >= best) continue;
                mine += WayTo(spot, 4) - Flat(spot - p);
                if (mine < best) { best = mine; at = spot; }
            }
        }
        else
        {
            int power = ToolProgress.Instance != null ? ToolProgress.Instance.pickaxeLevel : 1;
            foreach (var m in MeleeTarget.All)
            {
                if (m == null || !m.Alive || m.TooHardFor(power) || !Yields(m, k)) continue;
                if (Flat(m.transform.position - p) >= best || SandField.BlockedAt(m.transform.position)) continue;
                float d = WayTo(m.transform.position, 2) + Effort(m.transform.position);
                if (d < best) { best = d; at = m.transform.position; }
            }
        }
        farmNone = best == float.MaxValue;
        if (farmNone) return null;
        at.y = GroundUtil.Height(at, p.y);
        farmSpot.position = at;
        return farmSpot;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
}
