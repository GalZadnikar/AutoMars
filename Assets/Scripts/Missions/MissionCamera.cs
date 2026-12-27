using System;
using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// A short camera trip for a mission moment (the rock blowing up): the view slides over to a place, something
/// happens there, and it slides back. Black bars, no input, the HUD fades out meanwhile.
/// It makes its own camera, so a scene needs nothing set up:
///   yield return MissionCamera.Show(rock.position, 0.9f, 0.8f, Blast);
public static class MissionCamera
{
    public static bool Playing { get; private set; }

    static GameObject camObject;
    static CinemachineBrain brain;
    static CinemachineBlendDefinition blendWas;
    static CanvasGroup hud;
    static GameObject eye;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Playing = false; camObject = null; brain = null; hud = null; eye = null; }

    /// lookAt = the point that takes the player's place in the picture. closer: 1 = the usual distance, 0.8 = nearer.
    /// atTarget runs while the camera is there (it can take as long as it likes).
    /// sight: a circle this big round the place is lit while the camera looks at it (m), so nothing important happens in the dark.
    public static IEnumerator Show(Vector3 lookAt, float travel, float back, Func<IEnumerator> atTarget, string caption = null, Color? captionColor = null, float closer = 1f, float sight = 9f)
    {
        var cam = Camera.main;
        brain = cam != null ? cam.GetComponent<CinemachineBrain>() : null;
        var player = UnityEngine.Object.FindFirstObjectByType<JoystickPlayerController>();
        if (Playing || brain == null || player == null)
        {
            // no camera to move: the thing still happens
            if (atTarget != null) yield return Run(atTarget());
            yield break;
        }
        Playing = true;
        UIState.Cinematic = true;
        blendWas = brain.DefaultBlend;

        Vector3 offset = (cam.transform.position - player.transform.position) * closer;
        lookAt.y = GroundUtil.Height(lookAt, lookAt.y);
        camObject = new GameObject("Mission Camera");
        camObject.SetActive(false);
        camObject.transform.SetPositionAndRotation(lookAt + offset, cam.transform.rotation);
        var vcam = camObject.AddComponent<CinemachineCamera>();
        vcam.Lens = LensSettings.FromCamera(cam);
        var prio = vcam.Priority;
        prio.Value = 60;
        vcam.Priority = prio;
        // camera kicks reach this camera too (the same listener CameraShake puts on the others)
        var l = camObject.AddComponent<CinemachineImpulseListener>();
        l.ApplyAfter = CinemachineCore.Stage.Noise;
        l.ChannelMask = 1;
        l.Gain = 1f;
        l.Use2DDistance = false;
        l.UseCameraSpace = true;
        l.ReactionSettings = new CinemachineImpulseListener.ImpulseReaction { AmplitudeGain = 0f, FrequencyGain = 1f, Duration = 0.5f };

        if (sight > 0f)
        {
            eye = new GameObject("Mission Camera Sight");
            eye.transform.position = lookAt;
            eye.AddComponent<FogRevealer>().radius = sight;
        }

        var ui = GameObject.Find("MobileUI");
        if (ui != null)
        {
            hud = ui.GetComponent<CanvasGroup>();
            if (hud == null) hud = ui.AddComponent<CanvasGroup>();
        }

        CinematicOverlay.Bars(true, 0.3f);
        if (!string.IsNullOrEmpty(caption)) CinematicOverlay.Caption(caption, captionColor ?? Color.white, travel + 1.2f);
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, travel);
        camObject.SetActive(true);
        for (float t = 0f; t < travel; t += Time.deltaTime)
        {
            if (hud != null) hud.alpha = 1f - Mathf.Clamp01(t / 0.3f);
            yield return null;
        }
        if (hud != null) hud.alpha = 0f;

        if (atTarget != null) yield return Run(atTarget());

        if (!Playing) yield break;   // stopped from outside meanwhile
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, back);
        if (camObject != null) camObject.SetActive(false);
        CinematicOverlay.Bars(false, back * 0.8f);
        for (float t = 0f; t < back; t += Time.deltaTime)
        {
            if (hud != null) hud.alpha = Mathf.Clamp01((t / back - 0.5f) / 0.5f);
            yield return null;
        }
        End();
    }

    static IEnumerator Run(IEnumerator e)
    {
        while (e != null && e.MoveNext()) yield return e.Current;
    }

    /// Puts everything back at once (the object that started the shot was switched off).
    public static void End()
    {
        if (!Playing) return;
        Playing = false;
        if (brain != null) brain.DefaultBlend = blendWas;
        if (camObject != null) UnityEngine.Object.Destroy(camObject);
        camObject = null;
        if (eye != null) UnityEngine.Object.Destroy(eye);
        eye = null;
        if (hud != null) hud.alpha = 1f;
        CinematicOverlay.Bars(false, 0.3f);
        UIState.Cinematic = false;
    }
}
