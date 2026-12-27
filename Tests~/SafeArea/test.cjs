// KruzicSafeInsets in a real browser: node test.cjs (needs playwright with Chromium).
const assert = require("node:assert");
const { readFileSync } = require("node:fs");
const { chromium } = require("playwright");
const jslib = readFileSync(`${__dirname}/../../Runtime/Plugins/KruzicSDK.jslib`, "utf8");

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 400, height: 800 } });
  await page.setContent(`<body style="margin:0"><canvas style="position:fixed;left:0;top:0;width:100%;height:100%"></canvas>`);
  await page.evaluate((src) => {
    window.HEAPF32 = new Float32Array(8);
    window.Module = { canvas: document.querySelector("canvas") };
    new Function("autoAddDeps", "mergeInto", "LibraryManager", src)(() => {}, (_, l) => (window.lib = l), {});
  }, jslib);
  const read = () => page.evaluate(() => (lib.KruzicSafeInsets(16), [...HEAPF32.slice(4)].map((n) => +n.toFixed(4))));
  const set = (vars) => page.evaluate((v) => { for (const k in v) document.documentElement.style.setProperty(`--kruzic-safe-area-inset-${k}`, v[k] + "px"); }, vars);

  assert.deepStrictEqual(await read(), [0, 0, 0, 0]); // no notch
  await set({ top: 60, bottom: 40, left: 0, right: 0 }); // the Kružić app, upright
  assert.deepStrictEqual(await read(), [0, 0.05, 0, 0.075]);
  await page.setViewportSize({ width: 800, height: 400 }); // rotated
  await set({ top: 0, bottom: 20, left: 60, right: 60 });
  assert.deepStrictEqual(await read(), [0.075, 0.05, 0.075, 0]);
  await page.evaluate(() => { Module.canvas.style.left = "100px"; Module.canvas.style.width = "600px"; }); // canvas already clear of it
  assert.deepStrictEqual(await read(), [0, 0.05, 0, 0]);

  // The browser's own value, without Kružić
  await page.evaluate(() => { document.documentElement.removeAttribute("style"); Module.canvas.style.left = "0"; Module.canvas.style.width = "100%"; });
  const cdp = await page.context().newCDPSession(page);
  await cdp.send("Emulation.setSafeAreaInsetsOverride", { insets: { top: 0, left: 40, bottom: 20, right: 0 } });
  assert.deepStrictEqual(await read(), [0.05, 0.05, 0, 0]);
  await browser.close();
  console.log("ALL PASSED (safe area)");
})().catch((e) => { console.error(e); process.exit(1); });
