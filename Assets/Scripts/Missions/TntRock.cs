using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// TNT ROCK - a giant rock in the way, with a see-through TNT charge on it.
///  1. Come close: the price shows over the charge. Stand in the circle with the materials: the charge is placed.
///  2. A thin black fuse now runs from the charge to the player's hand. Find the detonator (it can stand anywhere,
///     move the Detonator child) and walk up to it: the fuse plugs in.
///  3. The camera goes over to the rock, the charge beeps down and the rock blows up.
/// The rock: `rock` is hidden at the blast and a handful of its own pieces fly out. Put a fractured version of the
/// rock into Fractured Prefab and that is shown instead, its pieces pushed apart.
public class TntRock : MonoBehaviour
{
    public static readonly List<TntRock> All = new List<TntRock>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    public string displayName = "TNT";
    [Tooltip("What the charge costs")]
    public List<MaterialCost> cost = new List<MaterialCost> { new MaterialCost(ResourceKind.Stone, 8), new MaterialCost(ResourceKind.Sand, 6) };

    [Header("Parts")]
    [Tooltip("The big rock: hidden when it blows up")]
    public Transform rock;
    [Tooltip("Optional: a broken-up copy of the rock (pieces as children). Shown at the blast in the rock's place, its pieces fly apart. Empty = small copies of the rock fly out")]
    public GameObject fracturedPrefab;
    [Tooltip("The charge on the rock (see-through until it is paid)")]
    public Transform tnt;
    [Tooltip("Where the fuse leaves the charge")]
    public Transform fuseStart;
    [Tooltip("The trigger. Move it anywhere in the level")]
    public Transform detonator;
    [Tooltip("The handle that goes down (optional)")]
    public Transform plunger;
    public float plungerTravel = 0.32f;
    [Tooltip("Where the fuse plugs into the detonator (optional)")]
    public Transform fusePoint;
    [Tooltip("Blinks on the charge and on the detonator (optional)")]
    public Renderer[] lamps;

    [Header("Build circle")]
    [Tooltip("Where the circle is, seen from this object")]
    public Vector3 ringOffset = new Vector3(0f, 0f, -4.6f);
    public float ringRadius = 1.2f;
    public float payTime = 1.4f;
    public Color color = new Color(1f, 0.55f, 0.2f);

    [Header("Fuse")]
    [Tooltip("The fuse plugs in when the player is this close to the detonator")]
    public float connectRange = 1.8f;
    public float fuseWidth = 0.06f;
    public Color fuseColor = new Color(0.05f, 0.05f, 0.06f);

    [Header("Blast")]
    [Tooltip("Seconds the camera needs to get to the rock / back")]
    public float cameraTravel = 0.9f;
    public float cameraBack = 0.8f;
    [Tooltip("Seconds the charge beeps before it goes off")]
    public float countdown = 1.1f;
    [Tooltip("Seconds the camera stays after the blast")]
    public float watchAfter = 1.5f;
    [Tooltip("Enemies this close to the rock are hit by the blast")]
    public float blastRadius = 7f;
    public float blastDamage = 60f;
    [Tooltip("Pieces of the rock that fly out (when there is no fractured prefab)")]
    public int chunks = 16;
    public float debrisSeconds = 6f;
    public ResourceKind reward = ResourceKind.Stone;
    public int rewardAmount = 15;
    [Tooltip("Switched on after the blast (what the rock was hiding)")]
    public GameObject[] showAfterBlast;

    [Header("Test scenes")]
    [Tooltip("Seconds after the blast until the rock is back (0 = it stays gone)")]
    public float resetAfter = 0f;

    public UnityEvent onCharged = new UnityEvent();
    public UnityEvent onExploded = new UnityEvent();

    public enum Phase { NeedsCharge, Carrying, Detonating, Done }
    public Phase Current { get; private set; } = Phase.NeedsCharge;

    PayRing ring;
    GameObject ghost;
    Material ghostMat, fuseMat;
    LineRenderer fuse, detRing;
    TextMeshPro detLabel;
    Transform player, hand;
    Vector3 plungerPos;
    float hintT, doneT;
    bool started;
    readonly List<GameObject> debris = new List<GameObject>();
    const int FusePoints = 24, RingPoints = 36;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }

    void OnDisable()
    {
        All.Remove(this);
        if (Current == Phase.Detonating) MissionCamera.End();
    }

    void OnDestroy()
    {
        if (ghostMat != null) Destroy(ghostMat);
        if (fuseMat != null) Destroy(fuseMat);
    }

    public static TntRock Nearest(Vector3 pos)
    {
        TntRock best = null;
        float bestD = float.MaxValue;
        foreach (var m in All)
        {
            if (m == null) continue;
            float d = (m.transform.position - pos).sqrMagnitude;
            if (d < bestD) { bestD = d; best = m; }
        }
        return best;
    }

    void Start()
    {
        started = true;
        if (plunger != null) plungerPos = plunger.localPosition;
        if (showAfterBlast != null) foreach (var g in showAfterBlast) if (g != null) g.SetActive(false);

        var rg = new GameObject("Build Circle");
        rg.transform.SetParent(transform, false);
        rg.transform.localPosition = ringOffset;
        ring = rg.AddComponent<PayRing>();
        ring.radius = ringRadius;
        ring.payTime = payTime;
        ring.color = color;
        if (tnt != null)
        {
            var anchor = new GameObject("Price Anchor").transform;
            anchor.SetParent(transform, false);
            anchor.position = tnt.position + Vector3.up * 1.7f;
            ring.signAnchor = anchor;
            ring.flyTo = tnt;
        }
        ring.Paid += OnPaid;

        fuseMat = new Material(Shader.Find("Sprites/Default")) { name = "Fuse" };
        fuse = Line("Fuse", FusePoints, false, fuseWidth, fuseColor);
        fuse.numCapVertices = 3;
        fuse.enabled = false;
        if (detonator != null)
        {
            detRing = Line("Detonator Circle", RingPoints, true, 0.09f, color);
            detRing.enabled = false;
            var lg = new GameObject("Detonator Label");
            lg.transform.SetParent(transform, false);
            detLabel = lg.AddComponent<TextMeshPro>();
            detLabel.fontSize = 3.6f;
            detLabel.fontStyle = FontStyles.Bold;
            detLabel.alignment = TextAlignmentOptions.Center;
            detLabel.textWrappingMode = TextWrappingModes.NoWrap;
            UIKit.Outlined(detLabel);
            detLabel.rectTransform.sizeDelta = new Vector2(10f, 2f);
            detLabel.sortingOrder = 15;
            detLabel.text = "DETONATOR";
            lg.AddComponent<Billboard>();
            lg.SetActive(false);
        }
        EnterNeedsCharge();
    }

    LineRenderer Line(string name, int count, bool loop, float width, Color c)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = fuseMat;
        lr.useWorldSpace = true;
        lr.loop = loop;
        lr.positionCount = count;
        lr.widthMultiplier = width;
        lr.numCornerVertices = 2;
        lr.startColor = lr.endColor = c;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    // ------------------------------------------------------------------ phases

    void EnterNeedsCharge()
    {
        Current = Phase.NeedsCharge;
        if (rock != null) rock.gameObject.SetActive(true);
        if (tnt != null)
        {
            tnt.gameObject.SetActive(false);
            ClearGhost();
            ghost = MissionLook.Ghost(tnt.gameObject, color, out ghostMat);
        }
        if (plunger != null) plunger.localPosition = plungerPos;
        fuse.enabled = false;
        if (detRing != null) detRing.enabled = false;
        if (detLabel != null) detLabel.gameObject.SetActive(false);
        Lamps(new Color(0.3f, 0.3f, 0.32f), 0f);
        ring.Open(displayName, cost);
    }

    void OnPaid()
    {
        if (Current != Phase.NeedsCharge) return;
        ClearGhost();
        Current = Phase.Carrying;
        if (tnt != null)
        {
            tnt.gameObject.SetActive(true);
            CombatFX.Hit(tnt.position, -tnt.forward, color, 1.6f);
        }
        CameraShake.Kick(0.2f, null, 0.18f);
        fuse.enabled = true;
        if (detRing != null && detonator != null)
        {
            detRing.enabled = true;
            Vector3 c = detonator.position;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / RingPoints;
                Vector3 p = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * connectRange;
                p.y = GroundUtil.Height(p, c.y) + 0.08f;
                detRing.SetPosition(i, p);
            }
        }
        GameToast.Show("CHARGE PLACED  -  TAKE THE FUSE TO THE DETONATOR", color);
        onCharged.Invoke();
    }

    /// Places the charge for free (debug).
    public void ChargeNow()
    {
        if (started && Current == Phase.NeedsCharge) ring.PayNow();
    }

    /// The rock is blown up where he stands, without the charge and the detonator (debug).
    public void BlowNow()
    {
        if (!started || Current == Phase.Detonating || Current == Phase.Done) return;
        ring.Close();
        ClearGhost();
        if (detRing != null) detRing.enabled = false;
        if (detLabel != null) detLabel.gameObject.SetActive(false);
        Current = Phase.Detonating;
        StartCoroutine(BlowRoutine());
    }

    IEnumerator BlowRoutine()
    {
        yield return Blast();
        Current = Phase.Done;
        doneT = 0f;
        onExploded.Invoke();
    }

    /// The rock is back and the charge is see-through again (test scenes; also in the debug menu).
    public void ResetMission()
    {
        if (!started || Current == Phase.Detonating) return;
        foreach (var d in debris) if (d != null) Destroy(d);
        debris.Clear();
        if (showAfterBlast != null) foreach (var g in showAfterBlast) if (g != null) g.SetActive(false);
        doneT = 0f;
        ring.Close();
        EnterNeedsCharge();
        if (rock != null) OutpostFX.Puff(rock.position + Vector3.up, 2.5f, OutpostFX.Dust, 14);
    }

    void Update()
    {
        if (player == null)
        {
            var pc = FindFirstObjectByType<JoystickPlayerController>();
            if (pc == null) return;
            player = pc.transform;
            var tools = pc.GetComponent<PlayerTools>();
            hand = tools != null ? tools.rightForearm : null;
        }
        float dt = Time.deltaTime;
        hintT -= dt;

        switch (Current)
        {
            case Phase.NeedsCharge:
                // at the detonator without a fuse
                if (detonator != null && hintT <= 0f && Flat(player.position - detonator.position).magnitude <= connectRange && !UIState.Cinematic)
                {
                    hintT = 6f;
                    GameToast.Show("NO FUSE  -  PLACE THE CHARGE ON THE ROCK FIRST", color);
                }
                break;

            case Phase.Carrying:
                DrawFuse(HandPoint());
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
                Lamps(new Color(1f, 0.25f, 0.15f), 0.3f + 1.2f * pulse);
                if (detonator == null) break;
                float dist = Flat(player.position - detonator.position).magnitude;
                if (detRing != null)
                {
                    Color rc = color; rc.a = Mathf.Lerp(0.5f, 1f, pulse);
                    detRing.startColor = detRing.endColor = rc;
                }
                if (detLabel != null)
                {
                    bool near = dist < 14f;
                    if (detLabel.gameObject.activeSelf != near) detLabel.gameObject.SetActive(near);
                    detLabel.transform.position = detonator.position + Vector3.up * 2.3f;
                    detLabel.color = Color.Lerp(color, Color.white, 0.4f + 0.4f * pulse);
                }
                if (dist <= connectRange && !UIState.ModalOpen && !UIState.Cinematic && !PlayerHealth.KnockedOut && !PipeRider.Riding && !Monowheel.Riding)
                    StartCoroutine(Detonate());
                break;

            case Phase.Done:
                if (resetAfter > 0f)
                {
                    doneT += dt;
                    if (doneT >= resetAfter) ResetMission();
                }
                break;
        }
    }

    Vector3 HandPoint()
    {
        if (hand != null) return hand.position + hand.up * 0.28f;   // the forearm's Y axis runs along the arm
        return player.position + Vector3.up * 1.1f + player.right * 0.35f;
    }

    Vector3 FuseEnd() => fusePoint != null ? fusePoint.position : detonator != null ? detonator.position + Vector3.up * 0.4f : transform.position;

    // the fuse hangs between the charge and the hand and lies on the ground where it is long enough
    void DrawFuse(Vector3 end)
    {
        Vector3 a = fuseStart != null ? fuseStart.position : tnt != null ? tnt.position : transform.position;
        float len = Vector3.Distance(a, end);
        float sag = Mathf.Clamp(len * 0.35f, 0.3f, 3f);
        for (int i = 0; i < FusePoints; i++)
        {
            float u = i / (FusePoints - 1f);
            Vector3 p = Vector3.Lerp(a, end, u);
            p.y -= sag * 4f * u * (1f - u);
            float g = GroundUtil.Height(p, p.y - 1f) + 0.04f;
            if (p.y < g) p.y = g;
            fuse.SetPosition(i, p);
        }
    }

    // ------------------------------------------------------------------ the blast

    IEnumerator Detonate()
    {
        Current = Phase.Detonating;
        if (detRing != null) detRing.enabled = false;
        if (detLabel != null) detLabel.gameObject.SetActive(false);
        Vector3 end = FuseEnd();
        DrawFuse(end);
        CombatFX.Hit(end, Vector3.up, new Color(1f, 0.85f, 0.4f), 1.2f);
        GameToast.Show("FUSE CONNECTED!", color);
        // the handle goes down
        if (plunger != null)
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
            {
                plunger.localPosition = plungerPos + Vector3.down * (plungerTravel * t * t);
                yield return null;
            }
        if (plunger != null) plunger.localPosition = plungerPos + Vector3.down * plungerTravel;
        CameraShake.Kick(0.15f, Vector3.down, 0.15f);

        Vector3 look = rock != null ? rock.position : transform.position;
        yield return MissionCamera.Show(look, cameraTravel, cameraBack, Blast, null, null, 0.9f);

        if (rewardAmount > 0 && Economy.Instance != null)
        {
            Economy.Instance.Add(reward, rewardAmount);
            LootGainText.Add(reward, rewardAmount);
        }
        Current = Phase.Done;
        doneT = 0f;
        onExploded.Invoke();
    }

    IEnumerator Blast()
    {
        // beeps faster and faster
        Vector3 at = tnt != null ? tnt.position : transform.position + Vector3.up;
        Vector3 tntScale = tnt != null ? tnt.localScale : Vector3.one;
        for (float t = 0f; t < countdown; t += Time.deltaTime)
        {
            float k = t / Mathf.Max(0.01f, countdown);
            float beep = Mathf.Sin(k * k * 46f);
            Lamps(new Color(1f, 0.2f, 0.12f), beep > 0f ? 4f : 0.2f);
            if (tnt != null) tnt.localScale = tntScale * (1f + (beep > 0f ? 0.07f : 0f) + 0.12f * k * k);
            yield return null;
        }
        if (tnt != null) { tnt.localScale = tntScale; tnt.gameObject.SetActive(false); }
        fuse.enabled = false;
        Lamps(new Color(0.3f, 0.3f, 0.32f), 0f);

        Vector3 centre = RockCentre();
        Color rockColor = new Color(0.55f, 0.45f, 0.4f);
        CombatFX.Explode(at, 4.5f, new Color(1f, 0.5f, 0.15f));
        CombatFX.Shatter(centre, 5f, rockColor);
        OutpostFX.Puff(centre, 4.5f, new Color(0.78f, 0.68f, 0.58f), 30);
        CameraShake.Kick(1.1f, null, 0.7f);
        BreakRock(centre);

        var hit = new List<Health>();
        Targeting.FindAll(Team.Enemy, centre, blastRadius, hit);
        foreach (var h in hit) h.Damage(blastDamage, gameObject);

        if (showAfterBlast != null) foreach (var g in showAfterBlast) if (g != null) g.SetActive(true);
        yield return new WaitForSeconds(0.25f);
        CombatFX.Shatter(centre + Vector3.up * 1.2f, 3.5f, rockColor);
        yield return new WaitForSeconds(Mathf.Max(0f, watchAfter - 0.25f));
    }

    Vector3 RockCentre()
    {
        if (rock == null) return transform.position + Vector3.up * 1.5f;
        var r = rock.GetComponentInChildren<Renderer>();
        return r != null ? r.bounds.center : rock.position + Vector3.up * 1.5f;
    }

    void BreakRock(Vector3 centre)
    {
        if (rock == null) return;
        float size = 4f;
        var rr = rock.GetComponentInChildren<Renderer>();
        if (rr != null) size = Mathf.Max(rr.bounds.size.x, rr.bounds.size.y, rr.bounds.size.z);

        if (fracturedPrefab != null)
        {
            // the broken-up rock takes the rock's place; every piece gets a body and a push
            var f = Instantiate(fracturedPrefab, rock.position, rock.rotation, transform);
            f.transform.localScale = Vector3.Scale(f.transform.localScale, rock.localScale);
            f.SetActive(true);
            foreach (var mr in f.GetComponentsInChildren<MeshRenderer>())
            {
                var piece = mr.gameObject;
                var body = piece.GetComponent<Rigidbody>();
                if (body == null)
                {
                    if (piece.GetComponent<Collider>() == null)
                    {
                        var mc = piece.AddComponent<MeshCollider>();
                        mc.convex = true;
                    }
                    body = piece.AddComponent<Rigidbody>();
                }
                body.isKinematic = false;
                body.AddExplosionForce(Random.Range(6f, 11f), centre + Vector3.down * 0.8f, size * 2f, 0.6f, ForceMode.VelocityChange);
                body.AddTorque(Random.insideUnitSphere * 6f, ForceMode.VelocityChange);
            }
            debris.Add(f);
            StartCoroutine(SinkAway(f, debrisSeconds));
        }
        else
        {
            var mf = rock.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && rr != null)
            {
                var root = new GameObject("Rock Pieces");
                root.transform.SetParent(transform, false);
                for (int i = 0; i < chunks; i++)
                {
                    var c = new GameObject("Piece");
                    c.transform.SetParent(root.transform, false);
                    c.transform.position = centre + Vector3.Scale(Random.insideUnitSphere, rr.bounds.extents * 0.6f);
                    c.transform.rotation = Random.rotation;
                    float s = Random.Range(0.1f, 0.24f);
                    c.transform.localScale = mf.transform.lossyScale * s;
                    c.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    c.AddComponent<MeshRenderer>().sharedMaterials = rr.sharedMaterials;
                    var col = c.AddComponent<SphereCollider>();
                    col.radius = mf.sharedMesh.bounds.extents.magnitude * 0.35f;
                    col.center = mf.sharedMesh.bounds.center;
                    var body = c.AddComponent<Rigidbody>();
                    body.mass = 2f;
                    Vector3 away = (c.transform.position - (centre + Vector3.down * 1.5f)).normalized;
                    body.linearVelocity = away * Random.Range(5f, 10f) + Vector3.up * Random.Range(2f, 5f);
                    body.angularVelocity = Random.insideUnitSphere * 8f;
                }
                debris.Add(root);
                StartCoroutine(SinkAway(root, debrisSeconds));
            }
        }
        rock.gameObject.SetActive(false);
    }

    // the pieces lie there for a while, then shrink away
    IEnumerator SinkAway(GameObject root, float after)
    {
        yield return new WaitForSeconds(after);
        if (root == null) yield break;
        var parts = root.GetComponentsInChildren<Rigidbody>();
        var scales = new Vector3[parts.Length];
        for (int i = 0; i < parts.Length; i++) { if (parts[i] != null) { scales[i] = parts[i].transform.localScale; parts[i].isKinematic = true; } }
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.8f)
        {
            if (root == null) yield break;
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] != null) parts[i].transform.localScale = scales[i] * (1f - t);
            yield return null;
        }
        debris.Remove(root);
        if (root != null) Destroy(root);
    }

    // ------------------------------------------------------------------ helpers

    void Lamps(Color c, float glow)
    {
        if (lamps == null) return;
        foreach (var l in lamps) MissionLook.Lamp(l, c, glow);
    }

    void ClearGhost()
    {
        if (ghost != null) Destroy(ghost);
        ghost = null;
        if (ghostMat != null) Destroy(ghostMat);
        ghostMat = null;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void OnDrawGizmos()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.TransformPoint(ringOffset), ringRadius);
        if (detonator == null) return;
        Gizmos.DrawWireSphere(detonator.position, connectRange);
        Gizmos.color = new Color(0f, 0f, 0f, 0.6f);
        Gizmos.DrawLine(fuseStart != null ? fuseStart.position : transform.position, detonator.position);
    }
}
