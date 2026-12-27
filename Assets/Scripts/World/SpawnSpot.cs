using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// SPAWN SPOT - "in this circle live 2 spiders" (or 4 stones, 1 drone, a leech hole ...).
/// Put it in the scene, drag in what should live there (any enemy prefab from Resources/Enemies, a rock, or an object
/// from the scene used as a template), set how many and the radius.
/// The members stand / wander there with their own behaviour (spiders and drones only come for the player when he
/// gets close or hits them). When they are gone a countdown shows on the spot, and at 0 they are back.
public class SpawnSpot : MonoBehaviour
{
    public enum Refill { WhenAllAreGone, OneByOne }

    [Header("What lives here")]
    [Tooltip("Enemy prefab, rock, or a scene object used as a template (it can be switched off: the copies are switched on)")]
    public GameObject prefab;
    [Min(1)] public int count = 2;
    [Tooltip("They appear (and spiders / drones stay) inside this circle (m)")]
    public float radius = 4f;
    [Tooltip("Height above the ground the copies are put at")]
    public float heightOffset = 0.05f;

    [Header("Respawn")]
    [Tooltip("Seconds on the countdown")]
    public float respawnSeconds = 30f;
    [Tooltip("When All Are Gone: the countdown starts when the last one is killed and all come back together. One By One: every loss is refilled after the countdown")]
    public Refill refill = Refill.WhenAllAreGone;
    public bool spawnAtStart = true;

    [Header("Enemies (0 = keep the prefab's own value)")]
    [Tooltip("Spiders: they notice the player this close")]
    public float noticeRange = 0f;
    [Tooltip("Spiders and drones: never chase further than this from the spot")]
    public float leashRadius = 0f;

    [Header("Countdown on the spot")]
    public bool showTimer = true;
    public float labelHeight = 2.2f;
    public float labelSize = 6f;
    public Color labelColor = new Color(1f, 0.95f, 0.8f);
    [Tooltip("Circle on the ground while the countdown runs")]
    public bool showRing = true;

    class Member
    {
        public GameObject go;
        public Health health;
        public MeleeTarget melee;
        public EnemyLeech leech;
    }

    readonly List<Member> members = new List<Member>();
    float timer = -1f;
    bool spawnedOnce;
    TextMeshPro label;
    LineRenderer ring;

    /// Members that are alive right now.
    public int Alive { get; private set; }
    /// Seconds left on the countdown (-1 = not running).
    public float TimeLeft => timer;

    void Start()
    {
        if (spawnAtStart) Fill();
    }

    void Update()
    {
        int alive = 0;
        for (int i = members.Count - 1; i >= 0; i--)
        {
            var m = members[i];
            if (m.go == null) { members.RemoveAt(i); continue; }
            if (!Dead(m)) alive++;
        }
        Alive = alive;
        int missing = count - alive;
        bool due = missing > 0 && (refill == Refill.OneByOne || alive == 0);
        if (!due || prefab == null) { timer = -1f; ShowTimer(false); return; }

        if (timer < 0f) timer = spawnedOnce ? respawnSeconds : spawnAtStart ? 0f : respawnSeconds;
        timer -= Time.deltaTime;
        if (timer > 0f) { ShowTimer(true); return; }

        timer = -1f;
        ShowTimer(false);
        if (refill == Refill.WhenAllAreGone) Fill();
        else { ClearBodies(1); SpawnOne(); }
    }

    static bool Dead(Member m)
    {
        if (!m.go.activeInHierarchy) return true;
        if (m.health == null) m.health = m.go.GetComponentInChildren<Health>();   // the leech adds its own later
        if (m.health != null && m.health.IsDead) return true;
        if (m.melee != null && m.melee.breakOnDeath && !m.melee.Alive) return true;
        if (m.leech != null && m.leech.IsDead) return true;
        return false;
    }

    /// Removes what is left of dead members (bodies, broken rocks): all of them, or at most 'max'.
    void ClearBodies(int max = int.MaxValue)
    {
        for (int i = members.Count - 1; i >= 0 && max > 0; i--)
        {
            var m = members[i];
            if (m.go != null && !Dead(m)) continue;
            if (m.go != null) Destroy(m.go);
            members.RemoveAt(i);
            max--;
        }
    }

    /// Brings the spot back to full strength right now.
    public void Fill()
    {
        ClearBodies();
        int guard = 0;
        while (members.Count < count && guard++ < count * 2) if (SpawnOne() == null) break;
    }

    public GameObject SpawnOne()
    {
        if (prefab == null) return null;
        spawnedOnce = true;
        Vector3 pos = transform.position;
        var paint = GroundPaint.Find();
        // things that stand still (rocks, crystals) keep their distance from what already stands there
        var body = prefab.GetComponent<MeleeTarget>();
        float size = body != null && body.breakOnDeath ? body.radius * prefab.transform.localScale.x : 0f;
        for (int tries = 0; tries < (size > 0f ? 48 : 16); tries++)
        {
            Vector2 r = Random.insideUnitCircle * Mathf.Max(0f, radius);
            Vector3 p = transform.position + new Vector3(r.x, 0f, r.y);
            if (paint != null && paint.LandSD(p.x, p.z) < 1f) continue;   // not over a hole
            bool crowded = false;
            float apart = Mathf.Max(1.4f, size * 2.1f);
            foreach (var m in members)
                if (m.go != null && Flat(m.go.transform.position - p) < apart) { crowded = true; break; }
            if (!crowded && size > 0f)
                foreach (var o in MeleeTarget.All)
                    if (o != null && o.breakOnDeath && Flat(o.transform.position - p) < size + o.radius * o.transform.lossyScale.x + 0.15f) { crowded = true; break; }
            // ... nor in a tree, a wall or a building
            if (!crowded && size > 0f && Physics.CheckSphere(new Vector3(p.x, GroundUtil.Height(p, transform.position.y) + size * 0.75f + 0.35f, p.z), size * 0.75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) crowded = true;
            pos = p;
            if (!crowded) break;
        }
        pos.y = GroundUtil.Height(pos, transform.position.y) + heightOffset;

        var go = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
        go.name = prefab.name;
        go.SetActive(true);
        var member = new Member { go = go, health = go.GetComponentInChildren<Health>(), melee = go.GetComponent<MeleeTarget>(), leech = go.GetComponent<EnemyLeech>() };

        // the spot does the respawning, and keeps its members around it
        var spider = go.GetComponent<EnemySpider>();
        if (spider != null)
        {
            spider.respawnDelay = 0f;
            spider.wanderRadius = Mathf.Min(spider.wanderRadius, Mathf.Max(1f, radius));
            if (noticeRange > 0f) spider.detectRange = noticeRange;
            if (leashRadius > 0f) spider.leashRadius = leashRadius;
        }
        var drone = go.GetComponent<EnemyDrone>();
        if (drone != null)
        {
            Vector3 home = transform.position; home.y = GroundUtil.Height(home, home.y);
            drone.home = home;
            drone.homeRadius = Mathf.Max(1f, radius);
            if (noticeRange > 0f) { drone.detectRange = noticeRange; drone.loseRange = Mathf.Max(noticeRange + 3f, drone.attackRange); }
            if (leashRadius > 0f) drone.leashRadius = leashRadius;
        }
        if (member.melee != null && spider == null) member.melee.respawnDelay = 0f;

        members.Add(member);
        return go;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    // ------------------------------------------------------------------ countdown

    /// Is the spot where the player can see it: not in the dark of the fog, or he stands close to its circle.
    bool Seen()
    {
        var fog = FogOfWar.Instance;
        if (fog == null || fog.IsKnown(transform.position)) return true;
        var player = PlayerHealth.Instance;
        if (player == null) return false;
        Vector3 d = player.transform.position - transform.position; d.y = 0f;
        return d.magnitude < radius + 5f;
    }

    void ShowTimer(bool on)
    {
        bool seen = on && Seen();
        if (showTimer && seen)
        {
            if (label == null)
            {
                var go = new GameObject("Countdown");
                go.transform.SetParent(transform, false);
                label = go.AddComponent<TextMeshPro>();
                label.alignment = TextAlignmentOptions.Center;
                label.fontStyle = FontStyles.Bold;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.rectTransform.sizeDelta = new Vector2(6f, 2f);
                UIKit.Outlined(label);
            }
            label.fontSize = labelSize;
            label.color = labelColor;
            int s = Mathf.CeilToInt(Mathf.Max(0f, timer));
            label.text = s >= 60 ? (s / 60) + ":" + (s % 60).ToString("00") : s.ToString();
            Vector3 p = transform.position; p.y = GroundUtil.Height(p, p.y) + labelHeight;
            label.transform.position = p;
            var cam = Camera.main;
            if (cam != null) label.transform.rotation = cam.transform.rotation;
        }
        if (label != null && label.gameObject.activeSelf != (showTimer && seen)) label.gameObject.SetActive(showTimer && seen);

        if (showRing && seen && ring == null)
        {
            var go = new GameObject("Ring");
            go.transform.SetParent(transform, false);
            ring = go.AddComponent<LineRenderer>();
            ring.useWorldSpace = true; ring.loop = true;
            ring.widthMultiplier = 0.09f;
            ring.material = new Material(Shader.Find("Sprites/Default"));
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            const int n = 48;
            ring.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Mathf.Max(1f, radius);
                p.y = GroundUtil.Height(p, p.y) + 0.12f;
                ring.SetPosition(i, p);
            }
        }
        if (ring != null)
        {
            bool show = showRing && seen;
            if (ring.gameObject.activeSelf != show) ring.gameObject.SetActive(show);
            if (show)
            {
                float k = respawnSeconds > 0f ? 1f - Mathf.Clamp01(timer / respawnSeconds) : 1f;
                var c = labelColor; c.a = Mathf.Lerp(0.25f, 0.8f, k);
                ring.startColor = ring.endColor = c;
            }
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.45f, 0.2f, 0.9f);
        const int n = 40;
        Vector3 prev = transform.position + Vector3.right * radius;
        for (int i = 1; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
        Gizmos.DrawSphere(transform.position + Vector3.up * 0.4f, 0.25f);
#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 1.6f, count + " x " + (prefab != null ? prefab.name : "(nothing set)") + "   " + respawnSeconds.ToString("0") + " s");
#endif
    }
}
