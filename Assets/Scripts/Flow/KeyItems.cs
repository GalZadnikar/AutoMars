using System;
using UnityEngine;

/// Story items that are not materials and don't show in the HUD counters.
/// For now only the crystal that repairs the crashed ship. No save system yet: it starts at 0 every run.
public static class KeyItems
{
    public static int Crystals { get; private set; }
    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Crystals = 0; Changed = null; }

    public static void AddCrystals(int amount)
    {
        Crystals = Mathf.Max(0, Crystals + amount);
        Changed?.Invoke();
    }

    public static bool TrySpendCrystals(int amount)
    {
        if (Crystals < amount) return false;
        Crystals -= amount;
        Changed?.Invoke();
        return true;
    }
}
