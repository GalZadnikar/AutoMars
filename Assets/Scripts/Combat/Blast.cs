using System.Collections.Generic;
using UnityEngine;

/// An explosion in the world (a bomber, a barrel): it hurts the player's side AND the monsters around it, throws them
/// away from its middle, and breaks the scrap and small rocks it reaches. So a bomber shot at the right moment is a
/// weapon, and standing next to one is a bad idea.
public static class Blast
{
    /// While a blast deals its damage: where it is. Enemies are thrown away from here, not away from the attacker.
    public static Vector3? Centre { get; private set; }

    static readonly List<Health> around = new List<Health>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Centre = null; around.Clear(); }

    /// source = who gets the blame (may be the thing that blows up).
    public static void Go(Vector3 at, float radius, float playerDamage, float enemyDamage, float push, Color color, GameObject source, float fx = 1f)
    {
        CombatFX.Explode(at + Vector3.up * 0.5f, radius * 0.75f * fx, color);
        CameraShake.Kick(Mathf.Clamp(Near(at, 16f) * 0.9f, 0f, 0.9f), null, 0.32f);
        if (playerDamage > 0f) EnemyBoss.HurtCircle(source, at, radius, playerDamage, push, 0.3f, true);

        var was = Centre;
        Centre = at;
        try
        {
            if (enemyDamage > 0f)
            {
                around.Clear();
                Targeting.FindAll(Team.Enemy, at, radius + 0.4f, around);
                var hit = around.ToArray();   // a kill may set off the next bomb while we go through the list
                foreach (var h in hit)
                {
                    if (h == null || h.IsDead || (source != null && h.gameObject == source)) continue;
                    var t = EnemyTraits.Of(h);
                    if (t != null && t.Armoured) t.BreakPlate(at);
                    float done = h.Damage(enemyDamage, source);
                    if (done > 0f) DamageNumber.Hit(h, done, HitGrade.Strong, h.IsDead);
                }
            }
            BreakThings(at, radius, enemyDamage > 0f ? enemyDamage : playerDamage);
        }
        finally { Centre = was; }
    }

    /// Scrap, crates and rocks in the blast (what needs a high pickaxe level holds).
    static void BreakThings(Vector3 at, float radius, float damage)
    {
        var all = MeleeTarget.All;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            if (i >= all.Count) continue;
            var m = all[i];
            if (m == null || !m.Alive || !m.breakOnDeath || m.requiredLevel > 1) continue;
            Vector3 d = m.transform.position - at; d.y = 0f;
            if (d.magnitude > radius + m.radius * 0.5f) continue;
            m.TakeHit(damage * 1.5f, m.Center, d.sqrMagnitude > 0.001f ? d.normalized : Vector3.forward, null);
        }
    }

    /// 1 = the player stands on it, 0 = further away than `range`.
    static float Near(Vector3 at, float range)
    {
        var p = PlayerHealth.Instance;
        if (p == null) return 0f;
        Vector3 d = p.transform.position - at; d.y = 0f;
        return 1f - Mathf.Clamp01(d.magnitude / range);
    }
}
