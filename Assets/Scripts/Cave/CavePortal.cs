using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// A door between the surface and a cave. Step into the ring and a button shows under the player:
///  Entrance (surface): ENTER CAVE - hops into the hole, slides down a rope into the cave.
///  Exit (the cave's light shaft): CLIMB OUT - shoots the rope up and is pulled out.
/// Right after arriving on a portal it does nothing until the player has stepped out of it once.
public class CavePortal : MonoBehaviour
{
    public enum Kind { Entrance, Exit }
    public static readonly List<CavePortal> All = new List<CavePortal>();

    public Kind kind = Kind.Entrance;
    [Tooltip("Entrance: the cave scene to load (must be in Build Settings)")]
    public string caveScene = CaveTrip.DefaultScene;
    [Tooltip("Entrance: where the player lands when he comes back up. Empty = 3 m in front of the entrance")]
    public Transform exitPoint;

    [Header("Trigger")]
    public float radius = 1.6f;
    [Tooltip("Show a button (ENTER CAVE / CLIMB OUT). Off = standing in the ring for holdTime is enough")]
    public bool useButton = true;
    [Tooltip("Empty = ENTER CAVE / CLIMB OUT")]
    public string buttonText = "";
    [Tooltip("Where the button sits on screen, relative to the player (canvas units)")]
    public Vector2 buttonOffset = new Vector2(0f, -170f);
    public float holdTime = 0.8f;

    [Header("Ring on the ground")]
    public Material ringMaterial;
    public Color ringColor = new Color(1f, 0.78f, 0.35f, 0.55f);
    public Color fillColor = new Color(1f, 0.95f, 0.6f, 1f);
    public float ringWidth = 0.1f;
    public float fillWidth = 0.22f;
    public float ringLift = 0.12f;

    public Vector3 ExitPosition => exitPoint != null ? exitPoint.position : transform.position + transform.forward * 3f;
    public Quaternion ExitRotation => Quaternion.Euler(0f, (exitPoint != null ? exitPoint : transform).eulerAngles.y, 0f);
    public float Hold01 => holdTime > 0f ? Mathf.Clamp01(hold / holdTime) : 0f;
    public bool PlayerInside { get; private set; }

    const int Segments = 48;
    float hold, pulse;
    bool armed, buttonShown;
    LineRenderer ring, fill;
    Vector3[] circle;
    WorldButton button;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); HideButton(); }
    void OnDestroy() { if (button != null) Destroy(button.gameObject); }

    void Start()
    {
        MakeRings();
        var p = Player();
        armed = p == null || !Inside(p.position);
    }

    void Update()
    {
        var p = Player();
        bool inside = p != null && Inside(p.position);
        PlayerInside = inside;
        // while a trip moves the player around, disarm: he may land right on a portal (the cave exit)
        if (CaveTrip.Busy || UIState.Cinematic) { armed = false; hold = 0f; HideButton(); DrawRings(false); return; }
        if (!inside) armed = true;

        bool rightSide = kind == Kind.Exit ? CaveTrip.InCave : !CaveTrip.InCave;
        bool can = inside && armed && rightSide && !UIState.ModalOpen && !UIState.BuildMode && !PlayerHealth.KnockedOut;

        if (useButton)
        {
            if (can) ShowButton(p); else HideButton();
        }
        else
        {
            hold = can ? hold + Time.deltaTime : Mathf.MoveTowards(hold, 0f, Time.deltaTime * 3f);
            if (can && hold >= holdTime) Go();
        }
        DrawRings(inside && armed);
    }

    /// Presses its button (testing: PlayBot).
    public bool Press()
    {
        if (!buttonShown) return false;
        Go();
        return true;
    }

    void Go()
    {
        hold = 0f;
        armed = false;
        HideButton();
        if (kind == Kind.Entrance) CaveTrip.Enter(this, caveScene);
        else CaveTrip.Exit(this);
    }

    bool Inside(Vector3 p)
    {
        Vector3 d = p - transform.position; d.y = 0f;
        return d.sqrMagnitude <= radius * radius;
    }

    static Transform Player() => PlayerHealth.Instance != null ? PlayerHealth.Instance.transform : null;

    // ------------------------------------------------------------------ button

    void ShowButton(Transform player)
    {
        if (buttonShown) return;
        if (button == null) button = MakeButton();
        if (button == null) { Go(); return; }   // no UI to put a button in: just go
        button.Show(player, Vector3.zero, Go, buttonOffset);
        buttonShown = true;
    }

    void HideButton()
    {
        if (!buttonShown) return;
        buttonShown = false;
        if (button != null) button.Hide();
    }

    /// A copy of one of the HUD's floating world buttons (UI Canvas/Prompts), with our text.
    WorldButton MakeButton()
    {
        string text = !string.IsNullOrEmpty(buttonText) ? buttonText : kind == Kind.Entrance ? "ENTER CAVE" : "CLIMB OUT";
        var kit = WorldButton.MakeKit(kind == Kind.Entrance ? "CaveEnterButton" : "CaveClimbButton", text, out _);
        if (kit != null) return kit;
        WorldButton src = null;
        foreach (var wb in FindObjectsByType<WorldButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (wb.transform.parent != null && wb.transform.parent.name == "Prompts") { src = wb; break; }
        if (src == null) return null;
        var go = Instantiate(src.gameObject, src.transform.parent);
        go.name = kind == Kind.Entrance ? "CaveEnterButton" : "CaveClimbButton";
        go.SetActive(false);
        var label = go.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.text = text;
        var b = go.GetComponent<WorldButton>();
        if (b.button != null) b.button.onClick.RemoveAllListeners();
        return b;
    }

    // ------------------------------------------------------------------ ring

    void MakeRings()
    {
        circle = new Vector3[Segments + 1];
        Vector3 c = transform.position;
        for (int i = 0; i <= Segments; i++)
        {
            float a = i / (float)Segments * Mathf.PI * 2f;
            Vector3 p = c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius;
            p.y = GroundUtil.Height(p, c.y) + ringLift;
            circle[i] = p;
        }
        ring = Line("Ring", ringWidth);
        ring.positionCount = Segments + 1;
        ring.SetPositions(circle);
        fill = Line("Fill", fillWidth);
        fill.positionCount = 0;
    }

    LineRenderer Line(string name, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.widthMultiplier = width;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.sharedMaterial = ringMaterial != null ? ringMaterial : new Material(Shader.Find("Sprites/Default"));
        return lr;
    }

    void DrawRings(bool active)
    {
        if (ring == null) return;
        pulse += Time.deltaTime * (active ? 6f : 2f);
        Color c = ringColor;
        c.a *= 0.75f + 0.25f * Mathf.Sin(pulse);
        ring.startColor = ring.endColor = active ? Color.Lerp(c, fillColor, 0.5f) : c;
        ring.widthMultiplier = ringWidth * (active ? 1.8f : 1f);

        int n = useButton ? 0 : Mathf.RoundToInt(Hold01 * Segments);
        if (n < 1) { fill.positionCount = 0; return; }
        fill.positionCount = n + 1;
        for (int i = 0; i <= n; i++) fill.SetPosition(i, circle[i]);
        fill.startColor = fill.endColor = fillColor;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = kind == Kind.Entrance ? new Color(1f, 0.7f, 0.2f) : new Color(0.4f, 0.9f, 1f);
        Gizmos.DrawWireSphere(transform.position, radius);
        if (kind == Kind.Entrance)
        {
            Gizmos.DrawLine(transform.position, ExitPosition);
            Gizmos.DrawWireCube(ExitPosition + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
        }
    }
}
