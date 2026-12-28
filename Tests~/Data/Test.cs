// GetData against the platform's answers: no save, a failed load, and what SetData wrote.
using System;
using Kruzic.GameSDK;
using UnityEngine;

class Player { public int level; }

static class DataTest
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) fails++; }

    static void Main()
    {
        var sdk = new KruzicSDK();
        SDKResponse answer = null;
        KruzicSDK.MockServerSendMessage = (type, id, payload) =>
        {
            answer.requestId = id;
            sdk.OnMessageReceived(JsonUtility.ToJson(answer));
        };
        Player got = null;
        string err = null;
        int calls = 0;
        Action<bool, string, string> load = (success, data, error) =>
        {
            answer = new SDKResponse { success = success, data = data, error = error };
            calls = 0;
            sdk.GetData<Player>("player", (d, e) => { got = d; err = e; calls++; });
        };

        load(true, null, null);
        Check(got == null && err == null && calls == 1, "no save: no data, no error");
        load(false, null, "offline");
        Check(got == null && err == "offline" && calls == 1, "failed load: the error");
        load(true, "\"{\\\"level\\\":5}\"", null);
        Check(got != null && got.level == 5 && err == null, "what SetData wrote (JSON text)");
        load(true, "{\"level\":5}", null);
        Check(got != null && got.level == 5, "an object");
        load(true, "0", null);
        Check(got == null && err != null, "a save that isn't this class is an error, not \"no save\"");

        answer = new SDKResponse { success = false, error = "offline" };
        int old = 0;
        sdk.GetData<Player>("player", d => old += d == null ? 1 : 100);
        Check(old == 1, "the old callback still gets null once");

        // A leaderboard field takes only a number
        string sent = null;
        KruzicSDK.MockServerSendMessage = (type, id, payload) =>
        {
            sent = payload;
            sdk.OnMessageReceived(JsonUtility.ToJson(new SDKResponse { requestId = id, success = true }));
        };
        sdk.SaveHighScore(1200);
        Check(sent == "{\"key\":\"highscore\",\"value\":1200}", "SaveHighScore sends a number: " + sent);
        sdk.SetData("name", "Ana");
        Check(sent == "{\"key\":\"name\",\"value\":\"Ana\"}", "SetData sends text: " + sent);
        sdk.SetData("player", new Player { level = 5 });
        Check(sent == "{\"key\":\"player\",\"value\":\"{\\\"level\\\":5}\"}", "SetData sends a class as JSON text: " + sent);

        Func<bool, string, string> high = (success, data) =>
        {
            KruzicSDK.MockServerSendMessage = (type, id, payload) =>
                sdk.OnMessageReceived(JsonUtility.ToJson(new SDKResponse { requestId = id, success = success, data = data, error = success ? null : "offline" }));
            string result = null;
            sdk.GetHighScore((score, e) => result += score + (e == null ? "" : " error"));
            return result;
        };
        Check(high(true, "1200") == "1200", "high score: a number");
        Check(high(true, "{\"score\":7}") == "7", "high score saved before 0.20.1");
        Check(high(true, "\"{\\\"score\\\":7}\"") == "7", "high score saved before 0.20.1, as text");
        Check(high(true, null) == "0", "no high score yet");
        Check(high(false, null) == "0 error", "failed load of the high score");

        Func<bool, string, string> level = (success, data) =>
        {
            KruzicSDK.MockServerSendMessage = (type, id, payload) =>
                sdk.OnMessageReceived(JsonUtility.ToJson(new SDKResponse { requestId = id, success = success, data = data, error = success ? null : "offline" }));
            string result = null;
            sdk.GetData<int>("level", (value, e) => result = value + (e == null ? "" : " error"));
            return result;
        };
        Check(level(true, "2") == "2", "GetData<int> reads a number");
        Check(level(true, null) == "0", "GetData<int> without a save");
        Check(level(false, null) == "0 error", "GetData<int> after a failed load");
        Check(level(true, "{\"level\":5}") == "0 error", "GetData<int> of an object is an error");

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        Environment.Exit(fails);
    }
}
