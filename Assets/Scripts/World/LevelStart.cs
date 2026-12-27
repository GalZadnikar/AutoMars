using UnityEngine;

/// LEVEL START - for scenes without the crash intro and the tutorial (level design, test scenes).
/// Sets the player up the moment the scene starts: which tools he owns and at what level, a weapon, some
/// materials, and whether the map is dark (fog of war) or all visible.
[DefaultExecutionOrder(50)]
public class LevelStart : MonoBehaviour
{
    [Header("Tools")]
    [Tooltip("Off = he starts without the pickaxe (no mining, no melee) until a tool pickup gives it")]
    public bool givePickaxe = true;
    public bool giveShovel = true;
    [Min(1)] public int pickaxeLevel = 1;
    [Min(1)] public int shovelLevel = 1;

    [Header("Weapon")]
    [Tooltip("He starts with this weapon (empty = none)")]
    public WeaponDef weapon;

    [Header("Materials")]
    public int coins;
    public int gems;
    public int sand;
    public int stone;
    public int bricks;
    public int scrap;
    public int metal;

    [Header("World")]
    [Tooltip("On = no fog of war: the whole map is visible")]
    public bool revealMap;
    [Tooltip("On = the player can't be hurt (test scenes)")]
    public bool godMode;

    void Start()
    {
        var tools = FindFirstObjectByType<PlayerTools>();
        if (tools != null)
        {
            // off = he really starts without it (the player prefab owns both by default)
            // while the tutorial plays he starts with empty hands (pistol only): the tutorial hands out the shovel
            bool tutorial = TutorialFlow.Running;
            if (givePickaxe && !tutorial) tools.Give(PlayerTool.Pickaxe); else tools.Take(PlayerTool.Pickaxe);
            if (giveShovel && !tutorial) tools.Give(PlayerTool.Shovel); else tools.Take(PlayerTool.Shovel);
            tools.SetAuto(true);
        }
        var tp = ToolProgress.Instance != null ? ToolProgress.Instance : FindFirstObjectByType<ToolProgress>();
        if (tp != null)
        {
            tp.SetLevel(ToolKind.Pickaxe, Mathf.Min(pickaxeLevel, tp.MaxLevel(ToolKind.Pickaxe)));
            tp.SetLevel(ToolKind.Shovel, Mathf.Min(shovelLevel, tp.MaxLevel(ToolKind.Shovel)));
        }
        var eco = Economy.Instance;
        if (eco != null)
        {
            if (coins > 0) eco.Add(ResourceKind.Coins, coins);
            if (gems > 0) eco.Add(ResourceKind.Gems, gems);
            if (sand > 0) eco.Add(ResourceKind.Sand, sand);
            if (stone > 0) eco.Add(ResourceKind.Stone, stone);
            if (bricks > 0) eco.Add(ResourceKind.Bricks, bricks);
            if (scrap > 0) eco.Add(ResourceKind.Scrap, scrap);
            if (metal > 0) eco.Add(ResourceKind.Metal, metal);
        }
        if (revealMap && FogOfWar.Instance != null) FogOfWar.Instance.revealAll = true;
        if (godMode) PlayerHealth.GodMode = true;
        var ph = PlayerHealth.Instance;
        if (weapon != null && ph != null) WeaponPickup.Spawn(weapon, ph.transform.position);   // he stands on it: taken at once
    }
}
