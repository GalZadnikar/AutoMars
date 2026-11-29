using UnityEngine;

/// Something shiny lying in the cave: walk over it to take it. (Placeholder until chests exist.)
/// Coins fly into the HUD counter; anything else is added straight away with a toast.
public class CaveLoot : MonoBehaviour
{
    public ResourceKind reward = ResourceKind.Gems;
    public int amount = 2;
    public float pickupRadius = 1.3f;

    [Header("Look")]
    [Tooltip("Bobs and turns slowly. Empty = first child")]
    public Transform visual;
    public float bob = 0.1f;
    public float spin = 35f;
    public Color fxColor = new Color(1f, 0.45f, 0.9f);

    Vector3 basePos;
    float phase;
    bool taken;

    void Start()
    {
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
        if (visual != null) basePos = visual.localPosition;
        phase = Random.value * 6f;
    }

    void Update()
    {
        if (taken) return;
        if (visual != null)
        {
            visual.localPosition = basePos + Vector3.up * (Mathf.Sin(Time.time * 2f + phase) * 0.5f + 0.5f) * bob;
            visual.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
        }
        var ph = PlayerHealth.Instance;
        if (ph == null || PlayerHealth.KnockedOut) return;
        Vector3 d = ph.transform.position - transform.position; d.y = 0f;
        if (d.sqrMagnitude <= pickupRadius * pickupRadius) Take();
    }

    void Take()
    {
        taken = true;
        Vector3 p = transform.position + Vector3.up * 0.5f;
        if (reward == ResourceKind.Coins) CoinFly.BurstWorld(p, amount, Mathf.Clamp(amount, 3, 8));
        else
        {
            if (Economy.Instance != null) Economy.Instance.Add(reward, amount);
            GameToast.Show("+" + amount + " " + Economy.Name(reward), fxColor);
        }
        CombatFX.Hit(p, Vector3.up, fxColor, 1.1f);
        Destroy(gameObject);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = fxColor;
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
    }
}
