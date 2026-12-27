using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// The level of the player's weapons, bought at the Armory outpost with sand / stone / metal (like ToolProgress for the
/// shovel and the pickaxe). It is one level for whatever weapon he holds: every hit deals more damage and
/// reloads get shorter (PlayerWeapon.DamageScale / ReloadTimeScale). Level 1 = the weapons' own numbers.
public class WeaponProgress : MonoBehaviour
{
    public static WeaponProgress Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Serializable]
    public class Level
    {
        [Tooltip("Damage of every hit is multiplied by this")] public float damage = 1f;
        [Tooltip("A reload takes this share of the weapon's reload time")] public float reload = 1f;
        [Tooltip("Cost to buy this level")] public int sandCost, stoneCost, metalCost;
    }

    [Min(1)] public int level = 1;

    public List<Level> levels = new List<Level>
    {
        new Level { damage = 1.00f, reload = 1.00f },
        new Level { damage = 1.25f, reload = 0.90f, sandCost = 20 },
        new Level { damage = 1.50f, reload = 0.80f, sandCost = 45, stoneCost = 8 },
        new Level { damage = 1.80f, reload = 0.70f, sandCost = 80, stoneCost = 20 },
        new Level { damage = 2.20f, reload = 0.60f, sandCost = 130, stoneCost = 40 },
    };

    public event Action OnChanged;

    void Awake() { Instance = this; }
    void Start() => Apply();
    void OnDestroy() { if (Instance == this) Instance = null; }

    public int MaxLevel => Mathf.Max(1, levels.Count);
    public bool IsMax => level >= MaxLevel;

    public void NextCost(out int sand, out int stone)
    {
        sand = stone = 0;
        if (IsMax) return;
        sand = levels[level].sandCost;
        stone = levels[level].stoneCost;
    }

    /// The price of the next level, material by material (empty at max level).
    public void NextBill(List<MaterialCost> into)
    {
        into.Clear();
        if (IsMax) return;
        Bill.Add(into, ResourceKind.Sand, levels[level].sandCost);
        Bill.Add(into, ResourceKind.Stone, levels[level].stoneCost);
        Bill.Add(into, ResourceKind.Metal, levels[level].metalCost);
    }

    readonly List<MaterialCost> bill = new List<MaterialCost>();

    public bool CanAfford()
    {
        if (IsMax) return false;
        NextBill(bill);
        return Bill.CanPay(bill);
    }

    public bool TryUpgrade()
    {
        if (!CanAfford()) return false;
        NextBill(bill);
        if (!Bill.Pay(bill)) return false;
        level++;
        Apply();
        return true;
    }

    /// Debug / save: set the level directly.
    public void SetLevel(int lv)
    {
        level = Mathf.Clamp(lv, 1, MaxLevel);
        Apply();
    }

    /// Pushes the level into the weapon slot.
    public void Apply()
    {
        level = Mathf.Clamp(level, 1, MaxLevel);
        var l = levels.Count > 0 ? levels[level - 1] : null;
        PlayerWeapon.DamageScale = l != null ? Mathf.Max(0.1f, l.damage) : 1f;
        PlayerWeapon.ReloadTimeScale = l != null ? Mathf.Clamp(l.reload, 0.1f, 3f) : 1f;
        OnChanged?.Invoke();
    }

    /// The numbers shown for a level (1-based), worked out for the weapon in the player's hands.
    public void Stats(int lv, List<KeyValuePair<string, string>> into)
    {
        into.Clear();
        if (levels.Count == 0) return;
        var l = levels[Mathf.Clamp(lv, 1, MaxLevel) - 1];
        var pw = PlayerWeapon.Instance;
        var def = pw != null ? pw.weapon : null;
        var inv = CultureInfo.InvariantCulture;
        if (def != null)
        {
            float dmg = (def.mode == WeaponMode.Beam ? Mathf.Max(def.damage, def.damageMax) : def.damage) * l.damage;   // a beam: when it is hot
            into.Add(new KeyValuePair<string, string>("DAMAGE", dmg.ToString("0.#", inv)));
            into.Add(new KeyValuePair<string, string>("RELOAD", (def.reloadTime * l.reload).ToString("0.0", inv) + "s"));
        }
        else
        {
            into.Add(new KeyValuePair<string, string>("DAMAGE", "x" + l.damage.ToString("0.00", inv)));
            into.Add(new KeyValuePair<string, string>("RELOAD TIME", "x" + l.reload.ToString("0.00", inv)));
        }
    }
}
