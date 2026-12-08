using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// THE PLUG: a huge rock that blocks a cave. It has weak points (MeleeTargets with a pickaxe level) that come
/// up one at a time. Breaking one wakes a wave of spiders; after the last one the rock bursts and the cave opens.
public class PlugRock : MonoBehaviour
{
    public static PlugRock Instance { get; private set; }
    public static event Action<PlugRock> Opened;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Opened = null; }

    public string displayName = "THE PLUG";
    [Tooltip("Pickaxe level every weak point needs")]
    public int requiredLevel = 3;
    [Tooltip("Broken in this order, one at a time")]
    public MeleeTarget[] weakPoints;
    [Tooltip("The big rock. Shrinks a little with every weak point and is gone at the end")]
    public Transform body;
    [Tooltip("Switched on when the plug is open (the cave portal)")]
    public Behaviour[] enableOnOpen;
    [Tooltip("Shown when the plug is open (labels, rings)")]
    public GameObject[] showOnOpen;
    public Color color = new Color(1f, 0.45f, 0.95f);

    [Header("Waves between the weak points")]
    public int waveBase = 2;
    public int wavePerStage = 1;
    [Tooltip("Spiders come out of the ground this far from the plug")]
    public float waveRadius = 7f;
    [Tooltip("Seconds before the next weak point shows, at the least")]
    public float nextDelay = 2.5f;
    [Tooltip("The next weak point shows after this long even if spiders are still alive")]
    public float waveTimeout = 14f;

    public bool Open { get; private set; }
    public int Broken { get; private set; }
    public int Total => weakPoints != null ? weakPoints.Length : 0;

    int index = -1;
    bool waiting, seenAlive;
    Vector3 bodyScale;
    readonly List<EnemySpider> wave = new List<EnemySpider>();

    void Awake()
    {
        Instance = this;
        if (body != null) bodyScale = body.localScale;
        if (weakPoints != null)
            foreach (var w in weakPoints)
            {
                if (w == null) continue;
                w.requiredLevel = requiredLevel;
                w.respawnDelay = 0f;
                w.gameObject.SetActive(false);
            }
        if (enableOnOpen != null) foreach (var b in enableOnOpen) if (b != null) b.enabled = false;
        if (showOnOpen != null) foreach (var g in showOnOpen) if (g != null) g.SetActive(false);
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start() { Activate(0); }

    void Activate(int i)
    {
        index = i;
        seenAlive = false;
        if (i < 0 || i >= Total || weakPoints[i] == null) return;
        weakPoints[i].gameObject.SetActive(true);
        OutpostFX.Sparkle(weakPoints[i].transform.position + Vector3.up * 0.8f, color, 1.6f, 24);
    }

    void Update()
    {
        if (Open || waiting || index < 0 || index >= Total) return;
        var w = weakPoints[index];
        if (w != null)
        {
            if (w.Alive) { seenAlive = true; return; }
            if (!seenAlive) return;   // not started yet
        }
        StartCoroutine(StageDone());
    }

    IEnumerator StageDone()
    {
        waiting = true;
        Broken++;
        CameraShake.Kick(0.35f, null, 0.5f);
        if (body != null) StartCoroutine(Shrink(bodyScale * Mathf.Lerp(1f, 0.7f, Broken / (float)Mathf.Max(1, Total))));

        if (Broken >= Total) { yield return OpenUp(); yield break; }

        GameToast.Show(displayName + " CRACKED  " + Broken + "/" + Total, color);
        SpawnWave(waveBase + wavePerStage * (Broken - 1));
        yield return new WaitForSeconds(nextDelay);
        for (float t = 0f; t < waveTimeout && WaveAlive(); t += Time.deltaTime) yield return null;
        Activate(index + 1);
        waiting = false;
    }

    IEnumerator Shrink(Vector3 to)
    {
        Vector3 from = body.localScale;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
        {
            if (body == null) yield break;
            body.localScale = Vector3.LerpUnclamped(from, to, 1f - (1f - t) * (1f - t));
            yield return null;
        }
        if (body != null) body.localScale = to;
    }

    IEnumerator OpenUp()
    {
        Vector3 p = (body != null ? body.position : transform.position) + Vector3.up * 1.2f;
        yield return new WaitForSeconds(0.35f);
        CameraShake.Kick(0.6f, null, 0.8f);
        OutpostFX.Puff(p, 3.5f, new Color(0.75f, 0.62f, 0.5f), 26);
        OutpostFX.Sparkle(p, color, 3.5f, 60);
        CombatFX.Hit(p, Vector3.up, color, 3f);
        if (body != null) body.gameObject.SetActive(false);
        if (enableOnOpen != null) foreach (var b in enableOnOpen) if (b != null) b.enabled = true;
        if (showOnOpen != null) foreach (var g in showOnOpen) if (g != null) g.SetActive(true);
        Open = true;
        GameToast.Show(displayName + " IS OPEN  -  A CAVE!", color);
        Opened?.Invoke(this);
    }

    void SpawnWave(int count)
    {
        wave.Clear();
        float start = UnityEngine.Random.Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            float a = (start + i * 360f / Mathf.Max(1, count)) * Mathf.Deg2Rad;
            Vector3 pos = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * waveRadius;
            var s = EnemySpider.Spawn(pos);
            if (s == null) continue;
            s.detectRange = 40f;
            s.loseRange = 60f;
            s.leashRadius = 60f;
            OutpostFX.Puff(pos + Vector3.up * 0.3f, 1.4f, new Color(0.75f, 0.62f, 0.5f), 10);
            wave.Add(s);
        }
    }

    bool WaveAlive()
    {
        foreach (var s in wave)
            if (s != null && s.Health != null && !s.Health.IsDead) return true;
        return false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, waveRadius);
    }
}
