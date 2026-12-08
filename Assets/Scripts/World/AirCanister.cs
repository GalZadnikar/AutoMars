using System;
using UnityEngine;

/// A spare air canister lying in the world. Walk into it: the tank gets bigger for good and is refilled on the spot.
/// The first one sits just outside the home ring: the first trip off the pipe on purpose.
public class AirCanister : MonoBehaviour
{
    public static event Action<AirCanister> Taken;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Taken = null; }

    [Tooltip("Seconds of air added to the tank for good")]
    public float extraSeconds = 3f;
    public float pickupRadius = 1.3f;
    [Tooltip("Spins and bobs. Empty = first child")]
    public Transform visual;
    public float hoverHeight = 0.9f;
    public float spinSpeed = 80f;
    public float bobHeight = 0.12f;
    public Color color = new Color(0.35f, 0.9f, 1f);

    bool taken;
    float phase;

    void Start()
    {
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
        phase = UnityEngine.Random.value * 5f;
    }

    void Update()
    {
        if (taken) return;
        if (visual != null)
        {
            visual.localPosition = Vector3.up * (hoverHeight + Mathf.Sin(Time.time * 2f + phase) * bobHeight);
            visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }
        var ph = PlayerHealth.Instance;
        if (ph == null || PlayerHealth.KnockedOut || UIState.Cinematic) return;
        Vector3 d = ph.transform.position - transform.position; d.y = 0f;
        if (d.sqrMagnitude <= pickupRadius * pickupRadius) Take();
    }

    void Take()
    {
        taken = true;
        var air = AirSupply.Instance;
        if (air != null) { air.airSeconds += extraSeconds; air.Refill(); }
        Vector3 p = visual != null ? visual.position : transform.position + Vector3.up;
        CombatFX.Hit(p, Vector3.up, color, 2f);
        CameraShake.Kick(0.2f, null, 0.3f);
        GameToast.Show("AIR TANK +" + Mathf.RoundToInt(extraSeconds) + " s", color);
        Taken?.Invoke(this);
        Destroy(gameObject);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
    }
}
