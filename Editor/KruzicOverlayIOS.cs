#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace Kruzic.GameSDK.Editor
{
    /// <summary>Adds the overlay to the Xcode project: the game's id, the page and the Sign in with Apple capability.</summary>
    internal static class KruzicOverlayIOS
    {
        [PostProcessBuild(100)]
        static void Add(BuildTarget target, string path)
        {
            var gameId = KruzicOverlaySettings.Load().gameId;
            if (target != BuildTarget.iOS || string.IsNullOrEmpty(gameId)) return;

            var plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("KruzicGameId", gameId);
            plist.WriteToFile(plistPath);

            // Xcode copies the whole Data folder into the app
            var raw = Path.Combine(path, "Data", "Raw");
            Directory.CreateDirectory(raw);
            File.Copy(KruzicOverlaySettings.PackagePath("kruzic-overlay.html"), Path.Combine(raw, "kruzic-overlay.html"), true);

            var projectPath = PBXProject.GetPBXProjectPath(path);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            var app = project.GetUnityMainTargetGuid();
            // Another plugin or the game may have its own list of capabilities: add to that one
            var entitlements = project.GetBuildPropertyForAnyConfig(app, "CODE_SIGN_ENTITLEMENTS");
            if (string.IsNullOrEmpty(entitlements)) entitlements = "Kruzic.entitlements";
            var capabilities = new ProjectCapabilityManager(projectPath, entitlements, null, app);
            capabilities.AddSignInWithApple();
            capabilities.WriteToFile();
        }
    }
}
#endif
