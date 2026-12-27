using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

/// TEST PLAYER - plays the game by itself: follows the yellow trail, digs, smashes, fights and presses the buttons of the
/// popups. Use it after a change to see whether the whole journey can still be played to the end, and how long every
/// goal takes (each finished goal is written to the console).
/// Tools > AutoMars > Testing > Play Bot (switch it on in Play mode, again = off). It is no good fighter: a real player
/// does better.
public static class PlayBot
{
    public static bool On { get; private set; }
    /// Time runs this many times faster while the bot plays.
    public static float speed = 1f;
    /// Go here instead of following the trail.
    public static Vector3? goTo;
    /// He walks past enemies instead of fighting them.
    public static bool coward;
    /// What happened, with times.
    public static readonly StringBuilder diary = new StringBuilder();
    public static string doing = "";

    static JoystickPlayerController pc;
    static int frame, knocked;
    static float clickAt, wayAt, cellsAt, stuckAt, goalAt, backAt;
    static Vector3 wayTo, stuckPos;
    static readonly List<Vector3> way = new List<Vector3>();
    static readonly Dictionary<long, float> cells = new Dictionary<long, float>();
    static readonly List<MaterialCost> bill = new List<MaterialCost>();
    static readonly Collider[] hits = new Collider[24];
    static string goal = "";
    static bool wasKO, breathless, unloading, farmTrail;
    static SuctionGun sandBag;
    static Vector3 wedgedAt, detour;
    static float wedgedSince, detourTill, swapAt;
    static Vector3 restAt;
    static float restSince;
    static readonly Dictionary<long, float> thin = new Dictionary<long, float>();

    /// He is after what is in it (or it stands in his way at the boulders).
    static bool WantsToSmash(MeleeTarget t)
    {
        if (!t.breakOnDeath) return false;
        if (t.GetComponent<MonsterNest>() != null || t.GetComponentInParent<CaveJobs>() != null || t.requiredLevel > 1) return true;
        if (!Trail(out Vector3 to, out float _)) return false;
        // what the trail leads to, or something else that is in the way right there
        return Flat(to - t.transform.position) < 1.2f || (farmTrail && Flat(to - pc.transform.position) < 2.2f);
    }
    static FieldInfo gInst, gOn, gTarget, gPoint, gRadius;

    [MenuItem("Tools/AutoMars/Testing/Play Bot (plays the game by itself, on or off)", priority = 60)]
    public static void Toggle() { if (On) Stop(); else Begin(); }

    public static void Begin()
    {
        if (On || !Application.isPlaying) return;
        On = true;
        diary.Length = 0;
        goal = ""; goalAt = Time.time; knocked = 0;
        way.Clear(); cells.Clear(); thin.Clear();
        // times of an earlier Play would hold him back (the project keeps statics from one Play to the next)
        clickAt = wayAt = cellsAt = backAt = detourTill = swapAt = 0f;
        stuckAt = wedgedSince = restSince = Time.time;
        stuckPos = wedgedAt = restAt = Vector3.zero;
        wasKO = breathless = unloading = farmTrail = false;
        pc = null; sandBag = null; frame = -1; doing = "";
        EditorApplication.update += Tick;
        Debug.Log("[Bot] plays");
    }

    public static void Stop()
    {
        if (!On) return;
        On = false;
        EditorApplication.update -= Tick;
        if (pc != null) pc.scriptedInput = Vector2.zero;
        if (Application.isPlaying && Time.timeScale > 0f) Time.timeScale = 1f;
        Debug.Log("[Bot] stops");
    }

    static void Tick()
    {
        if (!Application.isPlaying) { On = false; EditorApplication.update -= Tick; return; }
        if (Time.frameCount == frame) return;
        frame = Time.frameCount;
        if (pc == null) { pc = Object.FindFirstObjectByType<JoystickPlayerController>(); if (pc == null) return; }
        if (Time.timeScale > 0f && !Mathf.Approximately(Time.timeScale, speed)) Time.timeScale = speed;
        Write();
        Press();
        pc.scriptedInput = Vector2.zero;
        if (UIState.Cinematic || UIState.ModalOpen || PlayerHealth.KnockedOut || CrashArrival.Active) { doing = "waits"; stuckAt = Time.time; return; }
        Vector3 move = Think();
        // he pushes but does not get anywhere: a few steps in some other direction
        if (move.sqrMagnitude > 0.01f && Time.time > detourTill)
        {
            if (Flat(pc.transform.position - wedgedAt) > 1.2f) { wedgedAt = pc.transform.position; wedgedSince = Time.time; }
            else if (Time.time > wedgedSince + 9f)
            {
                wedgedSince = Time.time;
                for (int i = 0; i < 12; i++)
                {
                    Vector3 d = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                    if (!WalkMap.IsFree(pc.transform.position + d * 2f)) continue;
                    detour = d; detourTill = Time.time + Random.Range(1f, 2.2f); way.Clear();
                    break;
                }
            }
        }
        else if (move.sqrMagnitude <= 0.01f) wedgedSince = Time.time;
        if (Time.time < detourTill) { move = detour; doing = "finds a way round"; }
        if (move.sqrMagnitude < 0.01f) { stuckAt = Time.time; stuckPos = pc.transform.position; return; }
        // the joystick is relative to the camera
        var cam = Camera.main.transform;
        Vector3 f = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized, r = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
        pc.scriptedInput = Vector2.ClampMagnitude(new Vector2(Vector3.Dot(move, r), Vector3.Dot(move, f)), 1f);
    }

    /// Writes down every new goal with the time the last one took.
    static void Write()
    {
        var j = Journey.Instance;
        string g = KeeperRescue.Active != null ? "rescue" : AttackDirector.Attacking ? "attack: " + AttackDirector.Current.name
                 : TutorialFlow.Running ? "tutorial" : j != null && j.Current != null ? j.Index + " " + j.Current.name : j != null && j.Finished ? "all done" : "";
        if (PlayerHealth.KnockedOut && !wasKO) { knocked++; diary.AppendLine("    knocked out at " + pc.transform.position.ToString("F0") + " while " + doing); }
        wasKO = PlayerHealth.KnockedOut;
        if (g == goal) return;
        var e = Economy.Instance;
        string line = Mathf.RoundToInt(Time.time) + "s  '" + goal + "' took " + Mathf.RoundToInt(Time.time - goalAt) + "s" + (knocked > 0 ? ", knocked out " + knocked + "x" : "")
                    + (e != null ? "   [sand " + e.Get(ResourceKind.Sand) + " stone " + e.stone + " scrap " + e.scrap + " metal " + e.metal + " bricks " + e.bricks + " coins " + e.coins + "]" : "") + "  -> " + g;
        diary.AppendLine(line);
        Debug.Log("[Bot] " + line);
        goal = g; goalAt = Time.time; knocked = 0;
    }

    // ------------------------------------------------------------------ buttons

    static void Press()
    {
        if (Time.unscaledTime < clickAt) return;
        clickAt = Time.unscaledTime + 0.7f;
        if (InfoPopup.IsOpen) { InfoPopup.Instance.button.onClick.Invoke(); return; }
        if (UIState.Cinematic || PlayerHealth.KnockedOut) return;
        // the cave: in for the core, and out again once he has it
        foreach (var door in CavePortal.All)
        {
            if (door == null || !door.PlayerInside) continue;
            var jo = Journey.Instance;
            bool wants = door.kind == CavePortal.Kind.Entrance ? jo != null && jo.Current != null && jo.Current.kind == Journey.Kind.CaveCore : CaveTrip.HasDiamond;
            if (wants && door.Press()) return;
        }
        var s = ShipPanel.Instance;
        if (s != null && s.Showing && s.button != null) { s.button.onClick.Invoke(); return; }
        var r = RoverPanel.Instance;
        if (r != null && r.Showing) { r.button.onClick.Invoke(); return; }
        var b = BaseUpgradePanel.Instance;
        if (b != null && b.Showing && b.CanAfford && b.button != null) { b.button.onClick.Invoke(); return; }
        var o = OutpostPanel.Instance;
        if (o == null || !o.Covering || o.button == null) return;
        foreach (var site in OutpostSite.All)
        {
            if (site == null || !site.PlayerInside) continue;
            bool pay = false;
            if (site.state == OutpostState.Ruin) { site.RepairBill(bill); pay = Bill.CanPay(bill); }
            else if (site.state == OutpostState.Built && site.Offers && !site.KeeperAway) pay = OutpostOffer.CanAfford(site.kind);
            if (pay) { o.button.onClick.Invoke(); return; }
        }
    }

    // ------------------------------------------------------------------ what to do now

    static bool Sees(Health h) => FogOfWar.Instance == null || FogOfWar.Instance.IsVisible(h.transform.position);

    static Vector3 Think()
    {
        Vector3 me = pc.transform.position;
        var w = PlayerWeapon.Instance != null ? PlayerWeapon.Instance.weapon : null;

        // out of air soon: that comes before any fight
        var lungs = AirSupply.Instance;
        bool gasping = lungs != null && !CaveTrip.InCave && lungs.Outside && !Oasis.At(me) && lungs.SecondsLeft < Mathf.Max(3f, AwayFromAir(me) / 3f + 2f);
        if (gasping) breathless = true;

        // a red marker on the ground: out of it, as soon as he has seen it
        if (BossTelegraph.Danger(me, 0.75f, out Vector3 dodge, 0.25f))
        {
            if (!WalkMap.IsFree(me + dodge * 1.4f))
            {
                Vector3 other = Vector3.Cross(Vector3.up, dodge);
                dodge = WalkMap.IsFree(me + other * 1.6f) ? other : WalkMap.IsFree(me - other * 1.6f) ? -other : dodge;
            }
            doing = "gets out of the marker";
            return dodge;
        }

        bool fleeing = CaveTrip.InCave && CaveWaves.Instance != null && CaveWaves.Instance.Current == CaveWaves.Phase.Escape;   // out of the cave: run, don't fight
        if (!coward && !fleeing && w != null && !gasping)
        {
            // the other weapon is made for these: he takes that one (the HUD tells a player the same)
            if (PlayerWeapon.Instance.OtherFitsBetter && Time.time > swapAt) { swapAt = Time.time + 2f; PlayerWeapon.Instance.SelectSlot(1 - PlayerWeapon.Instance.Slot); w = PlayerWeapon.Instance.weapon; }
            Health near = null; float best = float.MaxValue;
            foreach (var h in Health.All(Team.Enemy))
            {
                if (h == null || !h.Targetable) continue;
                float c = Flat(h.transform.position - me), d = c - h.hitRadius;
                if (d >= best || c >= w.range * 0.97f || !Sees(h)) continue;   // (in the dark he can't aim at it: on, until he sees it)
                bool clear = EnemyTraits.KindOf(h) == EnemyClass.Flying ? Targeting.HasLineOfSight(me + Vector3.up * 1.2f, h) : WalkMap.FreeLine(me, h.transform.position);
                if (clear) { best = d; near = h; }
            }
            if (near != null)
            {
                var ph = PlayerHealth.Instance;
                bool hurt = ph != null && ph.Health.Fraction < 0.55f;
                Vector3 away = me - near.transform.position; away.y = 0f;
                // step back from the big ones and when hurt, a second at a time
                if (best < (hurt ? 2.6f : 1.2f) && EnemyTraits.KindOf(near) != EnemyClass.Flying && Time.time > backAt + 1.6f) backAt = Time.time;
                if (Time.time < backAt + 0.7f && WalkMap.IsFree(me + away.normalized * 1.6f)) { doing = "steps back from " + near.name; return away.normalized; }
                // something spits at him: a side step every now and then, as a player does
                bool spat = false;
                // a drone's red line stands on him: out of it (a player sees most of them, not every one)
                foreach (var dr in EnemyDrone.All)
                {
                    if (dr == null || !dr.Loading || PlayerHealth.Instance == null || dr.Target != PlayerHealth.Instance.Health || Mathf.FloorToInt(Time.time / 1.6f) % 4 == 3) continue;
                    Vector3 off = Vector3.Cross(Vector3.up, (me - dr.transform.position).normalized);
                    if (!WalkMap.IsFree(me + off * 1.6f)) off = -off;
                    if (WalkMap.IsFree(me + off * 1.6f)) { doing = "steps out of a drone's line"; off.y = 0f; return off.normalized; }
                }
                foreach (var h in Health.All(Team.Enemy))
                {
                    if (h == null || !h.Targetable || Flat(h.transform.position - me) > 11f) continue;
                    var sp = h.GetComponent<EnemySpider>();
                    if ((sp != null && sp.spit != null && sp.spit.on) || EnemyTraits.KindOf(h) == EnemyClass.Boss) { spat = true; break; }
                }
                if (spat && Time.time % 1.5f < 0.55f)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, away.normalized) * (Mathf.FloorToInt(Time.time / 4.5f) % 2 == 0 ? 1f : -1f);
                    if (!WalkMap.IsFree(me + side * 1.8f)) side = -side;
                    if (WalkMap.IsFree(me + side * 1.8f)) { doing = "dodges"; return side; }
                }
                doing = "fights " + near.name;
                return Vector3.zero;
            }
        }

        // heal and breathe first, until the tank is full again
        var air = AirSupply.Instance;
        if (air == null || CaveTrip.InCave || goTo != null) breathless = false;
        else if (breathless) breathless = air.SecondsLeft < air.TotalSeconds * 0.96f;
        else breathless = air.Outside && !Oasis.At(me) && air.SecondsLeft < Mathf.Max(2.2f, AwayFromAir(me) / 3.2f + 1.2f);
        if (breathless)
        {
            Vector3 safe = Safe(me);
            doing = "runs for air";
            return Walk(me, safe, 1f);
        }
        if (goTo != null) { doing = "goes to " + goTo.Value.ToString("F0"); return Walk(me, goTo.Value, 0.6f); }

        // an attack is on and nobody is in reach: he goes for the last ones, as a player does
        if (AttackDirector.Attacking && !coward)
        {
            Health last = null; float ld = float.MaxValue;
            foreach (var h in AttackDirector.Alive) if (h != null && !h.IsDead && Flat(h.transform.position - me) < ld) { ld = Flat(h.transform.position - me); last = h; }
            if (last != null && ld < 16f) { doing = "goes for " + last.name; return Walk(me, last.transform.position, 2f); }
        }

        // the bag is full and nobody says where to empty it (a rescue has its own goals)
        if (sandBag == null) sandBag = Object.FindFirstObjectByType<SuctionGun>(FindObjectsInactive.Include);
        if (sandBag != null && !CaveTrip.InCave && !TutorialFlow.Running)
        {
            if (sandBag.IsFull && Time.time - SuctionGun.RefusedAt < 2f) unloading = true;
            if (sandBag.Stored < 1f) unloading = false;
            if (unloading && (KeeperRescue.Active != null || sandBag.Unloading))
            {
                doing = "empties the bag";
                Vector3 home = me; float hd = float.MaxValue;
                foreach (var h in HomeBase.All) if (h != null && BaseDiscovery.Known(h) && Flat(h.transform.position - me) < hd) { hd = Flat(h.transform.position - me); home = h.transform.position; }
                return hd < 3.2f ? Vector3.zero : Walk(me, home, 2.6f);
            }
        }
        // next to something to smash: he only swings while the joystick is released
        var pick = pc.GetComponent<PlayerMelee>();
        if (pick != null && pick.enabled && pick.Target != null && !pick.Target.TooHardFor(pick.power) && WantsToSmash(pick.Target)) { doing = "smashes " + pick.Target.name; return Vector3.zero; }

        // places the trail only points at roughly
        var j = Journey.Instance;
        if (j != null && j.Current != null && !CaveTrip.InCave && KeeperRescue.Active == null && !AttackDirector.Attacking)
        {
            if (j.Current.kind == Journey.Kind.BlastRock && j.Current.thing != null)
            {
                var rock = j.Current.thing.GetComponent<TntRock>();
                if (rock != null && rock.Current == TntRock.Phase.NeedsCharge && Pays(rock.cost)) { doing = "charges the rock"; return Walk(me, rock.transform.TransformPoint(rock.ringOffset), 0.4f); }
            }
            if (j.Current.kind == Journey.Kind.Pump && j.Current.thing != null)
            {
                var p = j.Current.thing.GetComponent<PumpMission>();
                PipeSection next = null; float bd = float.MaxValue;
                if (p != null && p.sections != null)
                    foreach (var s in p.sections)
                    {
                        if (s == null || s.Current == PipeSection.State.Built) continue;
                        if (!Pays(s.Current == PipeSection.State.Broken ? s.RepairCost() : s.cost)) continue;
                        float d = Flat(s.transform.position - me);
                        if (d < bd) { bd = d; next = s; }
                    }
                if (next != null && bd < 13f) { doing = "builds the pipe"; return Walk(me, next.transform.TransformPoint(next.ringOffset), 0.4f); }
                if (p != null && p.Current == PumpMission.Phase.Working) { doing = "guards the pump"; return Walk(me, p.transform.position + new Vector3(2f, 0f, -2.5f), 1.5f); }
            }
        }

        if (!Trail(out Vector3 to, out float radius)) { doing = "has nothing to do"; return Vector3.zero; }
        doing = "follows the trail to " + to.ToString("F0");
        // a pile that has to go: he walks into what is left of it
        if (Flat(to - me) < 9f && PileGoal() && Clears(to, out Vector3 sand))
        {
            doing = "clears the sand";
            // he stands there and nothing happens: that rest is too thin to dig, on to the next one
            var sh = pc.GetComponent<PlayerShovel>();
            if (Flat(sand - me) > 0.75f || (sh != null && sh.Digging) || Flat(sand - restAt) > 0.3f) { restAt = sand; restSince = Time.time; }
            else if (Time.time > restSince + 1.2f) thin[Key(sand * 3f)] = Time.time + 25f;
            return Walk(me, sand, 0.5f);
        }
        return Walk(me, to, farmTrail ? 1.05f : Mathf.Clamp(radius * 0.55f, 0.35f, 6f));
    }

    static bool PileGoal()
    {
        if (TutorialFlow.Running) return true;
        var j = Journey.Instance;
        if (j == null || j.Current == null || j.Current.thing == null || KeeperRescue.Active != null || AttackDirector.Attacking) return false;
        var s = j.Current.thing.GetComponent<OutpostSite>();
        return s != null && s.state == OutpostState.Buried;
    }

    /// Metres to the nearest place with air.
    static float AwayFromAir(Vector3 me)
    {
        float best = 60f;
        foreach (var o in Oasis.All) if (o != null) best = Mathf.Min(best, Flat(o.transform.position - me) - o.radius);
        foreach (var h in HomeBase.All) if (h != null && BaseDiscovery.Known(h) && PipeTether.Instance != null) best = Mathf.Min(best, Flat(h.transform.position - me) - PipeTether.Instance.RangeOf(h.transform));
        return Mathf.Max(0f, best);
    }

    /// The trail leads to a pile that has to go: the nearest spot of it that is left.
    static bool Clears(Vector3 to, out Vector3 spot)
    {
        spot = to;
        var tools = pc.GetComponent<PlayerTools>();
        var shovel = pc.GetComponent<PlayerShovel>();
        if (tools == null || !tools.Has(PlayerTool.Shovel) || shovel == null) return false;
        Vector3 me = pc.transform.position;
        float best = float.MaxValue;
        foreach (var f in SandField.All)
        {
            if (f == null || f.IsCleared || f.DistanceTo(to) > 1f || f.hardness > ToolProgress.Instance.shovelLevel) continue;
            for (int x = 0; x < 18; x++)
                for (int z = 0; z < 18; z++)
                {
                    var q = f.transform.TransformPoint(new Vector3(((x + 0.5f) / 18f - 0.5f) * f.size.x, 0f, ((z + 0.5f) / 18f - 0.5f) * f.size.y));
                    float d = Flat(q - me);
                    if (d < best && f.AmountAt(q) > 0.18f && !(thin.TryGetValue(Key(q * 3f), out float until) && Time.time < until)) { best = d; spot = q; }
                }
        }
        return best < 14f;
    }

    static bool Pays(List<MaterialCost> cost) => Bill.CanPay(cost);

    /// The point the yellow trail leads to right now.
    static bool Trail(out Vector3 p, out float radius)
    {
        const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        if (gInst == null)
        {
            var t = typeof(GuideArrow);
            gInst = t.GetField("instance", F); gOn = t.GetField("on", F); gTarget = t.GetField("target", F); gPoint = t.GetField("point", F); gRadius = t.GetField("radius", F);
        }
        p = Vector3.zero; radius = 1.5f;
        var g = gInst.GetValue(null) as GuideArrow;
        if (g == null || !(bool)gOn.GetValue(g)) return false;
        var target = gTarget.GetValue(g) as Transform;
        farmTrail = target != null && target.name == "Farm Spot";   // something to smash or to dig: right up to it
        p = target != null ? target.position : (Vector3)gPoint.GetValue(g);
        radius = (float)gRadius.GetValue(g);
        return true;
    }

    static Vector3 Safe(Vector3 me)
    {
        Vector3 best = me; float bd = float.MaxValue;
        foreach (var o in Oasis.All) { if (o == null) continue; float d = Mathf.Max(0f, Flat(o.transform.position - me) - o.radius); if (d < bd) { bd = d; best = o.transform.position; } }
        float ring = PipeTether.Instance != null ? PipeTether.Instance.Range : 12f;
        foreach (var h in HomeBase.All) { if (h == null || !BaseDiscovery.Known(h)) continue; float d = Mathf.Max(0f, Flat(h.transform.position - me) - ring); if (d < bd) { bd = d; best = h.transform.position + new Vector3(0f, 0f, -4f); } }
        return best;
    }

    // ------------------------------------------------------------------ walking

    static Vector3 Walk(Vector3 me, Vector3 to, float near)
    {
        if (Flat(to - me) <= near) return Vector3.zero;
        if (Time.time > cellsAt + 6f) { cellsAt = Time.time; cells.Clear(); }
        // no progress: look at the ground again and close the spot in front of him for a while
        if (Flat(me - stuckPos) > 0.5f) { stuckPos = me; stuckAt = Time.time; }
        else if (Time.time > stuckAt + 2.5f && !(pc.GetComponent<PlayerShovel>() != null && pc.GetComponent<PlayerShovel>().Digging))
        {
            stuckAt = Time.time;
            cells.Clear(); cellsAt = Time.time;
            if (way.Count > 0) cells[Key(way[0])] = -1f;
            way.Clear();
        }
        if (way.Count == 0 || Flat(wayTo - to) > 0.7f || Time.time > wayAt + 2.5f) { Find(me, to); wayTo = to; wayAt = Time.time; }
        while (way.Count > 0 && Flat(way[0] - me) < 0.55f) way.RemoveAt(0);
        Vector3 next = way.Count > 0 ? way[0] : to;
        Vector3 d = next - me; d.y = 0f;
        return d.normalized;
    }

    static long Key(Vector3 p) => ((long)Mathf.RoundToInt(p.x) << 32) ^ (uint)Mathf.RoundToInt(p.z);

    /// What it costs to walk over this square metre (-1 = no way).
    static float Cost(int x, int z)
    {
        var p = new Vector3(x, 0f, z);
        long k = Key(p);
        if (cells.TryGetValue(k, out float c)) return c;
        c = 1f;
        float y = GroundUtil.Height(p, float.NaN);
        if (float.IsNaN(y)) c = -1f;
        else
        {
            int n = Physics.OverlapSphereNonAlloc(new Vector3(x, y + 0.85f, z), 0.42f, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && c > 0f; i++)
            {
                var h = hits[i];
                if (h is CharacterController || h.GetComponentInParent<LowPolyGround>() != null) continue;
                c = -1f;
            }
            if (c > 0f)
            {
                foreach (var f in SandField.All)
                    if (f != null && f.AmountAt(p) > f.blockAmount) c = f.hardness > (ToolProgress.Instance != null ? ToolProgress.Instance.shovelLevel : 1) ? -1f : 7f;
                if (c > 1f && pc.GetComponent<PlayerTools>() != null && !pc.GetComponent<PlayerTools>().Has(PlayerTool.Shovel)) c = -1f;
            }
        }
        cells[k] = c;
        return c;
    }

    static void Find(Vector3 from, Vector3 to)
    {
        way.Clear();
        int sx = Mathf.RoundToInt(from.x), sz = Mathf.RoundToInt(from.z), tx = Mathf.RoundToInt(to.x), tz = Mathf.RoundToInt(to.z);
        var open = new SortedSet<(float f, int x, int z)>();
        var g = new Dictionary<long, float>();
        var back = new Dictionary<long, (int x, int z)>();
        long K(int x, int z) => ((long)x << 32) ^ (uint)z;
        float H(int x, int z) => Mathf.Sqrt((x - tx) * (x - tx) + (z - tz) * (z - tz));
        g[K(sx, sz)] = 0f;
        open.Add((H(sx, sz), sx, sz));
        int bx = sx, bz = sz; float bh = H(sx, sz);
        int steps = 0;
        while (open.Count > 0 && steps++ < 26000)
        {
            var cur = open.Min;
            open.Remove(cur);
            float h = H(cur.x, cur.z);
            if (h < bh) { bh = h; bx = cur.x; bz = cur.z; }
            if (h < 1.5f) break;
            float gc = g[K(cur.x, cur.z)];
            for (int i = 0; i < 8; i++)
            {
                int dx = i == 0 || i == 4 || i == 5 ? 1 : i == 1 || i == 6 || i == 7 ? -1 : 0, dz = i == 2 || i == 4 || i == 6 ? 1 : i == 3 || i == 5 || i == 7 ? -1 : 0;
                int x = cur.x + dx, z = cur.z + dz;
                float c = Cost(x, z);
                if (c < 0f && !(x == tx && z == tz)) continue;
                if (dx != 0 && dz != 0 && (Cost(cur.x + dx, cur.z) < 0f || Cost(cur.x, cur.z + dz) < 0f)) continue;
                float ng = gc + Mathf.Max(1f, c) * (dx != 0 && dz != 0 ? 1.414f : 1f);
                long k = K(x, z);
                if (g.TryGetValue(k, out float old) && old <= ng) continue;
                g[k] = ng;
                back[k] = (cur.x, cur.z);
                open.Add((ng + H(x, z), x, z));
            }
        }
        var list = new List<Vector3>();
        (int x, int z) at = (bx, bz);
        for (int i = 0; i < 4000 && !(at.x == sx && at.z == sz); i++)
        {
            list.Add(new Vector3(at.x, 0f, at.z));
            if (!back.TryGetValue(K(at.x, at.z), out at)) break;
        }
        list.Reverse();
        way.AddRange(list);
        if (bh < 1.6f) way.Add(to);
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
}
