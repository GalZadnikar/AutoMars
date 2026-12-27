using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// ATTACKS - monsters that come for the player by themselves, in waves.
///  - Attacks: the big ones of the story. The Journey starts them by name ("Survive Attack" goal) and goes on when the
///    last monster is dead. If the player is knocked out, the attack starts again a little later.
///  - Surprise Attacks: small ones that come every few minutes while he is out farming. Which ones may come grows with
///    `threat` (the Journey raises it), so the world gets more dangerous as he gets stronger.
/// They come out of the dark from one side, find their way round the rocks (WalkMap) and hunt him down. Red arrows on
/// the edge of the screen point at the ones he can't see yet (ThreatArrows).
/// All numbers are in the inspector: an attack is a list of waves, a wave is a list of "4 x Swarmling, 1 x Brute".
/// Testing: DEBUG > JOURNEY > ATTACK NOW / END ATTACK.
public class AttackDirector : MonoBehaviour
{
    [Serializable]
    public class Group
    {
        [Tooltip("A monster prefab from Resources/Enemies")]
        public GameObject monster;
        [Min(1)] public int count = 4;
    }

    [Serializable]
    public class Wave
    {
        public List<Group> monsters = new List<Group>();
        [Tooltip("The next wave comes when this one is dead, or after this many seconds")]
        public float nextAfter = 22f;
    }

    [Serializable]
    public class Attack
    {
        public string name = "Attack";
        [Tooltip("Big line on the screen when it is about to start")]
        public string warning = "MONSTERS ARE COMING!";
        [Tooltip("Seconds between the warning and the first monster")]
        public float warnTime = 3.5f;
        public List<Wave> waves = new List<Wave>();
        [Tooltip("They come from this side (empty = any side, another one for every wave)")]
        public Transform from;
        public int coins = 15;
        public int gems;
        [Tooltip("This weapon drops where the last monster dies")]
        public WeaponDef reward;

        public int Count { get { int n = 0; foreach (var w in waves) foreach (var g in w.monsters) n += g.count; return n; } }
    }

    public static AttackDirector Instance { get; private set; }
    /// An attack is on (from the warning to the last monster).
    public static bool Attacking => Instance != null && Instance.current != null;
    /// The attack that is on (null = none).
    public static Attack Current => Instance != null ? Instance.current : null;
    /// An attack was beaten.
    public static event Action<Attack> Beaten;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Beaten = null; }

    [Header("Story attacks (the Journey starts them by name)")]
    public List<Attack> attacks = new List<Attack>();

    [Header("Surprise attacks while he is out in the world")]
    public bool surprises = true;
    [Tooltip("Seconds between two surprises (random between the two)")]
    public Vector2 every = new Vector2(150f, 240f);
    [Tooltip("From easy to hard. Only the first `threat` of them may come")]
    public List<Attack> surpriseAttacks = new List<Attack>();
    [Tooltip("How many of the surprise attacks may come (0 = none yet). The Journey raises this")]
    public int threat;

    [Header("Where they come from")]
    [Tooltip("Metres from the player: nearest, furthest")]
    public Vector2 distance = new Vector2(13f, 22f);
    [Tooltip("Seconds between two monsters")]
    public float spacing = 0.3f;
    [Tooltip("Knocked out during a story attack: it goes on this many seconds after he is back, with the wave that got him")]
    public float retryAfter = 6f;
    [Tooltip("... and every time a few monsters less come (0.8 = 20% less each time; never less than half)")]
    [Range(0.5f, 1f)] public float easier = 0.8f;

    [Header("Look")]
    public string goalText = "SURVIVE THE ATTACK";
    public Sprite icon;
    public Color warnColor = new Color(1f, 0.32f, 0.22f);

    Attack current;
    bool story, stop;
    int killed, total, waveNo;
    float nextSurprise;
    Vector3 lastDeath;
    readonly List<Health> alive = new List<Health>();

    /// The monsters of the attack that are alive.
    public static IReadOnlyList<Health> Alive => Instance != null ? Instance.alive : (IReadOnlyList<Health>)Array.Empty<Health>();
    /// Small label over the goal card while an attack is on.
    public static string Label => Instance != null && Instance.current != null && Instance.current.waves.Count > 1 && Instance.waveNo > 0
        ? "WAVE " + Instance.waveNo + " OF " + Instance.current.waves.Count : "ATTACK";

    void Awake()
    {
        Instance = this;
        nextSurprise = UnityEngine.Random.Range(every.x, every.y);
        if (GetComponent<ThreatArrows>() == null) gameObject.AddComponent<ThreatArrows>();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // ------------------------------------------------------------------ starting

    public Attack Find(string attackName)
    {
        foreach (var a in attacks) if (a != null && string.Equals(a.name, attackName, StringComparison.OrdinalIgnoreCase)) return a;
        foreach (var a in surpriseAttacks) if (a != null && string.Equals(a.name, attackName, StringComparison.OrdinalIgnoreCase)) return a;
        return null;
    }

    /// Starts a story attack. False = one is on already, or there is none with this name.
    public static bool StartAttack(string attackName)
    {
        var d = Instance;
        if (d == null || d.current != null) return false;
        var a = d.Find(attackName);
        if (a == null) { Debug.LogWarning("[Attacks] no attack called '" + attackName + "'"); return false; }
        d.StartCoroutine(d.Run(a, true));
        return true;
    }

    /// Debug: every monster of the attack drops dead and it counts as beaten.
    public static void EndNow()
    {
        var d = Instance;
        if (d == null || d.current == null) return;
        d.stop = true;
        foreach (var h in d.alive.ToArray()) if (h != null && !h.IsDead) h.Kill();
    }

    /// Debug: a surprise attack right now.
    public static void SurpriseNow()
    {
        var d = Instance;
        if (d == null || d.current != null || d.surpriseAttacks.Count == 0) return;
        d.StartCoroutine(d.Run(d.surpriseAttacks[Mathf.Clamp(d.threat - 1, 0, d.surpriseAttacks.Count - 1)], false));
    }

    void Update()
    {
        if (current != null || !surprises || threat <= 0 || surpriseAttacks.Count == 0) return;
        if (!GoodMoment()) return;
        nextSurprise -= Time.deltaTime;
        if (nextSurprise > 0f) { if (nextSurprise < 4f) WalkMap.Distance(PlayerHealth.Instance.transform.position); return; }
        int n = Mathf.Min(threat, surpriseAttacks.Count);
        // mostly the hardest ones he is ready for
        int pick = Mathf.Clamp(n - 1 - Mathf.FloorToInt(Mathf.Pow(UnityEngine.Random.value, 1.6f) * Mathf.Min(3, n)), 0, n - 1);
        StartCoroutine(Run(surpriseAttacks[pick], false));
    }

    /// Nothing else is going on, he is in good shape and has air (on the pipe).
    static bool GoodMoment()
    {
        var p = PlayerHealth.Instance;
        if (p == null || PlayerHealth.KnockedOut || p.Health == null || p.Health.Fraction < 0.6f) return false;
        if (TutorialFlow.Running || KeeperRescue.Active != null || CaveTrip.InCave || CaveTrip.Busy || CrashArrival.Active) return false;
        if (UIState.Cinematic || UIState.ModalOpen || UIState.BuildMode || MissionCamera.Playing || GoalReveal.Playing) return false;
        if (Monowheel.Riding || PipeRider.Riding) return false;
        if (AirSupply.Instance != null && AirSupply.Instance.Outside) return false;
        foreach (var b in EnemyBoss.All) if (b != null && b.Current == EnemyBoss.State.Fighting) return false;
        return true;
    }

    // ------------------------------------------------------------------ one attack

    IEnumerator Run(Attack a, bool isStory)
    {
        current = a;
        story = isStory;
        stop = false;
        int first = 0, fails = 0;
        while (true)
        {
            killed = 0;
            waveNo = 0;
            total = 0;
            for (int w = first; w < a.waves.Count; w++) foreach (var g in a.waves[w].monsters) total += Size(g, fails);
            alive.Clear();

            // the ground rumbles, a big line, then a few seconds to get ready
            CinematicOverlay.Caption(a.warning, warnColor, Mathf.Max(1.5f, a.warnTime));
            PlayerHealthHUD.Flash(0.55f);
            for (float t = 0f, r = 0f; t < a.warnTime && !stop; t += Time.deltaTime)
            {
                r -= Time.deltaTime;
                if (r <= 0f) { r = 0.55f; CameraShake.Kick(0.1f + 0.12f * t / Mathf.Max(0.1f, a.warnTime), null, 0.3f); }
                WalkMap.Distance(PlayerHealth.Instance != null ? PlayerHealth.Instance.transform.position : Vector3.zero);   // the way is worked out meanwhile
                yield return null;
            }
            GoalBanner.Show(goalText, icon, () => total > 0 ? killed / (float)total : 1f, () => Mathf.Max(0, total - killed) + " LEFT");

            bool ko = false;
            for (int w = first; w < a.waves.Count && !stop && !ko; w++)
            {
                waveNo = w + 1;
                if (w > 0) GameToast.Show("WAVE " + waveNo, warnColor);
                yield return Send(a.waves[w], a.from, fails);
                bool last = w == a.waves.Count - 1;
                for (float t = 0f; !stop && !ko; t += Time.deltaTime)
                {
                    Count();
                    if (PlayerHealth.KnockedOut) { ko = true; break; }
                    FetchLost();
                    if (alive.Count == 0 || (!last && t >= a.waves[w].nextAfter)) break;
                    yield return null;
                }
            }
            Count();

            if (ko)
            {
                // he lost: the monsters go back where they came from, and come again a little weaker
                first = Mathf.Max(0, waveNo - 1);
                fails++;
                GoalBanner.Hide();
                foreach (var h in alive) if (h != null) Destroy(h.gameObject, 0.6f);
                alive.Clear();
                while (PlayerHealth.KnockedOut) yield return null;
                if (!story) break;
                for (float t = 0f; t < retryAfter && !stop; t += Time.deltaTime) yield return null;
                if (!stop) continue;
            }

            // beaten
            alive.Clear();
            seen.Clear();
            Vector3 at = lastDeath != Vector3.zero ? lastDeath : PlayerHealth.Instance != null ? PlayerHealth.Instance.transform.position : Vector3.zero;
            GameToast.Show(story ? "ATTACK BEATEN!" : "THEY ARE GONE", new Color(0.5f, 1f, 0.55f));
            if (a.gems > 0 && Economy.Instance != null) { Economy.Instance.Add(ResourceKind.Gems, a.gems); LootGainText.Add(ResourceKind.Gems, a.gems); }
            if (a.reward != null) DropWeapon(a.reward, at);
            var done = GoalBanner.Complete(a.coins);
            if (done != null) yield return done;
            current = null;
            nextSurprise = UnityEngine.Random.Range(every.x, every.y);
            Beaten?.Invoke(a);
            yield break;
        }
        current = null;
        nextSurprise = UnityEngine.Random.Range(every.x, every.y);
    }

    void Count()
    {
        for (int i = alive.Count - 1; i >= 0; i--)
        {
            var h = alive[i];
            if (h != null && !h.IsDead) continue;
            if (h != null) lastDeath = h.transform.position;
            alive.RemoveAt(i);
            killed++;
        }
    }

    // where every monster was last seen moving (xyz) and when (w)
    readonly Dictionary<Health, Vector4> seen = new Dictionary<Health, Vector4>();
    float fetchAt;

    /// Nobody gets lost: a monster that has been hanging somewhere far away for a while comes out of the ground again
    /// nearer to the player, so an attack never waits for one that is stuck behind a rock.
    void FetchLost()
    {
        if (Time.time < fetchAt) return;
        fetchAt = Time.time + 1f;
        var p = PlayerHealth.Instance;
        if (p == null) return;
        foreach (var h in alive)
        {
            if (h == null || h.IsDead) continue;
            Vector3 at = h.transform.position, d = at - p.transform.position; d.y = 0f;
            Vector4 s;
            bool known = seen.TryGetValue(h, out s);
            if (!known || d.magnitude < 11f || (at - new Vector3(s.x, s.y, s.z)).sqrMagnitude > 2.5f)
            {
                seen[h] = new Vector4(at.x, at.y, at.z, Time.time);
                continue;
            }
            Vector3 spot;
            if (Time.time - s.w < 6f || !WalkMap.FindSpawn(distance.x * 0.8f, distance.x * 1.2f, d, out spot)) continue;
            var body = h.GetComponent<CharacterController>();
            bool was = body != null && body.enabled;
            if (was) body.enabled = false;
            h.transform.position = spot + Vector3.up * 0.1f;
            if (was) body.enabled = true;
            CombatFX.Hit(spot + Vector3.up * 0.2f, Vector3.up, new Color(0.8f, 0.55f, 0.35f), 1.3f);
            seen[h] = new Vector4(spot.x, spot.y, spot.z, Time.time);
        }
    }

    /// How many of a group come: a few less after every time he was knocked out.
    int Size(Group g, int fails) => fails <= 0 ? g.count : Mathf.Max(1, Mathf.RoundToInt(g.count * Mathf.Max(0.5f, Mathf.Pow(easier, fails))));

    IEnumerator Send(Wave wave, Transform side, int fails)
    {
        // mixed, not one kind after the other
        var list = new List<GameObject>();
        foreach (var g in wave.monsters) for (int i = 0, n = Size(g, fails); i < n; i++) if (g.monster != null) list.Add(g.monster);
        for (int i = 0; i < list.Count; i++) { int j = UnityEngine.Random.Range(i, list.Count); var x = list[i]; list[i] = list[j]; list[j] = x; }

        var player = PlayerHealth.Instance;
        Vector3 towards = Vector3.zero;
        if (side != null && player != null) towards = side.position - player.transform.position;
        else { float a = UnityEngine.Random.value * Mathf.PI * 2f; towards = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
        towards.y = 0f;

        foreach (var prefab in list)
        {
            if (stop || player == null || PlayerHealth.KnockedOut) yield break;
            while (UIState.Cinematic || UIState.ModalOpen) yield return null;
            Vector3 p = Vector3.zero;
            bool found = false;
            for (int tries = 0; tries < 12 && !found; tries++)
            {
                found = WalkMap.FindSpawn(distance.x, distance.y, towards, out p);
                if (!found) yield return new WaitForSeconds(0.15f);   // the map is still being worked out
            }
            if (!found)
            {
                Vector2 r = UnityEngine.Random.insideUnitCircle.normalized * distance.x;
                p = player.transform.position + new Vector3(r.x, 0f, r.y);
            }
            var h = SpawnHunter(prefab, p);
            if (h != null) alive.Add(h); else killed++;
            Count();
            yield return new WaitForSeconds(spacing * UnityEngine.Random.Range(0.6f, 1.5f));
        }
    }

    /// Puts a monster down that comes straight for the player.
    public static Health SpawnHunter(GameObject prefab, Vector3 p)
    {
        if (prefab == null) return null;
        CombatFX.Hit(p + Vector3.up * 0.2f, Vector3.up, new Color(0.8f, 0.55f, 0.35f), 1.3f);
        if (prefab.GetComponent<EnemySpider>() != null)
        {
            var s = EnemySpider.Spawn(prefab, p);
            s.Hunt();
            return s.GetComponent<Health>();
        }
        var go = Instantiate(prefab, p, Quaternion.identity);
        go.name = prefab.name;
        var d = go.GetComponent<EnemyDrone>();
        if (d != null)
        {
            var pl = PlayerHealth.Instance;
            d.home = pl != null ? pl.transform.position : p;
            d.homeRadius = 9f;
            d.detectRange = 40f;
            d.loseRange = 60f;
            d.leashRadius = 80f;
        }
        return go.GetComponentInChildren<Health>();
    }

    static void DropWeapon(WeaponDef def, Vector3 at)
    {
        // not inside a rock: next to the player if the last one died somewhere odd
        var p = PlayerHealth.Instance;
        if (p != null && (!WalkMap.IsFree(at) || (p.transform.position - at).magnitude > 14f)) at = p.transform.position + p.transform.forward * 2.5f;
        at.y = GroundUtil.Height(at, at.y);
        var w = WeaponPickup.Spawn(def, at);
        w.hideOutOfSight = false;
        CombatFX.Explode(at + Vector3.up * 0.4f, 0.8f, def.color);
        OutpostFX.Confetti(at + Vector3.up * 1f, 1.2f, 40);
    }
}
