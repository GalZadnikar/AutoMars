using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// The player's wrecked ship in the game scene (on the SpaceshipM model).
///  - smoke, sparks and small fires on the wreck (started by CrashArrival at the impact, or at once without it)
///  - a "!" marker over it until the player has walked up to it once
///  - standing within `interactRadius` shows the ShipPanel popup: it needs a crystal to be repaired
/// The ship's transform in the scene is its resting pose; CrashArrival flies it in and ends exactly there.
public class CrashedShip : MonoBehaviour
{
    public static CrashedShip Instance { get; private set; }

    [Header("Repair")]
    public string displayName = "YOUR SHIP";
    public string crystalName = "POWER CRYSTAL";
    public int crystalsNeeded = 1;
    [Tooltip("Player within this distance (from the ship's centre, on the ground) sees the popup")]
    public float interactRadius = 4.8f;
    public bool repaired;
    public UnityEvent onRepaired;
    [Tooltip("On = it can't be repaired any more: the popup only says so and shows the other way out (the rover)")]
    public bool wreckedForGood;
    public string wreckHeadline = "It will never fly again.";
    public string wreckLine = "Find another way out of here.";

    [Header("Damage FX (spawned at runtime)")]
    public GameObject smokeFX;
    public GameObject sparksFX;
    public GameObject fireFX;
    [Tooltip("Local positions on the model: first = smoke, then sparks, then fire")]
    public Vector3 smokePoint = new Vector3(1.1f, 0.6f, -1.8f);
    public Vector3 sparksPoint = new Vector3(1.15f, 0.2f, -1.4f);
    public Vector3 firePoint = new Vector3(-0.6f, 0.9f, 0.4f);
    [Tooltip("On = the fire uses Fire Rotation (local to the ship) instead of pointing straight up")]
    public bool fireCustomRotation = false;
    public Vector3 fireRotation = Vector3.zero;

    [Header("Marker")]
    public bool showMarker = true;
    public float markerHeight = 4.2f;
    public TMP_FontAsset markerFont;
    public Material markerFontMaterial;

    /// The player has stood next to it at least once.
    public bool Visited { get; private set; }

    bool fxOn;
    Transform marker;
    Transform player;
    GameObject fxRoot;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
        if (!CrashArrival.Active) { StartDamageFX(); ShowMarker(true); }
    }

    public bool PlayerInZone(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        return d.sqrMagnitude <= interactRadius * interactRadius;
    }

    public bool CanRepair => !repaired && KeyItems.Crystals >= crystalsNeeded;

    public bool TryRepair()
    {
        if (repaired) return true;
        if (!KeyItems.TrySpendCrystals(crystalsNeeded)) return false;
        repaired = true;
        StopDamageFX();
        onRepaired?.Invoke();
        return true;
    }

    // ------------------------------------------------------------------ FX

    public void StartDamageFX()
    {
        if (fxOn || repaired) return;
        fxOn = true;
        fxRoot = new GameObject("Damage FX");
        fxRoot.transform.SetParent(transform, false);
        Put(smokeFX, smokePoint, 1.6f, 1f);
        Put(sparksFX, sparksPoint, 0.6f, 0.35f);   // short sparks that stay at the wreck
        var fire = Put(fireFX, firePoint, 0.8f, 1f);
        if (fire != null && fireCustomRotation) fire.transform.localRotation = Quaternion.Euler(fireRotation);
        // the wreck's engine flames go out (they come back on repair)
        engines.Clear();
        foreach (var ps in GetComponentsInChildren<ParticleSystem>())
            if (!ps.transform.IsChildOf(fxRoot.transform)) { ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); engines.Add(ps); }
    }

    public void StopDamageFX()
    {
        fxOn = false;
        if (fxRoot != null) Destroy(fxRoot);
        foreach (var ps in engines) if (ps != null) ps.Play(true);
        engines.Clear();
    }

    readonly System.Collections.Generic.List<ParticleSystem> engines = new System.Collections.Generic.List<ParticleSystem>();

    GameObject Put(GameObject prefab, Vector3 local, float scale, float speed)
    {
        if (prefab == null) return null;
        var go = Instantiate(prefab, fxRoot.transform);
        go.transform.localPosition = local;
        // straight up whatever angle the wreck lies at: keep the prefab's own world rotation
        // (these Epic Toon FX prefabs are tilted -90 on X so they emit upwards)
        go.transform.rotation = prefab.transform.rotation;
        go.transform.localScale = Vector3.one * scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var main = ps.main;
            main.loop = true;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeedMultiplier *= speed;
            if (!ps.isPlaying) ps.Play();
        }
        return go;
    }

    // ------------------------------------------------------------------ marker

    public void ShowMarker(bool on)
    {
        if (!showMarker || Visited) on = false;
        if (on && marker == null) marker = MakeMarker();
        if (marker != null) marker.gameObject.SetActive(on);
    }

    Transform MakeMarker()
    {
        var go = new GameObject("Ship Marker");
        go.transform.SetParent(transform, false);
        var tmp = go.AddComponent<TextMeshPro>();
        if (markerFont != null) tmp.font = markerFont;
        if (markerFontMaterial != null) tmp.fontSharedMaterial = markerFontMaterial;
        tmp.text = "!";
        tmp.fontSize = 14;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 0.84f, 0.29f);
        UIKit.Outlined(tmp, true);
        tmp.rectTransform.sizeDelta = new Vector2(4f, 4f);
        return go.transform;
    }

    void Update()
    {
        if (player != null && !UIState.Cinematic && !Visited && PlayerInZone(player.position))
        {
            Visited = true;
            ShowMarker(false);
        }

        if (marker != null && marker.gameObject.activeSelf)
        {
            var cam = Camera.main;
            marker.position = transform.position + Vector3.up * (markerHeight + Mathf.Sin(Time.time * 3f) * 0.25f);
            if (cam != null) marker.rotation = Quaternion.LookRotation(marker.position - cam.transform.position, Vector3.up);
            marker.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 6f) * 0.06f) / Mathf.Max(0.01f, transform.lossyScale.x);
        }
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        UnityEditor.Handles.color = new Color(0.4f, 0.9f, 1f, 0.9f);
        UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, interactRadius);
    }
#endif
}
