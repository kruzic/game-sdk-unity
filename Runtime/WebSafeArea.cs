#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using UnityEngine;

// A game that never calls the SDK still gets this: without it Unity strips the unused assembly
[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Kruzic.GameSDK
{
    /// <summary>Makes Unity's own Screen.safeArea leave out the notch and bars on the web (Plugins/WebSafeArea.c).</summary>
    internal static class WebSafeArea
    {
        [DllImport("__Internal")]
        private static extern void KruzicHookSafeArea();

        // The earliest point: IL2CPP keeps whichever function the game's first Screen.safeArea finds
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            KruzicHookSafeArea();
        }
    }
}
#endif
