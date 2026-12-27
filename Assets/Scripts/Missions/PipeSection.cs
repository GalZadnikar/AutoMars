using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// PIPE SECTION - one piece of a pump mission's pipeline (PumpMission owns a row of them).
///  - Not built: a see-through copy of the pipe, with a circle next to it. Come close and the price shows over
///    the section; stand in the circle with the materials and it is built (like a BuildSpot).
///  - Built: it has HP. While the pump is working enemies can hit it; at 0 HP it breaks (dark, bent, smoking),
///    the pump stops, and the circle comes back with the repair price.
///  - The player can ride along built sections (PipeRider).
/// The pivot is the MIDDLE of the section on the ground; the pipe runs `length` metres along the blue arrow.
[RequireComponent(typeof(Health))]
public class PipeSection : MonoBehaviour
{
    public enum State { Ghost, Built, Broken }

    public string displayName = "PIPE";
    [Tooltip("What it costs to build")]
    public List<MaterialCost> cost = new List<MaterialCost> { new MaterialCost(ResourceKind.Stone, 5) };
    [Tooltip("A repair costs this share of the build price (at least 1 of each material)")]
    [Range(0f, 1f)] public float repairShare = 0.4f;

    [Header("Shape (for riding and for where enemies aim)")]
    [Tooltip("Metres along the blue arrow, the pivot in the middle")]
    public float length = 4f;
    [Tooltip("Height of the middle of the pipe above the pivot")]
    public float pipeHeight = 0.55f;
    public float pipeRadius = 0.3f;
    [Tooltip("The built pipe (a child). The see-through copy is made from it")]
    public Transform model;

    [Header("Build circle")]
    [Tooltip("Where the circle is, seen from the pivot (x = to the right of the blue arrow)")]
    public Vector3 ringOffset = new Vector3(1.8f, 0f, 0f);
    public float ringRadius = 1.1f;
    [Tooltip("Seconds standing in the circle to pay it all")]
    public float payTime = 1.2f;
    public Color ghostColor = new Color(0.4f, 0.85f, 1f);
    public Color repairColor = new Color(1f, 0.6f, 0.25f);

    [Header("Damage")]
    public float maxHP = 60f;

    public State Current { get; private set; } = State.Ghost;
    /// Built and whole: oil flows, the player can ride it.
    public bool Usable => Current == State.Built;
    public Health Health { get; private set; }
    public PayRing Ring { get; private set; }
    /// Raised when it is built, breaks or is repaired.
    public event Action<PipeSection> Changed;

    /// The two ends of the pipe's centre line.
    public Vector3 A => transform.position + transform.up * pipeHeight - transform.forward * (length * 0.5f);
    public Vector3 B => transform.position + transform.up * pipeHeight + transform.forward * (length * 0.5f);
    public Vector3 Middle => transform.position + transform.up * pipeHeight;

    GameObject ghost;
    Material ghostMat;
    ParticleSystem smoke;
    Vector3 modelPos, modelScale;
    Quaternion modelRot;
    bool attackable, started;
    Transform signAnchor;

    void Awake()
    {
        Health = GetComponent<Health>();
        Health.team = Team.Player;
        Health.targetable = false;
        Health.invulnerable = true;
        Health.OnDied += OnDied;
        if (model != null)
        {
            modelPos = model.localPosition;
            modelRot = model.localRotation;
            modelScale = model.localScale;
        }
    }

    void Start()
    {
        started = true;
        Health.aimHeight = pipeHeight;
        Health.SetMax(maxHP);

        signAnchor = new GameObject("Price Anchor").transform;
        signAnchor.SetParent(transform, false);
        signAnchor.localPosition = Vector3.up * (pipeHeight + pipeRadius + 1.5f);

        var rg = new GameObject("Build Circle");
        rg.transform.SetParent(transform, false);
        rg.transform.localPosition = ringOffset;
        Ring = rg.AddComponent<PayRing>();
        Ring.radius = ringRadius;
        Ring.payTime = payTime;
        Ring.signAnchor = signAnchor;
        var fly = new GameObject("Fly To").transform;
        fly.SetParent(transform, false);
        fly.localPosition = Vector3.up * pipeHeight;
        Ring.flyTo = fly;
        Ring.Paid += OnPaid;
        EnterGhost();
    }

    void OnDestroy()
    {
        if (Health != null) Health.OnDied -= OnDied;
        if (ghostMat != null) Destroy(ghostMat);
    }

    void Update()
    {
        if (Current == State.Ghost && ghostMat != null)
            ghostMat.color = new Color(ghostColor.r, ghostColor.g, ghostColor.b, 0.24f + 0.1f * Mathf.Sin(Time.time * 3f + transform.position.x));
    }

    /// The mission switches this on while the pump works: enemies pick it as a target and it takes damage.
    public void SetAttackable(bool on)
    {
        attackable = on;
        ApplyHealth();
    }

    void ApplyHealth()
    {
        Health.targetable = attackable && Current == State.Built;
        Health.invulnerable = !(attackable && Current == State.Built);
    }

    // ------------------------------------------------------------------ states

    /// Back to "not built" (the test scene's reset).
    public void EnterGhost()
    {
        if (!started) return;
        StopAllCoroutines();
        ClearSmoke();
        Current = State.Ghost;
        if (Health.IsDead) Health.HealFull();
        ApplyHealth();
        if (model != null)
        {
            RestoreModel();
            model.gameObject.SetActive(false);
            ClearGhost();
            ghost = MissionLook.Ghost(model.gameObject, ghostColor, out ghostMat);
        }
        Ring.color = ghostColor;
        Ring.Open(displayName, cost);
        Changed?.Invoke(this);
    }

    void OnPaid()
    {
        if (Current == State.Ghost) Build();
        else if (Current == State.Broken) Repair();
    }

    /// Builds it now without paying (debug).
    public void BuildNow()
    {
        if (!started) return;
        if (Current == State.Ghost) { Ring.Close(); Build(); }
        else if (Current == State.Broken) { Ring.Close(); Repair(); }
    }

    /// Breaks it now (debug).
    public void BreakNow()
    {
        if (Current != State.Built) return;
        Health.Kill();   // goes through OnDied
        ApplyHealth();
    }

    void Build()
    {
        ClearGhost();
        Current = State.Built;
        Health.HealFull();
        ApplyHealth();
        if (model != null)
        {
            RestoreModel();
            model.gameObject.SetActive(true);
            StartCoroutine(Pop());
        }
        OutpostFX.Puff(Middle, 1.1f, OutpostFX.Dust, 8);
        CombatFX.Hit(Middle, Vector3.up, ghostColor, 1.6f);
        CameraShake.Kick(0.18f, Vector3.up, 0.18f);
        Changed?.Invoke(this);
    }

    void OnDied()
    {
        if (Current != State.Built) return;
        Current = State.Broken;
        ApplyHealth();
        if (model != null)
        {
            // dark, sagging, a little out of line
            MissionLook.Tint(model, 0.32f);
            model.localPosition = modelPos + Vector3.down * 0.14f;
            model.localRotation = modelRot * Quaternion.Euler(4f, 5f, 9f);
        }
        CombatFX.Explode(Middle, 1.3f, new Color(0.25f, 0.2f, 0.15f));
        CameraShake.Kick(0.4f, null, 0.3f);
        smoke = CombatFX.BrokenSmoke(transform, pipeHeight + pipeRadius);
        Ring.color = repairColor;
        Ring.Open("REPAIR", RepairCost());
        Changed?.Invoke(this);
    }

    void Repair()
    {
        Current = State.Built;
        Health.HealFull();
        ApplyHealth();
        ClearSmoke();
        if (model != null)
        {
            RestoreModel();
            StartCoroutine(Pop());
        }
        OutpostFX.Sparkle(Middle, new Color(0.5f, 1f, 0.45f), 0.6f, 22);
        GameToast.Show(displayName + " REPAIRED", new Color(0.5f, 1f, 0.45f));
        Changed?.Invoke(this);
    }

    public List<MaterialCost> RepairCost()
    {
        var list = new List<MaterialCost>();
        // no metal for a repair (as long as something else is on the bill): the smelter is far away and the pump stands still
        bool other = false;
        foreach (var c in cost) if (c != null && c.amount > 0 && c.kind != ResourceKind.Metal) other = true;
        foreach (var c in cost)
            if (c != null && c.amount > 0 && !(other && c.kind == ResourceKind.Metal)) list.Add(new MaterialCost(c.kind, Mathf.Max(1, Mathf.RoundToInt(c.amount * repairShare))));
        return list;
    }

    // ------------------------------------------------------------------ looks

    void RestoreModel()
    {
        MissionLook.Tint(model, 1f);
        model.localPosition = modelPos;
        model.localRotation = modelRot;
        model.localScale = modelScale;
    }

    void ClearGhost()
    {
        if (ghost != null) Destroy(ghost);
        ghost = null;
        if (ghostMat != null) Destroy(ghostMat);
        ghostMat = null;
    }

    void ClearSmoke()
    {
        if (smoke == null) return;
        smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(smoke.gameObject, 2.5f);
        smoke = null;
    }

    // snaps into place: a bit too fat, then settles
    IEnumerator Pop()
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
        {
            float s = 1f + Mathf.Sin(t * Mathf.PI) * 0.22f * (1f - t);
            float grow = Mathf.Lerp(0.6f, 1f, 1f - (1f - t) * (1f - t));
            model.localScale = new Vector3(modelScale.x * s * grow, modelScale.y * s * grow, modelScale.z);
            yield return null;
        }
        model.localScale = modelScale;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f);
        Gizmos.DrawLine(A, B);
        Gizmos.DrawWireSphere(A, 0.12f);
        Gizmos.DrawWireSphere(B, 0.12f);
        Gizmos.color = ghostColor;
        Gizmos.DrawWireSphere(transform.TransformPoint(ringOffset), ringRadius);
    }
}
