using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kruzic.GameSDK;
using Kruzic.GameSDK.Netcode;
using Unity.Netcode;
using UnityEngine;

class Node {
  public string Id; public KruzicSDK Sdk; public GameRoom Room; public KruzicTransport T;
  public List<(NetworkEvent e, ulong c, byte[] d)> Got = new List<(NetworkEvent, ulong, byte[])>();
  public int Sent;
}
static class Program {
  static Dictionary<string, Node> nodes = new Dictionary<string, Node>();
  static Node current;
  static Queue<(Node to, string msg)> wire = new Queue<(Node, string)>();
  public static Func<string, string, bool> Drop = (to, type) => false;
  static int fails;
  static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) fails++; }

  static void Main() {
    KruzicSDK.MockServerSendMessage = (type, id, payload) => {
      if (type != "ROOMS_SEND") return;
      current.Sent++;
      var toAt = payload.LastIndexOf(",\"to\":[");
      var head = "{\"type\":";
      var typeEnd = payload.IndexOf(",\"data\":");
      var msgType = JsonUtility.FromJson<string>(payload.Substring(head.Length, typeEnd - head.Length));
      var data = payload.Substring(typeEnd + 8, toAt - typeEnd - 8);
      var to = JsonUtility.FromJson<string[]>(payload.Substring(toAt + 6, payload.Length - toAt - 7));
      if (data.Length > GameRoom.MaxData) throw new Exception("over MaxData");
      foreach (var t in to) {
        if (Drop(t, msgType)) continue;
        wire.Enqueue((nodes[t], JsonUtility.ToJson(new Msg { type = msgType, data = data, from = current.Id })));
      }
    };
    var players = "[{\"id\":\"A\",\"username\":\"a\",\"avatarUrl\":\"\"},{\"id\":\"B:x\",\"username\":\"b\",\"avatarUrl\":\"\"},{\"id\":\"C\",\"username\":\"c\",\"avatarUrl\":\"\"}]";
    foreach (var id in new[] { "A", "B:x", "C" }) {
      var n = new Node { Id = id, Sdk = new KruzicSDK(), T = new KruzicTransport() };
      current = n;
      var snap = JsonUtility.FromJson<RoomSnapshot>("{\"code\":\"R\",\"me\":\"" + id + "\",\"hostId\":\"A\",\"maxPlayers\":4,\"state\":\"null\",\"players\":" + players + "}");
      n.Room = (GameRoom)typeof(GameRoom).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)[0].Invoke(new object[] { n.Sdk, snap, "invite" });
      n.T.Room = n.Room;
      nodes[id] = n;
    }
    Node A = nodes["A"], B = nodes["B:x"], C = nodes["C"];
    var nm = new NetworkManager(); nm.NetworkConfig.NetworkTransport = A.T;

    // Clients start before the host: their hellos repeat until the host answers
    current = B; Check(B.T.StartClient(), "B starts client");
    current = C; Check(C.T.StartClient(), "C starts client");
    current = A; Check(!A.T.StartClient(), "host can't start as client");
    Tick(3);
    Check(A.Got.Count == 0 && B.Got.Count == 0, "nothing connects before the host starts");
    current = A; Check(A.Room.StartNetcode(nm), "A starts host via StartNetcode");
    Tick(1.5f);
    var conns = A.Got.Where(g => g.e == NetworkEvent.Connect).Select(g => g.c).ToList();
    Check(conns.Count == 2 && conns.Distinct().Count() == 2 && !conns.Contains(0UL), "host sees two clients with distinct non-zero ids");
    Check(B.Got.Count(g => g.e == NetworkEvent.Connect && g.c == 0) == 1 && C.Got.Count(g => g.e == NetworkEvent.Connect) == 1, "clients connect to the server exactly once");
    var bId = conns[0]; var cId = conns[1];
    A.Got.Clear(); B.Got.Clear(); C.Got.Clear();

    // Data both ways, one big payload chunked across messages, order kept
    var rnd = new System.Random(1);
    var big = new byte[100000]; rnd.NextBytes(big);
    var smalls = Enumerable.Range(0, 50).Select(i => new byte[] { (byte)i, 1, 2 }).ToList();
    current = A;
    A.T.Send(bId, new ArraySegment<byte>(new byte[] { 9 }), NetworkDelivery.Unreliable);
    A.T.Send(bId, new ArraySegment<byte>(big), NetworkDelivery.ReliableFragmentedSequenced);
    foreach (var s in smalls) A.T.Send(cId, new ArraySegment<byte>(s), NetworkDelivery.Reliable);
    current = B; B.T.Send(0, new ArraySegment<byte>(new byte[0]), NetworkDelivery.Reliable); B.T.Send(0, new ArraySegment<byte>(new byte[] { 7, 7 }), NetworkDelivery.Reliable);
    Tick(3);
    var bd = B.Got.Where(g => g.e == NetworkEvent.Data).ToList();
    Check(bd.Count == 2 && bd[0].d.SequenceEqual(new byte[] { 9 }) && bd[1].d.SequenceEqual(big), "B gets the 100 KB payload intact and in order");
    var cd = C.Got.Where(g => g.e == NetworkEvent.Data).ToList();
    Check(cd.Count == 50 && cd.Select((g, i) => g.d[0] == i).All(x => x), "C gets 50 small payloads in order");
    var ad = A.Got.Where(g => g.e == NetworkEvent.Data).ToList();
    Check(ad.Count == 2 && ad.All(g => g.c == bId) && ad[0].d.Length == 0 && ad[1].d.SequenceEqual(new byte[] { 7, 7 }), "host gets B's payloads (incl. empty) tagged with B's id");

    // Rate: a host sending every frame at 60 fps stays under the shell's 30 messages a second
    A.Sent = 0;
    for (int f = 0; f < 120; f++) {
      current = A; A.T.Send(bId, new ArraySegment<byte>(new byte[200]), NetworkDelivery.Unreliable); A.T.Send(cId, new ArraySegment<byte>(new byte[200]), NetworkDelivery.Unreliable);
      Step(1f / 60);
    }
    Console.WriteLine("     host messages in 2 s at 60 fps: " + A.Sent);
    Check(A.Sent <= 52, "host sends at most ~25 messages a second");
    Tick(1);
    Check(B.Got.Count(g => g.e == NetworkEvent.Data) == 2 + 120 && C.Got.Count(g => g.e == NetworkEvent.Data) == 50 + 120, "every rate-limited payload still arrives");

    // A lost message (relay reconnect) breaks the link instead of corrupting Netcode
    Drop = (to, type) => to == "B:x" && type == "ngo";
    current = A; A.T.Send(bId, new ArraySegment<byte>(new byte[] { 1 }), NetworkDelivery.Reliable); Tick(0.2f);
    Drop = (to, type) => false;
    A.Got.Clear(); B.Got.Clear();
    current = A; A.T.Send(bId, new ArraySegment<byte>(new byte[] { 2 }), NetworkDelivery.Reliable); Tick(0.5f);
    Check(B.Got.Count == 1 && B.Got[0].e == NetworkEvent.Disconnect && B.Got[0].c == 0, "B disconnects on a gap");
    Check(A.Got.Count == 1 && A.Got[0].e == NetworkEvent.Disconnect && A.Got[0].c == bId, "host hears B is gone");

    // B restarts Netcode in the same room: a new session, a new client id
    A.Got.Clear(); B.Got.Clear();
    current = B; Check(B.T.StartClient(), "B starts again"); Tick(1.5f);
    var bId2 = A.Got.Where(g => g.e == NetworkEvent.Connect).Select(g => g.c).FirstOrDefault();
    Check(bId2 != 0 && bId2 != bId && B.Got.Any(g => g.e == NetworkEvent.Connect), "B reconnects with a fresh id");

    // Client leaves cleanly
    A.Got.Clear();
    current = C; C.T.Send(0, new ArraySegment<byte>(new byte[] { 5 }), NetworkDelivery.Reliable); C.T.DisconnectLocalClient(); Tick(0.5f);
    Check(A.Got.Count == 2 && A.Got[0].e == NetworkEvent.Data && A.Got[1].e == NetworkEvent.Disconnect && A.Got[1].c == cId, "C's last payload arrives before its disconnect");

    // Host kicks B; B hears a disconnect after the last payload
    B.Got.Clear();
    current = A; A.T.Send(bId2, new ArraySegment<byte>(new byte[] { 6 }), NetworkDelivery.Reliable); A.T.DisconnectRemoteClient(bId2); Tick(0.5f);
    Check(B.Got.Count == 2 && B.Got[0].e == NetworkEvent.Data && B.Got[1].e == NetworkEvent.Disconnect, "kicked B gets the last payload, then a disconnect");

    // Host leaves: the room's next player (B) becomes the Netcode host and C follows it
    A.Got.Clear(); B.Got.Clear(); C.Got.Clear();
    current = B; B.T.StartClient(); current = C; C.T.StartClient(); Tick(1.5f);
    Check(A.Got.Count(g => g.e == NetworkEvent.Connect) == 2, "B and C connected again");
    var migrated = new List<string>();
    B.T.OnHostMigrated += r => migrated.Add("B" + r.IsHost); C.T.OnHostMigrated += r => migrated.Add("C" + r.IsHost);
    var nmB = new NetworkManager(); nmB.NetworkConfig.NetworkTransport = B.T; B.T.Initialize(nmB); nmB.IsListening = true;
    var nmC = new NetworkManager(); nmC.NetworkConfig.NetworkTransport = C.T; C.T.Initialize(nmC); nmC.IsListening = true;
    B.Got.Clear(); C.Got.Clear(); MonoBehaviour.Started.Clear();
    var pl = "{\"hostId\":\"B:x\",\"players\":[{\"id\":\"B:x\",\"username\":\"b\",\"avatarUrl\":\"\"},{\"id\":\"C\",\"username\":\"c\",\"avatarUrl\":\"\"}]}";
    current = B; B.Room.HandleEvent("ROOMS_PLAYERS", pl); Poll(B);
    current = C; C.Room.HandleEvent("ROOMS_PLAYERS", pl); Poll(C);
    Check(C.Got.Count == 1 && C.Got[0].e == NetworkEvent.Disconnect && C.Got[0].c == 0, "client disconnects when the host leaves the room");
    Check(migrated.Contains("BTrue") && migrated.Contains("CFalse"), "OnHostMigrated fires, B is the new host");
    var restarts = MonoBehaviour.Started.Where(e => e.GetType().Name.Contains("RestartNetcode")).ToList();
    Check(restarts.Count == 2, "both start a restart");
    // Netcode shuts down after the disconnect; the restart waits for that
    current = B; var rb = restarts[0]; rb.MoveNext(); Check(!B.T.GetType().GetField("_server", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(B.T).Equals(true), "restart waits while Netcode is still running");
    nmB.IsListening = false; nmC.IsListening = false;
    current = C; restarts[1].MoveNext(); // C starts first; its hellos wait for B
    current = B; rb.MoveNext();
    B.Got.Clear(); C.Got.Clear(); Tick(1.5f);
    Check(B.Got.Count(g => g.e == NetworkEvent.Connect && g.c != 0) == 1 && C.Got.Count(g => g.e == NetworkEvent.Connect && g.c == 0) == 1, "C connects to B, the new host");
    current = C; C.T.Send(0, new ArraySegment<byte>(new byte[] { 42 }), NetworkDelivery.Reliable); Tick(0.5f);
    Check(B.Got.Any(g => g.e == NetworkEvent.Data && g.d[0] == 42), "data flows to the new host");
    current = A; A.Room.HandleEvent("ROOMS_PLAYERS", "{\"hostId\":\"A\",\"players\":[{\"id\":\"A\",\"username\":\"a\",\"avatarUrl\":\"\"}]}"); Poll(A);
    Check(A.Got.Count(g => g.e == NetworkEvent.Disconnect) == 2, "old host drops clients who left its room");
    A.Got.Clear();

    // Room closes under the host
    A.Got.Clear();
    current = A; A.Room.HandleEvent("ROOMS_CLOSED", "{\"reason\":\"lost\"}"); Poll(A);
    Check(A.Got.Count == 1 && A.Got[0].e == NetworkEvent.TransportFailure, "host gets TransportFailure when the room closes");

    // Packing
    var sb = new System.Text.StringBuilder(); Wire.Append(sb, "a:b", "3:AAEC"); Wire.Append(sb, "c", "0:/w==");
    Check(Wire.Find(sb.ToString(), "a:b", out var sq, out var dd) && sq == 3 && dd.SequenceEqual(new byte[] { 0, 1, 2 }), "ids with ':' unpack");
    Check(!Wire.Find(sb.ToString(), "b", out sq, out dd), "other ids don't match");
    Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
    Environment.Exit(fails);
  }

  static void Step(float dt) {
    Time.realtimeSinceStartup += dt;
    foreach (var n in nodes.Values) { current = n; typeof(KruzicTransport).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(n.T, null); }
    while (wire.Count > 0) { var (to, msg) = wire.Dequeue(); current = to; to.Room.HandleEvent("ROOMS_MESSAGE", msg); }
    foreach (var n in nodes.Values) Poll(n);
  }
  static void Tick(float seconds) { for (float t = 0; t < seconds; t += 0.05f) Step(0.05f); }
  static void Poll(Node n) {
    current = n;
    while (true) { var e = n.T.PollEvent(out var c, out var p, out var _); if (e == NetworkEvent.Nothing) break; n.Got.Add((e, c, p.Array == null ? null : p.ToArray())); }
  }
}
[Serializable] class Msg { public string type; public string data; public string from; }
