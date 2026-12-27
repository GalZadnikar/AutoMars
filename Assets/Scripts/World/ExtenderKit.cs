using TMPro;
using UnityEngine;

/// The player's air posts: a floating button under the player while he is off the pipe ("PLACE AIR POST (3)").
/// A strict cap; every post comes back when the player plugs into a base again, so placing them is a choice on every trip.
public class ExtenderKit : MonoBehaviour
{
    public static ExtenderKit Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Tooltip("Off until the story hands the kit over (WorldProgress: when Relay A is found)")]
    public bool unlocked;
    public int maxPosts = 3;
    public float pocketRadius = 5f;
    public Material postMaterial;
    [Tooltip("Where the button sits on screen, relative to the player (canvas units)")]
    public Vector2 buttonOffset = new Vector2(0f, -250f);
    public string buttonText = "PLACE AIR POST  ({0})";
    public string unlockToast = "AIR POSTS UNLOCKED  -  PLACE THEM WHEN YOU ARE OFF THE PIPE";
    public Color color = new Color(0.35f, 0.95f, 1f);

    Transform player;
    PipeTether pipe;
    WorldButton button;
    TMP_Text label;
    int shownLeft = -1;
    bool showing;

    public int Left => Mathf.Max(0, maxPosts - ExtenderPost.All.Count);

    void Awake() { Instance = this; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (pipe != null) pipe.Replugged -= Recall;
        if (button != null) Destroy(button.gameObject);
    }

    public void Unlock()
    {
        if (unlocked) return;
        unlocked = true;
        if (!string.IsNullOrEmpty(unlockToast)) GameToast.Show(unlockToast, color);
    }

    void Update()
    {
        if (player == null) { var pc = FindFirstObjectByType<JoystickPlayerController>(); if (pc != null) player = pc.transform; }
        if (pipe == null) { pipe = PipeTether.Instance; if (pipe != null) pipe.Replugged += Recall; }

        bool show = unlocked && player != null && pipe != null && pipe.Detached && Left > 0
                    && !CaveTrip.InCave && !CaveTrip.Busy && !UIState.Cinematic && !UIState.ModalOpen && !UIState.BuildMode
                    && !PlayerHealth.KnockedOut && !ExtenderPost.Pocket(player.position);
        if (show)
        {
            if (button == null) button = MakeButton();
            if (button == null) return;
            if (label != null && shownLeft != Left) { shownLeft = Left; label.text = string.Format(buttonText, Left); }
            button.Show(player, Vector3.zero, Place, buttonOffset);
            showing = true;
        }
        else if (showing)
        {
            showing = false;
            if (button != null) button.Hide();
        }
    }

    public void Place()
    {
        if (player == null || Left <= 0) return;
        ExtenderPost.Place(player.position, pocketRadius, postMaterial);
        CameraShake.Kick(0.12f, null, 0.2f);
    }

    /// Plugged into a base again: every post folds up and is back in the kit.
    void Recall()
    {
        int n = ExtenderPost.All.Count;
        if (n == 0) return;
        foreach (var p in ExtenderPost.All.ToArray()) if (p != null) p.FoldUp();
        GameToast.Show("AIR POSTS BACK IN THE KIT  (" + maxPosts + ")", color);
    }

    /// A copy of one of the HUD's floating world buttons (UI Canvas/Prompts), like the cave's.
    WorldButton MakeButton()
    {
        var kit = WorldButton.MakeKit("AirPostButton", "AIR POST", out label, false);
        if (kit != null) return kit;
        WorldButton src = null;
        foreach (var wb in FindObjectsByType<WorldButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (wb.transform.parent != null && wb.transform.parent.name == "Prompts") { src = wb; break; }
        if (src == null) return null;
        var go = Instantiate(src.gameObject, src.transform.parent);
        go.name = "AirPostButton";
        go.SetActive(false);
        label = go.GetComponentInChildren<TMP_Text>(true);
        var b = go.GetComponent<WorldButton>();
        if (b.button != null) b.button.onClick.RemoveAllListeners();
        return b;
    }
}
