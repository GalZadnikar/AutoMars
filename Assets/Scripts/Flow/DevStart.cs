using UnityEngine;

/// Testing switches for pressing Play (Editor + development builds only; release builds always play normally).
/// Stored per machine in PlayerPrefs, so they are never committed and never ship.
///
///   Skip Tutorial On Play: no crash intro, no tutorial. The game starts in the state the tutorial leaves behind:
///   player next to the base with the shovel, pump broken (on the base pipe), brick maker built, base upgraded once.
///
/// Toggle it from the menu  AutoMars > Skip Tutorial On Play  or in game: DEBUG > TUTORIAL.
public static class DevStart
{
    const string KeySkipTutorial = "AutoMars.Dev.SkipTutorial";

    static bool Allowed => Application.isEditor || Debug.isDebugBuild;

    public static bool SkipTutorial
    {
        get => Allowed && PlayerPrefs.GetInt(KeySkipTutorial, 0) == 1;
        set { PlayerPrefs.SetInt(KeySkipTutorial, value ? 1 : 0); PlayerPrefs.Save(); }
    }
}
