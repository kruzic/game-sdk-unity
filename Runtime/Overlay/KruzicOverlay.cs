using System.Runtime.InteropServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Kruzic.GameSDK
{
    /// <summary>
    /// Kružić in a game that is its own app on the App Store or Google Play: carries the SDK's messages to
    /// the overlay page over the game (Plugins/iOS/KruzicOverlay.mm, Overlay~/Android) and its answers back.
    /// Does nothing in builds without a game id (Project Settings, Kružić).
    /// </summary>
    internal static class KruzicOverlay
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool KruzicOverlayStart(string receiver, string method);

        [DllImport("__Internal")]
        private static extern void KruzicOverlaySend(string message);
#elif UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaClass _java;

        private static bool KruzicOverlayStart(string receiver, string method)
        {
            try
            {
                // The build adds this class only to games with a game id
                _java = new AndroidJavaClass("rs.kruzic.overlay.KruzicUnity");
            }
            catch (AndroidJavaException)
            {
                return false;
            }
            _java.CallStatic("start", receiver, method);
            return true;
        }

        private static void KruzicOverlaySend(string message)
        {
            _java.CallStatic("send", message);
        }
#endif

#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        private static bool? _on;

        /// <summary>False when this build doesn't use the overlay.</summary>
        internal static bool On
        {
            get
            {
                if (_on == null)
                    _on = KruzicOverlayStart(KruzicSDK.Instance.gameObject.name, nameof(KruzicSDK.OnOverlayMessage));
                return _on.Value;
            }
        }

        // Also in a game that calls the SDK late: a signed-in player is greeted at launch
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartWithGame()
        {
            _ = On;
        }

        internal static bool Send(string type, int requestId, string payload)
        {
            if (!On) return false;
            KruzicOverlaySend(Message(type, requestId, payload));
            return true;
        }
#else
        internal static bool Send(string type, int requestId, string payload)
        {
            return false;
        }
#endif

        internal static string Message(string type, int requestId, string payload)
        {
            // The type stays first: the native part looks for GAME_READY there
            var message = new JObject { ["type"] = type, ["requestId"] = requestId };
            if (!string.IsNullOrEmpty(payload)) message["payload"] = new JRaw(payload);
            return message.ToString(Formatting.None);
        }

        /// <summary>
        /// From the page: the answer or event as KruzicSDK expects it, with data as JSON text (like Plugins/KruzicSDK.jslib).
        /// </summary>
        internal static void Receive(KruzicSDK sdk, string json)
        {
            var m = Read(json);
            if ((string)m["t"] == "restart")
            {
                sdk.ForgetRequests();
                Time.timeScale = 1;
                SceneManager.LoadScene(0);
                return;
            }
            if (!(m["message"] is JObject message)) return;
            var data = message["data"];
            var text = data == null || data.Type == JTokenType.Null ? null : data.ToString(Formatting.None);
            if ((string)message["type"] == "EVENT")
                sdk.OnEventReceived(new JObject { ["event"] = message["event"], ["data"] = text }.ToString(Formatting.None));
            else
                sdk.OnMessageReceived(new JObject
                {
                    ["type"] = message["type"],
                    ["requestId"] = message["requestId"],
                    ["success"] = message["success"],
                    ["data"] = text,
                    ["error"] = message["error"],
                }.ToString(Formatting.None));
        }

        private static JObject Read(string json)
        {
            // Newtonsoft would turn a saved text that looks like a date into another text
            using (var reader = new JsonTextReader(new System.IO.StringReader(json)) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }
    }
}
