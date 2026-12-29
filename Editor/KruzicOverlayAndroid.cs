#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace Kruzic.GameSDK.Editor
{
    /// <summary>Adds the overlay to the Gradle project: its Java, the page, Google's sign-in library and the way back from the browser.</summary>
    internal class KruzicOverlayAndroid : IPostGenerateGradleAndroidProject
    {
        const string Android = "http://schemas.android.com/apk/res/android";
        const string Libraries = @"
// Kruzic SDK
dependencies {
    implementation 'androidx.credentials:credentials:1.5.0'
    implementation 'androidx.credentials:credentials-play-services-auth:1.5.0'
    implementation 'com.google.android.libraries.identity.googleid:googleid:1.1.1'
}
";
        const string Keep = @"
# Kruzic SDK
-keep class rs.kruzic.overlay.** { *; }
-keep class com.google.android.libraries.identity.googleid.** { *; }
";

        public int callbackOrder => 100;

        /// <param name="path">unityLibrary</param>
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var gameId = KruzicOverlaySettings.Load().gameId;
            if (string.IsNullOrEmpty(gameId)) return;

            var main = Path.Combine(path, "src", "main");
            var java = Path.Combine(main, "java", "rs", "kruzic", "overlay");
            Directory.CreateDirectory(java);
            foreach (var file in Directory.GetFiles(KruzicOverlaySettings.PackagePath("Android/rs/kruzic/overlay"), "*.java"))
                File.Copy(file, Path.Combine(java, Path.GetFileName(file)), true);
            var assets = Path.Combine(main, "assets");
            Directory.CreateDirectory(assets);
            File.Copy(KruzicOverlaySettings.PackagePath("kruzic-overlay.html"), Path.Combine(assets, "kruzic-overlay.html"), true);

            AddOnce(Path.Combine(path, "build.gradle"), Libraries);
            AddOnce(Path.Combine(path, "proguard-unity.txt"), Keep);
            var properties = Path.Combine(path, "..", "gradle.properties");
            if (!File.Exists(properties) || !File.ReadAllText(properties).Contains("android.useAndroidX"))
                File.AppendAllText(properties, "\nandroid.useAndroidX=true\n");

            var manifest = Path.Combine(main, "AndroidManifest.xml");
            var xml = new XmlDocument();
            xml.Load(manifest);
            EditManifest(xml, gameId, UnityEngine.Application.identifier);
            xml.Save(manifest);
        }

        // Unity can build again into the same folder
        static void AddOnce(string file, string text)
        {
            var before = File.Exists(file) ? File.ReadAllText(file) : "";
            if (!before.Contains("Kruzic SDK")) File.WriteAllText(file, before + text);
        }

        internal static void EditManifest(XmlDocument xml, string gameId, string appId)
        {
            var root = xml.DocumentElement;
            foreach (var permission in new[] { "android.permission.INTERNET", "android.permission.ACCESS_NETWORK_STATE" })
                Child(xml, root, "uses-permission", permission);
            var app = root["application"] ?? (XmlElement)root.AppendChild(xml.CreateElement("application"));
            Child(xml, app, "meta-data", "rs.kruzic.GAME_ID").SetAttribute("value", Android, gameId);

            var activity = Child(xml, app, "activity", "rs.kruzic.overlay.SignInReturnActivity");
            activity.SetAttribute("exported", Android, "true");
            activity.SetAttribute("theme", Android, "@android:style/Theme.NoDisplay");
            activity.InnerXml = "";
            var filter = activity.AppendChild(xml.CreateElement("intent-filter"));
            Child(xml, filter, "action", "android.intent.action.VIEW");
            Child(xml, filter, "category", "android.intent.category.DEFAULT");
            Child(xml, filter, "category", "android.intent.category.BROWSABLE");
            var link = (XmlElement)filter.AppendChild(xml.CreateElement("data"));
            // Same rule as appScheme() on the platform: links allow no capitals or underscores there
            link.SetAttribute("scheme", Android, appId.ToLowerInvariant().Replace('_', '-'));
            link.SetAttribute("host", Android, "kruzic");
        }

        /// <summary>The child with this android:name, made if there is none.</summary>
        static XmlElement Child(XmlDocument xml, XmlNode parent, string tag, string name)
        {
            foreach (XmlNode node in parent.ChildNodes)
                if (node is XmlElement e && e.Name == tag && e.GetAttribute("name", Android) == name)
                    return e;
            var child = (XmlElement)parent.AppendChild(xml.CreateElement(tag));
            child.SetAttribute("name", Android, name);
            return child;
        }
    }
}
#endif
