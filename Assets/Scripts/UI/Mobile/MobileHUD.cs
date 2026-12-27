using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Portrait (1080x1920) gameplay HUD:
///  - top right: coins + gems, and under them the collected materials (a material with 0 is hidden)
///  - left: the player's tools (tap one for its info)
///  - a backpack button that opens the inventory (tools, materials, player / XP)
///  - at the base: the tool upgrade panel appears by itself while the player stands in the base zone
/// Built by Tools > AutoMars > Mobile UI > Build Mobile UI; everything here is plain scene objects you can restyle.
public class MobileHUD : MonoBehaviour
{
    public static MobileHUD Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; BarLayout = false; }

    [Header("Counters (HUD + inventory)")]
    public ResourceRow[] rows;
    public TMP_Text xpText;
    public Button[] shopButtons;

    [Header("Base upgrade panel (shown while standing at a base)")]
    public RectTransform basePanel;

    [Header("Inventory")]
    public GameObject inventory;
    public Button inventoryButton, inventoryClose, inventoryBackdrop;

    [Header("Layout A / B")]
    [Tooltip("Layout A: the tool tiles on the left; tools switch by themselves")]
    public GameObject sideTools;
    [Tooltip("Layout B: the bar at the bottom (ToolBarView); tap a tile to take that tool")]
    public GameObject toolBar;
    [Tooltip("Off = every run starts in layout A (side tiles, tools switch by themselves). Layout B can still be tried from the debug menu")]
    public bool rememberLayout = false;

    /// True while layout B (bottom bar, tap to switch) is on.
    public static bool BarLayout { get; private set; }
    const string LayoutKey = "automars_hud_bar";
    /// The layout that was chosen last (kept between runs).
    public static bool SavedBarLayout => PlayerPrefs.GetInt(LayoutKey, 0) == 1;

    /// Switches between layout A (side tiles, automatic tools) and B (bottom bar, tap to switch, two weapon slots).
    public static void SetBarLayout(bool bar)
    {
        PlayerPrefs.SetInt(LayoutKey, bar ? 1 : 0);
        if (Instance != null) Instance.ApplyLayout(bar);
    }

    [Header("Weapons (UI kit V4)")]
    [Tooltip("The two weapon slots at the bottom right (KitWeaponSlot). While it is there the player has two weapon slots in layout A too")]
    public GameObject weaponBar;
    [Tooltip("Faded out while the outpost panel is up: it sits over them at the bottom of the screen")]
    public CanvasGroup[] underOutpostPanel;

    void ApplyLayout(bool bar)
    {
        BarLayout = bar && toolBar != null;
        if (sideTools != null) sideTools.SetActive(!BarLayout);
        if (toolBar != null) toolBar.SetActive(BarLayout);
        if (weaponBar != null) weaponBar.SetActive(!BarLayout);   // layout B has its own weapon tiles
        PlayerWeapon.TwoSlots = BarLayout || weaponBar != null;
        var tools = player != null ? player.GetComponent<PlayerTools>() : FindFirstObjectByType<PlayerTools>();
        if (tools == null) return;
        if (BarLayout) tools.Equip(tools.tool);   // stays on what he holds; from now on only a tap changes it
        else tools.SetAuto(true);
    }

    [Header("Tool info popup")]
    public ToolInfoPopup toolInfo;

    Transform player;
    float baseT;
    int shownXp = -1;

    void Awake()
    {
        Instance = this;
        if (inventoryButton != null) inventoryButton.onClick.AddListener(OpenInventory);
        if (inventoryClose != null) inventoryClose.onClick.AddListener(CloseInventory);
        if (inventoryBackdrop != null) inventoryBackdrop.onClick.AddListener(CloseInventory);
        if (shopButtons != null)
            foreach (var b in shopButtons)
                if (b != null) b.onClick.AddListener(() => GameToast.Show("SHOP COMING SOON", Color.white));
        if (inventory != null) inventory.SetActive(false);
        if (toolInfo != null) toolInfo.gameObject.SetActive(false);
        if (basePanel != null) basePanel.gameObject.SetActive(false);
    }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
        ApplyLayout(rememberLayout && SavedBarLayout);
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Update()
    {
        var eco = Economy.Instance;
        if (rows != null)
            foreach (var r in rows)
                if (r != null) r.Refresh(eco);

        int xp = eco != null ? eco.xp : 0;
        if (xpText != null && xp != shownXp) { shownXp = xp; xpText.text = "XP  " + xp; }

        UpdateBasePanel();
        UpdateToolTiles();
        UpdateCovered();
    }

    float coveredK, rideK;

    /// The tool cards and the weapon slots fade out while a popup covers the bottom of the screen.
    void UpdateCovered()
    {
        if (underOutpostPanel == null || underOutpostPanel.Length == 0) return;
        var op = OutpostPanel.Instance;
        var bp = BaseUpgradePanel.Instance;
        var sp = ShipPanel.Instance;
        var rp = RoverPanel.Instance;
        bool covered = (op != null && op.Covering) || (bp != null && bp.Covering) || (sp != null && sp.Showing) || (rp != null && rp.Showing);
        coveredK = Mathf.MoveTowards(coveredK, covered ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        // riding a monowheel: no tools, the cards and weapon slots go pale
        rideK = Mathf.MoveTowards(rideK, Monowheel.Riding ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        foreach (var g in underOutpostPanel)
        {
            if (g == null) continue;
            g.alpha = (1f - coveredK) * (1f - 0.65f * rideK);
            g.blocksRaycasts = coveredK < 0.5f && rideK < 0.5f;
        }
    }

    // ------------------------------------------------------------------ tool tiles

    ToolSlotView[] toolTiles;
    ToolUpgradeRow[] upgradeRows;
    PlayerTools ownedTools;
    bool tilesReady;

    /// A tool tile (HUD column and inventory) is only there while the player owns that tool. A new one pops in.
    void UpdateToolTiles()
    {
        if (toolTiles == null) toolTiles = GetComponentsInChildren<ToolSlotView>(true);
        if (ownedTools == null)
        {
            ownedTools = player != null ? player.GetComponent<PlayerTools>() : null;
            if (ownedTools == null) return;
        }
        foreach (var t in toolTiles)
        {
            if (t == null) continue;
            bool own = t.kind == ToolKind.Pickaxe ? ownedTools.hasPickaxe : ownedTools.hasSandTool;
            if (t.gameObject.activeSelf == own) continue;
            t.gameObject.SetActive(own);
            if (own && tilesReady && t.gameObject.activeInHierarchy) StartCoroutine(PopTile(t.transform));
        }
        // the same for the upgrade rows of the base panel
        if (upgradeRows == null) upgradeRows = GetComponentsInChildren<ToolUpgradeRow>(true);
        foreach (var r in upgradeRows)
        {
            if (r == null) continue;
            bool own = r.kind == ToolKind.Pickaxe ? ownedTools.hasPickaxe : ownedTools.hasSandTool;
            if (r.gameObject.activeSelf != own) r.gameObject.SetActive(own);
        }
        tilesReady = true;
    }

    System.Collections.IEnumerator PopTile(Transform tile)
    {
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.45f)
        {
            if (tile == null) yield break;
            float e = 1f - (1f - t) * (1f - t);
            float sc = Mathf.LerpUnclamped(0.2f, 1f, e + Mathf.Sin(t * Mathf.PI) * 0.3f);
            tile.localScale = new Vector3(sc, sc, 1f);
            yield return null;
        }
        if (tile != null) tile.localScale = Vector3.one;
    }

    // ------------------------------------------------------------------ base panel

    void UpdateBasePanel()
    {
        if (basePanel == null) return;
        bool show = false;
        // in a scene with tool outposts (OutpostSite) the tools are upgraded there, not at the base
        if (player != null && !UIState.ModalOpen && !UIState.BuildMode && !PlayerHealth.KnockedOut && !OutpostSite.OwnsToolUpgrades)
            foreach (var h in HomeBase.All)
                if (h != null && h.InRange(player.position)) { show = true; break; }

        if (ownedTools != null && !ownedTools.hasPickaxe && !ownedTools.hasSandTool) show = false;   // no tool to upgrade yet
        if (TutorialFlow.Running) show = false;   // one thing at a time
        if (show && !basePanel.gameObject.activeSelf) { basePanel.gameObject.SetActive(true); baseT = 0f; }
        else if (!show && basePanel.gameObject.activeSelf) basePanel.gameObject.SetActive(false);

        if (show && baseT < 1f)
        {
            baseT = Mathf.Min(1f, baseT + Time.unscaledDeltaTime * 6f);
            float e = 1f - (1f - baseT) * (1f - baseT);
            basePanel.localScale = Vector3.one * Mathf.LerpUnclamped(0.85f, 1f, e + Mathf.Sin(baseT * Mathf.PI) * 0.06f);
        }
    }

    // ------------------------------------------------------------------ inventory + tool info

    public void OpenInventory()
    {
        if (inventory == null || (UIState.ModalOpen && !IsMineOpen)) return;
        inventory.SetActive(true);
        inventory.transform.SetAsLastSibling();
        if (toolInfo != null) toolInfo.transform.SetAsLastSibling();
        UIState.ModalOpen = true;
    }

    public void CloseInventory()
    {
        if (inventory != null) inventory.SetActive(false);
        UIState.ModalOpen = toolInfo != null && toolInfo.IsOpen;
    }

    /// Tap on a tool: its level, numbers and what the next level costs.
    public void ShowTool(ToolKind kind)
    {
        if (toolInfo == null || (UIState.ModalOpen && !IsMineOpen)) return;
        toolInfo.Show(kind, 0);
        UIState.ModalOpen = true;
    }

    /// After an upgrade at the base: "UPGRADED", old > new numbers.
    public void ShowUpgraded(ToolKind kind, int fromLevel)
    {
        if (toolInfo == null) return;
        toolInfo.Show(kind, fromLevel);
        UIState.ModalOpen = true;
    }

    /// Called by the tool popup when it closes.
    public void ToolInfoClosed()
    {
        UIState.ModalOpen = inventory != null && inventory.activeSelf;
    }

    bool IsMineOpen => (inventory != null && inventory.activeSelf) || (toolInfo != null && toolInfo.IsOpen);
}
