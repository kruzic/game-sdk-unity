// Test-only stand-ins for the UnityEngine and Unity.Netcode types the SDK uses.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
namespace UnityEngine {
  public class Object { public static void Destroy(Object o) {} public static void DontDestroyOnLoad(Object o) {} }
  public class Component : Object { public GameObject gameObject; }
  public class Behaviour : Component { public bool enabled = true; }
  public class MonoBehaviour : Behaviour { public static List<IEnumerator> Started = new List<IEnumerator>(); public Coroutine StartCoroutine(IEnumerator e) { Started.Add(e); return null; } }
  public class Coroutine {}
  public class GameObject : Object { public string name = ""; public GameObject(string n) {} public T AddComponent<T>() where T : new() { return new T(); } }
  public class WaitForSecondsRealtime { public WaitForSecondsRealtime(float s) {} }
  public class TooltipAttribute : Attribute { public TooltipAttribute(string s) {} }
  public class AddComponentMenu : Attribute { public AddComponentMenu(string s) {} }
  public class SerializeField : Attribute {}
  public static class Time { public static float realtimeSinceStartup, timeScale = 1; }
  public static class Application { public static bool isEditor; public static string absoluteURL = ""; public static string identifier = ""; }
  public static class Debug {
    public static List<string> Logs = new List<string>();
    public static void Log(object o) { Logs.Add("" + o); }
    public static void LogWarning(object o) { Logs.Add("W " + o); }
    public static void LogError(object o) { Logs.Add("E " + o); }
  }
  // Test-only JsonUtility: public fields, nested objects and arrays
  public static class JsonUtility {
    public static string ToJson(object o) { var sb = new StringBuilder(); W(sb, o); return sb.ToString(); }
    static void W(StringBuilder sb, object v) {
      if (v == null) { sb.Append("null"); return; }
      var t = v.GetType();
      if (v is string s) { Q(sb, s); return; }
      if (v is bool b) { sb.Append(b ? "true" : "false"); return; }
      if (t.IsPrimitive) { sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
      if (v is Array a) { sb.Append('['); for (int i = 0; i < a.Length; i++) { if (i > 0) sb.Append(','); W(sb, a.GetValue(i)); } sb.Append(']'); return; }
      sb.Append('{'); var first = true;
      foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) { if (!first) sb.Append(','); first = false; Q(sb, f.Name); sb.Append(':'); var fv = f.GetValue(v); if (fv == null && f.FieldType == typeof(string)) sb.Append("\"\""); else W(sb, fv); }
      sb.Append('}');
    }
    static void Q(StringBuilder sb, string s) { sb.Append('"'); foreach (var c in s) { if (c == '"') sb.Append("\\\""); else if (c == '\\') sb.Append("\\\\"); else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); } sb.Append('"'); }
    public static T FromJson<T>(string json) { int i = 0; return (T)Conv(P(json, ref i), typeof(T)); }
    static object Conv(object v, Type t) {
      if (v == null) return null;
      if (t == typeof(string)) return v as string;
      if (t == typeof(int)) return Convert.ToInt32(v); if (t == typeof(float)) return Convert.ToSingle(v); if (t == typeof(bool)) return (bool)v;
      if (t.IsArray) { var l = (List<object>)v; var a = Array.CreateInstance(t.GetElementType(), l.Count); for (int i = 0; i < l.Count; i++) a.SetValue(Conv(l[i], t.GetElementType()), i); return a; }
      var d = (Dictionary<string, object>)v; var o = Activator.CreateInstance(t, true);
      foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) if (d.TryGetValue(f.Name, out var fv)) f.SetValue(o, Conv(fv, f.FieldType));
      return o;
    }
    static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
    static object P(string s, ref int i) {
      Ws(s, ref i); var c = s[i];
      if (c == '{') { i++; var d = new Dictionary<string, object>(); Ws(s, ref i); if (s[i] == '}') { i++; return d; }
        while (true) { Ws(s, ref i); var k = (string)P(s, ref i); Ws(s, ref i); i++; d[k] = P(s, ref i); Ws(s, ref i); if (s[i++] == '}') return d; } }
      if (c == '[') { i++; var l = new List<object>(); Ws(s, ref i); if (s[i] == ']') { i++; return l; }
        while (true) { l.Add(P(s, ref i)); Ws(s, ref i); if (s[i++] == ']') return l; } }
      if (c == '"') { i++; var sb = new StringBuilder(); while (s[i] != '"') { if (s[i] == '\\') { i++; var e = s[i]; if (e == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; } else sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e); } else sb.Append(s[i]); i++; } i++; return sb.ToString(); }
      if (s.Substring(i).StartsWith("true")) { i += 4; return true; } if (s.Substring(i).StartsWith("false")) { i += 5; return false; } if (s.Substring(i).StartsWith("null")) { i += 4; return null; }
      var st = i; while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++; return double.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
    }
  }
}
namespace UnityEngine.Scripting { public class PreserveAttribute : Attribute {} }
namespace UnityEngine.SceneManagement { public static class SceneManager { public static int Loaded = -1; public static void LoadScene(int i) { Loaded = i; } } }
namespace Unity.Netcode {
  public enum NetworkEvent { Data, Connect, Disconnect, TransportFailure, Nothing }
  public enum NetworkDelivery { Unreliable, UnreliableSequenced, Reliable, ReliableSequenced, ReliableFragmentedSequenced }
  public abstract class NetworkTransport : UnityEngine.MonoBehaviour {
    public abstract ulong ServerClientId { get; }
    public virtual bool IsSupported => true;
    public abstract void Send(ulong clientId, ArraySegment<byte> payload, NetworkDelivery networkDelivery);
    public abstract NetworkEvent PollEvent(out ulong clientId, out ArraySegment<byte> payload, out float receiveTime);
    public abstract bool StartClient();
    public abstract bool StartServer();
    public abstract void DisconnectRemoteClient(ulong clientId);
    public abstract void DisconnectLocalClient();
    public abstract ulong GetCurrentRtt(ulong clientId);
    public abstract void Shutdown();
    public abstract void Initialize(NetworkManager networkManager = null);
  }
  public class NetworkConfig { public NetworkTransport NetworkTransport; }
  public class NetworkManager : UnityEngine.MonoBehaviour {
    public static NetworkManager Singleton;
    public NetworkConfig NetworkConfig = new NetworkConfig();
    public bool IsListening, ShutdownInProgress;
    public bool StartHost() { return IsListening = NetworkConfig.NetworkTransport.StartServer(); }
    public bool StartClient() { return IsListening = NetworkConfig.NetworkTransport.StartClient(); }
  }
}
