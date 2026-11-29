using System;
using TMPro;
using UnityEngine;

/// A tool stuck in the ground (the shovel of the tutorial). Walk into it and you own it: it goes into the
/// hands and its tile appears in the tool column of the HUD.
/// Looks like the weapon pickups: a ring on the ground, the name over it and the same sparkle.
/// The model is the child `visual` (placed by hand: tilt it, sink it into the ground).
public class ToolPickup : MonoBehaviour
{
    [Tooltip("Shovel (or Gun) = the sand tool, Pickaxe = the pickaxe")]
    public PlayerTool tool = PlayerTool.Shovel;
    public string displayName = "SHOVEL";
    public Color color = new Color(1f, 0.84f, 0.29f);
    [Tooltip("Walk this close to take it (m)")]
    public float pickupRadius = 1.3f;
    [Tooltip("The model in the ground. It rocks a little so it catches the eye")]
    public Transform visual;
    public float labelHeight = 2.1f;
    public bool showLabel = true;
    public bool showRing = true;

    /// Raised when the player has taken a tool pickup.
    public static event Action<ToolPickup> Taken;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Taken = null; }

    Transform cam, player;
    PlayerTools tools;
    TextMeshPro label;
    Quaternion visualRot;
    float phase;

    void Start()
    {
        phase = UnityEngine.Random.value * 6f;
        if (visual == null) { var v = transform.Find("Visual"); if (v != null) visual = v; }
        if (visual != null) visualRot = visual.localRotation;

        var pw = PlayerWeapon.Instance;
        if (pw != null && pw.pickupGlowFx != null)
        {
            var glow = FxPool.Create(pw.pickupGlowFx, transform, pw.pickupFxScale);
            glow.transform.localPosition = Vector3.up * 0.6f;
        }

        if (showRing)
        {
            var rgo = new GameObject("Ring");
            rgo.transform.SetParent(transform, false);
            rgo.transform.localPosition = Vector3.up * 0.06f;
            rgo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var ring = rgo.AddComponent<LineRenderer>();
            ring.sharedMaterial = Resources.Load<Material>("FX/ParticleSolid");
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.alignment = LineAlignment.TransformZ;
            const int N = 36;
            ring.positionCount = N;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.8f);
            }
            ring.widthMultiplier = 0.07f;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            Color c = color; c.a = 0.85f;
            ring.startColor = ring.endColor = c;
        }

        if (showLabel)
        {
            var lgo = new GameObject("Label");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = Vector3.up * labelHeight;
            label = lgo.AddComponent<TextMeshPro>();
            label.fontSize = 3.2f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.outlineWidth = 0.25f;
            label.outlineColor = new Color32(30, 22, 30, 255);
            label.rectTransform.sizeDelta = new Vector2(6f, 1.5f);
            label.sortingOrder = 15;
            label.text = displayName;
            label.color = Color.Lerp(color, Color.white, 0.5f);
        }
    }

    void Update()
    {
        if (visual != null)
            visual.localRotation = visualRot * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 2.2f + phase) * 3f);
        if (label != null)
        {
            if (cam == null && Camera.main != null) cam = Camera.main.transform;
            if (cam != null) label.transform.rotation = cam.rotation;
        }

        if (tools == null)
        {
            tools = FindFirstObjectByType<PlayerTools>();
            if (tools == null) return;
            player = tools.transform;
        }
        if (UIState.ModalOpen || UIState.BuildMode || UIState.Cinematic || PlayerHealth.KnockedOut || EnemyLeech.PlayerHeld) return;
        Vector3 d = player.position - transform.position; d.y = 0f;
        if (d.magnitude <= pickupRadius) Take();
    }

    void Take()
    {
        tools.Give(tool);
        GameToast.Show("+ " + displayName, Color.Lerp(color, Color.white, 0.3f));
        var pw = PlayerWeapon.Instance;
        if (pw != null && pw.pickupTakeFx != null) FxPool.Play(pw.pickupTakeFx, player.position + Vector3.up * 0.1f, Quaternion.identity, pw.pickupFxScale, 2f);
        CameraShake.Kick(0.06f);
        Taken?.Invoke(this);
        Destroy(gameObject);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
    }
}
