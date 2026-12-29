// The Unity types that the overlay uses and ../Netcode/Stubs.cs leaves out.
namespace UnityEditor.Android { public interface IPostGenerateGradleAndroidProject { int callbackOrder { get; } void OnPostGenerateGradleAndroidProject(string path); } }
namespace Kruzic.GameSDK.Editor {
  // Stands in for Editor/KruzicOverlaySettings.cs, which needs the Editor
  public class KruzicOverlaySettings {
    public string gameId = "";
    public static KruzicOverlaySettings Load() => new KruzicOverlaySettings { gameId = "12345" };
    internal static string PackagePath(string name) => System.IO.Path.Combine("..", "..", "Overlay~", name);
  }
}
