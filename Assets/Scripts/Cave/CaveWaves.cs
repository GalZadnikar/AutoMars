using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// The cave's rhythm:
///   CALM (explore, dig sand, mine stone, grab loot, look for the diamond)
///   -> WARNING (the cave rumbles, dust puffs out of the burrows)
///   -> WAVE (spiders, from wave 2 also drones, come out of the burrows and hunt the player)
///   -> CALM again when the wave is dead (or after `waveTimeout`). Every wave is bigger.
/// Taking the diamond (CaveDiamond) switches to ESCAPE for good: no more calm, enemies keep coming faster and
/// faster, the guide trail points back to the light shaft. Get out (CLIMB OUT) to keep the diamond.
/// The enemies lying around the cave from the start are separate: they only fight when you come close.
/// Two lines at the top of the screen: the goal, and the phase with its time / enemies left.
public class CaveWaves : MonoBehaviour
{
    public static CaveWaves Instance { get; private set; }
    static int failedRuns;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; failedRuns = 0; }

    public enum Phase { Calm, Warning, Wave, Escape }

    [Header("Timing (s)")]
    public float firstCalm = 35f;
    public float calmTime = 30f;
    public float warnTime = 4f;
    [Tooltip("A wave that isn't dead after this long ends anyway (its enemies keep hunting)")]
    public float waveTimeout = 75f;

    [Header("Wave size")]
    public int firstWaveSize = 3;
    public int growPerWave = 2;
    public int maxWaveSize = 12;
    [Tooltip("Seconds between two enemies of one wave")]
    public float spawnInterval = 0.7f;
    [Tooltip("Drones join from this wave on (one more every 2 waves)")]
    public int dronesFromWave = 2;
    public int maxDronesPerWave = 3;

    [Header("Escape (after the diamond)")]
    public float escapeFirstDelay = 1.2f;
    [Tooltip("Seconds between spawns at the start of the escape...")]
    public float escapeIntervalStart = 2.4f;
    [Tooltip("...and after escapeRampTime seconds")]
    public float escapeIntervalEnd = 0.9f;
    public float escapeRampTime = 60f;
    [Tooltip("No new spawns while this many escape enemies are alive")]
    public int escapeMaxAlive = 14;
    [Range(0f, 1f)] public float escapeDroneShare = 0.25f;
    [Tooltip("Every time he is knocked out on the way out, the next run has this many times the monsters")]
    [Range(0.3f, 1f)] public float easierAfterFail = 0.75f;
    [Tooltip("The core makes him this much faster while he runs for the exit (1 = no)")]
    public float rush = 1.18f;
    [Tooltip("The exit the trail points to. Empty = the CavePortal (Exit) in this scene")]
    public Transform exit;

    [Header("Burrows (spawn holes)")]
    [Tooltip("Empty = every child called 'Burrow...'")]
    public Transform[] burrows;
    [Tooltip("Enemies don't come out closer than this to the player...")]
    public float minPlayerDistance = 8f;
    [Tooltip("...and preferably not further than this")]
    public float maxPlayerDistance = 26f;
    public Color dustColor = new Color(0.45f, 0.4f, 0.38f);

    [Header("Wave enemies")]
    [Tooltip("Detect range of wave spiders: they come straight for the player")]
    public float huntRange = 45f;
    [Tooltip("Detect range of wave drones")]
    public float droneHuntRange = 32f;

    [Header("Monster mix (empty = only spiders)")]
    [Tooltip("The first one is the usual one; from every wave on one more kind of this list joins in")]
    public GameObject[] monsters;

    /// A kind that may come in this wave: mostly the first ones of the list.
    GameObject PickMonster()
    {
        if (monsters == null || monsters.Length == 0) return null;
        int n = Current == Phase.Escape ? monsters.Length : Mathf.Clamp(WaveNumber + 1, 1, monsters.Length);
        return monsters[Mathf.Min(n - 1, Mathf.FloorToInt(Mathf.Pow(Random.value, 1.5f) * n))];
    }

    [Header("HUD")]
    public bool showHud = true;
    public float hudY = -240f;

    public Phase Current { get; private set; }
    public int WaveNumber { get; private set; }
    public int Remaining => alive.Count + queue.Count;
    public float TimeLeft => Mathf.Max(0f, t);

    enum Kind { Spider, Drone }
    readonly List<Health> alive = new List<Health>();
    readonly List<Kind> queue = new List<Kind>();
    float t, spawnT, dustT, escapeT, rumbleT;
    bool failed;
    TMP_Text goalText, phaseText;

    void OnEnable() { Instance = this; }

    void Rush(float k)
    {
        var p = PlayerHealth.Instance;
        var pc = p != null ? p.GetComponent<JoystickPlayerController>() : null;
        if (pc != null) pc.rushMultiplier = k;
    }

    void OnDisable()
    {
        Rush(1f);
        if (Instance == this) Instance = null;
        if (goalText != null) Destroy(goalText.gameObject);
        if (phaseText != null) Destroy(phaseText.gameObject);
    }

    void Start()
    {
        if (burrows == null || burrows.Length == 0)
        {
            var list = new List<Transform>();
            foreach (var tr in GetComponentsInChildren<Transform>())
                if (tr != transform && tr.name.StartsWith("Burrow")) list.Add(tr);
            burrows = list.ToArray();
        }
        if (exit == null)
            foreach (var p in CavePortal.All)
                if (p != null && p.kind == CavePortal.Kind.Exit && p.gameObject.scene == gameObject.scene) { exit = p.transform; break; }
        EnterCalm(firstCalm);
    }

    /// Debug: skip the calm, the warning starts now.
    public static void StartNextNow()
    {
        if (Instance != null && Instance.Current == Phase.Calm) Instance.EnterWarning();
    }

    void Update()
    {
        if (PlayerHealth.Instance == null || UIState.Cinematic) { UpdateHud(); return; }
        alive.RemoveAll(h => h == null || h.IsDead);
        float dt = Time.deltaTime;
        t -= dt;

        switch (Current)
        {
            case Phase.Calm:
                if (t <= 0f) EnterWarning();
                break;

            case Phase.Warning:
                dustT -= dt;
                if (dustT <= 0f)
                {
                    dustT = 0.45f;
                    foreach (var b in burrows) if (b != null) CombatFX.Hit(b.position + Vector3.up * 0.2f, Vector3.up, dustColor, 0.9f);
                    CameraShake.Kick(0.12f, null, 0.25f);
                }
                if (t <= 0f) EnterWave();
                break;

            case Phase.Wave:
                spawnT -= dt;
                if (queue.Count > 0 && spawnT <= 0f) { spawnT = spawnInterval; SpawnNext(false); }
                if (queue.Count == 0 && alive.Count == 0)
                {
                    GameToast.Show("WAVE " + WaveNumber + " CLEARED", new Color(0.5f, 1f, 0.55f));
                    EnterCalm(calmTime);
                }
                else if (t <= 0f) { queue.Clear(); EnterCalm(calmTime); }
                break;

            case Phase.Escape:
                if (PlayerHealth.KnockedOut) { if (!failed) { failed = true; failedRuns++; } break; }
                escapeT += dt;
                spawnT -= dt;
                float ease = Mathf.Pow(easierAfterFail, failedRuns);
                if (spawnT <= 0f && alive.Count < Mathf.Max(3, Mathf.RoundToInt(escapeMaxAlive * ease)))
                {
                    queue.Clear();
                    queue.Add(Random.value < escapeDroneShare ? Kind.Drone : Kind.Spider);
                    SpawnNext(true);
                    spawnT = Mathf.Lerp(escapeIntervalStart, escapeIntervalEnd, escapeT / Mathf.Max(1f, escapeRampTime)) / ease;
                }
                rumbleT -= dt;
                if (rumbleT <= 0f)
                {
                    rumbleT = Random.Range(2.5f, 5f);
                    CameraShake.Kick(0.25f, null, 0.4f);
                    // dust and pebbles falling from the ceiling around the player
                    Vector3 pp = PlayerHealth.Instance.transform.position;
                    for (int i = 0; i < 3; i++)
                    {
                        Vector2 r = Random.insideUnitCircle * 6f;
                        Vector3 p = pp + new Vector3(r.x, 0f, r.y);
                        p.y = GroundUtil.Height(p, pp.y) + 0.2f;
                        CombatFX.Hit(p, Vector3.up, dustColor, 1.2f);
                    }
                }
                break;
        }
        UpdateHud();
    }

    void EnterCalm(float seconds) { Current = Phase.Calm; t = seconds; }

    void EnterWarning()
    {
        Current = Phase.Warning;
        t = warnTime;
        dustT = 0f;
        GameToast.Show("THE CAVE IS RUMBLING...", new Color(1f, 0.6f, 0.3f));
        CameraShake.Kick(0.35f, null, 0.5f);
    }

    void EnterWave()
    {
        Current = Phase.Wave;
        WaveNumber++;
        int size = Mathf.Min(maxWaveSize, firstWaveSize + growPerWave * (WaveNumber - 1));
        int drones = WaveNumber >= dronesFromWave ? Mathf.Min(maxDronesPerWave, 1 + (WaveNumber - dronesFromWave) / 2) : 0;
        queue.Clear();
        for (int i = 0; i < size; i++) queue.Add(i < drones ? Kind.Drone : Kind.Spider);
        // drones somewhere in the middle of the wave, not all first
        for (int i = 0; i < queue.Count; i++) { int j = Random.Range(i, queue.Count); var k = queue[i]; queue[i] = queue[j]; queue[j] = k; }
        spawnT = 0f;
        t = waveTimeout;
        GameToast.Show("WAVE " + WaveNumber + "!", new Color(1f, 0.35f, 0.3f));
    }

    /// The diamond was taken: from now on it's a run for the exit.
    public void StartEscape()
    {
        if (Current == Phase.Escape) return;
        Current = Phase.Escape;
        escapeT = 0f;
        spawnT = escapeFirstDelay;
        rumbleT = 0.6f;
        queue.Clear();
        Rush(rush);
        if (exit != null) GuideArrow.Override(exit, 1.6f);
        CinematicOverlay.Caption("THE CAVE WOKE UP!  GET OUT, FAST!", new Color(1f, 0.4f, 0.3f), 3.5f);
        CameraShake.Kick(0.6f, null, 0.7f);
    }

    void SpawnNext(bool escape)
    {
        if (queue.Count == 0) return;
        var kind = queue[0];
        queue.RemoveAt(0);
        var b = PickBurrow(escape);
        if (b == null) return;
        Vector2 r = Random.insideUnitCircle * 0.6f;
        Vector3 pos = b.position + new Vector3(r.x, 0f, r.y);
        GameObject go = null;
        if (kind == Kind.Spider)
        {
            var pick = PickMonster();
            var s = pick != null ? EnemySpider.Spawn(pick, pos) : EnemySpider.Spawn(pos);
            if (s != null)
            {
                go = s.gameObject;
                s.respawnDelay = 0f;
                s.detectRange = huntRange;
                s.loseRange = huntRange * 1.5f;
                s.leashRadius = huntRange * 2f;
                s.Hunt();
            }
        }
        else
        {
            var d = EnemyDrone.Spawn(pos, pos);
            if (d != null)
            {
                go = d.gameObject;
                d.detectRange = droneHuntRange;
                d.loseRange = droneHuntRange * 1.5f;
                d.leashRadius = droneHuntRange * 2f;
                d.homeRadius = 12f;
            }
        }
        if (go == null) return;
        // runtime objects land in the active (surface) scene: move it here so it goes when the cave unloads
        if (go.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        var hp = go.GetComponent<Health>();
        if (hp != null) alive.Add(hp);
        CombatFX.Hit(b.position + Vector3.up * 0.3f, Vector3.up, dustColor, 1.6f);
        CameraShake.Kick(0.15f, null, 0.2f);
    }

    /// A burrow between min and max distance from the player; else the furthest one that isn't too close; else any.
    /// Escaping: prefer burrows nearer the exit than the player is (they come at him from the front).
    Transform PickBurrow(bool escape)
    {
        if (burrows == null || burrows.Length == 0) return null;
        Vector3 p = PlayerHealth.Instance.transform.position;
        var good = new List<Transform>();
        Transform far = null;
        float farD = -1f;
        foreach (var b in burrows)
        {
            if (b == null) continue;
            Vector3 d = b.position - p; d.y = 0f;
            float dist = d.magnitude;
            if (dist >= minPlayerDistance && dist <= maxPlayerDistance) good.Add(b);
            if (dist > farD) { farD = dist; far = b; }
        }
        if (escape && exit != null && good.Count > 1)
        {
            float playerToExit = Flat(p - exit.position);
            var ahead = good.FindAll(b => Flat(b.position - exit.position) < playerToExit);
            if (ahead.Count > 0 && Random.value < 0.6f) good = ahead;
        }
        return good.Count > 0 ? good[Random.Range(0, good.Count)] : far;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    // ------------------------------------------------------------------ HUD

    void UpdateHud()
    {
        // (the rope ride and the camera shots have the screen to themselves)
        if (!showHud || !CaveTrip.InCave || CaveTrip.Busy || UIState.Cinematic)
        {
            if (goalText != null) goalText.gameObject.SetActive(false);
            if (phaseText != null) phaseText.gameObject.SetActive(false);
            if (cardTitle != null) { cardTitle = null; GoalBanner.Hide(); }
            return;
        }
        if (goalText == null && !MakeHud()) return;
        Card();
        goalText.gameObject.SetActive(!card);
        phaseText.gameObject.SetActive(true);
        float blink = Mathf.Abs(Mathf.Sin(Time.time * 8f));

        if (Current == Phase.Escape)
        {
            int m = exit != null && PlayerHealth.Instance != null ? Mathf.RoundToInt(Flat(PlayerHealth.Instance.transform.position - exit.position)) : 0;
            goalText.text = "GET OUT!  EXIT " + m + " m";
            goalText.color = new Color(1f, 0.35f, 0.3f, 0.65f + 0.35f * blink);
            phaseText.text = "ENEMIES: " + alive.Count;
            phaseText.color = new Color(1f, 0.6f, 0.45f, 0.9f);
            return;
        }

        goalText.text = CaveJobs.Instance != null ? CaveJobs.Instance.Goal : "FIND THE DIAMOND";
        goalText.color = new Color(1f, 0.75f, 0.98f, 0.95f);
        switch (Current)
        {
            case Phase.Calm:
                int s = Mathf.CeilToInt(TimeLeft);
                phaseText.text = "CALM  " + (s / 60) + ":" + (s % 60).ToString("00");
                phaseText.color = new Color(0.7f, 0.88f, 0.95f, 0.9f);
                break;
            case Phase.Warning:
                phaseText.text = "THEY ARE COMING!";
                phaseText.color = new Color(1f, 0.45f, 0.3f, 0.6f + 0.4f * blink);
                break;
            case Phase.Wave:
                phaseText.text = "WAVE " + WaveNumber + "  -  " + Remaining + " LEFT";
                phaseText.color = new Color(1f, 0.5f, 0.35f, 1f);
                break;
        }
    }

    float ToExit() => exit != null && PlayerHealth.Instance != null ? Flat(PlayerHealth.Instance.transform.position - exit.position) : 0f;

    // the goal card of the HUD, the same one as on the surface
    bool card;
    string cardTitle;
    void Card()
    {
        card = GoalBanner.Instance != null && UIKitTheme.Get() != null;
        if (!card) return;
        var jobs = CaveJobs.Instance;
        bool escape = Current == Phase.Escape, count = !escape && jobs != null && jobs.Counting;
        string title = escape ? "GET OUT OF THE CAVE" : jobs != null ? jobs.Goal : "FIND THE DIAMOND";
        if (title == cardTitle && GoalBanner.Visible) return;
        cardTitle = title;
        var j = Journey.Instance;
        var icon = j != null && j.Current != null ? j.Current.icon : null;
        float far = Mathf.Max(1f, ToExit());
        if (escape) GoalBanner.Show(title, icon, () => 1f - Mathf.Clamp01(ToExit() / far), () => Mathf.RoundToInt(ToExit()) + " m");
        else if (count) GoalBanner.Show(title, icon, () => jobs != null && jobs.Total > 0 ? jobs.Broken / (float)jobs.Total : 0f, () => jobs != null ? jobs.Broken + " / " + jobs.Total : "");
        else GoalBanner.Show(title, icon);
    }

    bool MakeHud()
    {
        var canvas = GameObject.Find("UI Canvas");
        if (canvas == null) return false;
        goalText = HudLine(canvas.transform, "Cave Goal HUD", hudY, 44);
        phaseText = HudLine(canvas.transform, "Cave Phase HUD", hudY - 34f, 40);
        return true;
    }

    static TMP_Text HudLine(Transform canvas, string name, float y, float size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(canvas, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = new Vector2(1000f, 60f);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.fontSize = size;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        UIKit.Outlined(tmp);
        return tmp;
    }

    void OnDrawGizmos()
    {
        if (burrows == null) return;
        Gizmos.color = new Color(1f, 0.3f, 0.2f);
        foreach (var b in burrows) if (b != null) Gizmos.DrawWireSphere(b.position, 0.8f);
    }
}
