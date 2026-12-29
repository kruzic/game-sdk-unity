// The overlay's messages to and from the page, and what the Android build gets.
using System;
using System.IO;
using System.Xml;
using Kruzic.GameSDK;
using Kruzic.GameSDK.Editor;
using UnityEngine;
using UnityEngine.SceneManagement;

static class OverlayTest
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) fails++; }

    static void Main()
    {
        Check(KruzicOverlay.Message("GAME_READY", 0, null) == "{\"type\":\"GAME_READY\",\"requestId\":0}", "no payload");
        Check(KruzicOverlay.Message("GET_USER_DATA", 3, "{\"key\":\"a\"}") == "{\"type\":\"GET_USER_DATA\",\"requestId\":3,\"payload\":{\"key\":\"a\"}}", "payload as it is");

        var sdk = new KruzicSDK();
        KruzicSDK.MockServerSendMessage = (type, id, payload) => { };
        Func<string, string> answer = (data) => "{\"t\":\"sdk\",\"message\":{\"type\":\"RESPONSE\",\"requestId\":" + next++ + ",\"success\":true,\"data\":" + data + "}}";
        string got = "";
        sdk.GetData<string>("s", v => got = v);
        sdk.OnOverlayMessage(answer("\"2026-12-28T10:00:00Z\""));
        Check(got == "2026-12-28T10:00:00Z", "a text that looks like a date stays the same: " + got);
        int number = 0;
        sdk.GetData<int>("n", v => number = v);
        sdk.OnOverlayMessage(answer("42"));
        Check(number == 42, "a number");
        string error = "";
        sdk.GetData<string>("s", (v, e) => { got = v; error = e; });
        sdk.OnOverlayMessage(answer("null"));
        Check(got == null && error == null, "nothing saved");
        sdk.GetData<string>("s", (v, e) => error = e);
        sdk.OnOverlayMessage("{\"t\":\"sdk\",\"message\":{\"type\":\"RESPONSE\",\"requestId\":" + next++ + ",\"success\":false,\"error\":\"offline\"}}");
        Check(error == "offline", "an error");

        string paused = null;
        sdk.OnPause += reason => paused = reason;
        sdk.OnOverlayMessage("{\"t\":\"sdk\",\"message\":{\"type\":\"EVENT\",\"event\":\"PAUSE\",\"data\":{\"reason\":\"menu\"}}}");
        Check(paused == "menu", "an event");

        string player = null;
        sdk.OnUserChanged += id => player = id ?? "guest";
        next++; // WATCH_USER
        sdk.OnOverlayMessage("{\"t\":\"sdk\",\"message\":{\"type\":\"EVENT\",\"event\":\"USER_CHANGED\",\"data\":{\"userId\":\"u1\"}}}");
        Check(player == "u1", "a new player");

        bool? opened = null;
        sdk.OpenPanel("achievements", o => opened = o);
        sdk.OnOverlayMessage(answer("[\"panel\"]"));
        sdk.OnOverlayMessage(answer("{\"opened\":true}"));
        Check(opened == true, "the panel opens");

        int late = 0;
        sdk.GetData<int>("n", v => late++);
        sdk.OnOverlayMessage("{\"t\":\"restart\"}");
        sdk.OnOverlayMessage(answer("1"));
        Check(SceneManager.Loaded == 0 && late == 0, "a new player starts the game over, and old questions get no answer");

        Android();
        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        Environment.Exit(fails);
    }
    static int next = 1;

    static void Android()
    {
        var root = Path.Combine(Path.GetTempPath(), "kruzic-gradle-" + Guid.NewGuid().ToString("N"));
        var library = Path.Combine(root, "unityLibrary");
        Directory.CreateDirectory(Path.Combine(library, "src", "main"));
        File.WriteAllText(Path.Combine(library, "build.gradle"), "apply plugin: 'com.android.library'\n");
        File.WriteAllText(Path.Combine(library, "src", "main", "AndroidManifest.xml"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\"><uses-permission android:name=\"android.permission.INTERNET\"/><application><activity android:name=\"com.unity3d.player.UnityPlayerActivity\"/></application></manifest>");
        Application.identifier = "rs.studio.Taxi_Mania";
        // Unity can build twice into the same folder
        for (var i = 0; i < 2; i++) new KruzicOverlayAndroid().OnPostGenerateGradleAndroidProject(library);

        Check(File.Exists(Path.Combine(library, "src/main/java/rs/kruzic/overlay/KruzicUnity.java")) && File.Exists(Path.Combine(library, "src/main/assets/kruzic-overlay.html")), "the Java and the page are in the project");
        Check(File.ReadAllText(Path.Combine(library, "build.gradle")).Split(new[] { "credentials-play-services-auth" }, 0).Length == 2, "the libraries are added once");
        Check(File.ReadAllText(Path.Combine(root, "gradle.properties")).Contains("android.useAndroidX=true"), "AndroidX is on");

        var xml = new XmlDocument();
        xml.Load(Path.Combine(library, "src/main/AndroidManifest.xml"));
        var ns = new XmlNamespaceManager(xml.NameTable);
        ns.AddNamespace("a", "http://schemas.android.com/apk/res/android");
        Check(xml.SelectNodes("//uses-permission[@a:name='android.permission.INTERNET']", ns).Count == 1, "a permission that was there is not added again");
        Check(xml.SelectSingleNode("//application/meta-data[@a:name='rs.kruzic.GAME_ID']/@a:value", ns).Value == "12345", "the game's id");
        var links = xml.SelectNodes("//activity[@a:name='rs.kruzic.overlay.SignInReturnActivity']/intent-filter/data/@a:scheme", ns);
        Check(links.Count == 1 && links[0].Value == "rs.studio.taxi-mania", "the browser finds the way back: " + links[0].Value);
        Directory.Delete(root, true);
    }
}
