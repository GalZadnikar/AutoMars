using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// Shows where the diamond is: the camera flies over to it, holds, and flies back (black bars, a caption, no input).
/// The dark stays dark: only a circle around the diamond is lit while the camera looks at it; the way there is
/// not shown. After the first time a small circle around the diamond stays lit (keepLitRadius).
///   yield return GoalReveal.Play();
/// The ship popup's OK plays it (TutorialFlow does the first time).
public class GoalReveal : MonoBehaviour
{
    public static GoalReveal Instance { get; private set; }
    public static bool Playing => Instance != null && Instance.playing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    public Transform target;
    [Tooltip("A CinemachineCamera with no Body / Aim, inactive in the scene, priority above the follow camera")]
    public CinemachineCamera goalCamera;
    [Tooltip("The gameplay HUD canvas (faded out while the camera is away)")]
    public Canvas hudCanvas;
    [TextArea] public string caption = "THE DIAMOND IS HERE";
    public Color captionColor = new Color(0.55f, 0.9f, 1f);
    public float travel = 1.3f;
    public float hold = 1.3f;
    public float back = 1.0f;
    [Tooltip("Lit circle around the diamond while the camera looks at it (m)")]
    public float sight = 6f;
    [Tooltip("After the first time, a circle this big around the diamond stays lit (m). 0 = none")]
    public float keepLitRadius = 3.5f;

    bool playing, keepGoal;
    CinemachineBrain brain;
    CinemachineBlendDefinition blendWas;
    CanvasGroup hud;
    GameObject eye;
    FogRevealer kept;

    void Awake() { Instance = this; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (playing) End();
    }

    public static Coroutine Play()
    {
        if (Instance == null || Instance.playing || !Instance.isActiveAndEnabled) return null;
        return Instance.StartCoroutine(Instance.Run(Instance.target, Instance.caption, Instance.sight, null, true));
    }

    /// The same camera shot for another place (the base): flies there, runs `atTarget` while it holds (e.g. the base
    /// lighting up), flies back. sight = lit circle while looking (0 = none).
    public static Coroutine PlayAt(Transform where, string text, float sightRadius, System.Func<IEnumerator> atTarget = null)
    {
        if (Instance == null || Instance.playing || !Instance.isActiveAndEnabled || where == null) return null;
        return Instance.StartCoroutine(Instance.Run(where, text, sightRadius, atTarget, false));
    }

    IEnumerator Run(Transform target, string caption, float sight, System.Func<IEnumerator> atTarget, bool isGoal)
    {
        var cam = Camera.main;
        brain = cam != null ? cam.GetComponent<CinemachineBrain>() : null;
        var player = FindFirstObjectByType<JoystickPlayerController>();
        if (brain == null || target == null || goalCamera == null || player == null) yield break;
        playing = true;
        UIState.Cinematic = true;   // no input, popups and the tutorial hand hide
        blendWas = brain.DefaultBlend;
        hud = hudCanvas != null ? hudCanvas.GetComponent<CanvasGroup>() : null;

        // the same view as the follow camera, moved over to the diamond
        Vector3 offset = cam.transform.position - player.transform.position;
        Vector3 look = target.position;
        look.y = GroundUtil.Height(look, look.y);
        goalCamera.transform.SetPositionAndRotation(look + offset, cam.transform.rotation);
        var lens = goalCamera.Lens;
        lens.FieldOfView = cam.fieldOfView;
        goalCamera.Lens = lens;

        if (sight > 0f)
        {
            eye = new GameObject("Goal Reveal Sight");
            eye.transform.position = target.position;
            eye.AddComponent<FogRevealer>().radius = sight;
        }
        keepGoal = isGoal;

        CinematicOverlay.Bars(true, 0.35f);
        if (!string.IsNullOrEmpty(caption)) CinematicOverlay.Caption(caption, captionColor, travel + hold);
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, travel);
        goalCamera.gameObject.SetActive(true);
        for (float t = 0f; t < travel; t += Time.deltaTime)
        {
            if (hud != null) hud.alpha = 1f - Mathf.Clamp01(t / 0.3f);
            yield return null;
        }
        if (hud != null) hud.alpha = 0f;
        float held = 0f;
        if (atTarget != null)
        {
            var e = atTarget();
            while (e != null && e.MoveNext()) { held += Time.deltaTime; yield return e.Current; }
        }
        for (float t = held; t < hold; t += Time.deltaTime) yield return null;

        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, back);
        goalCamera.gameObject.SetActive(false);
        CinematicOverlay.Bars(false, back * 0.8f);
        for (float t = 0f; t < back; t += Time.deltaTime)
        {
            if (hud != null) hud.alpha = Mathf.Clamp01((t / back - 0.6f) / 0.4f);
            yield return null;
        }
        End();
    }

    void End()
    {
        playing = false;
        if (brain != null) brain.DefaultBlend = blendWas;
        if (goalCamera != null) goalCamera.gameObject.SetActive(false);
        if (hud != null) hud.alpha = 1f;
        if (eye != null) Destroy(eye);
        CinematicOverlay.Bars(false, 0.3f);
        UIState.Cinematic = false;
        if (keepGoal && keepLitRadius > 0f && kept == null && target != null)
        {
            kept = target.gameObject.AddComponent<FogRevealer>();
            kept.radius = keepLitRadius;
        }
    }
}
