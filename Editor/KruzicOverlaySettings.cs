using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Kruzic.GameSDK.Editor
{
    /// <summary>
    /// Kružić u igri koja je posebna aplikacija na App Store-u ili Google Play-u: Project Settings, Kružić.
    /// Bez ID-ja igre iOS i Android buildovi ostaju kakvi jesu.
    /// </summary>
    [Serializable]
    public class KruzicOverlaySettings
    {
        const string Saved = "ProjectSettings/KruzicOverlay.json";

        /// <summary>ID igre sa kontrolne table na Kružiću.</summary>
        public string gameId = "";

        public static KruzicOverlaySettings Load()
        {
            var settings = new KruzicOverlaySettings();
            if (File.Exists(Saved)) JsonUtility.FromJsonOverwrite(File.ReadAllText(Saved), settings);
            return settings;
        }

        void Save()
        {
            File.WriteAllText(Saved, JsonUtility.ToJson(this, true) + "\n");
        }

        [SettingsProvider]
        static SettingsProvider Provider()
        {
            KruzicOverlaySettings settings = null;
            return new SettingsProvider("Project/Kružić", SettingsScope.Project)
            {
                activateHandler = (_, __) => settings = Load(),
                guiHandler = _ =>
                {
                    EditorGUILayout.HelpBox(
                        "Za igru koja izlazi kao posebna aplikacija na App Store-u ili Google Play-u: prijava, prijatelji, dostignuća i rang-liste rade preko igre. Web buildu za Kružić ovo ne treba.",
                        MessageType.Info);
                    EditorGUI.BeginChangeCheck();
                    settings.gameId = EditorGUILayout.TextField("ID igre", settings.gameId).Trim();
                    if (EditorGUI.EndChangeCheck()) settings.Save();
                },
                keywords = new[] { "Kruzic", "overlay" },
            };
        }

        /// <summary>A file or folder from Overlay~, which Unity doesn't import.</summary>
        internal static string PackagePath(string name)
        {
            var package = PackageInfo.FindForAssembly(typeof(KruzicOverlaySettings).Assembly);
            // Copied into Assets instead of installed as a package: next to this file
            var root = package != null ? package.resolvedPath : Path.GetDirectoryName(Path.GetDirectoryName(ThisFile()));
            var path = Path.Combine(root, "Overlay~", name);
            if (!File.Exists(path) && !Directory.Exists(path))
                throw new BuildFailedException("[Kruzic SDK] Paketu nedostaje " + path);
            return path;
        }

        static string ThisFile([System.Runtime.CompilerServices.CallerFilePath] string path = "")
        {
            return path;
        }
    }
}
