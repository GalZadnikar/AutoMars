using System.Collections.Generic;
using UnityEngine;

/// One line of an outpost's offer: a number now and what the next level makes of it (next = null: no change).
public struct OutpostStat
{
    public string label, now, next;
    public OutpostStat(string label, string now, string next) { this.label = label; this.now = now; this.next = next; }
}

/// What each kind of outpost upgrades, read from the systems that own the numbers:
///   Shovel / Pickaxe -> ToolProgress, Weapon -> WeaponProgress, Player -> the player's level (PlayerUpgrades / BuildingUpgrades).
/// The outpost popup only talks to this class, so a new kind needs a case here and nothing else.
public static class OutpostOffer
{
    static readonly List<KeyValuePair<string, string>> a = new List<KeyValuePair<string, string>>(), b = new List<KeyValuePair<string, string>>();

    /// The thing that gets better, as shown on the popup.
    public static string Subject(OutpostKind k)
    {
        switch (k)
        {
            case OutpostKind.Shovel: return ToolProgress.Name(ToolKind.Shovel);
            case OutpostKind.Pickaxe: return "PICKAXE";
            case OutpostKind.Weapon: return "WEAPON";
            default: return "SUIT";
        }
    }

    static bool IsTool(OutpostKind k) => k == OutpostKind.Shovel || k == OutpostKind.Pickaxe;
    static ToolKind Tool(OutpostKind k) => k == OutpostKind.Shovel ? ToolKind.Shovel : ToolKind.Pickaxe;

    static BuildingUpgrades PlayerTree
    {
        get
        {
            var p = PlayerUpgrades.Instance;
            var u = p != null ? p.Upgrades : null;
            return u != null && u.tree != null ? u : null;
        }
    }

    /// False when the scene has no system behind this kind (the popup then shows nothing to buy).
    public static bool Available(OutpostKind k)
    {
        if (IsTool(k)) return ToolProgress.Instance != null;
        if (k == OutpostKind.Weapon) return WeaponProgress.Instance != null;
        return PlayerTree != null;
    }

    public static int Level(OutpostKind k)
    {
        if (!Available(k)) return 1;
        if (IsTool(k)) return ToolProgress.Instance.Level(Tool(k));
        if (k == OutpostKind.Weapon) return WeaponProgress.Instance.level;
        return PlayerTree.Level;
    }

    public static int MaxLevel(OutpostKind k)
    {
        if (!Available(k)) return 1;
        if (IsTool(k)) return ToolProgress.Instance.MaxLevel(Tool(k));
        if (k == OutpostKind.Weapon) return WeaponProgress.Instance.MaxLevel;
        return PlayerTree.MaxLevel;
    }

    public static bool IsMax(OutpostKind k) => Level(k) >= MaxLevel(k);

    public static void NextCost(OutpostKind k, out int sand, out int stone)
    {
        sand = stone = 0;
        if (!Available(k) || IsMax(k)) return;
        if (IsTool(k)) ToolProgress.Instance.NextCost(Tool(k), out sand, out stone);
        else if (k == OutpostKind.Weapon) WeaponProgress.Instance.NextCost(out sand, out stone);
        else sand = PlayerTree.NextLevelCost;
    }

    /// The price of the next level, material by material (empty = nothing to buy).
    public static void NextBill(OutpostKind k, List<MaterialCost> into)
    {
        into.Clear();
        if (!Available(k) || IsMax(k)) return;
        if (IsTool(k)) ToolProgress.Instance.NextBill(Tool(k), into);
        else if (k == OutpostKind.Weapon) WeaponProgress.Instance.NextBill(into);
        else
        {
            Bill.Add(into, ResourceKind.Sand, PlayerTree.NextLevelCost);
            var more = PlayerUpgrades.Instance.AlsoForNextLevel;
            if (more != null) Bill.Add(into, more.kind, more.amount);
        }
    }

    static readonly List<MaterialCost> suit = new List<MaterialCost>();

    public static bool CanAfford(OutpostKind k)
    {
        if (!Available(k) || IsMax(k)) return false;
        if (IsTool(k)) return ToolProgress.Instance.CanAfford(Tool(k));
        if (k == OutpostKind.Weapon) return WeaponProgress.Instance.CanAfford();
        NextBill(k, suit);
        return Bill.CanPay(suit);
    }

    public static bool TryUpgrade(OutpostKind k)
    {
        if (!CanAfford(k)) return false;
        if (IsTool(k)) return ToolProgress.Instance.TryUpgrade(Tool(k));
        if (k == OutpostKind.Weapon) return WeaponProgress.Instance.TryUpgrade();
        var more = PlayerUpgrades.Instance.AlsoForNextLevel;   // (before the level goes up)
        if (!PlayerTree.TryLevelUp()) return false;            // takes the sand
        if (more != null && !BuildMode.FreeBuild) Economy.Instance.TrySpend(more.kind, more.amount);
        return true;
    }

    /// The numbers of the current level and, where they change, of the next one.
    public static void Stats(OutpostKind k, List<OutpostStat> into)
    {
        into.Clear();
        if (!Available(k)) return;
        int lv = Level(k);
        bool max = IsMax(k);

        if (IsTool(k))
        {
            var tp = ToolProgress.Instance;
            var now = tp.Stats(Tool(k), lv);
            var next = max ? null : tp.Stats(Tool(k), lv + 1);
            for (int i = 0; i < now.Count; i++)
                into.Add(new OutpostStat(now[i].label, now[i].text, next != null && next[i].text != now[i].text ? next[i].text : null));
            return;
        }

        if (k == OutpostKind.Weapon)
        {
            var wp = WeaponProgress.Instance;
            wp.Stats(lv, a);
            if (!max) wp.Stats(lv + 1, b); else b.Clear();
            for (int i = 0; i < a.Count; i++)
                into.Add(new OutpostStat(a[i].Key, a[i].Value, i < b.Count && b[i].Value != a[i].Value ? b[i].Value : null));
            return;
        }

        // the player: the stats a level changes that matter on foot
        var air = AirSupply.Instance;
        if (air != null && air.perSuitLevel > 0f)
            into.Add(new OutpostStat("AIR", Mathf.RoundToInt(air.SecondsAt(lv)) + " s", max ? null : Mathf.RoundToInt(air.SecondsAt(lv + 1)) + " s"));
        var ph = PlayerHealth.Instance;
        bool hp = ph != null && ph.hpPerSuitLevel > 0f;
        if (hp) into.Add(new OutpostStat("HEALTH", Mathf.RoundToInt(ph.MaxAt(lv)).ToString(), max ? null : Mathf.RoundToInt(ph.MaxAt(lv + 1)).ToString()));
        var tree = PlayerTree;
        var cur = tree.Current;
        var nxt = max ? null : tree.ComputeStatsAt(lv + 1);
        foreach (var st in hp ? new[] { StatType.MoveSpeed } : new[] { StatType.PipeRange, StatType.MoveSpeed })
        {
            string n0 = Short(st, cur[st]);
            string n1 = nxt != null ? Short(st, nxt[st]) : null;
            into.Add(new OutpostStat(st == StatType.MoveSpeed ? "SPEED" : global::Stats.Label(st).ToUpperInvariant(), n0, n1 != null && n1 != n0 ? n1 : null));
        }
    }

    /// There is only room for a short number next to the level ("3.8", not "3,8 m/s").
    static string Short(StatType st, float v) => st == StatType.MoveSpeed ? v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : global::Stats.Format(st, v);

    /// HUD-style icon of the thing (null = the popup uses its own fallback for that kind).
    public static Sprite Icon(OutpostKind k)
    {
        if (IsTool(k)) return ToolProgress.Instance != null ? ToolProgress.Instance.Icon(Tool(k)) : null;
        if (k == OutpostKind.Weapon)
        {
            var pw = PlayerWeapon.Instance;
            return pw != null && pw.weapon != null ? pw.weapon.icon : null;
        }
        return null;
    }
}
