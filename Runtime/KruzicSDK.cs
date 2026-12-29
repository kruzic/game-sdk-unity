using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Kruzic.GameSDK
{
    /// <summary>
    /// SDK za integraciju igara sa Kruzic platformom.
    /// Omogucava pristup korisnickim podacima i cuvanje podataka igre.
    /// </summary>
    public partial class KruzicSDK : MonoBehaviour
    {
        private static KruzicSDK _instance;
        public static KruzicSDK Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("KruzicSDK");
                    _instance = go.AddComponent<KruzicSDK>();
                    DontDestroyOnLoad(go);
                }
                return _instance;
            }
        }

        #region JavaScript Interop

        // Delegate za mock server (koristi Editor da se registruje)
        public delegate void MockServerMessageDelegate(string type, int requestId, string payload);
        public static MockServerMessageDelegate MockServerSendMessage;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void KruzicSendMessage(string type, int requestId, string payload);

        [DllImport("__Internal")]
        private static extern void KruzicNotifyReady();

        [DllImport("__Internal")]
        private static extern bool KruzicIsInIframe();
#else
        private static void KruzicSendMessage(string type, int requestId, string payload)
        {
            if (KruzicOverlay.Send(type, requestId, payload)) return;
            // U Editoru koristi mock server ako je registrovan
            if (MockServerSendMessage != null)
            {
                MockServerSendMessage(type, requestId, payload);
            }
            else
            {
#if UNITY_EDITOR
                var mockServerType = System.Type.GetType("Kruzic.GameSDK.Editor.KruzicMockServer, Kruzic.GameSDK.Editor");
                if (mockServerType != null)
                {
                    var initMethod = mockServerType.GetMethod("Init", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (initMethod != null)
                    {
                        initMethod.Invoke(null, null);

                        // Pokušaj ponovo
                        if (MockServerSendMessage != null)
                        {
                            MockServerSendMessage(type, requestId, payload);
                            return;
                        }
                    }
                }
#endif
                Logger.Log($"[Mock] SendMessage: {type}, {requestId}, {payload} (Mock server not initialized)");
            }
        }

        private static void KruzicNotifyReady()
        {
            if (KruzicOverlay.Send("GAME_READY", 0, null)) return;
            Logger.Log("[Mock] NotifyReady called");
        }

        private static bool KruzicIsInIframe()
        {
            return false;
        }
#endif

        #endregion

        #region Request Management

        private int _nextRequestId = 1;
        private readonly Dictionary<int, Action<SDKResponse>> _pendingRequests = new Dictionary<int, Action<SDKResponse>>();
        private const float REQUEST_TIMEOUT = 10f;

        private int SendRequest(string type, object payload, Action<SDKResponse> callback, float timeout = REQUEST_TIMEOUT)
        {
            return SendRawRequest(type, payload != null ? JsonUtility.ToJson(payload) : "", callback, timeout);
        }

        // JsonUtility can't write null objects, so some payloads are written by hand
        private int SendRawRequest(string type, string payloadJson, Action<SDKResponse> callback, float timeout = REQUEST_TIMEOUT)
        {
            int requestId = _nextRequestId++;

            _pendingRequests[requestId] = callback;
            StartCoroutine(TimeoutRequest(requestId, timeout));

            KruzicSendMessage(type, requestId, payloadJson);

            return requestId;
        }

        private IEnumerator TimeoutRequest(int requestId, float timeout)
        {
            yield return new WaitForSecondsRealtime(timeout);

            if (_pendingRequests.ContainsKey(requestId))
            {
                var callback = _pendingRequests[requestId];
                _pendingRequests.Remove(requestId);

                callback?.Invoke(new SDKResponse
                {
                    success = false,
                    error = "Request timeout"
                });
            }
        }

        // Called from JavaScript
        public void OnMessageReceived(string jsonResponse)
        {
            try
            {
                if (string.IsNullOrEmpty(jsonResponse))
                {
                    Logger.Error("Received empty response");
                    return;
                }

                var response = JsonUtility.FromJson<SDKResponse>(jsonResponse);

                if (response == null)
                {
                    Logger.Error($"Failed to parse response JSON: {jsonResponse}");
                    return;
                }

                if (_pendingRequests.ContainsKey(response.requestId))
                {
                    var callback = _pendingRequests[response.requestId];
                    _pendingRequests.Remove(response.requestId);
                    callback?.Invoke(response);
                }
            }
            catch (Exception e)
            {
                Logger.Error($"Failed to parse response: {e.Message}. JSON: {jsonResponse}");
            }
        }

        // Called from the native overlay (Overlay/KruzicOverlay.cs)
        [UnityEngine.Scripting.Preserve]
        public void OnOverlayMessage(string json)
        {
            KruzicOverlay.Receive(this, json);
        }

        // The scenes start over, and with them whoever waited for these answers
        internal void ForgetRequests()
        {
            _pendingRequests.Clear();
        }

        // Called from JavaScript: { event, data } the platform sends unasked
        public void OnEventReceived(string jsonEvent)
        {
            try
            {
                var e = JsonUtility.FromJson<SDKEvent>(jsonEvent);
                if (e == null) return;
                RaiseHostEvent(e.@event, e.data);
                switch (e.@event)
                {
                    case "JOIN":
                        var join = string.IsNullOrEmpty(e.data) ? null : JsonUtility.FromJson<JoinData>(e.data);
                        if (!string.IsNullOrEmpty(join?.joinSecret)) _onJoin?.Invoke(join.joinSecret);
                        break;
                    case "PAUSE":
                        var pause = string.IsNullOrEmpty(e.data) ? null : JsonUtility.FromJson<PauseData>(e.data);
                        OnPause?.Invoke(pause?.reason);
                        break;
                    case "RESUME":
                        OnResume?.Invoke();
                        break;
                    case "USER_CHANGED":
                        _onUserChanged?.Invoke(ProtocolJson.Read<UserChangedEvent>(e.data).userId);
                        break;
                    case "FRIENDS_PRESENCE_CHANGED":
                        OnFriendsPresenceChanged?.Invoke(ParseArray<FriendPresence>(e.data));
                        break;
                    default:
                        HandleSocialEvent(e.@event, e.data);
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to handle event: {ex.Message}. JSON: {jsonEvent}");
            }
        }

        private static T[] ParseArray<T>(string json)
        {
            if (string.IsNullOrEmpty(json) || json == "null") return new T[0];
            return JsonUtility.FromJson<ArrayWrapper<T>>("{\"items\":" + json + "}").items ?? new T[0];
        }

        #endregion

        #region Friends, Presence & Invites

        private Action<string> _onJoin;
        private bool _pendingJoinRequested;
        private string[] _capabilities;

        /// <summary>
        /// Tajna grupe kada igrač prihvati poziv ili uđe kod prijatelja, uključujući
        /// poziv kojim je igra pokrenuta: platforma ga čuva dok se ne prijavite na ovaj događaj.
        /// </summary>
        public event Action<string> OnJoin
        {
            add
            {
                _onJoin += value;
                if (_pendingJoinRequested) return;
                _pendingJoinRequested = true;
                SendRequest("GET_PENDING_JOIN", null, (response) =>
                {
                    if (!response.success || string.IsNullOrEmpty(response.data) || response.data == "null") return;
                    var join = JsonUtility.FromJson<JoinData>(response.data);
                    if (!string.IsNullOrEmpty(join?.joinSecret)) _onJoin?.Invoke(join.joinSecret);
                });
            }
            remove { _onJoin -= value; }
        }

        /// <summary>Platforma je prekrila igru: "menu", "background" ili "invite". Pauzirajte i utišajte.</summary>
        public event Action<string> OnPause;

        /// <summary>Igra je ponovo vidljiva.</summary>
        public event Action OnResume;

        /// <summary>
        /// Igrač se prijavio ili odjavio dok igra radi: ID novog igrača, ili null za gosta. Napredak je već prenet, pa
        /// ga učitajte ponovo. Bez ovog događaja igra se pri promeni igrača pokreće ispočetka.
        /// </summary>
        public event Action<string> OnUserChanged
        {
            add
            {
                if (_onUserChanged == null) SendRequest("WATCH_USER", null, null);
                _onUserChanged += value;
            }
            remove { _onUserChanged -= value; }
        }
        private Action<string> _onUserChanged;

        /// <summary>
        /// Status prijatelja kada se promeni, ako ga platforma sama javlja
        /// (Supports("presence-events")); inače pozovite GetFriendsPresence povremeno.
        /// </summary>
        public event Action<FriendPresence[]> OnFriendsPresenceChanged;

        /// <summary>
        /// Da li platforma podržava funkciju: "invites", "events", "friends", "presence", "presence-events",
        /// "party", "room", "rooms", "matchmaking", "ratings".
        /// Starije verzije aplikacije vraćaju false za pozive.
        /// </summary>
        public void Supports(string feature, Action<bool> callback)
        {
            if (_capabilities != null)
            {
                callback?.Invoke(Array.IndexOf(_capabilities, feature) >= 0);
                return;
            }
            SendRequest("GET_CAPABILITIES", null, (response) =>
            {
                _capabilities = response.success ? ParseArray<string>(response.data) : new string[0];
                callback?.Invoke(Array.IndexOf(_capabilities, feature) >= 0);
            });
        }

        /// <summary>
        /// Potpisan token (JWT) prijavljenog igrača za server vaše igre; null za goste.
        /// </summary>
        public void GetIdToken(Action<string> callback)
        {
            SendRequest("GET_ID_TOKEN", null, (response) =>
            {
                if (!response.success) Logger.Error($"GetIdToken failed: {response.error}");
                var data = response.success && !string.IsNullOrEmpty(response.data)
                    ? JsonUtility.FromJson<TokenResponse>(response.data)
                    : null;
                callback?.Invoke(string.IsNullOrEmpty(data?.token) ? null : data.token);
            });
        }

        /// <summary>Prijatelji prijavljenog igrača; prazno za goste.</summary>
        public void GetFriends(Action<Friend[]> callback)
        {
            SendRequest("GET_FRIENDS", null, (response) =>
            {
                if (!response.success) Logger.Error($"GetFriends failed: {response.error}");
                callback?.Invoke(response.success ? ParseArray<Friend>(response.data) : new Friend[0]);
            });
        }

        /// <summary>Status svih prijatelja; prazno za goste.</summary>
        public void GetFriendsPresence(Action<FriendPresence[]> callback)
        {
            SendRequest("GET_FRIENDS_PRESENCE", null, (response) =>
            {
                if (!response.success) Logger.Error($"GetFriendsPresence failed: {response.error}");
                callback?.Invoke(response.success ? ParseArray<FriendPresence>(response.data) : new FriendPresence[0]);
            });
        }

        /// <summary>Opis statusa za prijatelje ("Dan 12 · Niš"), do 64 znaka; null ga briše.</summary>
        public void SetRichPresence(string text)
        {
            SendRequest("SET_RICH_PRESENCE", new RichPresencePayload { text = text ?? "" }, null);
        }

        /// <summary>
        /// Objavljuje grupu u koju prijatelji mogu da uđu. Pozovite ponovo kada se
        /// promeni broj igrača; ClearJoinable zatvara grupu. Za goste ne radi ništa.
        /// </summary>
        public void SetJoinable(JoinableParty party, Action<bool> callback = null)
        {
            if (party == null)
            {
                ClearJoinable(callback);
                return;
            }
            SendRawRequest("SET_JOINABLE", ProtocolJson.Write(new SetJoinablePayload { party = party }), (response) =>
            {
                if (!response.success) Logger.Error($"SetJoinable failed: {response.error}");
                callback?.Invoke(response.success);
            });
        }

        /// <summary>Zatvara grupu (npr. kada počne meč).</summary>
        public void ClearJoinable(Action<bool> callback = null)
        {
            SendRawRequest("SET_JOINABLE", "{\"party\":null}", (response) => callback?.Invoke(response.success));
        }

        /// <summary>
        /// Otvara listu prijatelja platforme za slanje poziva. Vraća koliko je
        /// prijatelja pozvano (-1 ako nije uspelo). Igra nikada ne šalje pozive sama.
        /// </summary>
        public void OpenInviteDialog(Action<int> callback = null)
        {
            // The player picks friends for as long as they like
            SendRequest("OPEN_INVITE_DIALOG", null, (response) =>
            {
                if (!response.success)
                {
                    Logger.Error($"OpenInviteDialog failed: {response.error}");
                    callback?.Invoke(-1);
                    return;
                }
                var data = JsonUtility.FromJson<InvitedResponse>(response.data);
                callback?.Invoke(data?.invited ?? 0);
            }, 600f);
        }

        /// <summary>
        /// Otvara Kružić panel preko igre koja je posebna aplikacija na App Store-u ili Google Play-u: "friends",
        /// "achievements", "leaderboards" ili "account". Dok je otvoren stiže OnPause. Na samom Kružiću panel ne postoji i
        /// callback dobija false, pa dugme prikažite samo ako je Supports("panel") tačno.
        /// </summary>
        public void OpenPanel(string tab = "friends", Action<bool> callback = null)
        {
            Supports("panel", (supported) =>
            {
                if (!supported)
                {
                    callback?.Invoke(false);
                    return;
                }
                Protocol.OpenPanel(new OpenPanelPayload { tab = tab }, (result, error) => callback?.Invoke(error == null && result.opened));
            });
        }

        /// <summary>
        /// true dok runda traje: platforma čuva pozive i obaveštenja za kraj runde (false).
        /// </summary>
        public void SetGameplayActive(bool active)
        {
            SendRequest("SET_GAMEPLAY_ACTIVE", new GameplayActivePayload { active = active }, null);
        }

        #endregion

        #region Public API

        /// <summary>
        /// Proverava da li igra radi unutar Kruzic iframe-a.
        /// </summary>
        public bool IsInIframe()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return KruzicIsInIframe();
#else
            return false;
#endif
        }

        /// <summary>
        /// Obaveštava platformu da je igra učitana i spremna.
        /// Pozovite ovu metodu kada se igra inicijalizuje.
        /// </summary>
        public void Ready()
        {
            Logger.Log("Game ready");
            KruzicNotifyReady();
        }

        /// <summary>
        /// Proverava da li je korisnik prijavljen.
        /// </summary>
        public void IsSignedIn(Action<bool> callback)
        {
            SendRequest("IS_USER_SIGNED_IN", null, (response) =>
            {
                if (response.success)
                {
                    var data = JsonUtility.FromJson<SignedInResponse>(response.data);
                    callback?.Invoke(data.signedIn);
                }
                else
                {
                    Logger.Error($"IsSignedIn failed: {response.error}");
                    callback?.Invoke(false);
                }
            });
        }

        /// <summary>
        /// Vraća detalje o trenutnom korisniku.
        /// </summary>
        public void GetUserDetails(Action<UserDetails> callback)
        {
            SendRequest("GET_USER_DETAILS", null, (response) =>
            {
                if (response.success && !string.IsNullOrEmpty(response.data))
                {
                    var user = JsonUtility.FromJson<UserDetails>(response.data);
                    callback?.Invoke(user);
                }
                else
                {
                    if (!response.success)
                    {
                        Logger.Error($"GetUserDetails failed: {response.error}");
                    }
                    callback?.Invoke(null);
                }
            });
        }

        /// <summary>
        /// Vraća ID trenutnog korisnika.
        /// </summary>
        public void GetUserId(Action<string> callback)
        {
            SendRequest("GET_USER_ID", null, (response) =>
            {
                if (response.success && !string.IsNullOrEmpty(response.data))
                {
                    var data = JsonUtility.FromJson<UserIdResponse>(response.data);
                    callback?.Invoke(data.userId);
                }
                else
                {
                    if (!response.success)
                    {
                        Logger.Error($"GetUserId failed: {response.error}");
                    }
                    callback?.Invoke(null);
                }
            });
        }

        /// <summary>
        /// Učitava sačuvanu vrednost za trenutnog korisnika. null znači i "ništa nije sačuvano" i
        /// "učitavanje nije uspelo"; verzija sa (data, error) ih razlikuje.
        /// </summary>
        public void GetData<T>(string key, Action<T> callback)
        {
            GetData<T>(key, (data, error) => callback?.Invoke(data));
        }

        /// <summary>
        /// Učitava sačuvanu vrednost za trenutnog korisnika. Kada učitavanje ne uspe, error nije null:
        /// tada ne upisujte novi početak preko mogućeg pravog napretka. data i error su null kada ništa nije sačuvano (0 ili false kada je T broj ili bool).
        /// </summary>
        public void GetData<T>(string key, Action<T, string> callback)
        {
            var payload = new GetDataPayload { key = key };
            SendRequest("GET_USER_DATA", payload, (response) =>
            {
                T data = default(T);
                string error = null;
                if (!response.success)
                {
                    error = string.IsNullOrEmpty(response.error) ? "error" : response.error;
                    Logger.Error($"GetData failed: {error}");
                }
                else if (!string.IsNullOrEmpty(response.data))
                {
                    try
                    {
                        // SetData saves the object as JSON text, so it comes back as a JSON string
                        var json = response.data[0] == '"' ? ProtocolJson.Read<string>(response.data) : response.data;
                        data = typeof(T) == typeof(string) ? (T)(object)json
                            : typeof(T).IsPrimitive ? ProtocolJson.Read<T>(json)
                            : JsonUtility.FromJson<T>(json);
                    }
                    catch (Exception e)
                    {
                        error = $"Failed to parse data: {e.Message}";
                        Logger.Error($"{error}. JSON: {response.data}");
                    }
                }
                callback?.Invoke(data, error);
            });
        }

        /// <summary>
        /// Čuva vrednost za trenutnog korisnika: broj, tekst, bool ili klasu koju JsonUtility serijalizuje.
        /// Broj sačuvan u brojčanom polju može na rang-listu.
        /// </summary>
        public void SetData<T>(string key, T value, Action<bool> callback = null)
        {
            // JsonUtility writes a bare number, string or bool as "{}"
            JToken token = value is string || typeof(T).IsPrimitive ? (JToken)new JValue(value) : JsonUtility.ToJson(value);
            SendRawRequest("SET_USER_DATA", ProtocolJson.Write(new SetUserDataPayload { key = key, value = token }), (response) =>
            {
                if (!response.success)
                {
                    Logger.Error($"SetData failed: {response.error}");
                }
                callback?.Invoke(response.success);
            });
        }

        /// <summary>
        /// Briše sačuvanu vrednost.
        /// </summary>
        public void DeleteData(string key, Action<bool> callback = null)
        {
            var payload = new GetDataPayload { key = key };
            SendRequest("DELETE_USER_DATA", payload, (response) =>
            {
                if (!response.success)
                {
                    Logger.Error($"DeleteData failed: {response.error}");
                }
                callback?.Invoke(response.success);
            });
        }

        /// <summary>
        /// Vraća listu svih sačuvanih ključeva.
        /// </summary>
        public void ListData(Action<string[]> callback)
        {
            SendRequest("LIST_USER_DATA", null, (response) =>
            {
                if (response.success && !string.IsNullOrEmpty(response.data))
                {
                    try
                    {
                        // The platform answers with a bare list of keys
                        callback?.Invoke(ProtocolJson.Read<string[]>(response.data) ?? new string[0]);
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Error($"Failed to parse list: {e.Message}");
                    }
                }
                else if (!response.success)
                {
                    Logger.Error($"ListData failed: {response.error}");
                }
                callback?.Invoke(new string[0]);
            });
        }

        /// <summary>
        /// Atomski inkrementira numeričku vrednost za trenutnog korisnika.
        /// </summary>
        public void IncrementData(string key, float delta = 1f, Action<bool> callback = null)
        {
            var payload = new IncrementDataPayload { key = key, delta = delta };
            SendRawRequest("INCREMENT_DATA", ProtocolJson.Write(payload), (response) =>
            {
                if (!response.success)
                {
                    Logger.Error($"IncrementData failed: {response.error}");
                }
                callback?.Invoke(response.success);
            });
        }

        /// <summary>
        /// Vraća šemu podataka za ovu igru.
        /// Vraća null ako šema nije definisana.
        /// </summary>
        public void GetDataSchema(Action<SchemaField[]> callback)
        {
            SendRequest("GET_DATA_SCHEMA", null, (response) =>
            {
                if (response.success && !string.IsNullOrEmpty(response.data))
                {
                    try
                    {
                        var wrapper = JsonUtility.FromJson<SchemaFieldListWrapper>("{\"fields\":" + response.data + "}");
                        callback?.Invoke(wrapper.fields);
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Error($"Failed to parse schema: {e.Message}");
                    }
                }
                else if (!response.success)
                {
                    Logger.Error($"GetDataSchema failed: {response.error}");
                }
                callback?.Invoke(null);
            });
        }

        /// <summary>
        /// Vraća leaderboard za dato polje.
        /// </summary>
        public void GetLeaderboard(string field, Action<LeaderboardResult> callback, int limit = 50, int offset = 0)
        {
            var payload = new GetLeaderboardPayload { field = field, limit = limit, offset = offset };
            SendRawRequest("GET_LEADERBOARD", ProtocolJson.Write(payload), (response) =>
            {
                if (response.success && !string.IsNullOrEmpty(response.data))
                {
                    try
                    {
                        var result = JsonUtility.FromJson<LeaderboardResult>(response.data);
                        callback?.Invoke(result);
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Error($"Failed to parse leaderboard: {e.Message}");
                    }
                }
                else if (!response.success)
                {
                    Logger.Error($"GetLeaderboard failed: {response.error}");
                }
                callback?.Invoke(null);
            });
        }

        /// <summary>
        /// Vraća rang trenutnog korisnika za dato leaderboard polje.
        /// </summary>
        public void GetMyRank(string field, Action<UserRankResult> callback)
        {
            var payload = new GetMyRankPayload { field = field };
            SendRawRequest("GET_MY_RANK", ProtocolJson.Write(payload), (response) =>
            {
                if (response.success && !string.IsNullOrEmpty(response.data))
                {
                    try
                    {
                        var result = JsonUtility.FromJson<UserRankResult>(response.data);
                        callback?.Invoke(result);
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Error($"Failed to parse rank: {e.Message}");
                    }
                }
                else if (!response.success)
                {
                    Logger.Error($"GetMyRank failed: {response.error}");
                }
                callback?.Invoke(null);
            });
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// Čuva napredak igre.
        /// </summary>
        public void SaveProgress<T>(T progress, Action<bool> callback = null) where T : class
        {
            SetData("progress", progress, callback);
        }

        /// <summary>
        /// Učitava napredak igre.
        /// </summary>
        public void LoadProgress<T>(Action<T> callback) where T : class
        {
            GetData("progress", callback);
        }

        /// <summary>
        /// Učitava napredak igre; error nije null kada učitavanje nije uspelo.
        /// </summary>
        public void LoadProgress<T>(Action<T, string> callback) where T : class
        {
            GetData("progress", callback);
        }

        /// <summary>
        /// Čuva rezultat kao broj pod ključem "highscore". Za rang-listu napravite brojčano polje "highscore" na
        /// kontrolnoj tabli; uz „Najbolji rezultat“ platforma čuva samo bolji.
        /// </summary>
        public void SaveHighScore(int score, Action<bool> callback = null)
        {
            SetData("highscore", score, callback);
        }

        /// <summary>
        /// Učitava high score.
        /// </summary>
        public void GetHighScore(Action<int> callback)
        {
            GetHighScore((score, error) => callback?.Invoke(score));
        }

        /// <summary>
        /// Učitava high score; error nije null kada učitavanje nije uspelo (score je tada 0).
        /// </summary>
        public void GetHighScore(Action<int, string> callback)
        {
            Protocol.GetUserData(new GetUserDataPayload { key = "highscore" }, (data, error) =>
            {
                if (error == null && data != null)
                {
                    try
                    {
                        // Before 0.20.1 the score was saved as {"score":n}, also as JSON text
                        if (data.Type == JTokenType.String) data = JToken.Parse((string)data);
                        callback?.Invoke((int)(data.Type == JTokenType.Object ? data["score"] : data), null);
                        return;
                    }
                    catch (Exception e)
                    {
                        error = $"Failed to parse data: {e.Message}";
                    }
                }
                if (error != null) Logger.Error($"GetHighScore failed: {error}");
                callback?.Invoke(0, error);
            });
        }

        #endregion

        #region Lifecycle

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        #endregion
    }

    #region Data Types


    [Serializable]
    public class SDKResponse
    {
        public string type;
        public int requestId;
        public bool success;
        public string data;
        public string error;
    }

    [Serializable]
    internal class SDKEvent
    {
        public string @event;
        public string data;
    }

    [Serializable]
    internal class ArrayWrapper<T>
    {
        public T[] items;
    }

    [Serializable]
    internal class JoinData
    {
        public string joinSecret;
    }

    [Serializable]
    internal class PauseData
    {
        public string reason;
    }

    [Serializable]
    internal class TokenResponse
    {
        public string token;
    }

    [Serializable]
    internal class InvitedResponse
    {
        public int invited;
    }

    [Serializable]
    internal class RichPresencePayload
    {
        public string text;
    }

    [Serializable]
    internal class GameplayActivePayload
    {
        public bool active;
    }





    [Serializable]
    internal class SignedInResponse
    {
        public bool signedIn;
    }

    [Serializable]
    internal class UserIdResponse
    {
        public string userId;
    }

    [Serializable]
    internal class GetDataPayload
    {
        public string key;
    }





    [Serializable]
    internal class SchemaFieldListWrapper
    {
        public SchemaField[] fields;
    }





    #endregion

    #region Logger

    internal static class Logger
    {
        private const string PREFIX = "[Kruzic SDK]";

        public static void Log(string message)
        {
            Debug.Log($"{PREFIX} {message}");
        }

        public static void Warning(string message)
        {
            Debug.LogWarning($"{PREFIX} {message}");
        }

        public static void Error(string message)
        {
            Debug.LogError($"{PREFIX} {message}");
        }
    }

    #endregion
}
