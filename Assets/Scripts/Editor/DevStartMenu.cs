using UnityEditor;

/// Top menu  AutoMars > Skip Tutorial On Play  (checkmark). See DevStart.
public static class DevStartMenu
{
    const string Path = "AutoMars/Skip Tutorial On Play";

    [MenuItem(Path, false, 0)]
    static void Toggle()
    {
        DevStart.SkipTutorial = !DevStart.SkipTutorial;
        UnityEngine.Debug.Log("[DevStart] Skip Tutorial On Play: " + (DevStart.SkipTutorial ? "ON (intro + tutorial skipped)" : "OFF (normal start)"));
    }

    [MenuItem(Path, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(Path, DevStart.SkipTutorial);
        return true;
    }
}
