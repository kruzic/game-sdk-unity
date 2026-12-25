#if UNITY_6000_0_OR_NEWER
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace Kruzic.GameSDK.Editor
{
    /// <summary>
    /// Pravi Unity build profil sa podešavanjima za Kružić i postavlja ga kao aktivan.
    /// Podešavanja ostaju u profilu, pa se ostali buildovi igre ne menjaju.
    /// Batch mode: -executeMethod Kruzic.GameSDK.Editor.KruzicBuildProfile.Apply
    /// </summary>
    public static class KruzicBuildProfile
    {
        public const string ProfilePath = "Assets/Settings/Build Profiles/Kruzic.asset";

        [MenuItem("Kruzic/Build profil za Kružić")]
        static void ApplyFromMenu()
        {
            if (EditorUtility.DisplayDialog("Build profil za Kružić",
                "Projekat prelazi na Web i profil „Kruzic“. Unity će ponovo uvesti teksture, što u velikom projektu može da potraje.",
                "Nastavite", "Otkažite"))
                Apply();
        }

        public static void Apply()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                throw new InvalidOperationException("[Kruzic SDK] Dodajte modul Web Build Support u Unity Hub-u, pa probajte ponovo.");

            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(ProfilePath);
            if (!profile) profile = Create();

            // While the profile is active, PlayerSettings reads and writes the profile's own copy.
            BuildProfile.SetActiveBuildProfile(profile);
            if (BuildProfile.GetActiveBuildProfile() != profile)
                throw new InvalidOperationException("[Kruzic SDK] Unity nije prešao na profil „Kruzic“. Podešavanja nisu promenjena.");

            var web = NamedBuildTarget.WebGL;
            PlayerSettings.runInBackground = true;
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetIl2CppCodeGeneration(web, Il2CppCodeGeneration.OptimizeSize);
            // Gzip and stable file names keep small updates possible. The fallback lets the app run the files from disk.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            // Not None: with None any throw stops the game, even inside try/catch, which this SDK uses.
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.wasm2023 = true;
            // Threads need cross-origin isolation headers, which Kružić doesn't send.
            PlayerSettings.WebGL.threadsSupport = false;

            // These two live in the profile's Web section, not in PlayerSettings.
            var profileObject = new SerializedObject(profile);
            // Phones have no DXT. Desktops without ASTC unpack it in memory, which they have more of.
            Set(profileObject, "m_PlatformBuildProfile.m_WebGLTextureSubtarget", (int)WebGLTextureSubtarget.ASTC);
            profileObject.ApplyModifiedPropertiesWithoutUndo();
            SetCodeOptimization("DiskSizeLTO");

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Selection.activeObject = profile;
            Debug.Log("[Kruzic SDK] Profil „Kruzic“ je aktivan: " + ProfilePath);
        }

        // Unity has a public way to create a profile only from 6000.5, and to give it its own
        // Player settings only from 7000.0. These internal methods are the same in 6000.0-7000.0.
        static BuildProfile Create()
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var create = typeof(BuildProfile).GetMethod("CreateInstance", any, null,
                new[] { typeof(BuildTarget), typeof(StandaloneBuildSubtarget) }, null);
            var addPlayerSettings = typeof(BuildProfile).GetMethod("CreatePlayerSettingsFromGlobal", any, null, Type.EmptyTypes, null);
            if (create == null || addPlayerSettings == null)
                throw new NotSupportedException("[Kruzic SDK] Ova verzija Unity-ja ne dozvoljava pravljenje profila iz koda. Podesite ga ručno: https://github.com/kruzic/game-sdk-unity#webgl-build-settings");

            var profile = (BuildProfile)create.Invoke(null, new object[] { BuildTarget.WebGL, StandaloneBuildSubtarget.Default });
            Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
            AssetDatabase.CreateAsset(profile, ProfilePath);
            addPlayerSettings.Invoke(profile, null);
            return profile;
        }

        static void Set(SerializedObject target, string path, int value)
        {
            var property = target.FindProperty(path);
            if (property == null) throw new NotSupportedException("[Kruzic SDK] Nepoznato podešavanje: " + path);
            property.intValue = value;
        }

        // In the Web module's own assembly, so a direct reference wouldn't compile without the module.
        static void SetCodeOptimization(string value)
        {
            var property = Type.GetType("UnityEditor.WebGL.UserBuildSettings, UnityEditor.WebGL.Extensions")?.GetProperty("codeOptimization");
            if (property == null) throw new NotSupportedException("[Kruzic SDK] Nepoznato podešavanje: codeOptimization");
            property.SetValue(null, Enum.Parse(property.PropertyType, value));
        }
    }
}
#endif
