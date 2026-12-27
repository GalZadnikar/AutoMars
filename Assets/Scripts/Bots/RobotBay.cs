using System;
using System.Collections;
using UnityEngine;

/// THE ROBOT BAY - as soon as it is repaired the robot that slept in it wakes up and comes along: BuddyBot, who digs,
/// smashes scrap and shoots next to the player and empties his sand bag when it is full. He gets better together with
/// the player's own tools. The bay is an OutpostSite (kind Building); this sits on its `building`.
public class RobotBay : MonoBehaviour
{
    /// The robot is awake.
    public static event Action Woke;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Woke = null; }

    [Tooltip("Prefab with a BuddyBot")]
    public GameObject robot;
    [Tooltip("The sleeping robot in the dock; it makes place for the real one")]
    public Transform sleeper;
    [Tooltip("They light up when he wakes")]
    public Renderer[] lamps;
    public Color lampColor = new Color(0.4f, 1f, 0.75f);

    [Header("Popup")]
    public Sprite icon;
    public string title = "YOUR ROBOT";
    public string headline = "Meet Buddy!";
    [TextArea] public string text = "He digs, smashes scrap and shoots right next to you. And when your sand bag is full, he empties it for you.";

    MaterialPropertyBlock mpb;

    void OnEnable() { if (Application.isPlaying) StartCoroutine(Wake()); }

    IEnumerator Wake()
    {
        Lamps(0.1f);
        if (BuddyBot.Instance != null || robot == null) { if (sleeper != null) sleeper.gameObject.SetActive(false); Lamps(1f); yield break; }
        yield return new WaitForSeconds(1.1f);
        while (UIState.Cinematic || UIState.ModalOpen || AttackDirector.Attacking || PlayerHealth.KnockedOut) yield return null;

        // the lamps come on one after the other, he shakes the dust off and rises
        Vector3 at = sleeper != null ? sleeper.position : transform.position + Vector3.up;
        Quaternion rot = sleeper != null ? sleeper.rotation : transform.rotation;
        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            float k = t / 1.5f;
            Lamps(k * (0.7f + 0.3f * Mathf.Sin(t * 30f)));
            if (sleeper != null)
            {
                float up = Mathf.Clamp01((k - 0.45f) / 0.55f);
                sleeper.position = at + Vector3.up * (1.1f * up * up) + UnityEngine.Random.insideUnitSphere * (0.03f * (1f - up));
                sleeper.rotation = Quaternion.Slerp(rot, transform.rotation * Quaternion.Euler(0f, 180f, 0f), up);
            }
            if (UnityEngine.Random.value < 0.2f) CombatFX.Hit(at + UnityEngine.Random.insideUnitSphere * 0.5f, Vector3.up, lampColor, 0.5f);
            yield return null;
        }
        Lamps(1f);
        Vector3 p = sleeper != null ? sleeper.position : at;
        if (sleeper != null) sleeper.gameObject.SetActive(false);
        var go = Instantiate(robot, p, transform.rotation * Quaternion.Euler(0f, 180f, 0f));
        go.name = "Buddy";
        var b = go.GetComponent<BuddyBot>();
        if (b != null) { b.tapToDestroy = false; b.growsWithPlayer = true; b.emptiesBag = true; b.startHere = true; }
        CombatFX.Explode(p, 0.7f, lampColor);
        OutpostFX.Confetti(p + Vector3.up * 0.6f, 1.6f, 60);
        CameraShake.Kick(0.25f, null, 0.3f);
        yield return new WaitForSeconds(0.9f);
        yield return InfoPopup.ShowAndWait(title, headline, text, icon, InfoPopup.Info, "HI BUDDY!");
        Woke?.Invoke();
    }

    void Lamps(float k)
    {
        if (lamps == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        foreach (var r in lamps)
        {
            if (r == null) continue;
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", Color.Lerp(new Color(0.1f, 0.2f, 0.2f), lampColor, k));
            mpb.SetColor("_EmissionColor", lampColor * (1.5f * k));
            r.SetPropertyBlock(mpb);
        }
    }
}
