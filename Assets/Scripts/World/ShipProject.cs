using System;
using UnityEngine;

/// The ship as a repair project with several parts (world plan: three parts to launch).
/// Sits next to CrashedShip. Part 0 is carried as KeyItems.Crystals; later parts count in `carried`.
/// ShipPanel shows the checklist and installs whatever the player carries.
public class ShipProject : MonoBehaviour
{
    public static ShipProject Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Serializable]
    public class Part
    {
        public string name = "PART";
        [Tooltip("Where it comes from (one short line)")]
        public string hint = "";
        public bool installed;
        [NonSerialized] public int carried;
    }

    public Part[] parts =
    {
        new Part { name = "POWER CRYSTAL", hint = "In the cave behind THE PLUG" },
        new Part { name = "HULL PLATES", hint = "Metal from the canyon" },
        new Part { name = "REPAIR CORE", hint = "From the Fabricator" },
    };
    public Color installColor = new Color(0.61f, 1f, 0.42f);

    public event Action Changed;

    public int Count => parts != null ? parts.Length : 0;
    public int Installed { get { int n = 0; for (int i = 0; i < Count; i++) if (parts[i].installed) n++; return n; } }
    public bool Complete => Count > 0 && Installed >= Count;

    public bool Carrying(int i)
    {
        if (i < 0 || i >= Count) return false;
        return i == 0 ? KeyItems.Crystals > 0 : parts[i].carried > 0;
    }

    public bool CanInstall
    {
        get { for (int i = 0; i < Count; i++) if (!parts[i].installed && Carrying(i)) return true; return false; }
    }

    void Awake() { Instance = this; }
    void OnEnable() { KeyItems.Changed += OnKeyItems; }
    void OnDisable() { KeyItems.Changed -= OnKeyItems; }
    void OnDestroy() { if (Instance == this) Instance = null; }
    void OnKeyItems() { Changed?.Invoke(); }

    /// The player picked up part i (it still has to be carried to the ship).
    public void Give(int i)
    {
        if (i < 0 || i >= Count) return;
        if (i == 0) KeyItems.AddCrystals(1);
        else { parts[i].carried++; Changed?.Invoke(); }
    }

    /// Installs every part the player carries. True if something was installed.
    public bool InstallCarried()
    {
        bool any = false;
        for (int i = 0; i < Count; i++)
        {
            if (parts[i].installed || !Carrying(i)) continue;
            if (i == 0) { if (!KeyItems.TrySpendCrystals(1)) continue; }
            else parts[i].carried--;
            parts[i].installed = true;
            any = true;
            GameToast.Show(parts[i].name + " INSTALLED   SHIP " + Installed + "/" + Count, installColor);
        }
        if (!any) return false;
        CameraShake.Kick(0.25f, null, 0.4f);
        if (Complete)
        {
            var ship = GetComponent<CrashedShip>();
            if (ship != null && !ship.repaired) { ship.repaired = true; ship.StopDamageFX(); if (ship.onRepaired != null) ship.onRepaired.Invoke(); }
        }
        Changed?.Invoke();
        return true;
    }
}
