using System.Collections.Generic;
using UnityEngine;

/// What an enemy is, for the weapons: every weapon has one kind it is made for (WeaponDef > What it is good at).
public enum EnemyClass { Normal, Swarm, Armoured, Flying, Boss }

/// How a hit went: Strong = the right weapon for this enemy, Blocked = the armour (or its kind) took most of it.
public enum HitGrade { Normal, Strong, Blocked }

/// Kind and armour of an enemy. Put it next to its Health.
/// ARMOUR: every plate on it takes `armour` off each hit, so small bullets do next to nothing. A weapon that breaks
/// armour (revolver, nova, a pickaxe blow, any explosion) goes through and knocks one plate off per hit. With the last
/// plate gone it is a normal enemy for every weapon: strip it with the heavy gun, finish it with the fast one.
/// Enemies without this component still have a kind: drones fly, bosses are bosses, everything else is Normal.
public class EnemyTraits : MonoBehaviour
{
    public EnemyClass kind = EnemyClass.Normal;
    [Tooltip("Taken off every hit while it still has plates (a hit always does at least a little)")]
    public float armour;
    [Tooltip("The plates (parts of the model). One flies off per armour-breaking hit")]
    public Transform[] plates;
    public Color plateColor = new Color(0.75f, 0.82f, 0.9f);

    static readonly Dictionary<Health, EnemyTraits> known = new Dictionary<Health, EnemyTraits>();
    static readonly Dictionary<Health, EnemyClass> kinds = new Dictionary<Health, EnemyClass>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { known.Clear(); kinds.Clear(); }

    int left = -1;
    /// Plates still on it.
    public int PlatesLeft { get { if (left < 0) left = plates != null ? plates.Length : 0; return left; } }
    public bool Armoured => armour > 0f && PlatesLeft > 0;

    void Awake() { var h = GetComponent<Health>(); if (h != null) { known[h] = this; kinds[h] = kind; } }
    void OnDestroy() { var h = GetComponent<Health>(); if (h != null) { known.Remove(h); kinds.Remove(h); } }

    public static EnemyTraits Of(Health h)
    {
        EnemyTraits t;
        return h != null && known.TryGetValue(h, out t) ? t : null;
    }

    public static EnemyClass KindOf(Health h)
    {
        if (h == null) return EnemyClass.Normal;
        EnemyClass k;
        if (kinds.TryGetValue(h, out k)) return k;
        k = h.GetComponent<EnemyDrone>() != null ? EnemyClass.Flying : h.GetComponentInParent<EnemyBoss>() != null ? EnemyClass.Boss : EnemyClass.Normal;
        if (kinds.Count > 400) kinds.Clear();   // enemies come and go
        kinds[h] = k;
        return k;
    }

    /// Works out what a weapon's hit really does to this enemy.
    public static float Resolve(WeaponDef def, Health h, float damage, out HitGrade grade)
    {
        grade = HitGrade.Normal;
        if (def == null || h == null) return damage;
        float k = def.Against(KindOf(h));
        damage *= k;
        if (k >= 1.3f) grade = HitGrade.Strong;
        else if (k <= 0.7f) grade = HitGrade.Blocked;
        var t = Of(h);
        if (t != null && t.Armoured)
        {
            if (def.breaksArmour) { grade = HitGrade.Strong; t.BreakPlate(h.AimPoint); }
            else
            {
                damage = Mathf.Max(damage * 0.15f, damage - t.armour);
                grade = HitGrade.Blocked;
            }
        }
        return damage;
    }

    /// Knocks one plate off. True when that was the last one.
    public bool BreakPlate(Vector3 from)
    {
        if (PlatesLeft <= 0) return false;
        left--;
        var p = plates[left];
        if (p != null)
        {
            CombatFX.MeleeHit(p.position, Vector3.up, plateColor, 1.4f);
            FlyingBit.Throw(p, (p.position - transform.position).normalized + Vector3.up * 1.2f, 5f);
        }
        if (left > 0) return false;
        DamageNumber.Word(transform.position + Vector3.up * 2.4f, "ARMOUR BROKEN", new Color(1f, 0.85f, 0.3f));
        return true;
    }
}

/// A piece that came loose (an armour plate, a chunk of scrap): it flies off, bounces, lies there for a moment and shrinks away.
public class FlyingBit : MonoBehaviour
{
    Vector3 v, spin, scale;
    float age, life = 1.6f;

    public static void Throw(Transform bit, Vector3 dir, float speed)
    {
        if (bit == null) return;
        bit.SetParent(null, true);
        foreach (var c in bit.GetComponentsInChildren<Collider>()) Destroy(c);
        var f = bit.gameObject.AddComponent<FlyingBit>();
        f.v = dir.normalized * speed * Random.Range(0.8f, 1.25f);
        f.spin = Random.onUnitSphere * Random.Range(360f, 900f);
        f.scale = bit.localScale;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        if (age > life) { Destroy(gameObject); return; }
        v.y -= 20f * dt;
        Vector3 p = transform.position + v * dt;
        float g = GroundUtil.Height(p, p.y - 1f) + 0.12f;
        if (p.y < g && v.y < 0f)
        {
            p.y = g;
            v = new Vector3(v.x * 0.5f, -v.y * 0.35f, v.z * 0.5f);
            spin *= 0.45f;
        }
        transform.position = p;
        transform.Rotate(spin * dt, Space.World);
        if (age > life - 0.35f) transform.localScale = scale * Mathf.Clamp01((life - age) / 0.35f);
    }
}
