using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum ToolKind { Shovel, Pickaxe }

/// The levels of the player's tools (shovel for sand, pickaxe for rocks). Upgrades are bought at the base
/// with collected materials (sand / stone / metal). The tables below are the source of truth: the current level's
/// numbers overwrite PlayerShovel / PlayerMelee at start and after every upgrade.
/// Level 1 = the values the tools had before this system, so nothing changes until the first upgrade.
public class ToolProgress : MonoBehaviour
{
    public static ToolProgress Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Serializable]
    public class ShovelLevel
    {
        [Tooltip("Sand taken per dig")] public float bite = 1f;
        [Tooltip("How far the dig reaches (m)")] public float reach = 1.5f;
        [Tooltip("Dig animation speed")] public float digSpeed = 1f;
        [Tooltip("Cost to buy this level")] public int sandCost, stoneCost, metalCost;
        [Tooltip("Sand he can carry before he has to empty the bag")] public int bag = 60;
        [Header("Only from Gun From Level on: the sand gun")]
        [Tooltip("How fast it sucks")] public float suck = 1.8f;
        [Tooltip("How far it reaches (m)")] public float gunRange = 2.8f;
        [Tooltip("Half the width of its cone (degrees)")] public float gunCone = 24f;
        [Tooltip("Suction right at his feet")] public float gunMouth = 1.7f;
        [Tooltip("Walking speed while it sucks (share of normal)")] public float gunWalk = 0.85f;
    }

    [Serializable]
    public class PickaxeLevel
    {
        public float damage = 3f;
        [Tooltip("Swing animation speed")] public float swingSpeed = 1f;
        [Tooltip("Reach to the edge of the target (m)")] public float reach = 1f;
        [Tooltip("Cost to buy this level")] public int sandCost, stoneCost, metalCost;
    }

    public struct Stat
    {
        public string label, text;
        public Stat(string label, float value, string format) { this.label = label; text = value.ToString(format, CultureInfo.InvariantCulture); }
    }

    [Min(1)] public int shovelLevel = 1;
    [Min(1)] public int pickaxeLevel = 1;

    public List<ShovelLevel> shovelLevels = new List<ShovelLevel>
    {
        new ShovelLevel { bite = 1.0f, reach = 1.5f, digSpeed = 1.00f, bag = 60 },
        new ShovelLevel { bite = 1.3f, reach = 1.7f, digSpeed = 1.10f, sandCost = 15, bag = 100 },
        new ShovelLevel { bite = 1.6f, reach = 1.9f, digSpeed = 1.20f, sandCost = 35, bag = 170, suck = 1.9f, gunRange = 2.8f, gunCone = 24f, gunMouth = 1.7f, gunWalk = 0.85f },
        new ShovelLevel { bite = 2.0f, reach = 2.1f, digSpeed = 1.30f, sandCost = 70, stoneCost = 10, bag = 260, suck = 2.5f, gunRange = 3.5f, gunCone = 32f, gunMouth = 2.3f, gunWalk = 0.95f },
        new ShovelLevel { bite = 2.5f, reach = 2.3f, digSpeed = 1.45f, sandCost = 120, stoneCost = 25, bag = 380, suck = 3.3f, gunRange = 4.3f, gunCone = 42f, gunMouth = 3f, gunWalk = 1f },
    };

    public List<PickaxeLevel> pickaxeLevels = new List<PickaxeLevel>
    {
        new PickaxeLevel { damage = 3f, swingSpeed = 1.0f, reach = 1.0f },
        new PickaxeLevel { damage = 4f, swingSpeed = 1.1f, reach = 1.0f, sandCost = 10, stoneCost = 6 },
        new PickaxeLevel { damage = 6f, swingSpeed = 1.2f, reach = 1.1f, sandCost = 25, stoneCost = 15 },
        new PickaxeLevel { damage = 8f, swingSpeed = 1.3f, reach = 1.2f, sandCost = 50, stoneCost = 30 },
        new PickaxeLevel { damage = 12f, swingSpeed = 1.4f, reach = 1.3f, sandCost = 90, stoneCost = 50 },
    };

    [Header("Sand bag and sand gun")]
    [Tooltip("The bag has a limit (Bag, per level): full = he has to empty it at the base. Off = endless")]
    public bool bagLimit = true;
    [Tooltip("From this level on the shovel is replaced by the sand gun (0 = never)")]
    public int gunFromLevel = 3;
    public Sprite gunIcon;

    [Header("UI")]
    public Sprite shovelIcon;
    public Sprite pickaxeIcon;
    [Header("Pickaxe look")]
    [Tooltip("The pickaxe models (children of the player's Pickaxe object). One is shown: the last one whose level in Pickaxe Model Levels is reached")]
    public GameObject[] pickaxeModels;
    [Tooltip("Pickaxe level from which each model is used")]
    public int[] pickaxeModelLevels = { 1, 3, 5 };
    [Tooltip("HUD icon for each model (empty = Pickaxe Icon)")]
    public Sprite[] pickaxeIcons;

    public event Action OnChanged;

    PlayerShovel shovel;
    PlayerMelee melee;
    PlayerTools tools;

    /// The shovel has been replaced by the sand gun.
    public bool HasGun => IsGun(shovelLevel);
    public bool IsGun(int level) => gunFromLevel > 0 && level >= gunFromLevel;
    /// The next upgrade of the sand tool is the gun.
    public bool GunIsNext => !HasGun && IsGun(shovelLevel + 1) && !IsMax(ToolKind.Shovel);

    void Awake()
    {
        Instance = this;
        shovel = GetComponent<PlayerShovel>();
        melee = GetComponent<PlayerMelee>();
        tools = GetComponent<PlayerTools>();
    }

    void Start()
    {
        Apply();
        if (bagLimit && GetComponent<SandBagView>() == null) gameObject.AddComponent<SandBagView>();
        if (GetComponent<MineMarker>() == null) gameObject.AddComponent<MineMarker>();
        if (GetComponent<BehindWalls>() == null) gameObject.AddComponent<BehindWalls>();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    public int Level(ToolKind k) => k == ToolKind.Shovel ? shovelLevel : pickaxeLevel;
    public int MaxLevel(ToolKind k) => k == ToolKind.Shovel ? shovelLevels.Count : pickaxeLevels.Count;
    public bool IsMax(ToolKind k) => Level(k) >= MaxLevel(k);
    public Sprite Icon(ToolKind k)
    {
        if (k == ToolKind.Shovel) return HasGun && gunIcon != null ? gunIcon : shovelIcon;
        int look = PickaxeLook();
        return pickaxeIcons != null && look < pickaxeIcons.Length && pickaxeIcons[look] != null ? pickaxeIcons[look] : pickaxeIcon;
    }

    /// Which pickaxe model belongs to the current pickaxe level (index into pickaxeModels).
    public int PickaxeLook()
    {
        int look = 0;
        if (pickaxeModelLevels != null)
            for (int i = 0; i < pickaxeModelLevels.Length; i++)
                if (pickaxeLevel >= pickaxeModelLevels[i]) look = i;
        return look;
    }
    public static string Name(ToolKind k) => k != ToolKind.Shovel ? "PICKAXE" : Instance != null && Instance.HasGun ? "SAND GUN" : "SHOVEL";
    public static string Description(ToolKind k) => k == ToolKind.Shovel
        ? Instance != null && Instance.HasGun ? "Sucks up the sand in front of him. Empty its tank at the base." : "Digs sand. When the bag is full, empty it at the base."
        : "Breaks crystals and scrap. Stand next to one and he starts swinging.";

    /// Cost of the next level (0 / 0 at max level).
    public void NextCost(ToolKind k, out int sand, out int stone)
    {
        sand = stone = 0;
        if (IsMax(k)) return;
        int next = Level(k);   // index of the next level
        if (k == ToolKind.Shovel) { sand = shovelLevels[next].sandCost; stone = shovelLevels[next].stoneCost; }
        else { sand = pickaxeLevels[next].sandCost; stone = pickaxeLevels[next].stoneCost; }
    }

    /// The price of the next level, material by material (empty at max level).
    public void NextBill(ToolKind k, List<MaterialCost> into)
    {
        into.Clear();
        if (IsMax(k)) return;
        NextCost(k, out int sand, out int stone);
        int next = Level(k);
        Bill.Add(into, ResourceKind.Sand, sand);
        Bill.Add(into, ResourceKind.Stone, stone);
        Bill.Add(into, ResourceKind.Metal, k == ToolKind.Shovel ? shovelLevels[next].metalCost : pickaxeLevels[next].metalCost);
    }

    readonly List<MaterialCost> bill = new List<MaterialCost>();

    public bool CanAfford(ToolKind k)
    {
        if (IsMax(k)) return false;
        NextBill(k, bill);
        return Bill.CanPay(bill);
    }

    public bool TryUpgrade(ToolKind k)
    {
        if (!CanAfford(k)) return false;
        NextBill(k, bill);
        if (!Bill.Pay(bill)) return false;
        if (k == ToolKind.Shovel) shovelLevel++; else pickaxeLevel++;
        Apply();
        return true;
    }

    /// Debug / save: set a level directly.
    public void SetLevel(ToolKind k, int level)
    {
        level = Mathf.Clamp(level, 1, MaxLevel(k));
        if (k == ToolKind.Shovel) shovelLevel = level; else pickaxeLevel = level;
        Apply();
    }

    /// The numbers shown in the UI for a tool at a level (1-based).
    public List<Stat> Stats(ToolKind k, int level)
    {
        var list = new List<Stat>();
        level = Mathf.Clamp(level, 1, MaxLevel(k));
        if (k == ToolKind.Shovel)
        {
            var l = shovelLevels[level - 1];
            bool g = IsGun(level);
            list.Add(new Stat("DIG SPEED", g ? l.suck * 1.6f : l.bite * l.digSpeed, "0.0"));
            list.Add(new Stat("REACH", g ? l.gunRange : l.reach, "0.0"));
            if (bagLimit) list.Add(new Stat("BAG", l.bag, "0"));
            else list.Add(new Stat("SPEED", l.digSpeed, "0.00"));
        }
        else
        {
            var l = pickaxeLevels[level - 1];
            list.Add(new Stat("DAMAGE", l.damage, "0"));
            list.Add(new Stat("SPEED", l.swingSpeed, "0.00"));
            list.Add(new Stat("REACH", l.reach, "0.0"));
        }
        return list;
    }

    bool gaveGun;
    /// The bag and the gun of this level.
    void Tank(ShovelLevel l)
    {
        var gun = tools != null ? tools.gun : null;
        if (gun == null) gun = FindFirstObjectByType<SuctionGun>();
        if (gun == null) return;
        if (bagLimit)
        {
            gun.unlimitedCapacity = false;
            gun.countSand = true;
            gun.capacity = Mathf.Max(1, l.bag);
        }
        if (HasGun)
        {
            gun.power = shovelLevel;
            gun.suckRate = l.suck; gun.range = l.gunRange; gun.halfAngle = l.gunCone; gun.mouthPower = l.gunMouth; gun.suckMoveSpeed = l.gunWalk;
            if (!gaveGun && tools != null) { gaveGun = true; tools.SetSandTool(PlayerTool.Gun); }
        }
        else if (gaveGun && tools != null) { gaveGun = false; tools.SetSandTool(PlayerTool.Shovel); }   // debug: a level down again
    }

    /// Pushes the current levels into the tools.
    public void Apply()
    {
        shovelLevel = Mathf.Clamp(shovelLevel, 1, Mathf.Max(1, shovelLevels.Count));
        pickaxeLevel = Mathf.Clamp(pickaxeLevel, 1, Mathf.Max(1, pickaxeLevels.Count));
        if (shovel != null && shovelLevels.Count > 0)
        {
            var l = shovelLevels[shovelLevel - 1];
            shovel.bite = l.bite;
            shovel.reach = l.reach;
            shovel.attackSpeed = l.digSpeed;
            shovel.power = shovelLevel;   // against tough sand: sand of a higher level than this bounces the shovel
            Tank(l);
        }
        if (melee != null && pickaxeLevels.Count > 0)
        {
            var l = pickaxeLevels[pickaxeLevel - 1];
            melee.damage = l.damage;
            melee.attackSpeed = l.swingSpeed;
            melee.range = l.reach;
            melee.power = pickaxeLevel;   // rocks with a higher Required Level bounce the pickaxe
        }
        if (pickaxeModels != null && pickaxeModels.Length > 0)
        {
            int look = Mathf.Min(PickaxeLook(), pickaxeModels.Length - 1);
            for (int i = 0; i < pickaxeModels.Length; i++)
                if (pickaxeModels[i] != null && pickaxeModels[i].activeSelf != (i == look)) pickaxeModels[i].SetActive(i == look);
        }
        OnChanged?.Invoke();
    }
}
