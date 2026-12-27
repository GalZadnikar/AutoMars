using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// PUMP MISSION (like the pipeline job in Deep Rock Galactic).
///  1. The pump stands there from the start. Its pipeline is a row of see-through PipeSections up to the well head.
///     Each one shows its price when the player is near and is built by standing in its circle.
///  2. When every section is built the pump starts: it needs Extract Seconds of work. Enemies come in waves and
///     attack the pipe (and the player). A broken section stops the pump until it is repaired; then it goes on.
///  3. Built sections can be ridden (PipeRider puts a RIDE button over the pipe).
/// Put the sections under this object in order from the pump to the well (or fill the list by hand).
public class PumpMission : MonoBehaviour
{
    public static readonly List<PumpMission> All = new List<PumpMission>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    public string displayName = "OIL PUMP";
    [Tooltip("From the pump to the well head. Empty = every PipeSection under this object, in hierarchy order")]
    public PipeSection[] sections;

    [Header("Extraction")]
    [Tooltip("Seconds the pump has to work (the time it stands still for a broken pipe does not count)")]
    public float extractSeconds = 30f;
    [Tooltip("Coins paid when it is finished")]
    public int rewardCoins = 40;
    [Tooltip("Show it on the goal card at the top of the screen while it runs")]
    public bool useGoalBanner = true;

    [Header("Machine (all optional)")]
    [Tooltip("Moves up and down while the pump works")]
    public Transform piston;
    public float pistonTravel = 0.3f;
    [Tooltip("Turns while the pump works")]
    public Transform spinner;
    [Tooltip("Grey = waiting, green = working, red = stopped, blue = finished")]
    public Renderer[] lamps;
    [Tooltip("The status text floats here (empty = 4.3 m over this object)")]
    public Transform labelAnchor;

    [Header("Enemies while it works")]
    public bool spawnWaves = true;
    [Tooltip("Seconds after the pump starts until the first wave")]
    public float firstWaveDelay = 2f;
    public float waveEvery = 9f;
    public int spidersPerWave = 2;
    [Tooltip("Each later wave has this many more spiders")]
    public int spidersGrow = 1;
    [Tooltip("What comes instead of the spiders: one of these at random (Swarmling, Bomber ...; the same one twice = twice as often). Empty = only spiders")]
    public GameObject[] monsters;
    public int dronesPerWave = 0;
    [Tooltip("No new wave while this many of its enemies are alive")]
    public int maxAlive = 7;
    [Tooltip("They come out of the ground this far from a pipe section")]
    public float spawnDistance = 9f;
    [Tooltip("Off = enemies near the pipe attack it at any time, not only while the pump works")]
    public bool attackOnlyWhileWorking = true;

    [Header("Test scenes")]
    [Tooltip("Seconds after it is finished until everything is see-through again (0 = it stays finished)")]
    public float resetAfter = 0f;

    public UnityEvent onStarted = new UnityEvent();
    public UnityEvent onCompleted = new UnityEvent();

    public enum Phase { Building, Working, Stopped, Done }
    public Phase Current { get; private set; } = Phase.Building;
    public float Progress => extractSeconds > 0f ? Mathf.Clamp01(worked / extractSeconds) : 1f;
    public float SecondsLeft => Mathf.Max(0f, extractSeconds - worked);
    public int BuiltCount { get; private set; }

    readonly List<GameObject> enemies = new List<GameObject>();
    TextMeshPro label;
    Vector3 pistonPos;
    float worked, waveT, doneT, pumpPhase;
    int wave;
    bool bannerOn;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); HideBanner(); }

    void Awake()
    {
        if (sections == null || sections.Length == 0) sections = GetComponentsInChildren<PipeSection>(true);
        if (piston != null) pistonPos = piston.localPosition;
    }

    void Start()
    {
        foreach (var s in sections)
            if (s != null) s.SetAttackable(!attackOnlyWhileWorking);
        PipeRider.Ensure();
        MakeLabel();
    }

    /// The mission nearest to a point (the debug menu uses it).
    public static PumpMission Nearest(Vector3 pos)
    {
        PumpMission best = null;
        float bestD = float.MaxValue;
        foreach (var m in All)
        {
            if (m == null) continue;
            float d = (m.transform.position - pos).sqrMagnitude;
            if (d < bestD) { bestD = d; best = m; }
        }
        return best;
    }

    // ------------------------------------------------------------------ the mission

    void Update()
    {
        float dt = Time.deltaTime;
        int built = 0, broken = 0;
        foreach (var s in sections)
        {
            if (s == null) continue;
            if (s.Current == PipeSection.State.Built) built++;
            else if (s.Current == PipeSection.State.Broken) broken++;
        }
        BuiltCount = built;
        bool whole = built == sections.Length && sections.Length > 0;

        switch (Current)
        {
            case Phase.Building:
                if (whole) Begin();
                break;

            case Phase.Working:
                if (!whole)
                {
                    Current = Phase.Stopped;
                    GameToast.Show("PIPE BROKEN  -  THE PUMP STOPPED", new Color(1f, 0.4f, 0.35f));
                    CameraShake.Kick(0.3f, null, 0.3f);
                    break;
                }
                worked += dt;
                pumpPhase += dt;
                UpdateWaves(dt);
                if (worked >= extractSeconds) Complete();
                break;

            case Phase.Stopped:
                if (whole)
                {
                    Current = Phase.Working;
                    GameToast.Show("THE PUMP IS WORKING AGAIN", new Color(0.5f, 1f, 0.45f));
                }
                break;

            case Phase.Done:
                if (resetAfter > 0f)
                {
                    doneT += dt;
                    if (doneT >= resetAfter) ResetMission();
                }
                break;
        }
        Animate(dt);
        UpdateLabel(built, broken);
    }

    void Begin()
    {
        Current = Phase.Working;
        worked = 0f;
        wave = 0;
        waveT = firstWaveDelay;
        foreach (var s in sections) if (s != null) s.SetAttackable(true);
        GameToast.Show("PIPE CONNECTED  -  DEFEND IT FOR " + Mathf.CeilToInt(extractSeconds) + " S", new Color(1f, 0.75f, 0.3f));
        CameraShake.Kick(0.35f, Vector3.up, 0.3f);
        OutpostFX.Sparkle(LabelPoint() + Vector3.down * 1.5f, new Color(0.5f, 1f, 0.45f), 1.2f, 30);
        if (useGoalBanner && GoalBanner.Instance != null && !GoalBanner.Visible)
        {
            bannerOn = true;
            GoalBanner.Show(displayName + ": DEFEND THE PIPE", null, () => Progress, () => Current == Phase.Stopped ? "REPAIR!" : Mathf.CeilToInt(SecondsLeft) + " s");
        }
        onStarted.Invoke();
    }

    void Complete()
    {
        Current = Phase.Done;
        doneT = 0f;
        worked = extractSeconds;
        foreach (var s in sections) if (s != null) s.SetAttackable(false);
        GameToast.Show(displayName + ": TANK FULL!", new Color(0.5f, 1f, 0.45f));
        OutpostFX.Confetti(LabelPoint() + Vector3.down * 1f, 1.2f, 80);
        CameraShake.Kick(0.3f, Vector3.up, 0.3f);
        if (bannerOn) { bannerOn = false; GoalBanner.Complete(rewardCoins); }
        else if (rewardCoins > 0 && Economy.Instance != null)
        {
            Economy.Instance.Add(ResourceKind.Coins, rewardCoins);
            LootGainText.Add(ResourceKind.Coins, rewardCoins);
        }
        onCompleted.Invoke();
    }

    void HideBanner()
    {
        if (!bannerOn) return;
        bannerOn = false;
        GoalBanner.Hide();
    }

    /// Everything see-through again, the wave's enemies gone (test scenes; also in the debug menu).
    public void ResetMission()
    {
        HideBanner();
        foreach (var e in enemies) if (e != null) Destroy(e);
        enemies.Clear();
        Current = Phase.Building;
        worked = 0f;
        doneT = 0f;
        foreach (var s in sections)
        {
            if (s == null) continue;
            s.SetAttackable(!attackOnlyWhileWorking);
            s.EnterGhost();
        }
    }

    /// Builds every section for free (debug).
    public void BuildAll()
    {
        foreach (var s in sections) if (s != null) s.BuildNow();
    }

    /// The pipeline stands and the tank is full (debug).
    public void FinishNow()
    {
        if (Current == Phase.Done) return;
        BuildAll();
        Complete();
    }

    /// Breaks one whole section (debug).
    public void BreakOne()
    {
        var whole = new List<PipeSection>();
        foreach (var s in sections) if (s != null && s.Usable) whole.Add(s);
        if (whole.Count > 0) whole[Random.Range(0, whole.Count)].BreakNow();
    }

    // ------------------------------------------------------------------ enemies

    void UpdateWaves(float dt)
    {
        if (!spawnWaves) return;
        waveT -= dt;
        if (waveT > 0f) return;
        enemies.RemoveAll(e => e == null || !e.activeInHierarchy || Dead(e));
        if (enemies.Count >= maxAlive) { waveT = 1f; return; }
        waveT = Mathf.Max(1f, waveEvery);
        SpawnWave(spidersPerWave + spidersGrow * wave, dronesPerWave);
        wave++;
    }

    static bool Dead(GameObject e)
    {
        var h = e.GetComponent<Health>();
        return h != null && h.IsDead;
    }

    void SpawnWave(int spiders, int drones)
    {
        // they come up next to one stretch of the pipe, all from the same side
        var near = sections[Random.Range(0, sections.Length)];
        if (near == null) return;
        float baseAngle = Random.Range(0f, 360f);
        int total = spiders + drones;
        for (int i = 0; i < total; i++)
        {
            if (enemies.Count >= maxAlive) break;
            float a = (baseAngle + (i - (total - 1) * 0.5f) * 22f) * Mathf.Deg2Rad;
            Vector3 pos = near.transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * spawnDistance;
            pos.y = GroundUtil.Height(pos, near.transform.position.y);
            if (i < spiders)
            {
                var kind = monsters != null && monsters.Length > 0 ? monsters[Random.Range(0, monsters.Length)] : null;
                var s = kind != null ? EnemySpider.Spawn(kind, pos) : EnemySpider.Spawn(pos);
                if (s == null) continue;
                s.detectRange = 40f;
                s.loseRange = 60f;
                s.leashRadius = 60f;
                enemies.Add(s.gameObject);
            }
            else
            {
                var d = EnemyDrone.Spawn(pos, near.transform.position);
                if (d == null) continue;
                d.detectRange = 30f;
                d.loseRange = 40f;
                d.leashRadius = 40f;
                enemies.Add(d.gameObject);
            }
            OutpostFX.Puff(pos + Vector3.up * 0.3f, 1.4f, new Color(0.75f, 0.62f, 0.5f), 10);
        }
        if (wave == 0) GameToast.Show("THEY HEARD THE PUMP!", new Color(1f, 0.4f, 0.35f));
    }

    // ------------------------------------------------------------------ machine and label

    void Animate(float dt)
    {
        bool working = Current == Phase.Working;
        if (piston != null)
        {
            float y = working ? (0.5f - 0.5f * Mathf.Cos(pumpPhase * 7f)) * pistonTravel : 0f;
            piston.localPosition = Vector3.Lerp(piston.localPosition, pistonPos + Vector3.up * y, 1f - Mathf.Exp(-14f * dt));
        }
        if (spinner != null && working) spinner.Rotate(0f, 260f * dt, 0f, Space.Self);
        if (lamps != null && lamps.Length > 0)
        {
            Color c; float glow;
            float blink = 0.5f + 0.5f * Mathf.Sin(Time.time * 9f);
            switch (Current)
            {
                case Phase.Working: c = new Color(0.3f, 1f, 0.4f); glow = 1.5f + blink; break;
                case Phase.Stopped: c = new Color(1f, 0.2f, 0.15f); glow = 0.4f + 2.6f * blink; break;
                case Phase.Done: c = new Color(0.35f, 0.75f, 1f); glow = 1.8f; break;
                default: c = new Color(0.35f, 0.36f, 0.4f); glow = 0f; break;
            }
            foreach (var l in lamps) MissionLook.Lamp(l, c, glow);
        }
    }

    Vector3 LabelPoint() => labelAnchor != null ? labelAnchor.position : transform.position + Vector3.up * 4.3f;

    void MakeLabel()
    {
        var go = new GameObject("Status Label");
        go.transform.SetParent(transform, false);
        label = go.AddComponent<TextMeshPro>();
        label.fontSize = 5f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        UIKit.Outlined(label);
        label.rectTransform.sizeDelta = new Vector2(12f, 3f);
        label.sortingOrder = 14;
        go.AddComponent<Billboard>();
    }

    void UpdateLabel(int built, int broken)
    {
        if (label == null) return;
        label.transform.position = LabelPoint();
        switch (Current)
        {
            case Phase.Building:
                label.text = displayName + "\n<size=70%>BUILD THE PIPE  " + built + " / " + sections.Length + "</size>";
                label.color = new Color(1f, 0.95f, 0.8f);
                break;
            case Phase.Working:
                label.text = "PUMPING  " + Mathf.RoundToInt(Progress * 100f) + "%\n<size=70%>" + Mathf.CeilToInt(SecondsLeft) + " s LEFT</size>";
                label.color = new Color(0.55f, 1f, 0.5f);
                break;
            case Phase.Stopped:
                label.text = "PUMP STOPPED\n<size=70%>REPAIR THE PIPE" + (broken > 1 ? "  (" + broken + ")" : "") + "</size>";
                label.color = Color.Lerp(new Color(1f, 0.35f, 0.3f), Color.white, 0.3f * Mathf.Abs(Mathf.Sin(Time.time * 6f)));
                break;
            default:
                label.text = displayName + "\n<size=70%>TANK FULL</size>";
                label.color = new Color(0.55f, 0.85f, 1f);
                break;
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.25f, 0.6f);
        if (sections == null) return;
        foreach (var s in sections) if (s != null) Gizmos.DrawWireSphere(s.transform.position, spawnDistance);
    }
}
