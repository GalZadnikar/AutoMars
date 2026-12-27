using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// Floating damage number: pops in bigger than its final size, drifts up and shrinks away. Built in code and reused (pool).
/// Bullets that hit the same enemy quickly after each other add up in ONE number that grows with every hit, so a
/// burst reads as "48" and not as twelve little fours. The colour tells if the weapon fits the enemy:
/// orange = strong against it, white = normal, small grey = the armour took most of it.
public class DamageNumber : MonoBehaviour
{
    /// How the hit that is being dealt right now goes (PlayerWeapon sets it around its hits; MeleeTarget reads it).
    public static HitGrade Grade;
    /// On while a weapon deals its hits: numbers on the same enemy add up.
    public static bool Stacks;

    static readonly Dictionary<Health, DamageNumber> live = new Dictionary<Health, DamageNumber>();
    static readonly Stack<DamageNumber> pool = new Stack<DamageNumber>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Grade = HitGrade.Normal; Stacks = false; live.Clear(); pool.Clear(); }

    const float StackTime = 0.42f;
    static readonly Color Normal = Color.white, Strong = new Color(1f, 0.7f, 0.18f), Blocked = new Color(0.72f, 0.78f, 0.86f), Kill = new Color(1f, 0.85f, 0.3f);

    TextMeshPro text;
    Transform cam;
    Health on;
    float age, size, side, total, life;
    int hits;

    /// A number on an enemy. While a weapon is firing (Stacks) it adds to the number that is already there.
    public static void Hit(Health h, float amount, HitGrade grade, bool killed)
    {
        if (h == null) return;
        Vector3 pos = h.transform.position + Vector3.up * (h.barHeight + 0.4f);
        DamageNumber n;
        if (Stacks && live.TryGetValue(h, out n) && n != null && n.on == h && n.age < StackTime)
        {
            n.total += amount;
            n.hits++;
            n.age = 0f;
            n.Set(grade, killed);
            return;
        }
        n = Make(pos);
        n.on = h;
        n.total = amount;
        n.Set(grade, killed);
        live[h] = n;
    }

    /// A plain number at a place (rocks, crates).
    public static void Spawn(Vector3 pos, float amount, bool big = false)
    {
        var n = Make(pos);
        n.total = amount;
        n.Set(HitGrade.Normal, big);
    }

    /// A short word that pops up the same way ("ARMOUR BROKEN").
    public static void Word(Vector3 pos, string word, Color color)
    {
        var n = Make(pos);
        n.side = 0f;
        n.size = 0.8f;
        n.life = 1.15f;
        n.text.text = word;
        n.text.color = color;
    }

    void Set(HitGrade grade, bool killed)
    {
        text.text = Mathf.Max(1, Mathf.RoundToInt(total)).ToString();
        text.color = killed ? Kill : grade == HitGrade.Strong ? Strong : grade == HitGrade.Blocked ? Blocked : Normal;
        float s = killed ? 1.3f : grade == HitGrade.Strong ? 1.12f : grade == HitGrade.Blocked ? 0.72f : 0.95f;
        size = s * (1f + Mathf.Min(0.4f, (hits - 1) * 0.05f));
    }

    static DamageNumber Make(Vector3 pos)
    {
        DamageNumber n = null;
        while (pool.Count > 0 && n == null) n = pool.Pop();
        if (n == null)
        {
            var go = new GameObject("Damage Number");
            var t = go.AddComponent<TextMeshPro>();
            t.fontSize = 8.5f;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(8f, 2f);
            t.sortingOrder = 20;
            UIKit.Outlined(t, true);   // dark rim round the letters: readable on sand, on pale rock and in the dark
            n = go.AddComponent<DamageNumber>();
            n.text = t;
        }
        // a step nearer to the camera: the same spot on the screen, but not behind the rock next to the enemy
        if (Camera.main != null) pos += (Camera.main.transform.position - pos).normalized * 2.5f;
        n.on = null;
        n.age = 0f;
        n.hits = 1;
        n.life = 0.75f;
        n.side = Random.Range(-0.4f, 0.4f);
        n.transform.position = pos + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.1f, 0.15f), 0f);
        n.transform.localScale = Vector3.one * 0.3f;
        n.text.alpha = 1f;
        n.gameObject.SetActive(true);
        return n;
    }

    void LateUpdate()
    {
        age += Time.deltaTime;
        float k = age / life;
        if (k >= 1f)
        {
            DamageNumber n;
            if (on != null && live.TryGetValue(on, out n) && n == this) live.Remove(on);
            on = null;
            gameObject.SetActive(false);
            pool.Push(this);
            return;
        }

        // pop: 0.3 -> 1.4 in 0.08 s, settle to 1 in the next 0.12 s (a number that grows pops from its own size)
        float from = hits > 1 ? 1f : 0.3f, top = hits > 1 ? 1.25f : 1.4f;
        float s = age < 0.08f ? Mathf.Lerp(from, top, age / 0.08f) : Mathf.Lerp(top, 1f, Mathf.Clamp01((age - 0.08f) / 0.12f));
        if (k > 0.7f) s *= Mathf.SmoothStep(1f, 0f, (k - 0.7f) / 0.3f);   // it shrinks away; fading would build its letters new every frame
        transform.localScale = Vector3.one * s * size;
        transform.position += (Vector3.up * Mathf.Lerp(hits > 1 ? 0.8f : 2.4f, 0.4f, k) + Vector3.right * side) * Time.deltaTime;

        if (cam == null && Camera.main != null) cam = Camera.main.transform;
        if (cam != null) transform.rotation = cam.rotation;
    }
}
