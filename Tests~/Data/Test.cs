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

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        Environment.Exit(fails);
    }
}
