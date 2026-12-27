using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;

/// THE ROVER - the goal of the first zone: an old six-wheeler, half sunk in the sand next to the locked gate.
/// The ship is finished for good; the rover is the way out. It needs four parts:
///   WHEELS      are made of metal, right here (cost)
///   FUEL, POWER CORE, KEY   have to be found: a mission, the cave and the boss give them (Give)
/// Standing next to it shows the RoverPanel with the four parts. Every part that is put in changes the rover: it stands
/// up on its wheels, gets its fuel can, its core glows, its lights come on. With all four in it, DRIVE takes the player
/// through the gate: the end of the zone (then he can stay and keep exploring).
public class RoverProject : MonoBehaviour
{
    public static RoverProject Instance { get; private set; }
    /// Part number i was put into the rover.
    public static event Action<int> PartInstalled;
    /// The rover has driven off.
    public static event Action Left;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; PartInstalled = null; Left = null; }

    [Serializable]
    public class Part
    {
        public string name = "WHEELS";
        public Sprite icon;
        [Tooltip("Where to get it, one short line")]
        public string hint = "Made of metal";
        [Tooltip("Materials it is made of, paid at the rover. Empty = the part has to be found")]
        public List<MaterialCost> cost = new List<MaterialCost>();
        public bool installed;
        [Tooltip("Shown once the part is in (wheels, fuel can, lights ...)")]
        public GameObject[] show;
        [Tooltip("Gone once the part is in (wheels lying around, smoke ...)")]
        public GameObject[] hide;
        [Tooltip("The player says this when it is in")]
        public string line = "";
        [NonSerialized] public bool carried;
    }

    public string displayName = "OLD ROVER";
    public Part[] parts = new Part[0];
    [Tooltip("The popup shows while the player is this close (m)")]
    public float interactRadius = 4.6f;

    [Header("Looks")]
    [Tooltip("The car. It lies sunk and tilted until the wheels are on")]
    public Transform model;
    public Vector3 sunkOffset = new Vector3(0f, -0.62f, 0f);
    public Vector3 sunkTilt = new Vector3(3f, 0f, -7f);
    [Tooltip("Brightness of the paint as a wreck; it gets clean part by part")]
    [Range(0.2f, 1f)] public float wreckBrightness = 0.62f;
    public Color partColor = new Color(0.61f, 1f, 0.42f);
    [Tooltip("These turn while it drives (their own X axis)")]
    public Transform[] wheels;
    public float wheelRadius = 0.57f;

    [Tooltip("Plain box around the car, so that nobody climbs onto its bed (width, height, length)")]
    public Vector3 bodySize = new Vector3(2.7f, 2.6f, 6.7f);

    [Header("Driving off")]
    [Tooltip("The door it drives through: it sinks into the ground")]
    public Transform gate;
    public float gateDrop = 3.6f;
    [Tooltip("The way it takes (from where it stands to the last point)")]
    public Transform[] road;
    public float driveSpeed = 9f;
    public string leaveCaption = "OUT OF THE CRASH ZONE!";
    public string endTitle = "ZONE 1 COMPLETE";
    [TextArea] public string endText = "The next zone is being built.";
    public int leaveCoins = 100;
    public int leaveGems = 10;

    /// Something about the parts changed.
    public event Action Changed;
    public int Count => parts != null ? parts.Length : 0;
    public int Installed { get { int n = 0; for (int i = 0; i < Count; i++) if (parts[i].installed) n++; return n; } }
    public bool Complete => Count > 0 && Installed >= Count;
    /// It has been driven off once.
    public bool Gone { get; private set; }
    public bool Driving { get; private set; }

    Transform player, marker;
    TextMeshPro markText;
    float stand = -1f, markT;
    Vector3 modelPos;
    Quaternion modelRot;

    [Tooltip("This part comes out of the cave (its core); empty = the cave pays gems")]
    public string cavePart = "POWER CORE";

    void OnCore()
    {
        int i = IndexOf(cavePart);
        if (i < 0 || Has(i)) return;
        Give(i);
        GameToast.Show("ROVER PART: " + parts[i].name, partColor);
    }

    void Awake()
    {
        Instance = this;
        StartCounting();
        if (!string.IsNullOrEmpty(cavePart)) { CaveTrip.PaysGems = false; CaveTrip.DiamondSecured += OnCore; }
        if (model != null) { modelPos = model.localPosition; modelRot = model.localRotation; }
    }

    // what he has done, for the last popup
    int kills, rocks, scraps;
    void OnFell(Health h) { if (h != null && h.team == Team.Enemy && h.targetable) kills++; }
    void OnSmashed(MeleeTarget t) { if (t == null) return; if (t.stoneYield > 0) rocks++; else scraps++; }
    string Record()
    {
        int min = Mathf.Max(1, Mathf.RoundToInt(Time.timeSinceLevelLoad / 60f));
        return "<b>" + min + "</b> minutes   ·   <b>" + kills + "</b> monsters beaten\n<b>" + rocks + "</b> crystal rocks   ·   <b>" + scraps + "</b> pieces of scrap";
    }

    void StartCounting() { Health.Fell += OnFell; MeleeTarget.Smashed += OnSmashed; }

    void OnDestroy()
    {
        Health.Fell -= OnFell;
        MeleeTarget.Smashed -= OnSmashed;
        CaveTrip.DiamondSecured -= OnCore;
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
        stand = Count > 0 && parts[0].installed ? 1f : 0f;
        Pose(stand);
        for (int i = 0; i < Count; i++) ShowPart(i, parts[i].installed);
        Paint();
        KeepOff();
    }

    BoxCollider fence;
    /// The truck's own shape has a low bed that he would climb onto: a plain, tall box around it keeps him on the ground.
    void KeepOff()
    {
        var go = new GameObject("Keep Off");
        go.transform.SetParent(transform, false);
        fence = go.AddComponent<BoxCollider>();
        fence.center = new Vector3(0f, bodySize.y * 0.5f, 0f);
        fence.size = bodySize;
    }

    // ------------------------------------------------------------------ parts

    /// The player has it: in his bag or already in the rover.
    public bool Has(int i) => i >= 0 && i < Count && (parts[i].carried || parts[i].installed);

    /// A found part goes into the player's bag (it still has to be brought here).
    public void Give(int i)
    {
        if (i < 0 || i >= Count || Has(i)) return;
        parts[i].carried = true;
        Changed?.Invoke();
    }

    public int IndexOf(string partName)
    {
        for (int i = 0; i < Count; i++) if (string.Equals(parts[i].name, partName, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// Can part i be put in right now (he carries it, or he has the materials for it)?
    public bool CanInstall(int i)
    {
        if (i < 0 || i >= Count || parts[i].installed) return false;
        return parts[i].carried || (parts[i].cost.Count > 0 && Bill.CanPay(parts[i].cost));
    }

    /// The first part that can be put in now (-1 = none).
    public int NextInstallable()
    {
        for (int i = 0; i < Count; i++) if (CanInstall(i)) return i;
        return -1;
    }

    /// Puts part i in (pays for it, or takes it out of the bag).
    public bool Install(int i, bool free = false)
    {
        if (i < 0 || i >= Count || parts[i].installed) return false;
        var p = parts[i];
        if (!free)
        {
            if (p.carried) { }
            else if (p.cost.Count == 0 || !Bill.Pay(p.cost)) return false;
        }
        p.carried = false;
        p.installed = true;
        StartCoroutine(PutIn(i));
        PartInstalled?.Invoke(i);
        Changed?.Invoke();
        return true;
    }

    IEnumerator PutIn(int i)
    {
        var p = parts[i];
        Vector3 c = Centre;
        OutpostFX.Puff(c, 1.8f, OutpostFX.Dust, 16);
        CameraShake.Kick(0.35f, null, 0.3f);
        if (p.hide != null) foreach (var g in p.hide) if (g != null) { OutpostFX.Puff(g.transform.position, 0.6f, OutpostFX.Dust, 5); g.SetActive(false); }
        if (p.show != null)
            foreach (var g in p.show)
            {
                if (g == null) continue;
                g.SetActive(true);
                if (g.GetComponent<BuildPop>() == null && g.GetComponent<Light>() == null) g.AddComponent<BuildPop>();
                CombatFX.Hit(g.transform.position, Vector3.up, partColor, 0.9f);
                yield return new WaitForSeconds(0.09f);
            }
        if (i == 0)
        {
            // it stands up on its wheels
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.7f)
            {
                float e = 1f - Mathf.Pow(1f - t, 3f);
                Pose(e + Mathf.Sin(t * Mathf.PI) * 0.12f);
                if (UnityEngine.Random.value < 0.35f)
                    OutpostFX.Puff(transform.position + transform.rotation * new Vector3(UnityEngine.Random.Range(-1.4f, 1.4f), 0.2f, UnityEngine.Random.Range(-3f, 3f)), 0.9f, OutpostFX.Dust, 3);
                yield return null;
            }
            stand = 1f;
            Pose(1f);
            CameraShake.Kick(0.3f, Vector3.down, 0.25f);
        }
        Paint();
        OutpostFX.Confetti(c + Vector3.up * 1.4f, 1.8f, 50);
        // the popup shows it already (green card, 2/4); the toast would lie on its title
        if (RoverPanel.Instance == null || !RoverPanel.Instance.Showing) GameToast.Show(p.name + " INSTALLED   " + Installed + "/" + Count, partColor);
        if (!string.IsNullOrEmpty(p.line)) PlayerSpeech.Say(p.line, 2.4f);
    }

    Vector3 Centre => transform.position + Vector3.up * 1.2f;

    void ShowPart(int i, bool on)
    {
        var p = parts[i];
        if (p.show != null) foreach (var g in p.show) if (g != null) g.SetActive(on);
        if (p.hide != null) foreach (var g in p.hide) if (g != null) g.SetActive(!on);
    }

    void Pose(float k)
    {
        if (model == null) return;
        model.localPosition = modelPos + sunkOffset * (1f - k);
        model.localRotation = modelRot * Quaternion.Euler(sunkTilt * (1f - k));
    }

    void Paint()
    {
        if (model != null) MissionLook.Tint(model, Mathf.Lerp(wreckBrightness, 1f, Count > 0 ? Installed / (float)Count : 0f));
    }

    public bool PlayerInZone(Vector3 p)
    {
        if (Gone || Driving) return false;
        Vector3 d = Quaternion.Inverse(Quaternion.Euler(0f, transform.eulerAngles.y, 0f)) * (p - transform.position);
        // a rounded box round the car: long sides count as much as its nose
        float dx = Mathf.Max(0f, Mathf.Abs(d.x) - 1.4f), dz = Mathf.Max(0f, Mathf.Abs(d.z) - 3.4f);
        return dx * dx + dz * dz <= Mathf.Pow(Mathf.Max(0.5f, interactRadius - 2f), 2f);
    }

    void Update()
    {
        // a marker over it while something can be done here
        bool can = !Gone && !Driving && player != null && !UIState.Cinematic && !TutorialFlow.Running && (NextInstallable() >= 0 || Complete) && !PlayerInZone(player.position);
        markT = Mathf.MoveTowards(markT, can ? 1f : 0f, Time.deltaTime * 5f);
        if (markT > 0.01f)
        {
            if (marker == null) MakeMarker();
            marker.gameObject.SetActive(true);
            marker.position = transform.position + Vector3.up * (4.3f + Mathf.Sin(Time.time * 3f) * 0.2f);
            marker.localScale = Vector3.one * markT * (1f + Mathf.Sin(Time.time * 6f) * 0.06f);
            var cam = Camera.main;
            if (cam != null) marker.rotation = cam.transform.rotation;
        }
        else if (marker != null && marker.gameObject.activeSelf) marker.gameObject.SetActive(false);
    }

    void MakeMarker()
    {
        var go = new GameObject("Rover Marker");
        go.transform.SetParent(transform, false);
        markText = go.AddComponent<TextMeshPro>();
        var th = UIKitTheme.Get();
        if (th != null && th.lilita != null) markText.font = th.lilita;
        markText.text = "!";
        markText.fontSize = 13f;
        markText.alignment = TextAlignmentOptions.Center;
        markText.color = partColor;
        UIKit.Outlined(markText, true);
        markText.rectTransform.sizeDelta = new Vector2(4f, 4f);
        markText.sortingOrder = 15;
        marker = go.transform;
    }

    // ------------------------------------------------------------------ driving off

    /// All parts are in: he gets in, the gate opens and off it goes.
    public void Drive()
    {
        if (!Complete || Driving || Gone) return;
        StartCoroutine(DriveRoutine());
    }

    IEnumerator DriveRoutine()
    {
        Driving = true;
        if (fence != null) fence.enabled = false;
        UIState.Cinematic = true;
        GoalBanner.Hide();
        GuideArrow.Override(null);   // no trail, no hose and no air to think of any more
        bool hoseWas = PipeTether.Disabled;
        PipeTether.Disabled = true;
        var air = AirSupply.Instance;
        bool airWas = air != null && air.enabled;
        if (air != null) air.enabled = false;
        CinematicOverlay.Bars(true, 0.4f);
        var hud = GameObject.Find("MobileUI");
        CanvasGroup cg = null;
        if (hud != null) { cg = hud.GetComponent<CanvasGroup>(); if (cg == null) cg = hud.AddComponent<CanvasGroup>(); }

        // the camera follows the car
        var cam = Camera.main;
        var brain = cam != null ? cam.GetComponent<CinemachineBrain>() : null;
        var pc = player != null ? player.GetComponent<JoystickPlayerController>() : null;
        CinemachineCamera shot = null;
        CinemachineBlendDefinition blendWas = default;
        Vector3 offset = cam != null && player != null ? cam.transform.position - player.position : new Vector3(0f, 14f, -11.5f);
        if (brain != null)
        {
            blendWas = brain.DefaultBlend;
            var go = new GameObject("Rover Camera");
            go.SetActive(false);
            go.transform.SetPositionAndRotation(transform.position + offset * 1.12f, cam.transform.rotation);
            shot = go.AddComponent<CinemachineCamera>();
            shot.Lens = LensSettings.FromCamera(cam);
            var prio = shot.Priority; prio.Value = 70; shot.Priority = prio;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.9f);
            go.SetActive(true);
        }

        // he hops in
        if (player != null)
        {
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            Vector3 a = player.position, b = Centre + Vector3.up * 0.4f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.55f)
            {
                player.position = Vector3.Lerp(a, b, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.5f;
                player.localScale = Vector3.one * Mathf.Lerp(1f, 0.25f, t * t);
                if (cg != null) cg.alpha = 1f - t;
                yield return null;
            }
            foreach (var r in player.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
            player.localScale = Vector3.one;
        }
        if (cg != null) cg.alpha = 0f;

        // the engine coughs, then it runs; the gate opens
        Vector3 rest = model != null ? model.localPosition : Vector3.zero;
        Vector3 gate0 = gate != null ? gate.position : Vector3.zero;
        for (float t = 0f; t < 1.9f; t += Time.deltaTime)
        {
            bool runs = t > 0.75f;
            if (model != null) model.localPosition = rest + (Vector3)(UnityEngine.Random.insideUnitCircle * (runs ? 0.025f : Mathf.Repeat(t, 0.38f) < 0.16f ? 0.05f : 0f));
            if (UnityEngine.Random.value < (runs ? 0.5f : 0.15f)) OutpostFX.Puff(transform.position - transform.forward * 3.7f + Vector3.up * 0.7f, runs ? 0.8f : 0.5f, new Color(0.55f, 0.5f, 0.48f, 0.8f), 3);
            if (gate != null && t > 0.8f)
            {
                float k = Mathf.Clamp01((t - 0.8f) / 1f);
                gate.position = gate0 + Vector3.down * (gateDrop * k * k) + (Vector3)(UnityEngine.Random.insideUnitCircle * 0.03f);
                if (UnityEngine.Random.value < 0.4f) OutpostFX.Puff(new Vector3(gate0.x, transform.position.y + 0.2f, gate0.z), 1.4f, OutpostFX.Dust, 4);
            }
            if (runs && UnityEngine.Random.value < 0.2f) CameraShake.Kick(0.08f, null, 0.2f);
            yield return null;
        }
        if (model != null) model.localPosition = rest;
        if (gate != null) foreach (var c in gate.GetComponentsInChildren<Collider>()) c.enabled = false;

        // off through the gate
        CinematicOverlay.Caption(leaveCaption, new Color(1f, 0.85f, 0.4f), 3.4f);
        var way = new List<Vector3> { transform.position };
        if (road != null) foreach (var r in road) if (r != null) way.Add(r.position);
        if (way.Count == 1) way.Add(transform.position + transform.forward * 40f);
        float v = 0f, dust = 0f, spin = 0f;
        int seg = 1;
        float faded = 0f;
        while (seg < way.Count)
        {
            float dt = Time.deltaTime;
            v = Mathf.MoveTowards(v, driveSpeed, dt * 5.5f);
            Vector3 to = way[seg] - transform.position; to.y = 0f;
            if (to.magnitude < v * dt + 0.4f) { seg++; continue; }
            var want = Quaternion.LookRotation(to);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 70f * dt);
            Vector3 p = transform.position + transform.forward * v * dt;
            p.y = Mathf.Lerp(p.y, GroundUtil.Height(p, p.y), dt * 8f);
            transform.position = p;
            spin += v * dt / Mathf.Max(0.1f, wheelRadius) * Mathf.Rad2Deg;
            if (wheels != null) foreach (var w in wheels) if (w != null) w.localRotation = Quaternion.Euler(spin, 0f, 0f);
            if (model != null) model.localPosition = rest + Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 11f)) * 0.05f);
            dust -= dt;
            if (dust <= 0f) { dust = 0.05f; OutpostFX.Puff(p - transform.forward * 3.2f + Vector3.up * 0.2f, 1.5f, OutpostFX.Dust, 4); }
            if (player != null) player.position = transform.position + Vector3.up * 0.5f;
            Plough(p, dt);
            // the camera stays with it all the way, a little ahead of it
            if (shot != null) shot.transform.position = Vector3.Lerp(shot.transform.position, p + transform.forward * 2f + offset * 1.12f, dt * 4.5f);
            if (seg >= way.Count - 1 && faded <= 0f) { faded = 1f; CinematicOverlay.Fade(Color.black, 1f, 1.6f); }
            yield return null;
        }
        if (faded <= 0f) CinematicOverlay.Fade(Color.black, 1f, 0.8f);
        yield return new WaitForSeconds(1.2f);

        // the end of the zone: what he has done, and back into the world
        Gone = true;
        Left?.Invoke();
        if (Economy.Instance != null)
        {
            Economy.Instance.Add(ResourceKind.Coins, leaveCoins);
            Economy.Instance.Add(ResourceKind.Gems, leaveGems);
        }
        PipeTether.Disabled = hoseWas;
        if (air != null) air.enabled = airWas;
        GuideArrow.EndOverride();
        ComeBack(pc);
        if (shot != null) Destroy(shot.gameObject);
        if (brain != null) brain.DefaultBlend = blendWas;
        yield return null;
        CinematicOverlay.Fade(Color.black, 0f, 0.9f);
        CinematicOverlay.Bars(false, 0.4f);
        if (cg != null) cg.alpha = 1f;
        UIState.Cinematic = false;
        Driving = false;
        yield return new WaitForSeconds(0.7f);
        yield return InfoPopup.ShowAndWait(endTitle, "You made it out!", Record() + "\n\n" + endText, icon, InfoPopup.Info, "PLAY ON");
        OutpostFX.Confetti(player.position + Vector3.up * 2f, 2f, 80);
    }

    /// Sand in the way flies off to the sides.
    void Plough(Vector3 p, float dt)
    {
        Vector3 nose = p + transform.forward * 3.6f;
        bool sand = SandField.TryGetSurface(nose, out float y, out float amount, out SandField field) && amount > 0.15f;
        for (int i = SandField.All.Count - 1; i >= 0; i--)
        {
            var f = SandField.All[i];
            if (f != null && f.DistanceTo(p) < 8f) f.Suck(p - transform.forward * 1.5f, transform.forward, 7.5f, 120f, 30f, dt, out float _);
        }
        if (!sand) return;
        OutpostFX.Puff(nose + Vector3.up * 0.8f + transform.right * UnityEngine.Random.Range(-1.4f, 1.4f), 1.7f, field.ParticleColor, 7);
        if (UnityEngine.Random.value < 0.25f) CameraShake.Kick(0.14f, null, 0.2f);
    }

    [Tooltip("Picture on the last popup")]
    public Sprite icon;
    readonly List<Renderer> hidden = new List<Renderer>();

    /// The player stands at the first base again; the rover is parked next to the open gate.
    void ComeBack(JoystickPlayerController pc)
    {
        foreach (var r in hidden) if (r != null) r.enabled = true;
        hidden.Clear();
        if (player == null) return;
        var home = HomeBase.All.Count > 0 ? HomeBase.All[0].transform : null;
        foreach (var h in HomeBase.All) if (h != null && (home == null || (h.transform.position - start).sqrMagnitude < (home.position - start).sqrMagnitude)) home = h.transform;
        Vector3 p = home != null ? home.position + new Vector3(0f, 0f, -4.5f) : start;
        p.y = GroundUtil.Height(p, p.y) + 0.05f;
        var ph = player.GetComponent<PlayerHealth>();
        if (ph != null) ph.Teleport(p); else player.position = p;
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = true;
        if (AirSupply.Instance != null) AirSupply.Instance.Refill();
        transform.SetPositionAndRotation(start, startRot);
    }

    Vector3 start;
    Quaternion startRot;
    void OnEnable() { start = transform.position; startRot = transform.rotation; }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = partColor;
        Gizmos.DrawWireSphere(transform.position, interactRadius);
        if (road == null) return;
        Vector3 a = transform.position;
        foreach (var r in road) if (r != null) { Gizmos.DrawLine(a, r.position); a = r.position; }
    }
}
