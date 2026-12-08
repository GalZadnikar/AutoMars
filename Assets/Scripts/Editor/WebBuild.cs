using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// Tools > AutoMars > Build: the web (WebGL, 16:9) build.
///
///   Builds/WebGL/                          normal WebGL build (index.html + Build/ + TemplateData/), for hosting
///   Builds/WebGL-SingleFile/AutoMars.html  the same build packed into one file that opens by double-click
///
/// The page (Assets/WebGLTemplates/AutoMars) shows the game 16:9, as big as the window allows; in a tall window
/// (phone held upright) it fills the window and the UI goes to its portrait layout by itself (ScreenLayout).
/// After the build the editor goes back to the platform it was on.
public static class WebBuild
{
    public const string Title = "AutoMars";
    public const string OutDir = "Builds/WebGL";
    public const string SingleFile = "Builds/WebGL-SingleFile/AutoMars.html";
    public const string ResultFile = "Logs/webgl_build_result.txt";
    const string Template = "PROJECT:AutoMars";

    [MenuItem("Tools/AutoMars/Build/WebGL 16x9 (build + single-file HTML)", false, 0)]
    public static void BuildFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[WebBuild] Stop Play mode first."); return; }
        if (Build(true)) EditorUtility.RevealInFinder(OutDir + "/index.html");
    }

    [MenuItem("Tools/AutoMars/Build/WebGL: Pack Single File Again", false, 1)]
    public static void PackFromMenu()
    {
        try { Debug.Log("[WebBuild] " + Pack()); EditorUtility.RevealInFinder(SingleFile); }
        catch (Exception e) { Debug.LogError("[WebBuild] Single file failed: " + e.Message); }
    }

    [MenuItem("Tools/AutoMars/Build/Game View: Web 16x9 (1920x1080)", false, 20)]
    public static void GameViewWeb() => SetGameView(1920, 1080);

    [MenuItem("Tools/AutoMars/Build/Game View: Phone (1080x1920)", false, 21)]
    public static void GameViewPhone() => SetGameView(1080, 1920);

    /// Builds the enabled Build Settings scenes for WebGL, then packs the single file. Returns true on success.
    public static bool Build(bool restoreTarget)
    {
        var originalTarget = EditorUserBuildSettings.activeBuildTarget;
        var originalGroup = BuildPipeline.GetBuildTargetGroup(originalTarget);
        Directory.CreateDirectory("Logs");
        File.WriteAllText(ResultFile, "RUNNING " + DateTime.Now.ToString("s"));

        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        string result;
        bool ok = false;
        try
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;   // works on any host without server settings, and from a single file
            PlayerSettings.WebGL.template = Template;
            PlayerSettings.defaultWebScreenWidth = 1920;
            PlayerSettings.defaultWebScreenHeight = 1080;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutDir,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            });
            var s = report.summary;
            ok = s.result == BuildResult.Succeeded;
            result = (ok ? "OK" : "FAILED " + s.result) + " | " + (s.totalSize / (1024f * 1024f)).ToString("0.0") + " MB | "
                     + s.totalTime.TotalMinutes.ToString("0.0") + " min | errors " + s.totalErrors;
            if (ok) result += " | " + Pack();
        }
        catch (Exception e) { ok = false; result = "FAILED exception: " + e.Message; }

        File.WriteAllText(ResultFile, result + " | " + DateTime.Now.ToString("s"));
        if (ok) Debug.Log("[WebBuild] " + result); else Debug.LogError("[WebBuild] " + result);

        if (restoreTarget && originalTarget != BuildTarget.WebGL && EditorUserBuildSettings.activeBuildTarget != originalTarget)
            EditorUserBuildSettings.SwitchActiveBuildTargetAsync(originalGroup, originalTarget);
        return ok;
    }

    // ───────── single file ─────────

    /// Packs Builds/WebGL into one HTML file (loader inline, data / framework / wasm as base64).
    public static string Pack()
    {
        string build = Path.Combine(OutDir, "Build");
        string loader = File.ReadAllText(Find(build, @"\.loader\.js$"), Encoding.UTF8);
        string data = Find(build, @"\.data(\.unityweb|\.br|\.gz)?$");
        string framework = Find(build, @"\.framework\.js(\.unityweb|\.br|\.gz)?$");
        string code = Find(build, @"\.wasm(\.unityweb|\.br|\.gz)?$");
        string css = File.ReadAllText(Path.Combine(OutDir, "TemplateData/style.css"), Encoding.UTF8);

        var sb = new StringBuilder(64 * 1024 * 1024);
        sb.Append("<!DOCTYPE html>\n<html lang=\"en-us\">\n<head>\n<meta charset=\"utf-8\">\n");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, height=device-height, initial-scale=1.0, user-scalable=no, shrink-to-fit=yes\">\n");
        sb.Append("<title>").Append(Title).Append("</title>\n<style>\n").Append(css).Append("\n</style>\n</head>\n<body>\n");
        sb.Append("<div id=\"unity-container\">\n  <canvas id=\"unity-canvas\" tabindex=\"-1\"></canvas>\n");
        sb.Append("  <div id=\"unity-loading-bar\"><div id=\"unity-logo\"></div><div id=\"unity-progress-bar-empty\"><div id=\"unity-progress-bar-full\"></div></div></div>\n");
        sb.Append("  <div id=\"unity-warning\"> </div>\n</div>\n");
        sb.Append("<script>\n").Append(loader).Append("\n</script>\n");
        AppendBlob(sb, "ud-data", data);
        AppendBlob(sb, "ud-framework", framework);
        AppendBlob(sb, "ud-code", code);
        sb.Append(BootScript.Replace("@@TITLE@@", Title).Replace("@@COMPANY@@", PlayerSettings.companyName).Replace("@@VERSION@@", PlayerSettings.bundleVersion));
        sb.Append("</body>\n</html>\n");

        Directory.CreateDirectory(Path.GetDirectoryName(SingleFile));
        File.WriteAllText(SingleFile, sb.ToString(), new UTF8Encoding(false));
        return "single file " + (new FileInfo(SingleFile).Length / (1024f * 1024f)).ToString("0.0") + " MB";
    }

    static void AppendBlob(StringBuilder sb, string id, string path)
    {
        sb.Append("<script id=\"").Append(id).Append("\" type=\"application/octet-stream\">");
        sb.Append(Convert.ToBase64String(File.ReadAllBytes(path)));
        sb.Append("</script>\n");
    }

    static string Find(string dir, string pattern)
    {
        var hits = Directory.GetFiles(dir).Where(f => Regex.IsMatch(Path.GetFileName(f), pattern)).ToArray();
        if (hits.Length != 1) throw new Exception("expected one file matching " + pattern + " in " + dir + ", found " + hits.Length + " (build first)");
        return hits[0];
    }

    const string BootScript = @"<script>
(function () {
  var canvas = document.querySelector('#unity-canvas');
  function unityShowBanner(msg, type) {
    var b = document.querySelector('#unity-warning');
    function vis() { b.style.display = b.children.length ? 'block' : 'none'; }
    var div = document.createElement('div'); div.innerHTML = msg; b.appendChild(div);
    if (type == 'error') div.style = 'background: red; padding: 10px;';
    else { if (type == 'warning') div.style = 'background: yellow; padding: 10px;'; setTimeout(function () { b.removeChild(div); vis(); }, 5000); }
    vis();
  }
  function blobUrl(id, type) {
    var s = document.getElementById(id).textContent.trim();
    return fetch('data:' + type + ';base64,' + s).then(function (r) { return r.blob(); })
      .then(function (b) { document.getElementById(id).textContent = ''; return URL.createObjectURL(b); });
  }
  document.querySelector('#unity-loading-bar').style.display = 'block';
  Promise.all([
    blobUrl('ud-data', 'application/octet-stream'),
    blobUrl('ud-framework', 'application/javascript'),
    blobUrl('ud-code', 'application/wasm')
  ]).then(function (u) {
    var config = {
      arguments: [],
      dataUrl: u[0], frameworkUrl: u[1], codeUrl: u[2],
      streamingAssetsUrl: 'StreamingAssets',
      companyName: '@@COMPANY@@', productName: '@@TITLE@@', productVersion: '@@VERSION@@',
      showBanner: unityShowBanner,
      cacheControl: function () { return 'no-store'; }
    };
    return createUnityInstance(canvas, config, function (p) {
      document.querySelector('#unity-progress-bar-full').style.width = 100 * p + '%';
    });
  }).then(function (unityInstance) {
    window.unityInstance = unityInstance;
    document.querySelector('#unity-loading-bar').style.display = 'none';
  }).catch(function (message) { unityShowBanner(String(message), 'error'); console.error(message); });
})();
</script>
";

    // ───────── Game view size (for checking both layouts in the Editor) ─────────

    static void SetGameView(int width, int height)
    {
        try
        {
            var asm = typeof(Editor).Assembly;
            var sizesType = asm.GetType("UnityEditor.GameViewSizes");
            var instance = sizesType.BaseType.GetProperty("instance").GetValue(null, null);
            int groupType = (int)instance.GetType().GetProperty("currentGroupType").GetValue(instance, null);
            var group = instance.GetType().GetMethod("GetGroup").Invoke(instance, new object[] { groupType });
            var texts = (string[])group.GetType().GetMethod("GetDisplayTexts").Invoke(group, null);
            string wanted = width + "x" + height;
            int index = Array.FindIndex(texts, t => t.Contains(wanted));
            if (index < 0)
            {
                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                var kind = Enum.Parse(asm.GetType("UnityEditor.GameViewSizeType"), "FixedResolution");
                var size = Activator.CreateInstance(sizeType, kind, width, height, width > height ? "Web 16:9" : "Phone");
                group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
                index = texts.Length;
            }
            var view = EditorWindow.GetWindow(asm.GetType("UnityEditor.GameView"), false, null, false);
            view.GetType().GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(view, index, null);
            view.Repaint();
        }
        catch (Exception e) { Debug.LogWarning("[WebBuild] Could not set the Game view size: " + e.Message); }
    }
}
