using UnityEngine;

/// The cave's prize, deep inside. Walk into it to take it: then the cave wakes up (CaveWaves goes into
/// ESCAPE: enemies keep coming, a trail shows the way back to the light shaft) and the player has to get out.
/// Getting out pays CaveTrip.DiamondReward; being knocked out on the way loses it.
public class CaveDiamond : MonoBehaviour
{
    public string displayName = "DIAMOND";
    [Tooltip("Floats, spins and bobs. Empty = first child")]
    public Transform visual;
    public float pickupRadius = 1.4f;
    public float hoverHeight = 1.2f;
    public float spinSpeed = 60f;
    public float bobHeight = 0.15f;
    public Color color = new Color(1f, 0.45f, 0.95f);
    [Tooltip("Its glow (breathes; gone with the diamond)")]
    public Light glow;
    public GameObject takeFx;
    [Tooltip("On = it can't be taken yet (CaveJobs: the shield is still up)")]
    public bool locked;

    [Header("The burst when it is taken (a head start for the run)")]
    [Tooltip("Monsters this near are thrown back and hurt. 0 = no burst")]
    public float burstRadius = 9f;
    public float burstDamage = 70f;
    [Tooltip("This share of his health comes back")]
    [Range(0f, 1f)] public float burstHeal = 0.5f;

    float baseGlow, phase, hintAt;
    bool taken;

    void Start()
    {
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
        if (glow != null) baseGlow = glow.intensity;
        phase = Random.value * 5f;
    }

    void Update()
    {
        if (taken) return;
        if (visual != null)
        {
            visual.localPosition = Vector3.up * (hoverHeight + Mathf.Sin(Time.time * 2f + phase) * bobHeight);
            visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }
        if (glow != null) glow.intensity = baseGlow * (1f + 0.25f * Mathf.Sin(Time.time * 3f));

        var ph = PlayerHealth.Instance;
        if (ph == null || PlayerHealth.KnockedOut || UIState.Cinematic) return;
        Vector3 d = ph.transform.position - transform.position; d.y = 0f;
        if (locked)
        {
            if (d.sqrMagnitude <= 9f && Time.time > hintAt) { hintAt = Time.time + 5f; GameToast.Show("THE SHIELD IS UP  -  SMASH THE POWER NODES", color); }
            return;
        }
        if (d.sqrMagnitude <= pickupRadius * pickupRadius) Take();
    }

    void Take()
    {
        taken = true;
        CaveTrip.HasDiamond = true;
        Vector3 p = visual != null ? visual.position : transform.position + Vector3.up;
        if (takeFx != null) Destroy(Instantiate(takeFx, p, Quaternion.identity, transform.parent), 4f);
        CombatFX.Hit(p, Vector3.up, color, 2f);
        CameraShake.Kick(0.5f, null, 0.5f);
        GameToast.Show("+1 " + displayName + "!", color);
        if (burstRadius > 0f)
        {
            Blast.Go(transform.position, burstRadius, 0f, burstDamage, 7f, color, null, 0.7f);
            var hp = PlayerHealth.Instance != null ? PlayerHealth.Instance.Health : null;
            if (hp != null && burstHeal > 0f) hp.Heal(hp.maxHP * burstHeal);
        }
        if (CaveWaves.Instance != null) CaveWaves.Instance.StartEscape();
        Destroy(gameObject);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
    }
}
