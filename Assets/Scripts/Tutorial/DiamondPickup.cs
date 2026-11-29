using UnityEngine;

/// The diamond (end goal): floats and spins over the ground with a sparkle. Walk into it and you have it
/// (KeyItems.Crystals + 1): the ship popup then offers REPAIR.
public class DiamondPickup : MonoBehaviour
{
    public string displayName = "DIAMOND";
    [Tooltip("The spinning model")]
    public Transform visual;
    public float pickupRadius = 1.3f;
    public float hoverHeight = 1.1f;
    public float spinSpeed = 70f;
    public float bobHeight = 0.15f;
    public Color color = new Color(0.55f, 0.92f, 1f);
    public GameObject sparkleFx;
    public GameObject takeFx;

    Transform player;
    float baseY;
    bool taken;

    void Start()
    {
        if (visual != null)
        {
            Vector3 p = transform.position;
            baseY = GroundUtil.Height(p, p.y) + hoverHeight;
        }
        if (sparkleFx != null)
        {
            var fx = FxPool.Create(sparkleFx, visual != null ? visual : transform, 0.9f);
            fx.transform.localPosition = Vector3.zero;
        }
    }

    void Update()
    {
        if (taken) return;
        if (visual != null)
        {
            visual.rotation = Quaternion.Euler(0f, Time.time * spinSpeed, 0f);
            Vector3 p = visual.position;
            p.y = baseY + Mathf.Sin(Time.time * 2f) * bobHeight;
            visual.position = p;
        }
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        if (UIState.ModalOpen || UIState.Cinematic || PlayerHealth.KnockedOut) return;
        Vector3 d = player.position - transform.position; d.y = 0f;
        if (d.magnitude > pickupRadius) return;
        taken = true;
        KeyItems.AddCrystals(1);
        GameToast.Show("+ " + displayName + "!  BACK TO YOUR SHIP", color);
        if (takeFx != null) FxPool.Play(takeFx, player.position + Vector3.up * 0.1f, Quaternion.identity, 0.8f, 2f);
        CombatFX.Hit(visual != null ? visual.position : transform.position, Vector3.up, color, 1.6f);
        CameraShake.Kick(0.1f);
        if (visual != null) visual.gameObject.SetActive(false);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
    }
}
