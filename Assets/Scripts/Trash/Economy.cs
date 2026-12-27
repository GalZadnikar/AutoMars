using System;
using UnityEngine;

/// New kinds go at the END (scenes and prefabs save the number).
public enum ResourceKind { Coins, Gems, Sand, Stone, Bricks, Scrap, Metal }

/// Holds everything the player owns in numbers: the two core currencies (coins, gems), the collected
/// materials (sand, stone, bricks, scrap, metal) and XP. `materials` is the sand counter: it is the old single 'materials'
/// value, so buildings and upgrade trees that pay with AddMaterials / TrySpend(int) keep working.
public class Economy : MonoBehaviour
{
    public static Economy Instance { get; private set; }

    [Header("Core currencies")]
    public int coins;
    public int gems;

    [Header("Materials")]
    [Tooltip("Sand (the old 'materials' counter)")]
    public int materials;
    [Tooltip("Crystals: broken out of the rocks with the pickaxe. They pay for better tools and weapons")]
    public int stone;
    [Tooltip("Made by the brick maker from sand; pay for base upgrades")]
    public int bricks;
    [Tooltip("Smashed out of the scrap on the ground with the pickaxe. The smelter melts it")]
    public int scrap;
    [Tooltip("Made by the smelter out of scrap: pays for better tools, weapons and the rover")]
    public int metal;

    [Header("Player")]
    [Tooltip("Earned by completing tasks (later); will pay for player upgrades")]
    public int xp;

    public event Action<int> OnMaterialsChanged;
    /// Any counter changed.
    public event Action OnChanged;

    void Awake() { Instance = this; }

    public int Get(ResourceKind r)
    {
        switch (r)
        {
            case ResourceKind.Coins: return coins;
            case ResourceKind.Gems: return gems;
            case ResourceKind.Sand: return materials;
            case ResourceKind.Bricks: return bricks;
            case ResourceKind.Scrap: return scrap;
            case ResourceKind.Metal: return metal;
            default: return stone;
        }
    }

    void Set(ResourceKind r, int v)
    {
        switch (r)
        {
            case ResourceKind.Coins: coins = v; break;
            case ResourceKind.Gems: gems = v; break;
            case ResourceKind.Sand: materials = v; break;
            case ResourceKind.Bricks: bricks = v; break;
            case ResourceKind.Scrap: scrap = v; break;
            case ResourceKind.Metal: metal = v; break;
            default: stone = v; break;
        }
        if (r == ResourceKind.Sand) OnMaterialsChanged?.Invoke(materials);
        OnChanged?.Invoke();
    }

    public void Add(ResourceKind r, int amount) => Set(r, Mathf.Max(0, Get(r) + amount));

    public bool TrySpend(ResourceKind r, int amount)
    {
        if (Get(r) < amount) return false;
        Set(r, Get(r) - amount);
        return true;
    }

    public void AddXp(int amount)
    {
        xp = Mathf.Max(0, xp + amount);
        OnChanged?.Invoke();
    }

    // the old single-material API (sand)
    public void AddMaterials(int amount) => Add(ResourceKind.Sand, amount);
    public bool TrySpend(int amount) => TrySpend(ResourceKind.Sand, amount);

    /// The name on screen. (Stone is called crystals in the game: the rocks he breaks are full of them.)
    public static string Name(ResourceKind r) => r == ResourceKind.Stone ? "CRYSTALS" : r.ToString().ToUpperInvariant();
}
