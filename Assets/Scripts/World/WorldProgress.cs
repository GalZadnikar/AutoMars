using System;
using System.Collections;
using UnityEngine;

/// The goal chain of the world scene (plan: automars-world-progression-plan.md, slice A).
/// One goal at a time on the goal banner, with the guide trail:
///   canister (first trip off the pipe) > follow the signal (Relay A catches you) > break THE PLUG
///   > take the power crystal out of the cave > install it in the ship (part 1 of 3).
/// Keeper rescues and the cave have their own goals: this one steps back while they run.
public class WorldProgress : MonoBehaviour
{
    public enum Goal { None, Canister, Signal, Plug, Crystal, Install, Done }

    public static WorldProgress Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    public Goal Current { get; private set; }

    [Header("Scene")]
    public Transform player;
    public AirCanister canister;
    [Tooltip("Relay A: a dormant base far outside the home ring")]
    public HomeBase relay;
    public BaseDiscovery relayDiscovery;
    [Tooltip("The blinking beacon at the relay (the camera shot looks at it)")]
    public Transform relaySignal;
    public PlugRock plug;
    public CavePortal caveEntrance;
    public CrashedShip ship;
    public ShipProject project;

    [Header("Timing")]
    public float startDelay = 2.5f;
    [Tooltip("Lit circle around the signal during the camera shot (m)")]
    public float signalSight = 5f;

    [Header("Coins")]
    public int canisterCoins = 5;
    public int relayCoins = 15;
    public int plugCoins = 15;
    public int crystalCoins = 20;
    public int installCoins = 25;

    [Header("Texts")]
    public string label = "SHIP PART 1 OF 3";
    public string canisterGoal = "GRAB THE AIR CANISTER";
    public string signalCaption = "A SIGNAL!  SOMETHING IS OUT THERE";
    public string signalGoal = "FOLLOW THE SIGNAL";
    public string lowAirLine = "I can't make it back...";
    public string caughtLine = "A relay! Its pipe caught me!";
    public string levelGoal = "GET PICKAXE LV {0}";
    public string plugGoal = "BREAK THE PLUG";
    public string crystalGoal = "TAKE THE POWER CRYSTAL";
    public string installGoal = "BRING THE CRYSTAL TO YOUR SHIP";
    public string doneToast = "SHIP 1/3   NEXT: HULL PLATES";
    public Color crystalColor = new Color(1f, 0.45f, 0.95f);

    bool canisterTaken, relayFound, diamondOut, saidLowAir;
    float signalStartDist = 1f;
    PlayerTools tools;
    PipeTether pipe;

    void Awake()
    {
        Instance = this;
        CaveTrip.PaysGems = false;   // the cave's diamond is the ship's power crystal here
    }

    void OnEnable()
    {
        AirCanister.Taken += OnCanister;
        CaveTrip.DiamondSecured += OnDiamond;
    }

    void OnDisable()
    {
        AirCanister.Taken -= OnCanister;
        CaveTrip.DiamondSecured -= OnDiamond;
        if (pipe != null) pipe.Replugged -= OnReplugged;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void OnCanister(AirCanister c) { canisterTaken = true; }

    void OnDiamond()
    {
        diamondOut = true;
        if (project != null) project.Give(0); else KeyItems.AddCrystals(1);
        GameToast.Show("POWER CRYSTAL SECURED!", crystalColor);
    }

    void OnReplugged()
    {
        if (relay != null && pipe != null && pipe.AttachedBase == relay.transform) FoundRelay();
    }

    void FoundRelay()
    {
        if (relayFound) return;
        relayFound = true;
        if (relayDiscovery != null && !relayDiscovery.Discovered) relayDiscovery.Reveal(true);
        if (!string.IsNullOrEmpty(caughtLine)) PlayerSpeech.Say(caughtLine, 2.5f);
        if (ExtenderKit.Instance != null) ExtenderKit.Instance.Unlock();   // chapter 2's new tool
    }

    IEnumerator Start()
    {
        if (player == null) { var pc = FindFirstObjectByType<JoystickPlayerController>(); if (pc != null) player = pc.transform; }
        if (player != null) tools = player.GetComponent<PlayerTools>();
        if (ship == null) ship = CrashedShip.Instance;
        if (project == null) project = ShipProject.Instance;
        pipe = PipeTether.Instance;
        if (pipe != null) pipe.Replugged += OnReplugged;

        yield return new WaitForSeconds(startDelay);
        GoalBanner.LabelFor = () => Current != Goal.None && Current != Goal.Done ? label : null;
        GoalBanner.RewardFor = () => RewardOf(Current);

        // 1. first trip off the pipe on purpose
        if (canister != null)
            yield return Run(Goal.Canister, () => canisterTaken || canister == null, () => canisterGoal, () => canister != null ? canister.transform : null, null, null, canisterCoins);

        // 2. the signal: farther than the air lasts comfortably; the relay's pipe catches the player
        if (relay != null)
        {
            while (Blocked() || UIState.Cinematic) yield return null;
            Transform look = relaySignal != null ? relaySignal : relay.transform;
            var shot = GoalReveal.PlayAt(look, signalCaption, signalSight);
            if (shot != null) yield return shot;
            signalStartDist = Mathf.Max(1f, Flat(player, relay.transform));
            yield return Run(Goal.Signal, () => relayFound, () => signalGoal, () => relay.transform,
                () => 1f - Mathf.Clamp01(Flat(player, relay.transform) / signalStartDist),
                () => Mathf.RoundToInt(Flat(player, relay.transform)) + " m", relayCoins);
        }

        // 3. THE PLUG (needs a pickaxe level: until then the goal sends the player to the forge)
        if (plug != null)
            yield return Run(Goal.Plug, () => plug.Open, PlugTitle, PlugTarget, PlugProgress, PlugText, plugCoins);

        // 4. the crystal is in the cave behind it
        if (caveEntrance != null)
            yield return Run(Goal.Crystal, () => diamondOut, () => crystalGoal, () => caveEntrance.transform, null, null, crystalCoins);

        // 5. home with it
        if (ship != null && project != null && project.Count > 0)
            yield return Run(Goal.Install, () => project.parts[0].installed, () => installGoal, () => ship.transform, null, null, installCoins);

        Current = Goal.Done;
        GoalBanner.Hide();
        GuideArrow.Clear();
        if (!string.IsNullOrEmpty(doneToast)) GameToast.Show(doneToast, new Color(0.61f, 1f, 0.42f));
    }

    void Update()
    {
        if (Current != Goal.Signal || relayFound) return;
        if (relayDiscovery != null && relayDiscovery.Discovered) { FoundRelay(); return; }
        var air = AirSupply.Instance;
        if (!saidLowAir && air != null && air.Outside && air.Air01 < 0.38f)
        {
            saidLowAir = true;
            if (!string.IsNullOrEmpty(lowAirLine)) PlayerSpeech.Say(lowAirLine, 2.2f, true);
        }
    }

    // ------------------------------------------------------------------ one goal

    /// Other systems own the banner right now (a keeper rescue, the cave).
    bool Blocked() => KeeperRescue.Active != null || CaveTrip.InCave || CaveTrip.Busy;

    IEnumerator Run(Goal g, Func<bool> done, Func<string> title, Func<Transform> target, Func<float> progress, Func<string> text, int coins)
    {
        Current = g;
        bool showing = false;
        string shownTitle = null;
        Transform shownTarget = null;
        while (!done())
        {
            if (Blocked())
            {
                if (showing)
                {
                    showing = false; shownTitle = null; shownTarget = null;
                    if (CaveTrip.InCave || CaveTrip.Busy) GoalBanner.Hide();   // a rescue shows its own goal instead
                }
            }
            else if (!UIState.Cinematic)
            {
                string t = title();
                Transform tg = target != null ? target() : null;
                if (!showing || t != shownTitle) { GoalBanner.Show(t, null, progress, text); shownTitle = t; }
                if (!showing || tg != shownTarget)
                {
                    if (tg != null) GuideArrow.Point(tg, 2f); else GuideArrow.Clear();
                    shownTarget = tg;
                }
                showing = true;
            }
            yield return null;
        }
        GuideArrow.Clear();
        while (Blocked()) yield return null;
        if (!showing) GoalBanner.Show(title(), null, progress, text);
        var c = GoalBanner.Complete(coins);
        if (c != null) yield return c;
    }

    int RewardOf(Goal g)
    {
        switch (g)
        {
            case Goal.Canister: return canisterCoins;
            case Goal.Signal: return relayCoins;
            case Goal.Plug: return plugCoins;
            case Goal.Crystal: return crystalCoins;
            case Goal.Install: return installCoins;
            default: return 0;
        }
    }

    // ------------------------------------------------------------------ the plug goal

    int PickLevel => LevelGateSign.PickaxeLevel(tools);
    bool PickReady => plug == null || PickLevel >= plug.requiredLevel;

    string PlugTitle() => PickReady ? plugGoal : string.Format(levelGoal, plug.requiredLevel);

    Transform PlugTarget()
    {
        if (PickReady) return plug.transform;
        var forge = OutpostSite.Find(OutpostKind.Pickaxe);
        return forge != null ? forge.transform : plug.transform;
    }

    float PlugProgress() => PickReady ? plug.Broken / (float)Mathf.Max(1, plug.Total) : PickLevel / (float)Mathf.Max(1, plug.requiredLevel);
    string PlugText() => PickReady ? plug.Broken + "/" + plug.Total : "LV " + PickLevel + "/" + plug.requiredLevel;

    static float Flat(Transform a, Transform b)
    {
        if (a == null || b == null) return 0f;
        Vector3 d = a.position - b.position; d.y = 0f;
        return d.magnitude;
    }
}
