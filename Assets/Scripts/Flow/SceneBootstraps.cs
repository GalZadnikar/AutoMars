using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Several game systems set themselves up with [RuntimeInitializeOnLoadMethod(AfterSceneLoad)]: the HP bar,
/// the debug menu, the air supply, the ground leveling of hand-placed buildings... Unity calls those only once
/// per app start, for the first scene. Now that the Intro scene comes first, they would find nothing there and
/// never run for the game scene. This calls all of them again after every later scene load.
/// (Each of them checks for itself whether there is anything to do, so running them again is safe.)
public static class SceneBootstraps
{
    static int firstSceneHandle;
    static List<MethodInfo> methods;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        firstSceneHandle = SceneManager.GetActiveScene().handle;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single || scene.handle == firstSceneHandle) return;   // Unity already ran them for the first scene
        if (methods == null) Collect();
        foreach (var m in methods)
        {
            try { m.Invoke(null, null); }
            catch (System.Exception e) { Debug.LogException(e.InnerException ?? e); }
        }
    }

    static void Collect()
    {
        methods = new List<MethodInfo>();
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (var type in typeof(SceneBootstraps).Assembly.GetTypes())
        {
            if (type == typeof(SceneBootstraps)) continue;
            foreach (var m in type.GetMethods(flags))
            {
                if (m.GetParameters().Length != 0) continue;
                var a = m.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                if (a != null && a.loadType == RuntimeInitializeLoadType.AfterSceneLoad) methods.Add(m);
            }
        }
    }
}
