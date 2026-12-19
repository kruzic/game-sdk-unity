using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace Kruzic.GameSDK.Netcode
{
    /// <summary>
    /// Netcode for GameObjects preko Kružić sobe: bez servera, port forwardinga i Relay-a.
    /// Domaćin sobe je Netcode host, ostali igrači su klijenti. Sve ide pouzdano i redom
    /// (kao TCP), pa NetworkDelivery.Unreliable ne skraćuje kašnjenje.
    /// </summary>
    [AddComponentMenu("Netcode/Kruzic Transport")]
    public class KruzicTransport : NetworkTransport
    {
        // Room types this transport uses; the game can use any other type on the same room
        private const string Hello = "ngo.hi", Welcome = "ngo.ok", Bye = "ngo.bye", Data = "ngo";
        // The shell lets a player send 30 messages a second; leave room for hello/bye
        private const float MessagesPerSecond = 25f;
        // Base64 characters per message, under GameRoom.MaxData with room for ids and JSON
        private const int MessageBudget = GameRoom.MaxData - 1024;
        private const float HelloEvery = 1f, HelloTimeout = 15f;

        public override ulong ServerClientId => 0;

        /// <summary>Soba preko koje ide igra. Postavite je pre StartHost/StartClient, ili koristite room.StartNetcode().</summary>
        public GameRoom Room { get; set; }

        /// <summary>
        /// Kada domaćin izađe, soba bira novog domaćina i transport sam ponovo pokreće Netcode:
        /// novi domaćin postaje host, ostali se povezuju na njega. Stanje Netcode objekata se ne
        /// prenosi; vratite ga iz room.StateJson u OnHostMigrated. false: klijenti samo dobiju disconnect.
        /// </summary>
        [Tooltip("Kada domaćin izađe, ponovo pokreni Netcode sa novim domaćinom sobe")]
        public bool followNewHost = true;

        /// <summary>Domaćin je izašao i soba ima novog (room.IsHost: to ste vi). Stiže pre ponovnog pokretanja.</summary>
        public event Action<GameRoom> OnHostMigrated;

        private NetworkManager _manager;

        [Serializable]
        private class Packet
        {
            public string p;
            public string s;
        }

        private class Peer
        {
            public string Id;
            public ulong ClientId;
            public string Session;
            public readonly Outbox Out = new Outbox();
            public readonly Inbox In = new Inbox();
        }

        private struct Event
        {
            public NetworkEvent Type;
            public ulong ClientId;
            public byte[] Data;
        }

        private readonly Queue<Event> _events = new Queue<Event>();
        private readonly Dictionary<string, Peer> _byId = new Dictionary<string, Peer>();
        private readonly Dictionary<ulong, Peer> _byClient = new Dictionary<ulong, Peer>();
        private GameRoom _room;
        private bool _server;
        private ulong _nextClientId = 1;
        private float _nextFlush;
        // Client only: the host we connected to, our session and the hello timer
        private string _hostId;
        private string _session;
        private bool _welcomed;
        private float _helloStart, _nextHello;

        public override void Initialize(NetworkManager networkManager = null) => _manager = networkManager;

        public override bool StartServer()
        {
            if (Room == null || !Room.IsOpen || !Room.IsHost)
            {
                Debug.LogError("[Kruzic] KruzicTransport: StartHost/StartServer traži otvorenu sobu u kojoj ste domaćin");
                return false;
            }
            Attach(true);
            return true;
        }

        public override bool StartClient()
        {
            if (Room == null || !Room.IsOpen || Room.IsHost)
            {
                Debug.LogError("[Kruzic] KruzicTransport: StartClient traži otvorenu sobu u kojoj niste domaćin");
                return false;
            }
            Attach(false);
            _hostId = Room.HostId;
            _session = Guid.NewGuid().ToString("N");
            _welcomed = false;
            _helloStart = Time.realtimeSinceStartup;
            _nextHello = 0;
            var host = new Peer { Id = _hostId, ClientId = ServerClientId };
            _byId[_hostId] = host;
            _byClient[ServerClientId] = host;
            return true;
        }

        private void Attach(bool server)
        {
            Detach();
            _room = Room;
            _server = server;
            _events.Clear();
            _byId.Clear();
            _byClient.Clear();
            _nextClientId = 1;
            _room.On(Hello, OnHello);
            _room.On(Welcome, OnWelcome);
            _room.On(Bye, OnBye);
            _room.On(Data, OnData);
            _room.OnPlayersChanged += OnPlayersChanged;
            _room.OnClosed += OnClosed;
        }

        private void Detach()
        {
            if (_room == null) return;
            _room.Off(Hello, OnHello);
            _room.Off(Welcome, OnWelcome);
            _room.Off(Bye, OnBye);
            _room.Off(Data, OnData);
            _room.OnPlayersChanged -= OnPlayersChanged;
            _room.OnClosed -= OnClosed;
            _room = null;
        }

        public override void Send(ulong clientId, ArraySegment<byte> payload, NetworkDelivery networkDelivery)
        {
            if (_byClient.TryGetValue(clientId, out var peer)) peer.Out.Add(payload);
        }

        public override NetworkEvent PollEvent(out ulong clientId, out ArraySegment<byte> payload, out float receiveTime)
        {
            receiveTime = Time.realtimeSinceStartup;
            if (_events.Count == 0)
            {
                clientId = 0;
                payload = default(ArraySegment<byte>);
                return NetworkEvent.Nothing;
            }
            var e = _events.Dequeue();
            clientId = e.ClientId;
            payload = e.Data != null ? new ArraySegment<byte>(e.Data) : default(ArraySegment<byte>);
            return e.Type;
        }

        public override void DisconnectRemoteClient(ulong clientId)
        {
            if (!_server || !_byClient.TryGetValue(clientId, out var peer)) return;
            Flush(true); // Netcode sends the disconnect reason just before this
            SendTo(peer.Id, Bye, peer.Session);
            Forget(peer);
        }

        public override void DisconnectLocalClient()
        {
            if (_server || _room == null) return;
            Flush(true);
            if (_welcomed) SendTo(_hostId, Bye, _session);
            Shutdown();
        }

        // shortcut: no ping messages, Netcode only shows RTT in stats; measure hello->ok if a game needs it
        public override ulong GetCurrentRtt(ulong clientId) => 0;

        public override void Shutdown()
        {
            if (_room != null && _room.IsOpen)
            {
                Flush(true);
                foreach (var peer in _byId.Values.ToList())
                    if (_server || _welcomed) SendTo(peer.Id, Bye, _server ? peer.Session : _session);
            }
            Detach();
            _byId.Clear();
            _byClient.Clear();
            _events.Clear();
        }

        private void LateUpdate()
        {
            if (_room == null) return;
            if (!_server && !_welcomed)
            {
                var now = Time.realtimeSinceStartup;
                if (now - _helloStart > HelloTimeout)
                {
                    Debug.LogError("[Kruzic] KruzicTransport: domaćin nije odgovorio (da li je pokrenuo StartHost?)");
                    _events.Enqueue(new Event { Type = NetworkEvent.Disconnect, ClientId = ServerClientId });
                    Detach();
                    return;
                }
                if (now >= _nextHello)
                {
                    SendTo(_hostId, Hello, _session);
                    _nextHello = now + HelloEvery;
                }
            }
            Flush(false);
        }

        // Each message carries chunks for every peer with pending data. Unless forced, it stays
        // under the shell's message rate, so the room never closes with too_fast.
        private void Flush(bool force)
        {
            if (_room == null || !_room.IsOpen) return;
            var now = Time.realtimeSinceStartup;
            if (!force && now < _nextFlush) return;
            var sent = 0;
            while (force || sent < 3)
            {
                var sb = new StringBuilder();
                var to = new List<string>();
                var budget = MessageBudget;
                foreach (var peer in _byId.Values)
                {
                    if (peer.Out.Pending == 0 || (!_server && !_welcomed)) continue;
                    var n = Wire.BytesFor(budget, peer.Id);
                    if (n < 256) break;
                    var before = sb.Length;
                    Wire.Append(sb, peer.Id, peer.Out.Take(n));
                    budget -= sb.Length - before;
                    to.Add(peer.Id);
                }
                if (to.Count == 0) break;
                _room.Send(Data, JsonUtility.ToJson(new Packet { p = sb.ToString() }), to.ToArray());
                sent++;
            }
            if (sent > 0) _nextFlush = now + sent / MessagesPerSecond;
        }

        private void SendTo(string playerId, string type, string session)
        {
            _room.Send(type, JsonUtility.ToJson(new Packet { s = session }), new[] { playerId });
        }

        private static string SessionOf(string dataJson) => JsonUtility.FromJson<Packet>(dataJson)?.s;

        // Host: a client started Netcode. A new session from the same player is a restart.
        private void OnHello(string dataJson, string from)
        {
            if (!_server || !IsPlayer(from)) return;
            var session = SessionOf(dataJson);
            if (string.IsNullOrEmpty(session)) return;
            if (_byId.TryGetValue(from, out var known))
            {
                if (known.Session == session)
                {
                    SendTo(from, Welcome, session); // our first ok crossed a repeated hello
                    return;
                }
                Lost(known);
            }
            var peer = new Peer { Id = from, ClientId = _nextClientId++, Session = session };
            _byId[from] = peer;
            _byClient[peer.ClientId] = peer;
            SendTo(from, Welcome, session);
            _events.Enqueue(new Event { Type = NetworkEvent.Connect, ClientId = peer.ClientId });
        }

        private void OnWelcome(string dataJson, string from)
        {
            if (_server || _welcomed || from != _hostId || SessionOf(dataJson) != _session) return;
            _welcomed = true;
            _events.Enqueue(new Event { Type = NetworkEvent.Connect, ClientId = ServerClientId });
        }

        private void OnBye(string dataJson, string from)
        {
            if (!_byId.TryGetValue(from, out var peer)) return;
            if (_server ? SessionOf(dataJson) != peer.Session : SessionOf(dataJson) != _session) return;
            Lost(peer);
        }

        private void OnData(string dataJson, string from)
        {
            if (!_byId.TryGetValue(from, out var peer) || (!_server && !_welcomed)) return;
            var packet = JsonUtility.FromJson<Packet>(dataJson);
            if (packet == null || !Wire.Find(packet.p, _room.MyId, out var seq, out var data)) return;
            var frames = peer.In.Add(seq, data);
            if (frames == null)
            {
                Debug.LogWarning("[Kruzic] KruzicTransport: poruke su se izgubile (veza je pukla), prekidam vezu");
                SendTo(peer.Id, Bye, _server ? peer.Session : _session);
                Lost(peer);
                return;
            }
            foreach (var frame in frames)
                _events.Enqueue(new Event { Type = NetworkEvent.Data, ClientId = peer.ClientId, Data = frame });
        }

        private void OnPlayersChanged(GameRoomPlayer[] players)
        {
            // Netcode can't move a host: clients disconnect, then (followNewHost) restart on the room's new host
            if (!_server && _room.HostId != _hostId && _byId.TryGetValue(_hostId, out var host))
            {
                var room = _room;
                Lost(host);
                OnHostMigrated?.Invoke(room);
                var manager = _manager != null ? _manager : NetworkManager.Singleton;
                if (followNewHost && manager != null) StartCoroutine(room.RestartNetcode(manager));
                return;
            }
            foreach (var peer in _byId.Values.ToList())
                if (!IsPlayer(peer.Id)) Lost(peer);
        }

        private void OnClosed(string reason)
        {
            Debug.LogWarning($"[Kruzic] KruzicTransport: soba je zatvorena ({reason})");
            _events.Enqueue(_server
                ? new Event { Type = NetworkEvent.TransportFailure, ClientId = ServerClientId }
                : new Event { Type = NetworkEvent.Disconnect, ClientId = ServerClientId });
            Detach();
        }

        private bool IsPlayer(string id) => _room.Players.Any(p => p.id == id);

        private void Lost(Peer peer)
        {
            Forget(peer);
            _events.Enqueue(new Event { Type = NetworkEvent.Disconnect, ClientId = peer.ClientId });
            if (!_server) Detach();
        }

        private void Forget(Peer peer)
        {
            _byId.Remove(peer.Id);
            _byClient.Remove(peer.ClientId);
        }
    }

    public static class KruzicNetcode
    {
        /// <summary>Čeka da se Netcode ugasi (posle disconnect-a), pa ga ponovo pokreće u sobi.</summary>
        public static IEnumerator RestartNetcode(this GameRoom room, NetworkManager networkManager)
        {
            while (networkManager.IsListening || networkManager.ShutdownInProgress) yield return null;
            if (room.IsOpen) room.StartNetcode(networkManager);
        }

        /// <summary>
        /// Pokreće Netcode u sobi: domaćin sobe postaje host, ostali klijenti. Transport u
        /// NetworkManager-u mora biti KruzicTransport.
        /// </summary>
        public static bool StartNetcode(this GameRoom room, NetworkManager networkManager)
        {
            if (!(networkManager.NetworkConfig.NetworkTransport is KruzicTransport transport))
            {
                Debug.LogError("[Kruzic] NetworkManager ne koristi KruzicTransport");
                return false;
            }
            transport.Room = room;
            return room.IsHost ? networkManager.StartHost() : networkManager.StartClient();
        }
    }
}
