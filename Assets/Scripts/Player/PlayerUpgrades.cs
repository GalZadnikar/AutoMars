using UnityEngine;

/// The player's upgrade tree, the same system as the robot factory (BuildingUpgrades + a BuildingUpgradeTree asset):
/// LEVEL UP costs materials, grows the stats a little (tree.perLevel) and unlocks the next tier of perks
/// (pick one per tier, swap any time for free). Opened from the base popup's PLAYER tab in the Workshop screen.
/// Every level also lengthens the pipe: pipe level = player level (PipeTether.rangePerLevel; the H2O pump at pumpAtLevel).
/// The level-1 values below are the source of truth: they overwrite PlayerCarrier / JoystickPlayerController on start.
[RequireComponent(typeof(BuildingUpgrades))]
public class PlayerUpgrades : MonoBehaviour, IUpgradeBase
{
    public static PlayerUpgrades Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Header("Level 1 stats (before level growth and perks)")]
    public int capacity = 5;
    [Tooltip("Items picked up per second")]
    public float collectRate = 3f;
    [Tooltip("Items dropped at the base per second")]
    public float unloadRate = 6f;
    [Tooltip("Metres per second")]
    public float moveSpeed = 4.2f;

    [Header("Suit Lab")]
    [Tooltip("What a suit level costs besides the sand (the sand is on the upgrade tree, Level Costs). Element 0 = level 3, element 1 = level 4 ... Level 2 costs only sand")]
    public MaterialCost[] suitAlsoCosts =
    {
        new MaterialCost(ResourceKind.Metal, 12), new MaterialCost(ResourceKind.Stone, 40),
        new MaterialCost(ResourceKind.Metal, 24), new MaterialCost(ResourceKind.Stone, 80),
    };

    [Header("Workshop showcase")]
    [Tooltip("Model shown in the Workshop (the astronaut prefab)")]
    public GameObject previewPrefab;

    BuildingUpgrades upgrades;
    PlayerCarrier carrier;
    JoystickPlayerController mover;

    public BuildingUpgrades Upgrades => upgrades != null ? upgrades : (upgrades = GetComponent<BuildingUpgrades>());
    public StatBlock Current => Upgrades.Current;
    public int Level => Upgrades.Level;
    /// What the next suit level costs besides the sand, or null.
    public MaterialCost AlsoForNextLevel
    {
        get
        {
            int i = Level - 2;
            return suitAlsoCosts != null && i >= 0 && i < suitAlsoCosts.Length && !Upgrades.IsMaxLevel ? suitAlsoCosts[i] : null;
        }
    }

    void Awake()
    {
        Instance = this;
        carrier = GetComponent<PlayerCarrier>();
        mover = GetComponent<JoystickPlayerController>();
        Upgrades.OnChanged += Apply;
    }

    void Start() => Apply();   // after PipeTether.Awake

    void OnDestroy()
    {
        if (upgrades != null) upgrades.OnChanged -= Apply;
        if (Instance == this) Instance = null;
    }

    public void FillBase(StatBlock s)
    {
        s[StatType.CarryCapacity] = capacity;
        s[StatType.CollectRate] = collectRate;
        s[StatType.UnloadRate] = unloadRate;
        s[StatType.MoveSpeed] = moveSpeed;
        var pt = PipeTether.Instance;
        s[StatType.PipeRange] = pt != null ? pt.RangeAt(s.Level) : 12f;
    }

    /// Pushes the current stats into the player + the pipe.
    public void Apply()
    {
        var s = Current;
        if (carrier != null)
        {
            carrier.capacity = s.Int(StatType.CarryCapacity);
            carrier.pickupInterval = 1f / Mathf.Max(0.1f, s[StatType.CollectRate]);
            carrier.depositInterval = 1f / Mathf.Max(0.1f, s[StatType.UnloadRate]);
        }
        if (mover != null) mover.moveSpeed = s[StatType.MoveSpeed] + BaseUpgradePanel.WalkBonus;
        var ph = GetComponent<PlayerHealth>();
        if (ph != null) ph.SetSuit(Level);

        var pt = PipeTether.Instance;
        if (pt != null)
        {
            float baseRange = pt.RangeAt(Level);
            pt.bonusRange = baseRange >= Stats.NoLimit * 0.5f ? 0f : s[StatType.PipeRange] - baseRange;   // perks
            // (where the bases have their own popup the pipe only grows there, for bricks)
            if (pt.level < Level && BaseUpgradePanel.Instance == null) pt.SetLevel(Level);    // also swaps the pipe for the H2O pump at its level (a base upgrade may already be higher)
            else pt.SetLevel(pt.level);                  // redraw the range circle
        }
    }

    public static PlayerUpgrades Ensure()
    {
        if (Instance != null) return Instance;
        var carrier = FindFirstObjectByType<PlayerCarrier>();
        if (carrier == null) return null;
        var u = carrier.GetComponent<PlayerUpgrades>();
        return u != null ? u : carrier.gameObject.AddComponent<PlayerUpgrades>();
    }
}
