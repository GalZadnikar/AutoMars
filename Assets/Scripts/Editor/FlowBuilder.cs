using System.Collections.Generic;
using TMPro;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Game flow builders (Tools > AutoMars > Flow):
///   Build Intro Scene      - (re)creates Assets/Scenes/Intro.unity: space, RedPlanet, SpaceshipM, Station, asteroid, IntroCinematic
///   Setup Crash Site       - in the open scene: CrashedShip on the SpaceshipM, ShipPanel (copy of the outpost popup),
///                            Arrival Camera and CrashArrival
///   Set Build Scenes       - Intro, the level it opens, the cave; scenes nobody can get to are unticked
/// All three are safe to re-run. Build Intro Scene overwrites the Intro scene (hand edits to it are lost);
/// Setup Crash Site keeps the ship where it is and replaces only the objects it made.
public static class FlowBuilder
{
    const string IntroPath = "Assets/Scenes/Intro.unity";
    const string GamePath = "Assets/Scenes/" + GameFlow.GameScene + ".unity";
    const string CavePath = "Assets/Scenes/Cave.unity";
    const string CSF = "Assets/CartoonSpaceForce/";
    const string ETFX = "Assets/Epic Toon FX/Prefabs/";
    const string FontPath = "Assets/UI/Packs/GUI Pro-FantasyRPG/ResourcesData/Fonts/Alata-Regular SDF.asset";
    const string FontMatPath = "Assets/UI/Mobile/HUD Text Outline.mat";
    const string CrystalIconPath = "Assets/UI/Packs/GUI Pro-FantasyRPG/ResourcesData/Sprites/Component/Icon_ItemIcons/Shadow/256/icon_gem_2_purple.png";

    static T Load<T>(string path) where T : Object
    {
        var a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a == null) Debug.LogWarning("[FlowBuilder] missing asset: " + path);
        return a;
    }

    static GameObject Fx(string rel) => Load<GameObject>(ETFX + rel + ".prefab");

    // ================================================================== INTRO

    [MenuItem("Tools/AutoMars/Flow/Build Intro Scene")]
    public static void BuildIntroScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildIntroSceneNoPrompt();
    }

    public static void BuildIntroSceneNoPrompt()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // camera
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 6000f;
        camGo.AddComponent<AudioListener>();
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;

        // light: the sun comes from the upper left, so the planet has a lit side and a dark side
        var sunGo = new GameObject("Sun Light");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.6f;
        sun.color = new Color(1f, 0.95f, 0.86f);
        sun.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(18f, 62f, 0f);
        sunGo.AddComponent<UniversalAdditionalLightData>();

        // post (same profile as the game: tonemapping, bloom, vignette)
        var volGo = new GameObject("Global Volume");
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = Load<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");

        // environment
        var sky = Load<Material>(CSF + "Materials/Misc/Skybox.mat");
        RenderSettings.skybox = sky;
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.28f, 0.3f, 0.42f);
        RenderSettings.ambientEquatorColor = new Color(0.18f, 0.16f, 0.24f);
        RenderSettings.ambientGroundColor = new Color(0.08f, 0.06f, 0.1f);
        RenderSettings.sun = sun;

        // planet (radius ~60)
        var planet = Instance(CSF + "Prefabs/RedPlanet.prefab", "RedPlanet");
        planet.transform.position = Vector3.zero;
        planet.transform.rotation = Quaternion.Euler(12f, 30f, -8f);
        planet.transform.localScale = Vector3.one * 44f;
        foreach (Transform c in planet.transform)
            if (c.name.Contains("Ring")) c.gameObject.SetActive(false);   // no ring on the way down
        foreach (var col in planet.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);

        // ship
        var ship = Instance(CSF + "Prefabs/SpaceshipM.prefab", "SpaceshipM");
        ship.transform.position = new Vector3(-25f, 30f, -300f);
        foreach (var col in ship.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);

        // station in the background of the first shot (placed by IntroCinematic at start)
        var station = Instance(CSF + "Prefabs/Station.prefab", "Station");
        station.transform.localScale = Vector3.one * 5f;
        station.transform.rotation = Quaternion.Euler(10f, 40f, 15f);
        station.transform.position = new Vector3(-40f, 20f, -370f);
        station.AddComponent<IntroSpin>().speed = new Vector3(0f, 0f, 4f);

        // asteroid (hidden until it flies in)
        var asteroid = Instance(CSF + "Prefabs/Asteroid01.prefab", "Asteroid");
        asteroid.transform.localScale = Vector3.one * 3f;
        foreach (var col in asteroid.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);

        // a few far rocks drifting by for depth
        var rocks = new GameObject("Far Asteroids");
        var rnd = new System.Random(7);
        for (int i = 0; i < 14; i++)
        {
            var r = Instance(CSF + "Prefabs/Asteroid0" + (1 + i % 3) + ".prefab", "Rock " + i);
            r.transform.SetParent(rocks.transform, true);
            float side = rnd.NextDouble() < 0.5 ? -1f : 1f;
            r.transform.position = new Vector3(side * (25f + (float)rnd.NextDouble() * 60f), -30f + (float)rnd.NextDouble() * 80f, -330f + (float)rnd.NextDouble() * 160f);
            r.transform.rotation = Random.rotationUniform;
            r.transform.localScale = Vector3.one * (1.5f + (float)rnd.NextDouble() * 4f);
            r.AddComponent<IntroSpin>().speed = new Vector3((float)rnd.NextDouble() * 30f, (float)rnd.NextDouble() * 30f, 0f);
            foreach (var col in r.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        }

        // director
        var dirGo = new GameObject("Intro");
        var intro = dirGo.AddComponent<IntroCinematic>();
        intro.cam = cam;
        intro.ship = ship.transform;
        intro.planet = planet.transform;
        intro.station = station.transform;
        intro.asteroid = asteroid.transform;
        intro.impactExplosion = Fx("Combat/Explosions/FireballSharpExplosion/ExplosionFireballSharpFire");
        intro.impactDebris = Fx("Combat/Explosions (Misc)/MetalExplosionBig");
        intro.impactSparks = Fx("Environment/Sparks/SparkRadialExplosionYellow");
        intro.smokeTrail = Fx("Environment/Smoke/Dark/SmokeDarkSoftTrail");
        intro.fireTrail = Fx("Environment/Fire/Trails/ToonFireTrail");
        intro.engineSparks = Fx("Environment/Sparks/SparkLoopYellow");
        intro.entryFire = Fx("Environment/Fire/Spiky/Big/SpikyFireBigAdditiveRed");
        intro.dustMaterial = Load<Material>("Assets/Epic Toon FX/Materials/Basics/circle_ADD.mat");
        intro.font = Load<TMP_FontAsset>(FontPath);
        intro.fontMaterial = Load<Material>(FontMatPath);

        // starting frame for the Scene / Game view
        cam.transform.position = ship.transform.position + new Vector3(9f, 2.6f, 6f);
        cam.transform.LookAt(ship.transform.position);

        EditorSceneManager.SaveScene(scene, IntroPath);
        Debug.Log("[FlowBuilder] Intro scene built: " + IntroPath);
    }

    static GameObject Instance(string prefabPath, string name)
    {
        var prefab = Load<GameObject>(prefabPath);
        var go = prefab != null ? (GameObject)PrefabUtility.InstantiatePrefab(prefab) : new GameObject();
        go.name = name;
        return go;
    }

    // ================================================================== CRASH SITE

    [MenuItem("Tools/AutoMars/Flow/Setup Crash Site (open scene)")]
    public static void SetupCrashSite()
    {
        var scene = SceneManager.GetActiveScene();

        // the ship: one with CrashedShip already, else the SpaceshipM in the scene
        var crashed = Object.FindFirstObjectByType<CrashedShip>(FindObjectsInactive.Include);
        GameObject shipGo = crashed != null ? crashed.gameObject : GameObject.Find("SpaceshipM");
        if (shipGo == null) { Debug.LogError("[FlowBuilder] No SpaceshipM in the scene. Place the wreck (SpaceshipM prefab) where it should lie, then run again."); return; }
        if (crashed == null) crashed = shipGo.AddComponent<CrashedShip>();
        crashed.smokeFX = Fx("Environment/Smoke/Dark/SmokeDarkSoft");
        crashed.sparksFX = Fx("Environment/Sparks/SparkLoopYellow");
        crashed.fireFX = Fx("Environment/Fire/Cartoon/Torch/ToonFireTorchRed");
        crashed.markerFont = Load<TMP_FontAsset>(FontPath);
        crashed.markerFontMaterial = Load<Material>(FontMatPath);
        var rev = shipGo.GetComponent<FogRevealer>();
        if (rev == null) rev = shipGo.AddComponent<FogRevealer>();
        rev.radius = 9f;
        EditorUtility.SetDirty(crashed);

        // player, cameras, HUD
        var pc = Object.FindFirstObjectByType<JoystickPlayerController>();
        var hudGo = GameObject.Find("UI Canvas");
        CinemachineCamera follow = null;
        foreach (var c in Object.FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.name == "Follow Camera") follow = c;

        // arrival camera (replaced on re-run)
        var oldCam = GameObject.Find("Arrival Camera");
        if (oldCam != null) Object.DestroyImmediate(oldCam);
        var camGo = new GameObject("Arrival Camera");
        var vcam = camGo.AddComponent<CinemachineCamera>();
        var pr = vcam.Priority; pr.Value = 50; pr.Enabled = true; vcam.Priority = pr;
        var lens = vcam.Lens;
        lens.FieldOfView = 52f;
        lens.NearClipPlane = 0.3f;
        lens.FarClipPlane = follow != null ? follow.Lens.FarClipPlane : 1000f;
        vcam.Lens = lens;
        camGo.transform.position = shipGo.transform.position + new Vector3(3f, 6.5f, -17f);   // = CrashArrival.cameraOffset
        camGo.transform.LookAt(shipGo.transform.position + Vector3.up * 3f);

        // director (re-made on re-run: its settings go back to the defaults in CrashArrival.cs)
        var oldArrival = Object.FindFirstObjectByType<CrashArrival>(FindObjectsInactive.Include);
        GameObject arrivalGo = oldArrival != null ? oldArrival.gameObject : new GameObject("Crash Arrival");
        if (oldArrival != null) Object.DestroyImmediate(oldArrival);
        var arrival = arrivalGo.AddComponent<CrashArrival>();
        arrival.ship = crashed;
        arrival.player = pc != null ? pc.transform : null;
        arrival.arrivalCamera = vcam;
        arrival.hudCanvas = hudGo != null ? hudGo.GetComponent<Canvas>() : null;
        arrival.fireTrail = Fx("Environment/Fire/Trails/ToonFireTrail");
        arrival.smokeTrail = Fx("Environment/Smoke/Dark/SmokeDarkSoftTrail");
        arrival.impactExplosion = Fx("Combat/Explosions/FireballSharpExplosion/ExplosionFireballSharpFire");
        arrival.impactDust = Fx("Environment/Smoke/Dark/SmokeExplosionDark");
        arrival.skidDust = Fx("Environment/Dust/DustDirtyPoofSoft");
        arrival.landDust = Fx("Environment/Dust/DustDirtyPoof");
        arrival.font = Load<TMP_FontAsset>(FontPath);
        arrival.fontMaterial = Load<Material>(FontMatPath);
        EditorUtility.SetDirty(arrival);

        BuildShipPanel();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[FlowBuilder] Crash site set up in " + scene.name + " (ship: " + shipGo.name + ")");
    }

    /// The ship popup is a copy of the outpost popup, so both look the same.
    static void BuildShipPanel()
    {
        var old = Object.FindFirstObjectByType<ShipPanel>(FindObjectsInactive.Include);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var src = Object.FindFirstObjectByType<OutpostPanel>(FindObjectsInactive.Include);
        if (src == null) { Debug.LogWarning("[FlowBuilder] No OutpostPanel to copy the ship popup from (run Outposts > Build Outposts first)."); return; }

        var copy = Object.Instantiate(src.gameObject, src.transform.parent);
        copy.name = "ShipPanel";
        copy.transform.SetSiblingIndex(src.transform.GetSiblingIndex() + 1);
        var srcPanel = copy.GetComponent<OutpostPanel>();
        var sp = copy.AddComponent<ShipPanel>();
        sp.panel = srcPanel.panel;
        sp.header = srcPanel.header;
        sp.titleText = srcPanel.titleText;
        sp.headlineText = srcPanel.headlineText;
        sp.levelText = srcPanel.levelText;
        sp.icon = srcPanel.icon;
        sp.lines = srcPanel.lines;
        sp.crystalChip = srcPanel.sandChip;
        sp.crystalText = srcPanel.sandText;
        sp.button = srcPanel.button;
        sp.buttonImage = srcPanel.buttonImage;
        sp.buttonLabel = srcPanel.buttonLabel;
        sp.canSprite = srcPanel.canSprite;
        sp.cantSprite = srcPanel.cantSprite;
        sp.crystalIcon = Load<Sprite>(CrystalIconPath);
        if (srcPanel.sandChip != null)
        {
            srcPanel.sandChip.name = "Crystal Cost";
            var ic = srcPanel.sandChip.transform.Find("Icon");
            if (ic != null) { sp.crystalChipIcon = ic.GetComponent<Image>(); if (sp.crystalChipIcon != null) sp.crystalChipIcon.sprite = sp.crystalIcon; }
        }
        if (srcPanel.stoneChip != null) Object.DestroyImmediate(srcPanel.stoneChip);
        if (srcPanel.header != null) srcPanel.header.color = sp.headerColor;
        if (srcPanel.titleText != null) srcPanel.titleText.text = "YOUR SHIP";
        Object.DestroyImmediate(srcPanel);
        if (sp.panel != null) sp.panel.gameObject.SetActive(false);
        EditorUtility.SetDirty(sp);
    }

    // ================================================================== BUILD SETTINGS

    [MenuItem("Tools/AutoMars/Flow/Set Build Scenes (Intro first)")]
    public static void SetBuildScenes()
    {
        var list = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(IntroPath, true),
            new EditorBuildSettingsScene(GamePath, true),
            new EditorBuildSettingsScene(CavePath, true),
        };
        // the others stay in the list, unticked: nothing leads to them, they would only make the build bigger
        foreach (var s in EditorBuildSettings.scenes)
            if (s.path != IntroPath && s.path != GamePath && s.path != CavePath)
                list.Add(new EditorBuildSettingsScene(s.path, false));
        EditorBuildSettings.scenes = list.ToArray();
        Debug.Log("[FlowBuilder] Build scenes: " + string.Join(", ", list.ConvertAll(s => s.path + (s.enabled ? "" : " (off)"))));
    }
}
