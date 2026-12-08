using System.IO;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

/// Tools > AutoMars > Build > Record Web Preview: plays the game from the Intro scene in a 1920x1080 Game view and
/// records it to Recordings/AutoMars_Preview.mp4 (intro, crash arrival, then a few seconds of walking, driven by
/// fake key presses). Stops Play mode by itself. The open scene is not changed.
///
/// Tools > AutoMars > Build > Record Gameplay Preview: no intro and no tutorial (DevStart.SkipTutorial for this run only).
/// About 10 s to Recordings/AutoMars_Gameplay.mp4: the player digs into the DIG SHOP sand cover, two spiders come in,
/// he shoots them. The DEBUG button and the camera slider are hidden for the recording.
[InitializeOnLoad]
public static class PreviewRecorder
{
    const string SessionKey = "AutoMars.PreviewRecorder.Active";
    public const string OutputFile = "Recordings/AutoMars_Preview";
    const float PlayAfterControl = 9f;    // seconds recorded after the player gets control
    const float MaxTotal = 45f;           // safety stop

    static RecorderController controller;
    const string ModeKey = "AutoMars.PreviewRecorder.Gameplay";
    const string SkipBeforeKey = "AutoMars.PreviewRecorder.SkipBefore";
    public const string GameplayFile = "Recordings/AutoMars_Gameplay";
    const float GameplayLength = 10.6f;

    static bool gameplay, placed, spawned;
    static float placedAt, recordAt;
    static double startedAt, controlAt;
    static InputSettings.EditorInputBehaviorInPlayMode inputBefore;

    static PreviewRecorder()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    [MenuItem("Tools/AutoMars/Build/Record Web Preview (1920x1080 mp4)", false, 40)]
    public static void Record()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Preview] Stop Play mode first."); return; }
        var intro = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Intro.unity");
        if (intro == null) { Debug.LogError("[Preview] Assets/Scenes/Intro.unity not found."); return; }
        WebBuild.GameViewWeb();
        SessionState.SetBool(SessionKey, true);
        EditorSceneManager.playModeStartScene = intro;
        EditorApplication.isPlaying = true;
    }

    [MenuItem("Tools/AutoMars/Build/Record Gameplay Preview (10 s, digging + shooting)", false, 41)]
    public static void RecordGameplay()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Preview] Stop Play mode first."); return; }
        var game = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/" + GameFlow.GameScene + ".unity");
        if (game == null) { Debug.LogError("[Preview] Game scene not found."); return; }
        WebBuild.GameViewWeb();
        SessionState.SetBool(SessionKey, true);
        SessionState.SetBool(ModeKey, true);
        SessionState.SetBool(SkipBeforeKey, DevStart.SkipTutorial);
        DevStart.SkipTutorial = true;
        if (SceneManager.GetActiveScene().name != GameFlow.GameScene) EditorSceneManager.playModeStartScene = game;
        EditorApplication.isPlaying = true;
    }

    static void OnPlayMode(PlayModeStateChange change)
    {
        if (!SessionState.GetBool(SessionKey, false)) return;
        if (change == PlayModeStateChange.EnteredPlayMode) Begin();
        else if (change == PlayModeStateChange.EnteredEditMode)
        {
            bool wasGameplay = SessionState.GetBool(ModeKey, false);
            SessionState.SetBool(SessionKey, false);
            SessionState.SetBool(ModeKey, false);
            if (wasGameplay) DevStart.SkipTutorial = SessionState.GetBool(SkipBeforeKey, false);
            EditorSceneManager.playModeStartScene = null;
            Debug.Log("[Preview] Saved " + (wasGameplay ? GameplayFile : OutputFile) + ".mp4");
        }
    }

    static void Begin()
    {
        var gameView = EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.GameView"), false, null, true);
        if (gameView != null) gameView.Focus();
        // the fake key presses must reach the game even when the Game view loses focus
        inputBefore = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

        gameplay = SessionState.GetBool(ModeKey, false);
        placed = spawned = false;
        recordAt = -1f;
        startedAt = EditorApplication.timeSinceStartup;
        controlAt = -1;
        if (!gameplay) StartRecorder(OutputFile);   // gameplay: the recorder starts once the player stands at the sand
        EditorApplication.update += Tick;
    }

    static void StartRecorder(string file)
    {
        Directory.CreateDirectory("Recordings");
        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "AutoMars Preview";
        movie.Enabled = true;
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High,
        };
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        movie.CaptureAudio = true;
        movie.OutputFile = file;
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToManual();
        settings.FrameRate = 30f;
        RecorderOptions.VerboseMode = false;

        controller = new RecorderController(settings);
        controller.PrepareRecording();
        controller.StartRecording();
    }

    static void Stop()
    {
        EditorApplication.update -= Tick;
        Press();
        if (controller != null && controller.IsRecording()) controller.StopRecording();
        controller = null;
        InputSystem.settings.editorInputBehaviorInPlayMode = inputBefore;
        EditorApplication.isPlaying = false;
    }

    // Digging, then shooting. Times are game time from the first recorded frame.
    static void TickGameplay()
    {
        if (EditorApplication.timeSinceStartup - startedAt > MaxTotal) { Stop(); return; }
        if (SceneManager.GetActiveScene().name != GameFlow.GameScene || UIState.Cinematic) return;
        var player = GameObject.FindWithTag("Player");
        if (player == null) return;

        if (!placed)
        {
            if (Time.timeSinceLevelLoad < 1.5f) return;
            // in front of the nearest free sand, so that W (camera forward, +Z) walks straight into it
            SandField field = null; float best = float.MaxValue;
            foreach (var f in SandField.All)
            {
                if (f == null || f.Locked || f.IsCleared) continue;
                float d = (f.transform.position - player.transform.position).sqrMagnitude;
                if (d < best) { best = d; field = f; }
            }
            if (field != null)
            {
                var pos = field.transform.position + new Vector3(0f, 0f, -field.size.y * 0.5f - 2.4f);
                pos.y = player.transform.position.y;
                var cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.transform.SetPositionAndRotation(pos, Quaternion.identity);
                if (cc != null) cc.enabled = true;
            }
            DebugMenu.HideOpenButton = true;
            foreach (var s in Object.FindObjectsByType<UnityEngine.UI.Slider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (s.name == "CameraDistanceSlider") s.gameObject.SetActive(false);
            var spot = DebugMenu.OpenButtonSpot; if (spot != null) spot.gameObject.SetActive(false);
            placed = true; placedAt = Time.time;
            return;
        }

        if (recordAt < 0f)
        {
            if (Time.time - placedAt < 1.6f) return;   // let the camera catch up with the new place
            StartRecorder(GameplayFile);
            recordAt = Time.time;
            return;
        }

        float t = Time.time - recordAt;
        // JoystickPlayerController.scriptedInput: the same as pushing the joystick (fake keys need Game view focus)
        var pc = player.GetComponent<JoystickPlayerController>();
        if (pc != null) pc.scriptedInput = t > 0.3f && t < 3.8f ? new Vector2(0f, 1f) : Vector2.zero;
        if (!spawned && t > 2.8f)
        {
            // on the open, lit ground behind him (he only shoots what the fog shows)
            spawned = true;
            EnemySpider.Spawn(player.transform.position + new Vector3(-5.5f, 0f, -4f));
            EnemySpider.Spawn(player.transform.position + new Vector3(6f, 0f, -1.5f));
        }
        if (t > GameplayLength) { if (pc != null) pc.scriptedInput = Vector2.zero; Stop(); }
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
        if (gameplay) { TickGameplay(); return; }
        double now = EditorApplication.timeSinceStartup;

        bool inGame = SceneManager.GetActiveScene().name == GameFlow.GameScene;
        if (controlAt < 0 && inGame && !UIState.Cinematic && now - startedAt > 3) controlAt = now;

        if (controlAt >= 0)
        {
            float t = (float)(now - controlAt);
            // a short walk: up to the ship, a pause, then around it
            if (t > 0.8f && t < 2.6f) Press(Key.W, Key.A);
            else if (t > 3.8f && t < 5.4f) Press(Key.D);
            else if (t > 5.4f && t < 7.4f) Press(Key.S, Key.D);
            else Press();
        }

        if ((controlAt >= 0 && now - controlAt > PlayAfterControl) || now - startedAt > MaxTotal)
            Stop();
    }

    static void Press(params Key[] keys)
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        InputSystem.QueueStateEvent(kb, new KeyboardState(keys));
    }
}
