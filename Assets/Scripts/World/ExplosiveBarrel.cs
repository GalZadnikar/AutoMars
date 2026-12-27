using UnityEngine;

/// A barrel that blows up: hit by a bullet, the pickaxe or another blast. It takes the monsters around it with it (and the
/// player, when he stands too close). Its Health and MeleeTarget are on the same object.
[RequireComponent(typeof(Health))]
public class ExplosiveBarrel : MonoBehaviour
{
    public float radius = 3.2f;
    public float playerDamage = 15f;
    public float enemyDamage = 45f;
    public float push = 9f;
    [Tooltip("Seconds it hisses before it goes off")]
    public float fuse = 0.35f;
    public Color color = new Color(1f, 0.5f, 0.15f);

    Health hp;
    float t = -1f;
    BossTelegraph mark;

    void Awake()
    {
        hp = GetComponent<Health>();
        hp.OnDied += Light;
    }

    void OnDestroy() { if (hp != null) hp.OnDied -= Light; }

    void Light()
    {
        t = Mathf.Max(0.02f, fuse);
        mark = BossTelegraph.Disc(this, transform.position, radius, color);
        CombatFX.Hit(transform.position + Vector3.up * 1f, Vector3.up, color, 1.4f);
    }

    void Update()
    {
        if (t < 0f) return;
        t -= Time.deltaTime;
        if (mark != null) mark.progress = 1f - Mathf.Clamp01(t / Mathf.Max(0.02f, fuse));
        if (t > 0f) return;
        t = -1f;
        if (mark != null) { mark.Hit(); mark = null; }
        Blast.Go(transform.position, radius, playerDamage, enemyDamage, push, color, gameObject);
    }

    /// A bullet hit something that is not an enemy: was it a barrel?
    public static bool Shot(Health h, float damage)
    {
        if (h == null || h.GetComponent<ExplosiveBarrel>() == null) return false;
        h.Damage(Mathf.Max(damage, 2.5f));
        return true;
    }
}
