const assert = require("node:assert");
const { readFileSync } = require("node:fs");
const { chromium } = require("playwright");

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 400, height: 800 } });
  await page.setContent(`<body style="margin:0"><canvas style="position:fixed;left:0;top:0;width:100%;height:100%"></canvas>`);
  await page.addScriptTag({ content: readFileSync(process.argv[2], "utf8") });
  await page.evaluate(async () => {
    const canvas = document.querySelector("canvas");
    window.unity = await createUnity({ canvas });
    window.fit = () => { const b = canvas.getBoundingClientRect(); canvas.width = b.width * 2; canvas.height = b.height * 2; }; // a 2x screen
    window.fit();
    unity.ccall("start", null, ["number"], [1]);
  });
  // Rect: x, y (from the bottom), width, height in Unity's pixels
  const read = () => page.evaluate(() => { const p = unity.ccall("read", "number") >> 2; return [...unity.HEAPF32.slice(p, p + 4)]; });
  const set = (vars) => page.evaluate((v) => { for (const k in v) document.documentElement.style.setProperty(`--kruzic-safe-area-inset-${k}`, v[k] + "px"); }, vars);

  assert.deepStrictEqual(await read(), [0, 0, 800, 1600]); // no notch: the engine's answer
  await set({ top: 60, bottom: 40, left: 0, right: 0 }); // the Kružić app, upright
  assert.deepStrictEqual(await read(), [0, 80, 800, 1400]);
  // Before Unity's first frame: the engine knows the screen, the canvas still has the default 300x150
  await page.evaluate(() => { unity.screen = [800, 1600]; unity.canvas.width = 300; unity.canvas.height = 150; });
  assert.deepStrictEqual(await read(), [0, 80, 800, 1400]);
  await page.evaluate(() => { unity.screen = null; fit(); });
  await page.setViewportSize({ width: 800, height: 400 }); // rotated
  await set({ top: 0, bottom: 20, left: 60, right: 50 });
  await page.evaluate(() => fit());
  assert.deepStrictEqual(await read(), [120, 40, 1380, 760]);
  await page.evaluate(() => { unity.canvas.style.left = "100px"; unity.canvas.style.width = "600px"; fit(); }); // canvas already clear of the sides
  assert.deepStrictEqual(await read(), [0, 40, 1200, 760]);

  // The browser's own value, without Kružić
  await page.evaluate(() => { document.documentElement.removeAttribute("style"); unity.canvas.style.left = "0"; unity.canvas.style.width = "100%"; fit(); });
  const cdp = await page.context().newCDPSession(page);
  await cdp.send("Emulation.setSafeAreaInsetsOverride", { insets: { top: 0, left: 40, bottom: 20, right: 0 } });
  assert.deepStrictEqual(await read(), [80, 40, 1520, 760]);

  // A Unity that names it differently: nothing is hooked, nothing breaks
  await page.evaluate(async () => { window.unity = await createUnity({ canvas: document.querySelector("canvas") }); unity.ccall("start", null, ["number"], [0]); });
  assert.deepStrictEqual(await read(), [0, 0, 0, 0]);
  await browser.close();
  console.log("ALL PASSED (safe area)");
})().catch((e) => { console.error(e); process.exit(1); });
