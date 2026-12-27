using TMPro;
using UnityEngine;

/// Shows the pickaxe level a rock needs BEFORE it is hit ("PICKAXE LV 3" above it, red while the
/// player's pickaxe is too weak, green once it is strong enough). Only for rocks with requiredLevel 2+,
/// only while the player is near. The bounce + "LVL n NEEDED" tag on a failed hit stays as it is.
[RequireComponent(typeof(MeleeTarget))]
public class LevelGateSign : MonoBehaviour
{
    public string toolName = "PICKAXE";
    [Tooltip("Height of the sign above the rock's pivot (world metres)")]
    public float height = 2.4f;
    public float showDistance = 12f;
    public float fontSize = 3.4f;
    public Color lockedColor = new Color(1f, 0.45f, 0.35f);
    public Color openColor = new Color(0.55f, 1f, 0.5f);

    MeleeTarget target;
    TextMeshPro label;
    Transform player;
    PlayerTools tools;
    int shownLevel = -1;
    bool shownOpen, crystals;

    /// The player's pickaxe level (0 = he owns no pickaxe).
    public static int PickaxeLevel(PlayerTools tools)
    {
        if (tools != null && !tools.hasPickaxe) return 0;
        return ToolProgress.Instance != null ? ToolProgress.Instance.Level(ToolKind.Pickaxe) : 1;
    }

    void Start() { target = GetComponent<MeleeTarget>(); crystals = GetComponent<CrystalRock>() != null; }

    void Update()
    {
        if (target == null) return;
        // (crystals he can break have the hopping pickaxe instead, MineMarker)
        bool need = target.requiredLevel > 1 && target.Alive && !(shownOpen && crystals);
        if (need && player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc != null) { player = pc.transform; tools = pc.GetComponent<PlayerTools>(); }
        }
        bool near = need && player != null && (player.position - transform.position).sqrMagnitude < showDistance * showDistance;
        if (!near)
        {
            if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
            return;
        }
        if (label == null) Build();
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        label.transform.position = transform.position + Vector3.up * height;

        bool open = PickaxeLevel(tools) >= target.requiredLevel;
        if (shownLevel == target.requiredLevel && shownOpen == open) return;
        shownLevel = target.requiredLevel;
        shownOpen = open;
        label.text = toolName + " LV " + shownLevel;
        label.color = open ? openColor : lockedColor;
    }

    void Build()
    {
        var go = new GameObject("Level Sign");
        go.transform.SetParent(transform, true);
        label = go.AddComponent<TextMeshPro>();
        label.fontSize = fontSize;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.sizeDelta = new Vector2(10f, 1.6f);
        go.AddComponent<Billboard>();
    }
}
