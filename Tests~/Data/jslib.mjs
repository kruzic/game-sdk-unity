// What the bridge hands to Unity for each saved value.
import assert from "node:assert";
import { readFileSync } from "node:fs";

let lib, listener, sent;
new Function("autoAddDeps", "mergeInto", "LibraryManager", "window", "Module", "UTF8ToString",
  readFileSync(new URL("../../Runtime/Plugins/KruzicSDK.jslib", import.meta.url), "utf8")
    .replace("autoAddDeps(", "globalThis.KruzicState = KruzicSDKPlugin.$KruzicState; autoAddDeps("),
)(() => {}, (_, l) => (lib = l), {}, { addEventListener: (_, f) => (listener = f), parent: { postMessage() {} } },
  { SendMessage: (_, __, json) => (sent = JSON.parse(json)) }, (s) => s);
lib.KruzicSendMessage("GET_USER_DATA", 1, "");
for (const [data, want] of [[0, "0"], [false, "false"], ["", '""'], [null, null], [undefined, null], [{ a: 1 }, '{"a":1}']]) {
  listener({ data: { type: "RESPONSE", requestId: 1, success: true, data } });
  assert.strictEqual(sent.data, want);
}
console.log("ALL PASSED (jslib)");
