using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Kruzic.GameSDK
{
    // Party, Discord call room and multiplayer rooms: the same protocol as the JS SDK's
    // getParty/getRoom/rooms. Room data travels as JSON strings (JsonUtility can't hold
    // arbitrary JSON), so write it with JsonUtility.ToJson and read it with FromJson.
    public partial class KruzicSDK
    {
        #region Party & call room

        /// <summary>Kružić ekipa igrača, ili null (i za goste). Proverite Supports("party").</summary>
        public void GetParty(Action<Party> callback)
        {
            SendRequest("GET_PARTY", null, (response) =>
            {
                if (!response.success) Logger.Error($"GetParty failed: {response.error}");
                callback?.Invoke(ParseOrNull<Party>(response));
            });
        }

        /// <summary>Neko je ušao u ekipu ili izašao, ili se promenio vođa (null: igrač više nije u ekipi).</summary>
        public event Action<Party> OnPartyChanged;

        /// <summary>
        /// Ljudi u istom Discord pozivu, ili null van Discorda. Svi dobijaju isti room.id:
        /// koristite ga u JoinOrCreateRoom. Proverite Supports("room").
        /// </summary>
        public void GetRoom(Action<Room> callback)
        {
            SendRequest("GET_ROOM", null, (response) => callback?.Invoke(ParseOrNull<Room>(response)));
        }

        /// <summary>Neko je ušao u poziv ili izašao.</summary>
        public event Action<Room> OnRoomChanged;

        private static T ParseOrNull<T>(SDKResponse response) where T : class
        {
            if (!response.success || string.IsNullOrEmpty(response.data) || response.data == "null") return null;
            return JsonUtility.FromJson<T>(response.data);
        }

        #endregion

        #region Multiplayer rooms

        private GameRoom _room;

        /// <summary>
        /// Nova soba za više igrača; vi ste domaćin. Prijatelji ulaze kroz poziv (OnJoin daje kod).
        /// Samo za prijavljene igrače, jedna soba u isto vreme. Proverite Supports("rooms").
        /// callback dobija sobu ili grešku.
        /// </summary>
        public void CreateRoom(CreateRoomOptions options, Action<GameRoom, string> callback)
        {
            options = options ?? new CreateRoomOptions();
            OpenRoom(
                "{\"mode\":\"create\",\"maxPlayers\":" + options.maxPlayers
                + ",\"invitePopup\":" + Bool(options.invitePopup) + ",\"public\":" + Bool(options.isPublic) + "}",
                options.joinable, callback);
        }

        /// <summary>Ulazak po kodu (iz OnJoin ili koji je igrač ukucao).</summary>
        public void JoinRoom(string code, Action<GameRoom, string> callback)
        {
            OpenRoom("{\"mode\":\"join\",\"code\":" + Json.Quote(code) + "}", "invite", callback);
        }

        /// <summary>Ista soba za sve koji pošalju isti ključ, npr. Room.id iz Discord poziva ili Party.id.</summary>
        public void JoinOrCreateRoom(string key, CreateRoomOptions options, Action<GameRoom, string> callback)
        {
            options = options ?? new CreateRoomOptions();
            OpenRoom("{\"mode\":\"key\",\"key\":" + Json.Quote(key) + ",\"maxPlayers\":" + options.maxPlayers + "}",
                options.joinable, callback);
        }

        /// <summary>
        /// Soba sa nepoznatim igračima. Kada igra počne, domaćin neka pozove SetPublic(false).
        /// Proverite Supports("matchmaking").
        /// </summary>
        public void FindMatch(int maxPlayers, bool ranked, Action<GameRoom, string> callback)
        {
            OpenRoom("{\"mode\":\"match\",\"maxPlayers\":" + maxPlayers + ",\"ranked\":" + Bool(ranked) + "}", "invite", callback);
        }

        /// <summary>
        /// Ulazi u najstariju javnu sobu sa slobodnim mestom i ovim oznakama (null: bilo koja).
        /// Bez takve sobe callback dobija grešku; tada napravite svoju sa CreateRoom(isPublic).
        /// Proverite Supports("room-list").
        /// </summary>
        public void QuickJoinRoom(Dictionary<string, string> tags, int maxPlayers, Action<GameRoom, string> callback)
        {
            var sb = new StringBuilder("{\"mode\":\"quick\"");
            if (maxPlayers > 0) sb.Append(",\"maxPlayers\":").Append(maxPlayers);
            if (tags != null && tags.Count > 0)
            {
                sb.Append(",\"tags\":{");
                var first = true;
                foreach (var tag in tags)
                {
                    sb.Append(first ? "" : ",").Append(Json.Quote(tag.Key)).Append(':').Append(Json.Quote(tag.Value));
                    first = false;
                }
                sb.Append('}');
            }
            OpenRoom(sb.Append('}').ToString(), "invite", callback);
        }

        private void OpenRoom(string payload, string joinable, Action<GameRoom, string> callback)
        {
            _room?.Closed("left");
            _room = null;
            SendRawRequest("ROOMS_OPEN", payload, (response) =>
            {
                if (!response.success)
                {
                    callback?.Invoke(null, response.error ?? "failed");
                    return;
                }
                var snap = JsonUtility.FromJson<RoomSnapshot>(response.data);
                _room = new GameRoom(this, snap, joinable ?? "invite");
                callback?.Invoke(_room, null);
            }, 20f);
        }

        internal void RoomRequest(string type, string payloadJson, Action<SDKResponse> callback = null)
        {
            SendRawRequest(type, payloadJson, callback ?? (_ => { }));
        }

        private static string Bool(bool v) => v ? "true" : "false";

        private bool HandleSocialEvent(string name, string data)
        {
            switch (name)
            {
                case "PARTY_CHANGED":
                    OnPartyChanged?.Invoke(string.IsNullOrEmpty(data) || data == "null" ? null : JsonUtility.FromJson<Party>(data));
                    return true;
                case "ROOM_CHANGED":
                    OnRoomChanged?.Invoke(string.IsNullOrEmpty(data) || data == "null" ? null : JsonUtility.FromJson<Room>(data));
                    return true;
                case "ROOMS_MESSAGE":
                case "ROOMS_PLAYERS":
                case "ROOMS_STATE":
                case "ROOMS_CLOSED":
                    _room?.HandleEvent(name, data);
                    return true;
            }
            return false;
        }

        internal void RoomGone(GameRoom room)
        {
            if (_room == room) _room = null;
        }

        #endregion
    }

    /// <summary>
    /// Soba za više igrača. Platforma prenosi poruke; prvi igrač je domaćin i jedini menja
    /// zajedničko stanje. Kada domaćin izađe, domaćin postaje sledeći, sa poslednjim stanjem.
    /// Kada veza pukne, platforma sama ponovo ulazi i igrač 30 s zadržava mesto; poruke
    /// poslate njemu u međuvremenu se gube, a po povratku stižu OnStateChanged i OnPlayersChanged.
    /// </summary>
    public class GameRoom
    {
        /// <summary>Najviše bajtova u jednoj poruci ili stanju.</summary>
        public const int MaxData = 15 * 1024;

        /// <summary>Kod sobe: za JoinRoom ili da ga prikažete igračima.</summary>
        public string Code { get; }
        /// <summary>id ovog igrača.</summary>
        public string MyId { get; }
        public int MaxPlayers { get; }
        public string HostId { get; private set; }
        public bool IsHost => HostId == MyId;
        /// <summary>Redom kojim su ušli; prvi je domaćin.</summary>
        public GameRoomPlayer[] Players { get; private set; }
        /// <summary>Zajedničko stanje kao JSON (piše ga samo domaćin), ili "null".</summary>
        public string StateJson { get; private set; }
        public bool IsOpen { get; private set; } = true;

        /// <summary>Novo zajedničko stanje (JSON).</summary>
        public event Action<string> OnStateChanged;
        public event Action<GameRoomPlayer[]> OnPlayersChanged;
        /// <summary>Domaćin je izašao; novi domaćin je sledeći po redu ulaska.</summary>
        public event Action<GameRoomPlayer> OnHostChanged;
        /// <summary>"left", "lost" (veza se nije vratila za 30 s), "replaced", "full", "not_found", "too_fast", "too_big".</summary>
        public event Action<string> OnClosed;

        private readonly KruzicSDK _sdk;
        private readonly string _joinable;
        private readonly Dictionary<string, Action<string, string>> _handlers = new Dictionary<string, Action<string, string>>();

        internal GameRoom(KruzicSDK sdk, RoomSnapshot snap, string joinable)
        {
            _sdk = sdk;
            _joinable = joinable;
            Code = snap.code;
            MyId = snap.me;
            MaxPlayers = snap.maxPlayers;
            HostId = snap.hostId;
            Players = snap.players ?? new GameRoomPlayer[0];
            StateJson = string.IsNullOrEmpty(snap.state) ? "null" : snap.state;
            Publish();
        }

        /// <summary>
        /// Šalje poruku (JSON, do 15 KiB) svima osim sebi, ili samo igračima iz to. Do 30 u
        /// sekundi, ostale čekaju red. Veća poruka baca InvalidOperationException("TOO_BIG").
        /// </summary>
        public void Send(string type, string dataJson = "null", string[] to = null)
        {
            if (!IsOpen) return;
            var data = string.IsNullOrEmpty(dataJson) ? "null" : dataJson;
            Fits(data);
            var sb = new StringBuilder("{\"type\":").Append(Json.Quote(type)).Append(",\"data\":").Append(data);
            if (to != null)
            {
                sb.Append(",\"to\":[");
                for (int i = 0; i < to.Length; i++) sb.Append(i > 0 ? "," : "").Append(Json.Quote(to[i]));
                sb.Append("]");
            }
            _sdk.RoomRequest("ROOMS_SEND", sb.Append("}").ToString());
        }

        /// <summary>Poruke jedne vrste: (dataJson, id pošiljaoca).</summary>
        public void On(string type, Action<string, string> handler)
        {
            _handlers.TryGetValue(type, out var existing);
            _handlers[type] = existing + handler;
        }

        public void Off(string type, Action<string, string> handler)
        {
            if (_handlers.TryGetValue(type, out var existing)) _handlers[type] = existing - handler;
        }

        /// <summary>
        /// Samo domaćin: zamenjuje celo zajedničko stanje (JSON, do 15 KiB) i šalje ga svima.
        /// Za razliku od JS SDK-a ne spaja delove: pošaljite celo stanje.
        /// </summary>
        public void SetState(string stateJson)
        {
            if (!IsOpen) return;
            if (!IsHost) throw new InvalidOperationException("Samo domaćin menja stanje sobe");
            var state = string.IsNullOrEmpty(stateJson) ? "null" : stateJson;
            Fits(state);
            StateJson = state;
            _sdk.RoomRequest("ROOMS_SET_STATE", "{\"state\":" + state + "}");
            OnStateChanged?.Invoke(StateJson);
        }

        /// <summary>Samo domaćin: false zatvara sobu za FindMatch (npr. kada igra počne).</summary>
        public void SetPublic(bool isPublic)
        {
            if (!IsOpen) return;
            if (!IsHost) throw new InvalidOperationException("Samo domaćin otvara i zatvara sobu");
            _sdk.RoomRequest("ROOMS_SET_PUBLIC", "{\"public\":" + (isPublic ? "true" : "false") + "}");
        }

        /// <summary>
        /// Kraj partije u sobi iz FindMatch: ko je pobedio i oznaka partije. callback dobija da li
        /// je ocena promenjena. Proverite Supports("ratings").
        /// </summary>
        public void ReportResult(string winner, string match, Action<bool> callback = null)
        {
            if (!IsOpen)
            {
                callback?.Invoke(false);
                return;
            }
            _sdk.RoomRequest("ROOMS_REPORT_RESULT", "{\"winner\":" + Json.Quote(winner) + ",\"match\":" + Json.Quote(match) + "}",
                (response) => callback?.Invoke(response.success && response.data != null && response.data.Contains("\"rated\":true")));
        }

        public void Leave()
        {
            if (!IsOpen) return;
            _sdk.RoomRequest("ROOMS_LEAVE", "");
            Closed("left");
        }

        private static void Fits(string json)
        {
            if (Encoding.UTF8.GetByteCount(json) > MaxData) throw new InvalidOperationException("TOO_BIG");
        }

        // The host keeps the room joinable for friends; the code is the join secret, so invites land here
        private void Publish()
        {
            if (!IsOpen || !IsHost) return;
            _sdk.SetJoinable(new JoinableParty
            {
                partyId = Code,
                size = Math.Max(1, Players.Length),
                maxSize = MaxPlayers,
                joinSecret = Code,
                joinable = _joinable,
            });
        }

        internal void HandleEvent(string name, string data)
        {
            if (!IsOpen) return;
            switch (name)
            {
                case "ROOMS_MESSAGE":
                    var m = JsonUtility.FromJson<RoomMessage>(data);
                    if (m != null && _handlers.TryGetValue(m.type, out var handler)) handler?.Invoke(m.data ?? "null", m.from);
                    break;
                case "ROOMS_STATE":
                    StateJson = JsonUtility.FromJson<RoomStateData>(data)?.state ?? "null";
                    OnStateChanged?.Invoke(StateJson);
                    break;
                case "ROOMS_PLAYERS":
                    var p = JsonUtility.FromJson<RoomPlayersData>(data);
                    if (p == null) break;
                    var hostChanged = p.hostId != HostId;
                    Players = p.players ?? new GameRoomPlayer[0];
                    HostId = p.hostId;
                    OnPlayersChanged?.Invoke(Players);
                    if (hostChanged && Players.Length > 0) OnHostChanged?.Invoke(Players[0]);
                    Publish();
                    break;
                case "ROOMS_CLOSED":
                    Closed(JsonUtility.FromJson<PauseData>(data)?.reason ?? "lost");
                    break;
            }
        }

        internal void Closed(string reason)
        {
            if (!IsOpen) return;
            if (IsHost) _sdk.ClearJoinable();
            IsOpen = false;
            _sdk.RoomGone(this);
            OnClosed?.Invoke(reason);
        }
    }

    [Serializable]
    public class CreateRoomOptions
    {
        /// <summary>2-8.</summary>
        public int maxPlayers = 8;
        /// <summary>"invite" (samo pozvani) ili "friends" (i prijatelji bez poziva).</summary>
        public string joinable = "invite";
        /// <summary>Platforma pokazuje kod i QR kod sobe; false ako igra ima svoj lobi.</summary>
        public bool invitePopup = true;
        /// <summary>true pušta i nepoznate igrače preko FindMatch.</summary>
        public bool isPublic;
    }

    /// <summary>Igrač u sobi; id je isti kao GetUserId().</summary>
    [Serializable]
    public class GameRoomPlayer
    {
        public string id;
        public string username;
        public string avatarUrl;
    }

    /// <summary>Kružić ekipa; članovi redom kojim su ušli.</summary>
    [Serializable]
    public class Party
    {
        public string id;
        public string leaderId;
        public Friend[] members;
    }

    /// <summary>Ljudi u istom Discord pozivu; id igrača je Discord ID, ne Kružić ID.</summary>
    [Serializable]
    public class Room
    {
        public string id;
        public string platform;
        public string you;
        public RoomPlayer[] players;
    }

    [Serializable]
    public class RoomPlayer
    {
        public string id;
        public string name;
        public string avatarUrl;
    }

    // The jslib turns state/data into JSON strings so these can hold them
    [Serializable]
    internal class RoomSnapshot
    {
        public string code;
        public string me;
        public GameRoomPlayer[] players;
        public string hostId;
        public int maxPlayers;
        public string state;
    }

    [Serializable]
    internal class RoomMessage
    {
        public string type;
        public string data;
        public string from;
    }

    [Serializable]
    internal class RoomStateData
    {
        public string state;
    }

    [Serializable]
    internal class RoomPlayersData
    {
        public GameRoomPlayer[] players;
        public string hostId;
    }

    internal static class Json
    {
        public static string Quote(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
