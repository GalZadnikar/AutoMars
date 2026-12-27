using System;
using System.Collections;
using UnityEngine;

/// The tutorial, right after the crash arrival (the Journey goes on when it is done). One goal at a time; each goal is shown in the
/// GoalBanner at the top, the GuideArrow trail points the way, and finishing it pays a few coins.
///
///   1  SHIP      walk to the wreck. Its popup says it will never fly again; the hand taps OK
///   2  REVEAL    the camera flies to the old rover and back (GoalReveal): that is the way out. The way stays dark
///   3  ENEMY     once the player is well away from the ship, a scorpion comes out of the dark: a little faster than
///                the player, more HP, small damage. When it is on screen the game pauses: popup, OK goes on. No HP bar
///                yet. Its first sting cracks the pump: it starts leaking (a hissing jet of vapour, more with every
///                sting). Killing it throws coins into the counter
///   4  AIR       the H2O pump blows up (explosion, water spray, the player is thrown forward) and falls off; pause
///                popup: the oxygen will run out. OK: the camera flies to the base, which lights up (it was in the
///                dark), and back. Then the air runs down like on an unplug trip but it deals no damage. Near the
///                base ring the pipe grabs the player. From here the ring can't be left
///   5  SHOVEL    pick up the shovel that sticks in the ground
///   6  SAND      dig the sand pile away, 100 %: under it lies the ruin of the brick maker (an OutpostSite)
///   7  REPAIR    stand on the ruin: its popup asks for coins; the hand taps REPAIR. Scaffolding, a blueprint that
///                puts itself together, then the real brick maker
///   8  UNLOAD    stand in the sand ring next to the hopper: the sand pours in, bricks come out onto the pad
///   9  BRICKS    pick up the bricks on the pad
///   10 UPGRADE   at the base the upgrade popup comes up; the hand taps UPGRADE: the pipe ring grows (expand effect)
///
/// The lines the player says and all numbers are fields here.
/// Testing: DEBUG > TUTORIAL > NEXT STEP finishes the current goal, SKIP ALL ends it.
/// AutoMars > Skip Tutorial On Play (DevStart) starts the scene in the state the tutorial leaves behind.
public class TutorialFlow : MonoBehaviour
{
    public enum Step { None, Ship, Reveal, Walk, Enemy, Air, Shovel, Sand, Build, Unload, Bricks, Upgrade, Done }

    public static TutorialFlow Instance { get; private set; }
    /// True from scene start until the last goal is done (or the tutorial is skipped).
    public static bool Running { get; private set; }
    public static Step Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Running = false; Current = Step.None; }

    [Tooltip("Off = no tutorial: the scene plays as before")]
    public bool playTutorial = true;
    [Tooltip("Where the player stands when the tutorial is skipped (AutoMars > Skip Tutorial On Play, DEBUG > SKIP ALL). Empty = next to the base, towards the brick maker")]
    public Transform skipSpawnPoint;
    [Tooltip("World scenes: always start in the state the tutorial leaves behind (no tutorial, no 'skipped' toast)")]
    public bool alwaysSkip;

    [Header("Scene")]
    public Transform player;
    public CrashedShip ship;
    [Tooltip("The way out: the old rover (end goal)")]
    public Transform endGoal;
    public HomeBase home;
    public SandField sandField;
    public ToolPickup shovel;
    [Tooltip("The brick maker's plot (buried under the sand pile, repaired with coins)")]
    public OutpostSite brickSite;
    public BrickMaker brickMaker;
    [Tooltip("Shown with a camera shot after the pump breaks (it starts in the dark)")]
    public BaseDiscovery baseDiscovery;

    [Header("1 Ship")]
    public string shipGoal = "CHECK YOUR SHIP";
    public string shipOkGoal = "TAP OK";

    [Header("2 The way out (camera shot)")]
    public string revealLine = "A rover! If I can fix it, I can get out of here.";
    public string walkGoal = "GO TO THE ROVER";

    [Header("3 Enemy")]
    public string enemyGoal = "KILL THE SCORPION";
    public string enemyLine = "What is that?!";
    [Tooltip("The enemy appears once the player has walked this far after the reveal (m)")]
    public float moveBeforeAttack = 2.5f;
    [Tooltip("... and is at least this far from the ship (m), so the fight is not next to the wreck")]
    public float enemyAfterShipDistance = 11f;
    [Tooltip("It appears this far ahead of the player, out in the dark (m)")]
    public float enemySpawnDistance = 16f;
    [Tooltip("The scorpion starts here (empty = straight ahead of the player at the spawn distance). Use it where rock walls stand beside the way")]
    public Transform enemySpawnPoint;
    [Tooltip("Its run speed, times the player's walk speed (above 1 = can't be outrun)")]
    public float enemySpeedFactor = 1.08f;
    public float enemyDamage = 3f;
    public float enemyHP = 60f;
    [Tooltip("The scorpion lights up a small circle around itself, so it is seen coming out of the dark (m). 0 = off")]
    public float enemyGlow = 2.5f;
    [Tooltip("It can't be finished off before it has hit the player once, for at most this many seconds (the hit is what breaks the pump). 0 = off")]
    public float enemyGuardTime = 8f;
    [Tooltip("Coins thrown into the counter when it dies")]
    public int enemyCoins = 10;
    public string enemyPopupTitle = "DANGER!";
    public string enemyPopupHeadline = "A scorpion is coming for you!";
    [TextArea] public string enemyPopupText = "Its sting hurts. Stand still and your pistol shoots by itself.";

    [Header("4 Pump breaks: to the base on the air tank")]
    public string pumpToast = "WARNING!  H2O PUMP DAMAGED";
    public string pumpPopupTitle = "H2O PUMP BROKEN";
    public string pumpPopupHeadline = "The scorpion broke your pump!";
    [TextArea] public string pumpPopupText = "Without it your oxygen runs out. Get to the base fast: its pipe gives you air.";
    public string pumpLine = "Quick, I need to find the base!";
    [Tooltip("How hard the blast throws the player (m/s)")]
    public float pumpBlastPush = 9f;
    public GameObject pumpExplosion;
    public float pumpExplosionScale = 0.6f;
    [Tooltip("Said when the first sting cracks the pump (it starts leaking)")]
    public string leakLine = "My pump is leaking!";
    public Color leakColor = new Color(0.78f, 0.95f, 1f, 1f);
    [Tooltip("Vapour puffs per second at the first sting; every further sting adds half of it")]
    public float leakRate = 24f;
    [Tooltip("The leak runs at least this long before the pump blows (s). If the scorpion never stung, it starts when it dies")]
    public float leakMinTime = 1.6f;
    [TextArea] public string baseCaption = "YOUR BASE: ITS PIPE GIVES YOU AIR";
    public string airGoal = "RUN TO THE BASE";
    [Tooltip("Seconds of air for this run (back to normal once the pipe is on)")]
    public float brokenPumpAir = 10f;
    public string reliefLine = "Thank god... our oxygen is refilled!";
    [Tooltip("Once plugged in, the player can't leave the pipe ring (snap back instead of popping off)")]
    public bool lockRing = true;
    [Tooltip("Leaving the ring is allowed again when the tutorial is done")]
    public bool unlockRingAtEnd = true;

    [Header("5 Shovel")]
    public string shovelGoal = "PICK UP THE SHOVEL";

    [Header("6 Sand")]
    public string sandGoal = "CLEAR THE SAND PILE";

    [Header("7 - 10 Bricks and the base")]
    public string buildGoal = "REPAIR THE BRICK MAKER";
    public string buildLine = "With that I can make bricks.";
    public string unloadGoal = "PUT THE SAND IN";
    public string bricksGoal = "PICK UP THE BRICKS";
    public string upgradeGoal = "UPGRADE THE BASE";
    public string endLine = "More room! Now let's fix that rover.";

    [Header("Rewards (coins)")]
    public int stepCoins = 5;
    public int sandCoins = 10;
    public int finalCoins = 20;

    [Header("Goal icons")]
    public Sprite iconShip;
    public Sprite iconGoal;
    public Sprite iconEnemy;
    public Sprite iconBase;
    public Sprite iconShovel;
    public Sprite iconSand;
    public Sprite iconBrick;
    public Sprite iconBrickMaker;
    [Header("Popup pictures")]
    public Sprite popupScorpion;
    public Sprite popupPump;

    static readonly Color Alert = new Color(1f, 0.3f, 0.25f);

    PipeTether pipe;
    AirSupply air;
    PlayerTools tools;
    SuctionGun tank;
    // things changed for the tutorial, to put back
    bool ringChanged, ringWas, airChanged, shipOk, upgraded;
    // testing
    bool startSkipped, skipStep;
    EnemySpider tutorialEnemy;
    float airWas;

    // ------------------------------------------------------------------ goal card label + reward

    const int StepCount = 10;

    static string GoalLabel(Step s)
    {
        int n = StepNumber(s);
        return n > 0 ? "STEP " + n + " OF " + StepCount : null;
    }

    static int StepNumber(Step s)
    {
        switch (s)
        {
            case Step.Ship: return 1;
            case Step.Reveal: return 2;
            case Step.Walk: case Step.Enemy: return 3;
            case Step.Air: return 4;
            case Step.Shovel: return 5;
            case Step.Sand: return 6;
            case Step.Build: return 7;
            case Step.Unload: return 8;
            case Step.Bricks: return 9;
            case Step.Upgrade: return 10;
            default: return 0;
        }
    }

    /// What finishing the step pays (the numbers its GoalBanner.Complete call uses).
    int GoalReward(Step s)
    {
        switch (s)
        {
            case Step.Ship: case Step.Enemy: case Step.Air: case Step.Shovel: case Step.Build: case Step.Unload: case Step.Bricks: return stepCoins;
            case Step.Sand: return sandCoins;
            case Step.Upgrade: return finalCoins;
            default: return 0;
        }
    }

    // ------------------------------------------------------------------ lifecycle

    void Awake()
    {
        Instance = this;
        if (!playTutorial) { enabled = false; return; }
        if (DevStart.SkipTutorial || alwaysSkip)
        {
            // testing: start as if the tutorial was already played. Not Running, so the base etc. start known
            startSkipped = true;
            if (player == null) { var pc = FindFirstObjectByType<JoystickPlayerController>(); if (pc != null) player = pc.transform; }
            if (player != null) MovePlayer(EndSpot(), true);   // before the cameras look at it
            return;
        }
        Running = true;
        // the goal card's small label and reward: "STEP 4 OF 10", +5
        GoalBanner.LabelFor = () => Running ? GoalLabel(Current) : null;
        GoalBanner.RewardFor = () => Running ? GoalReward(Current) : 0;
        PlayerHealthHUD.BarHidden = true;   // comes on when the tutorial is done
        HomeBase.SandBlocked = true;        // the sand has to go into the brick maker
        SuctionGun.NeverFull = true;        // ... and a full bag must not stop him from clearing the pile
        ShipPanel.Acknowledged += OnShipOk;
        BaseUpgradePanel.Upgraded += OnUpgraded;
    }

    void Start()
    {
        if (startSkipped) { StartSkipped(); return; }
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc != null) player = pc.transform;
        }
        if (player == null) { Finish(false); return; }
        if (ship == null) ship = CrashedShip.Instance;
        tools = player.GetComponent<PlayerTools>();
        tank = FindFirstObjectByType<SuctionGun>();
        if (BaseUpgradePanel.Instance != null) BaseUpgradePanel.Instance.available = false;
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ShipPanel.Acknowledged -= OnShipOk;
        BaseUpgradePanel.Upgraded -= OnUpgraded;
        if (Running) { PutBack(); Running = false; }
    }

    void OnShipOk() => shipOk = true;
    void OnUpgraded(int level) => upgraded = true;

    /// Debug: ends the tutorial where it is. The player gets the shovel and the brick maker is built.
    public static void SkipAll()
    {
        var t = Instance;
        if (t == null || !Running) return;
        t.StopAllCoroutines();
        InfoPopup.CloseNow();
        t.ApplyEndState(true, true);
        t.Finish(false);
        GameToast.Show("TUTORIAL SKIPPED", Color.white);
    }

    /// Debug: finishes the current goal (does what the player would have done) and the tutorial goes on to the next one.
    public static void SkipStep()
    {
        var t = Instance;
        if (t == null || !Running) { if (!Journey.SkipGoal()) KeeperRescue.SkipStep(); return; }   // after the tutorial: the journey's goals
        t.skipStep = true;
        InfoPopup.CloseNow();
        switch (Current)
        {
            case Step.Enemy:
                t.KillTutorialEnemy();
                break;
            case Step.Air:
                if (t.home != null) t.MovePlayer(t.home.transform.position + Vector3.back * 2.5f, false);   // the pipe grabs him
                break;
            case Step.Shovel:
                if (t.tools != null && !t.tools.hasSandTool) t.tools.Give(PlayerTool.Shovel);
                if (t.shovel != null) { Destroy(t.shovel.gameObject); t.shovel = null; }
                break;
            case Step.Sand:
                if (t.sandField != null) t.sandField.gameObject.SetActive(false);
                break;
            case Step.Build:
                if (t.brickSite != null) t.brickSite.CompleteNow();
                break;
            case Step.Unload:
                if (t.tank != null) t.tank.DevSetStored(0f);
                break;
            case Step.Bricks:
                var bp = BaseUpgradePanel.Instance;
                var eco = Economy.Instance;
                int need = bp != null ? Mathf.Max(1, bp.NextCost) : 10;
                if (eco != null && eco.bricks < need) eco.Add(ResourceKind.Bricks, need - eco.bricks);
                break;
            case Step.Upgrade:
                if (t.pipe != null && !t.upgraded) t.pipe.SetLevel(t.pipe.level + 1);
                t.upgraded = true;
                break;
        }
        GameToast.Show("SKIPPED: " + Current.ToString().ToUpper(), Color.white);
    }

    // ------------------------------------------------------------------ skipping (testing)

    /// AutoMars > Skip Tutorial On Play: the scene starts in the state the tutorial leaves behind.
    void StartSkipped()
    {
        if (player == null) return;
        tools = player.GetComponent<PlayerTools>();
        tank = FindFirstObjectByType<SuctionGun>();
        MovePlayer(EndSpot(), true);   // again, now that the ground mesh is there
        ApplyEndState(false, false);   // (BaseDiscovery shows the base by itself when no tutorial runs)
        int coins = 7 * stepCoins + sandCoins + finalCoins + enemyCoins - (brickSite != null ? brickSite.coinCost : 0);
        if (coins > 0 && Economy.Instance != null) Economy.Instance.Add(ResourceKind.Coins, coins);   // what the goals would have paid
        Current = Step.Done;
        if (!alwaysSkip) GameToast.Show("TUTORIAL SKIPPED (AutoMars > Skip Tutorial On Play)", Color.white);
    }

    /// What the tutorial leaves behind: shovel, sand pile gone, brick maker built, the pump gone (on the base pipe), base upgraded once.
    void ApplyEndState(bool moveToBase, bool revealBase)
    {
        if (player == null) return;
        if (tools == null) tools = player.GetComponent<PlayerTools>();
        if (pipe == null) pipe = PipeTether.Instance;
        KillTutorialEnemy();
        if (moveToBase) MovePlayer(EndSpot(), true);
        if (tools != null && !tools.hasSandTool) tools.Give(PlayerTool.Shovel);
        if (shovel != null) { Destroy(shovel.gameObject); shovel = null; }
        if (sandField != null && !sandField.IsCleared) sandField.gameObject.SetActive(false);
        if (brickSite != null && brickSite.state != OutpostState.Built) brickSite.CompleteNow();
        if (revealBase && baseDiscovery != null && !baseDiscovery.Discovered) baseDiscovery.Reveal();
        if (pipe != null)
        {
            if (pipe.PackWorn) { var pack = pipe.BreakPack(); if (pack != null) Destroy(pack); }
            if (pipe.level < 2) pipe.SetLevelQuiet(2);
        }
        if (endGoal != null && endGoal.GetComponent<FogRevealer>() == null)
            endGoal.gameObject.AddComponent<FogRevealer>().radius = GoalReveal.Instance != null ? GoalReveal.Instance.keepLitRadius : 3.5f;   // as after the diamond reveal
    }

    void KillTutorialEnemy()
    {
        if (tutorialEnemy == null || tutorialEnemy.Health == null || tutorialEnemy.Health.IsDead) return;
        tutorialEnemy.Health.invulnerable = false;
        tutorialEnemy.Health.Kill();
    }

    /// Where the tutorial ends: the skip spawn point, else next to the base on the brick maker's side (inside the pipe ring).
    Vector3 EndSpot()
    {
        if (skipSpawnPoint != null) return skipSpawnPoint.position;
        Transform b = home != null ? home.transform : null;
        if (b == null) return player.position;
        Vector3 toward = brickSite != null ? Flat(brickSite.transform.position - b.position) : Vector3.back;
        if (toward.sqrMagnitude < 0.01f) toward = Vector3.back;
        toward.Normalize();
        return b.position + toward * 3f + Vector3.Cross(Vector3.up, toward) * 2f;
    }

    void MovePlayer(Vector3 p, bool faceBrickMaker)
    {
        if (player == null) return;
        p.y = GroundUtil.Height(p, p.y) + 0.05f;
        var cc = player.GetComponent<CharacterController>();
        bool was = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false;
        player.position = p;
        if (faceBrickMaker && brickSite != null)
        {
            Vector3 f = Flat(brickSite.transform.position - p);
            if (f.sqrMagnitude > 0.01f) player.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
        }
        if (cc != null) cc.enabled = was;
    }

    // ------------------------------------------------------------------ the steps

    IEnumerator Run()
    {
        var pc = player.GetComponent<JoystickPlayerController>();
        var hp = player.GetComponent<Health>();
        yield return null;
        while (CrashArrival.Active || UIState.Cinematic) yield return null;
        yield return new WaitForSeconds(0.8f);
        pipe = PipeTether.Instance;
        air = player.GetComponent<AirSupply>();

        // 1 ---- the wreck: walk there, read the popup, OK
        Current = Step.Ship; skipStep = false;
        if (ship != null && !ship.repaired)
        {
            GoalBanner.Show(shipGoal, iconShip);
            GuideArrow.Point(ship.transform, Mathf.Max(1f, ship.interactRadius - 0.8f));
            TutorialHand.ShowDrag();
            while (ship != null && !ship.Visited && !skipStep) yield return null;
            TutorialHand.Hide();
            GuideArrow.Clear();
            yield return GoalBanner.Complete(stepCoins);
            GoalBanner.Show(shipOkGoal, iconShip);
            var sp = ShipPanel.Instance;
            while (!shipOk && !skipStep)
            {
                bool showing = sp != null && sp.Showing;
                if (showing) { GuideArrow.Clear(); TutorialHand.ShowTap(sp.ButtonRect); }
                else { if (TutorialHand.Tapping) TutorialHand.Hide(); GuideArrow.Point(ship.transform, Mathf.Max(1f, ship.interactRadius - 0.8f)); }
                yield return null;
            }
            TutorialHand.Hide();
            GuideArrow.Clear();
            GoalBanner.Hide();
        }
        TutorialHand.Hide();

        // 2 ---- the camera shows the diamond
        Current = Step.Reveal; skipStep = false;
        var reveal = GoalReveal.Play();
        if (reveal != null) yield return reveal;
        PlayerSpeech.Say(revealLine, 2.2f);

        // 3 ---- walking on: the scorpion
        Current = Step.Walk; skipStep = false;
        GoalBanner.Show(walkGoal, iconGoal);
        if (endGoal != null) GuideArrow.Point(endGoal, 3f);
        Vector3 from = player.position, walked;
        Vector3 shipPos = ship != null ? ship.transform.position : player.position;
        do
        {
            yield return null;
            walked = Flat(player.position - from);
        }
        while (!skipStep && (walked.magnitude < moveBeforeAttack || Flat(player.position - shipPos).magnitude < enemyAfterShipDistance));

        Current = Step.Enemy; skipStep = false;
        var enemy = SpawnEnemy(SpawnPoint(walked.normalized), pc);
        tutorialEnemy = enemy;
        if (enemy != null)
        {
            var eh = enemy.Health;
            // it comes out of the dark; once it is on screen the game stops and warns the player
            for (float t = 0f; t < 10f && enemy != null && !skipStep && !Seen(enemy.transform.position); t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.1f);
            GuideArrow.Clear();
            GoalBanner.Hide();
            if (!skipStep) yield return InfoPopup.ShowAndWait(enemyPopupTitle, enemyPopupHeadline, enemyPopupText, popupScorpion != null ? popupScorpion : iconEnemy, InfoPopup.Danger);
            PlayerSpeech.Say(enemyLine, 1.6f, true);

            bool stung = false;
            float guard = enemyGuardTime;
            Action<float, GameObject> onPlayerHit = (amount, src) => { if (enemy != null && src == enemy.gameObject) { stung = true; LeakMore(); } };
            if (hp != null) hp.OnDamaged += onPlayerHit;
            GoalBanner.Show(enemyGoal, iconEnemy, () => eh != null ? 1f - eh.Fraction : 1f);
            Vector3 last = enemy.transform.position;
            while (enemy != null && eh != null && !eh.IsDead && !skipStep)
            {
                last = enemy.transform.position;
                guard -= Time.deltaTime;
                // it gets its sting in first: until then (for a few seconds) the last third of its HP holds
                eh.invulnerable = !stung && guard > 0f && eh.Fraction <= 0.34f;
                yield return null;
            }
            if (hp != null) hp.OnDamaged -= onPlayerHit;
            if (enemyCoins > 0) CoinFly.BurstWorld(last + Vector3.up * 0.6f, enemyCoins, 7);
            yield return GoalBanner.Complete(stepCoins);
        }

        // 4 ---- the pump is broken: to the base on the air tank
        Current = Step.Air; skipStep = false;
        if (pipe != null && pipe.PackWorn)
        {
            // the leak gets worse, then the pump blows
            if (leak == null) LeakMore();
            if (leak != null)
            {
                var em = leak.emission;
                em.rateOverTime = leakRate * 3f;
                OutpostFX.Puff(leak.transform.position, 0.4f, leakColor, 8);
            }
            yield return new WaitForSeconds(Mathf.Max(0.6f, leakMinTime - (Time.time - leakStart)));
            if (air != null) { airWas = air.airSeconds; airChanged = true; air.airSeconds = brokenPumpAir; air.Refill(); }
            AirSupply.NoDamage = true;
            StopLeak();
            var pack = pipe.BreakPack();
            PumpBlast(pack != null ? pack.transform.position : player.position + Vector3.up * 1.2f);
            GameToast.Show(pumpToast, Alert);
            if (pack != null) StartCoroutine(DropPack(pack));
            yield return new WaitForSeconds(1.1f);   // the pump tumbles off, the air circle comes up
            if (!skipStep) yield return InfoPopup.ShowAndWait(pumpPopupTitle, pumpPopupHeadline, pumpPopupText, popupPump, InfoPopup.Danger);
            // where to go: the camera flies to the base, which lights up, and back
            if (baseDiscovery != null && !baseDiscovery.Discovered)
            {
                var shot = skipStep ? null : GoalReveal.PlayAt(baseDiscovery.transform, baseCaption, 0f, BaseLightsUp);
                if (shot != null) yield return shot;
                else baseDiscovery.Reveal();
            }
            if (air != null) air.Refill();
            PlayerSpeech.Say(pumpLine, 2.4f, true);

            Transform baseT = home != null ? home.transform : pipe.transform;
            float far = Mathf.Max(0.5f, Outside(baseT));
            GoalBanner.Show(airGoal, iconBase, () => 1f - Mathf.Clamp01(Outside(baseT) / far), () => Mathf.CeilToInt(Outside(baseT)) + " m");
            GuideArrow.Point(baseT, pipe.Range);
            yield return null;
            yield return null;
            while (pipe != null && (pipe.Detached || pipe.Catching)) yield return null;
            GuideArrow.Clear();
            if (lockRing && pipe != null) { ringWas = pipe.unplugAtFullStretch; ringChanged = true; pipe.unplugAtFullStretch = false; }
            yield return new WaitForSeconds(0.6f);   // the pipe pulls him in, the tank fills
            if (airChanged && air != null) { air.airSeconds = airWas; airChanged = false; }
            PlayerSpeech.Say(reliefLine, 2.8f);
            yield return GoalBanner.Complete(stepCoins);
        }

        // 5 ---- the shovel in the ground
        Current = Step.Shovel; skipStep = false;
        if (shovel != null && tools != null && !tools.hasSandTool)
        {
            GoalBanner.Show(shovelGoal, iconShovel);
            GuideArrow.Point(shovel.transform, 0.8f);
            while (tools != null && !tools.hasSandTool) yield return null;
            GuideArrow.Clear();
            yield return GoalBanner.Complete(stepCoins);
        }

        // 6 ---- dig the sand pile away
        Current = Step.Sand; skipStep = false;
        if (sandField != null && sandField.isActiveAndEnabled && !sandField.IsCleared)
        {
            GoalBanner.Show(sandGoal, iconSand, () => sandField != null ? sandField.Progress : 1f);
            GuideArrow.Point(sandField.transform, Mathf.Max(sandField.size.x, sandField.size.y) * 0.5f + 0.5f);
            while (sandField != null && sandField.isActiveAndEnabled && !sandField.IsCleared) yield return null;
            GuideArrow.Clear();
            yield return GoalBanner.Complete(sandCoins);
        }

        // 7 ---- the ruin of the brick maker lay under the sand: repair it (its popup asks for coins)
        Current = Step.Build; skipStep = false;
        if (brickSite != null && brickSite.state != OutpostState.Built)
        {
            var eco = Economy.Instance;
            if (eco != null && eco.coins < brickSite.coinCost) eco.Add(ResourceKind.Coins, brickSite.coinCost - eco.coins);   // never stuck for coins
            while (brickSite.state == OutpostState.Buried) yield return null;   // (the sand was the last thing on it)
            GoalBanner.Show(buildGoal, iconBrickMaker, () => brickSite.RepairProgress, () => brickSite.state == OutpostState.Repairing ? "REPAIRING" : Mathf.RoundToInt(brickSite.RepairProgress * 100f) + "%");
            var op = OutpostPanel.Instance;
            while (brickSite.state != OutpostState.Built)
            {
                bool popup = op != null && op.Shown == brickSite && brickSite.state == OutpostState.Ruin;
                if (popup) { GuideArrow.Clear(); TutorialHand.ShowTap(op.ButtonRect); }
                else
                {
                    if (TutorialHand.Tapping) TutorialHand.Hide();
                    if (brickSite.state == OutpostState.Ruin) GuideArrow.Point(brickSite.transform, 1.2f);
                    else GuideArrow.Clear();
                }
                yield return null;
            }
            TutorialHand.Hide();
            GuideArrow.Clear();
            yield return new WaitForSeconds(0.6f);
            PlayerSpeech.Say(buildLine, 2.2f);
            yield return GoalBanner.Complete(stepCoins);
        }

        // 8 ---- pour the sand into the machine
        Current = Step.Unload; skipStep = false;
        if (brickMaker != null && brickMaker.sandInput != null && tank != null && tank.Stored > 0.01f)
        {
            float start = Mathf.Max(0.01f, tank.Stored);
            GoalBanner.Show(unloadGoal, iconSand, () => tank != null ? 1f - Mathf.Clamp01(tank.Stored / start) : 1f);
            GuideArrow.Point(brickMaker.sandInput, brickMaker.inputRadius * 0.6f);
            while (tank != null && tank.Stored > 0.01f) yield return null;
            GuideArrow.Clear();
            yield return GoalBanner.Complete(stepCoins);
        }
        HomeBase.SandBlocked = false;
        SuctionGun.NeverFull = false;

        // 9 ---- pick the bricks up
        Current = Step.Bricks; skipStep = false;
        var panel = BaseUpgradePanel.Instance;
        int need = panel != null ? Mathf.Max(1, panel.NextCost) : 10;
        var economy = Economy.Instance;
        if (brickMaker != null && economy != null && economy.bricks < need)
        {
            Func<int> have = () => Economy.Instance != null ? Economy.Instance.bricks : 0;
            GoalBanner.Show(bricksGoal, iconBrick, () => have() / (float)need, () => Mathf.Min(have(), need) + "/" + need);
            GuideArrow.Point(brickMaker.padCenter != null ? brickMaker.padCenter : brickMaker.transform, brickMaker.collectRadius * 0.7f);
            float idle = 0f;
            while (have() < need)
            {
                // the field gave too little sand for the upgrade: top it up so the tutorial never gets stuck
                idle = brickMaker.Busy || brickMaker.PadCount > 0 ? 0f : idle + Time.deltaTime;
                if (idle > 1.5f) { Economy.Instance.Add(ResourceKind.Bricks, need - have()); break; }
                yield return null;
            }
            GuideArrow.Clear();
            yield return GoalBanner.Complete(stepCoins);
        }

        // 10 ---- upgrade the base: the ring grows
        Current = Step.Upgrade; skipStep = false;
        if (panel != null && !panel.IsMax)
        {
            panel.available = true;
            GoalBanner.Show(upgradeGoal, iconBase);
            Transform baseT = home != null ? home.transform : pipe != null ? pipe.transform : null;
            while (!upgraded)
            {
                if (panel.Showing) { GuideArrow.Clear(); TutorialHand.ShowTap(panel.ButtonRect); }
                else
                {
                    if (TutorialHand.Tapping) TutorialHand.Hide();
                    if (baseT != null) GuideArrow.Point(baseT, home != null ? home.radius * 0.7f : 2f);
                }
                yield return null;
            }
            TutorialHand.Hide();
            GuideArrow.Clear();
            yield return null;
            while (pipe != null && pipe.Expanding) yield return null;   // the ring grows
            yield return GoalBanner.Complete(finalCoins);
        }

        Finish(true);
    }

    void Finish(bool completed)
    {
        PutBack();
        Running = false;
        Current = Step.Done;
        GuideArrow.Clear();
        TutorialHand.Hide();
        GoalBanner.Hide();
        if (completed)
        {
            GameToast.Show("TUTORIAL COMPLETE", new Color(0.5f, 1f, 0.45f));
            PlayerSpeech.Say(endLine, 2.8f);
        }
    }

    /// Everything the tutorial switched off comes back.
    void PutBack()
    {
        StopLeak();
        PlayerHealthHUD.BarHidden = false;
        AirSupply.NoDamage = false;
        HomeBase.SandBlocked = false;
        SuctionGun.NeverFull = false;
        if (BaseUpgradePanel.Instance != null) BaseUpgradePanel.Instance.available = true;
        if (airChanged && air != null) air.airSeconds = airWas;
        airChanged = false;
        if (ringChanged && pipe != null && unlockRingAtEnd) pipe.unplugAtFullStretch = ringWas;
        ringChanged = false;
    }

    // ------------------------------------------------------------------ 3 enemy

    /// Ahead of the player, out in the dark, inside the level.
    Vector3 SpawnPoint(Vector3 dir)
    {
        if (enemySpawnPoint != null) return enemySpawnPoint.position;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        Vector3 p = player.position + dir * enemySpawnDistance;
        p.x = Mathf.Clamp(p.x, -36f, 36f);
        p.z = Mathf.Clamp(p.z, -36f, 36f);
        return p;
    }

    /// On screen and in the player's sight (out of the dark).
    static bool Seen(Vector3 p)
    {
        var cam = Camera.main;
        if (cam == null) return true;
        Vector3 v = cam.WorldToViewportPoint(p + Vector3.up * 0.5f);
        bool onScreen = v.z > 0f && v.x > 0.06f && v.x < 0.94f && v.y > 0.12f && v.y < 0.88f;
        var fog = FogOfWar.Instance;
        return onScreen && (fog == null || fog.IsVisible(p));
    }

    EnemySpider SpawnEnemy(Vector3 pos, JoystickPlayerController pc)
    {
        var e = EnemySpider.Spawn(pos);
        if (e == null) return null;
        e.name = "Tutorial Enemy";
        float speed = (pc != null ? pc.moveSpeed : 5f) * enemySpeedFactor;
        e.runClipSpeed *= speed / Mathf.Max(0.1f, e.chaseSpeed);
        e.chaseSpeed = speed;
        e.detectRange = 80f;     // it knows where the player is from the start
        e.loseRange = 120f;
        e.leashRadius = 500f;
        e.respawnDelay = 0f;
        if (e.attacks != null)
            foreach (var a in e.attacks) a.damage = enemyDamage;
        e.Health.SetMax(enemyHP);
        // a small lit circle travels with it: it is seen coming out of the dark, well before it reaches the player
        if (enemyGlow > 0f) e.gameObject.AddComponent<FogRevealer>().radius = enemyGlow;
        return e;
    }

    // ------------------------------------------------------------------ 4 pump

    // ------------------------------------------------------------------ the pump leaks (after the first sting)

    ParticleSystem leak;
    float leakStart = -1f;

    /// First call: the pump cracks and a jet of vapour hisses out of it (with a line). Every further call: more of it.
    void LeakMore()
    {
        if (leak != null)
        {
            var em0 = leak.emission;
            em0.rateOverTime = em0.rateOverTime.constant + leakRate * 0.5f;
            OutpostFX.Puff(leak.transform.position, 0.3f, leakColor, 5);
            return;
        }
        if (pipe == null || pipe.Pump == null) return;
        Transform pack = pipe.Pump.transform;
        var rs = pack.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(pack.position, Vector3.one * 0.3f);
        foreach (var r in rs) b.Encapsulate(r.bounds);

        var go = new GameObject("Pump Leak");
        go.transform.SetParent(pack, false);
        go.transform.position = b.center + Vector3.up * b.extents.y * 0.55f - player.forward * b.extents.z * 0.4f + player.right * b.extents.x * 0.5f;
        go.transform.rotation = Quaternion.LookRotation((-player.forward * 0.7f + player.right * 0.6f + Vector3.up * 0.5f).normalized, Vector3.up);
        leak = go.AddComponent<ParticleSystem>();
        leak.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = leak.main;
        m.loop = true;
        m.playOnAwake = false;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.36f);   // (its own scale: the pack it sits on is scaled down)
        m.startColor = new ParticleSystem.MinMaxGradient(leakColor, new Color(1f, 1f, 1f, 0.9f));
        m.gravityModifier = -0.2f;
        m.maxParticles = 250;
        var em = leak.emission;
        em.rateOverTime = leakRate;
        em.SetBursts(new[] { new ParticleSystem.Burst(0.2f, 4, 8, 0, 0.45f) });   // it sputters
        var sh = leak.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 16f;
        sh.radius = 0.03f;
        var lim = leak.limitVelocityOverLifetime;
        lim.enabled = true; lim.limit = 1.2f; lim.dampen = 0.1f;
        var sol = leak.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.4f)));
        var col = leak.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.65f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = Resources.Load<Material>("FX/ParticleSoft");
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        leak.Play();
        leakStart = Time.time;

        // the crack: a pop of vapour and a few drops
        OutpostFX.Puff(go.transform.position, 0.35f, leakColor, 6);
        CombatFX.Hit(go.transform.position, go.transform.forward, leakColor, 0.7f);
        PlayerSpeech.Say(leakLine, 2f, true);
    }

    /// The leak stops (the pump blows / the tutorial ends): what is in the air drifts away.
    void StopLeak()
    {
        if (leak == null) return;
        leak.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        leak.transform.SetParent(null, true);
        Destroy(leak.gameObject, 1.5f);
        leak = null;
    }

    /// The pump on the back blows: fire ball, water spray, smoke, red flash, a hard shake, the player thrown forward.
    void PumpBlast(Vector3 at)
    {
        if (pumpExplosion != null)
        {
            var fx = Instantiate(pumpExplosion, at, Quaternion.identity);
            fx.transform.localScale *= pumpExplosionScale;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>()) { var m = ps.main; m.scalingMode = ParticleSystemScalingMode.Hierarchy; }
            Destroy(fx, 5f);
        }
        CombatFX.Explode(at, 0.9f, new Color(1f, 0.55f, 0.2f));
        Color water = new Color(0.45f, 0.85f, 1f);
        for (int i = 0; i < 4; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 90f + 30f, 0f) * Vector3.forward + Vector3.up * 0.8f;
            CombatFX.Hit(at + dir * 0.2f, dir, water, 1.3f);
        }
        PlayerHealthHUD.Flash(1f);
        CameraShake.Kick(0.9f, Vector3.up, 0.3f);
        var pc = player.GetComponent<JoystickPlayerController>();
        if (pc != null)
        {
            Vector3 f = player.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
            pc.Push((f.normalized + player.right * 0.3f).normalized * pumpBlastPush);   // thrown forward, a little sideways
        }
    }

    /// While the camera looks at the base: it lights up.
    IEnumerator BaseLightsUp()
    {
        yield return new WaitForSeconds(0.25f);
        var grow = baseDiscovery.Reveal();
        if (grow != null) yield return grow;
        yield return new WaitForSeconds(0.5f);
    }

    /// Metres between the player and the edge of the base's pipe ring (0 = inside).
    float Outside(Transform baseT)
    {
        if (baseT == null || pipe == null || player == null) return 0f;
        return Mathf.Max(0f, Flat(player.position - baseT.position).magnitude - pipe.Range);
    }

    /// The broken pump tumbles off the back, lands behind the player and lies there, smoking.
    IEnumerator DropPack(GameObject pack)
    {
        Transform t = pack.transform;
        Vector3 from = t.position;
        Quaternion rot = t.rotation;
        Vector3 back = -player.forward;
        Vector3 to = player.position + back * 1.1f + player.right * 0.35f;
        to.y = GroundUtil.Height(to, player.position.y) + 0.12f;
        Color spark = new Color(1f, 0.6f, 0.2f);
        CombatFX.Hit(from, back, spark, 1.4f);
        Vector3 axis = (player.right + Vector3.up * 0.3f).normalized;
        for (float u = 0f; u < 1f; u += Time.deltaTime / 0.55f)
        {
            if (t == null) yield break;
            t.position = Vector3.Lerp(from, to, u) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * 0.7f);
            t.rotation = Quaternion.AngleAxis(u * 320f, axis) * rot;
            yield return null;
        }
        if (t == null) yield break;
        t.position = to;
        t.rotation = Quaternion.Euler(80f, rot.eulerAngles.y + 40f, 0f);   // on its side
        CombatFX.Hit(to, Vector3.up, spark, 1.2f);
        var smoke = new GameObject("Broken Pump Smoke");
        smoke.transform.position = to;
        CombatFX.BrokenSmoke(smoke.transform, 0.25f);
        for (int i = 0; i < 3; i++)
        {
            yield return new WaitForSeconds(0.45f);
            CombatFX.Hit(to + Vector3.up * 0.2f, Vector3.up, spark, 0.8f);
        }
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
}
