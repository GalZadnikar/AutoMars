using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// One UI design (portrait, 1080x1920) for both screen shapes.
///
///   Portrait (phones)       canvas scalers match WIDTH : canvas is 1080 wide, 1920 or more tall.
///   Landscape (WebGL 16:9)  canvas scalers match HEIGHT: canvas is 1920 tall and as wide as the screen
///                           (3413 at 16:9), so every HUD piece keeps its size relative to the screen height,
///                           corner-anchored pieces stay in their corners and the popups stay centred.
///
/// Runs by itself (no scene object needed) and follows the screen live, so resizing the browser window or
/// rotating a phone just works. Only scalers with a portrait reference resolution are touched.
/// Pieces that need a different place in landscape use LandscapeOverride.
public static class ScreenLayout
{
    public static bool IsLandscape { get; private set; }

    /// Fired when the screen changes between portrait and landscape (and once at start).
    public static event Action OnChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsLandscape = false; OnChanged = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        IsLandscape = Screen.width > Screen.height;
        var go = new GameObject("Screen Layout");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        go.AddComponent<Runner>();
    }

    public static void ApplyNow()
    {
        IsLandscape = Screen.width > Screen.height;
        float match = IsLandscape ? 1f : 0f;
        var scalers = UnityEngine.Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < scalers.Length; i++)
        {
            var s = scalers[i];
            if (s.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) continue;
            if (s.screenMatchMode != CanvasScaler.ScreenMatchMode.MatchWidthOrHeight) continue;
            if (s.referenceResolution.y <= s.referenceResolution.x) continue;   // landscape designs keep their own setting
            if (!Mathf.Approximately(s.matchWidthOrHeight, match)) s.matchWidthOrHeight = match;
        }
    }

    class Runner : MonoBehaviour
    {
        int w, h;
        float nextScan;

        void OnEnable() => SceneManager.sceneLoaded += OnScene;
        void OnDisable() => SceneManager.sceneLoaded -= OnScene;
        void OnScene(Scene s, LoadSceneMode m) => Refresh(false);
        void Start() => Refresh(true);

        void Update()
        {
            if (Screen.width != w || Screen.height != h) Refresh(false);
            else if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; ApplyNow(); }   // canvases made later
        }

        void Refresh(bool force)
        {
            bool was = IsLandscape;
            w = Screen.width; h = Screen.height;
            ApplyNow();
            nextScan = Time.unscaledTime + 1f;
            if (force || was != IsLandscape) { var e = OnChanged; if (e != null) e(); }
        }
    }
}
