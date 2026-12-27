using System;
using System.Collections.Generic;
using UnityEngine;

/// A NEST - a pulsing thing full of eggs. While the player is near, small monsters keep crawling out of it; the only way
/// to stop them is to destroy it (shoot it or hit it with the pickaxe). It holds good loot, and it grows back after a
/// few minutes once he is far away.
/// Needs Health (the nest is a target), MeleeTarget (it can be smashed) and usually a LootDrop.
[RequireComponent(typeof(Health))]
[RequireComponent(typeof(MeleeTarget))]
public class MonsterNest : MonoBehaviour
{
    public static readonly List<MonsterNest> All = new List<MonsterNest>();
    /// A nest was destroyed.
    public static event Action<MonsterNest> Destroyed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); Destroyed = null; }

    [Tooltip("What crawls out")]
    public GameObject monster;
    [Tooltip("At most this many of its monsters are alive at the same time")]
    [Min(1)] public int atOnce = 5;
    [Tooltip("How many come out at once when it wakes up")]
    public int firstBurst = 3;
    [Tooltip("Seconds between two monsters")]
    public float every = 2.6f;
    [Tooltip("It wakes up when the player is this close (m)")]
    public float wakeRange = 9f;
    [Tooltip("How far its monsters follow him (m)")]
    public float leash = 20f;
    [Tooltip("The part that breathes")]
    public Transform breathing;
    public float breath = 0.06f;
    public Color slime = new Color(0.75f, 0.35f, 0.95f);

    Health hp;
    readonly List<EnemySpider> brood = new List<EnemySpider>();
    Vector3 scale;
    float t, hurt;
    bool awake, dead;

    public bool Alive => hp != null && !hp.IsDead;

    void Awake()
    {
        hp = GetComponent<Health>();
        hp.OnDied += OnDied;
        hp.OnHealed += OnHealed;
        hp.OnDamaged += (a, s) => { hurt = 1f; if (!awake) Wake(); };
        if (breathing != null) scale = breathing.localScale;
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void OnDied()
    {
        if (dead) return;
        dead = true;
        awake = false;
        CombatFX.Explode(transform.position + Vector3.up * 0.6f, 1.6f, slime);
        CameraShake.Kick(0.6f, null, 0.35f);
        Destroyed?.Invoke(this);
    }

    void OnHealed() { if (dead && hp.IsFull) dead = false; }   // it has grown back

    void Wake()
    {
        awake = true;
        t = every;
        if (!string.IsNullOrEmpty(name)) CombatFX.Hit(transform.position + Vector3.up * 0.8f, Vector3.up, slime, 1.8f);
        CameraShake.Kick(0.25f, null, 0.3f);
        for (int i = 0; i < firstBurst; i++) Hatch();
    }

    void Update()
    {
        if (dead || hp == null) return;
        hurt = Mathf.MoveTowards(hurt, 0f, Time.deltaTime * 4f);
        if (breathing != null)
        {
            float s = Mathf.Sin(Time.time * (awake ? 5.5f : 1.8f)) * breath * (awake ? 1.6f : 1f) + hurt * 0.08f;
            breathing.localScale = new Vector3(scale.x * (1f + s), scale.y * (1f - s * 0.7f), scale.z * (1f + s));
        }
        var p = PlayerHealth.Instance;
        if (p == null || monster == null) return;
        Vector3 d = p.transform.position - transform.position; d.y = 0f;
        float dist = d.magnitude;
        if (!awake)
        {
            if (dist <= wakeRange && !PlayerHealth.KnockedOut && !UIState.Cinematic) Wake();
            return;
        }
        if (dist > wakeRange * 1.9f || PlayerHealth.KnockedOut) { awake = false; return; }
        for (int i = brood.Count - 1; i >= 0; i--) if (brood[i] == null || brood[i].Health.IsDead) brood.RemoveAt(i);
        t -= Time.deltaTime;
        if (t > 0f || brood.Count >= atOnce) return;
        t = every;
        Hatch();
    }

    void Hatch()
    {
        if (monster == null || brood.Count >= atOnce) return;
        Vector2 r = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(1.3f, 2.1f);
        Vector3 p = transform.position + new Vector3(r.x, 0f, r.y);
        CombatFX.Hit(p + Vector3.up * 0.3f, Vector3.up, slime, 1f);
        var s = EnemySpider.Spawn(monster, p);
        if (s == null) return;
        s.detectRange = Mathf.Max(s.detectRange, wakeRange + 6f);
        s.loseRange = s.detectRange * 1.6f;
        s.leashRadius = leash;
        s.respawnDelay = 0f;
        brood.Add(s);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = slime;
        Gizmos.DrawWireSphere(transform.position, wakeRange);
    }
}
