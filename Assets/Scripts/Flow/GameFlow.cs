using UnityEngine;
using UnityEngine.SceneManagement;

/// Order of the scenes and the hand-off between them.
///
///   Intro          space cinematic, no controls (IntroCinematic)
///     | white flash, scene load
///   GamePlay_Flow_LevelDesign  crash arrival (CrashArrival), then the player has control
///
/// There is no save system yet, so every launch is a new game and starts with the intro (SKIP is on screen).
/// With saves, "continue" would load the game scene directly and skip both cinematic parts.
public static class GameFlow
{
    public const string IntroScene = "Intro";
    /// The level the intro opens. It has to be ticked in the Build Settings (Tools > AutoMars > Flow > Set Build Scenes).
    public const string GameScene = "GamePlay_Flow_LevelDesign";

    /// Set by the intro right before it loads the game scene: the game scene starts with its crash arrival.
    public static bool ArrivingFromIntro;

    /// The player skipped the intro: the arrival plays shorter (no slow fade from white).
    public static bool IntroSkipped;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { ArrivingFromIntro = false; IntroSkipped = false; }

    public static void LoadGameFromIntro(bool skipped)
    {
        ArrivingFromIntro = true;
        IntroSkipped = skipped;
        SceneManager.LoadScene(GameScene);
    }

    public static void RestartIntro()
    {
        ArrivingFromIntro = false;
        SceneManager.LoadScene(IntroScene);
    }
}
