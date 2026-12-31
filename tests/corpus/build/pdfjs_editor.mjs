// Drives pdf.js's own annotation editor in Chromium, as a reader of a document would with a mouse and a keyboard, and
// saves what it writes: `node pdfjs_editor.mjs <folder with node_modules/pdfjs-dist> <source.pdf> <target.pdf>`.
//
// pdf.js is the version the integration tests' referee pins (Referees/pdfjs/package-lock.json); Playwright and its
// Chromium are the machine's, like the Chromium the other documents are printed with. Nothing is fetched: the page and
// pdf.js are served from this process.

import { execFileSync } from "node:child_process";
import { readFile, writeFile } from "node:fs/promises";
import { createServer } from "node:http";
import { createRequire } from "node:module";
import { extname, join, normalize } from "node:path";

const [modules, source, target] = process.argv.slice(2);
const { chromium } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_MODULE ?? join(execFileSync("npm", ["root", "-g"], { encoding: "utf8" }).trim(), "playwright"));

const PAGE = `<!DOCTYPE html><meta charset="utf-8">
<link rel="stylesheet" href="/pdfjs/web/pdf_viewer.css">
<style>body { margin: 0 } #container { position: absolute; width: 900px; height: 1250px; overflow: auto }</style>
<div id="container"><div id="viewer" class="pdfViewer"></div></div>`;

const TYPES = { ".mjs": "text/javascript", ".css": "text/css", ".pdf": "application/pdf", ".svg": "image/svg+xml", ".wasm": "application/wasm" };

const server = createServer(async (request, response) => {
  const path = normalize(new URL(request.url, "http://localhost").pathname);
  try {
    const body = path === "/" ? PAGE
      : path === "/source.pdf" ? await readFile(source)
        : await readFile(join(modules, "node_modules/pdfjs-dist", path.replace(/^\/pdfjs\//, "")));
    response.writeHead(200, { "content-type": path === "/" ? "text/html" : TYPES[extname(path)] ?? "application/octet-stream" });
    response.end(body);
  } catch {
    response.writeHead(404).end();
  }
});
await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));

const browser = await chromium.launch();
try {
  const page = await browser.newPage({ viewport: { width: 900, height: 1250 }, deviceScaleFactor: 1, locale: "fr-FR" });
  page.on("pageerror", (error) => { console.error(error); process.exitCode = 1; });
  await page.goto(`http://127.0.0.1:${server.address().port}/`);
  await page.evaluate(async () => {
    const pdfjs = globalThis.pdfjsLib = await import("/pdfjs/build/pdf.mjs");
    const viewer = await import("/pdfjs/web/pdf_viewer.mjs");
    pdfjs.GlobalWorkerOptions.workerSrc = "/pdfjs/build/pdf.worker.mjs";
    const eventBus = new viewer.EventBus();
    const linkService = new viewer.PDFLinkService({ eventBus });
    const rendered = new Promise((resolve) => eventBus.on("annotationeditorlayerrendered", resolve, { once: true }));
    const view = new viewer.PDFViewer({
      container: document.getElementById("container"), eventBus, linkService,
      annotationEditorMode: pdfjs.AnnotationEditorType.NONE,
      annotationEditorHighlightColors: "yellow=#FFFF98,green=#53FFBC",
      l10n: new viewer.GenericL10n("en-US"),
    });
    linkService.setViewer(view);
    const loaded = await pdfjs.getDocument({ url: "/source.pdf", standardFontDataUrl: "/pdfjs/standard_fonts/", wasmUrl: "/pdfjs/wasm/" }).promise;
    view.setDocument(loaded);
    linkService.setDocument(loaded);
    await view.firstPagePromise;
    view.currentScale = 1;
    await rendered;
    Object.assign(globalThis, { view, loaded, eventBus });
  });

  // Points of the first page in CSS pixels, whose scale is 96 / 72: its canvas, inside the border the viewer draws.
  const box = await page.locator(".page canvas").first().boundingBox();
  const at = (x, y) => [box.x + x * 96 / 72, box.y + (842 - y) * 96 / 72];
  const mode = (name, set) => page.evaluate(async ([name, set]) => {
    const switched = new Promise((resolve) => eventBus.on("annotationeditormodechanged", resolve, { once: true }));
    view.annotationEditorMode = { mode: pdfjsLib.AnnotationEditorType[name] };
    await switched;
    for (const [type, value] of set) {
      eventBus.dispatch("switchannotationeditorparams", { source: window, type: pdfjsLib.AnnotationEditorParamsType[type], value });
    }
  }, [name, set ?? []]);
  const kept = (count) => page.waitForFunction(
    (count) => document.querySelectorAll(".annotationEditorLayer > div").length === count, count);

  await mode("FREETEXT", [["FREETEXT_COLOR", "#c00000"], ["FREETEXT_SIZE", 14]]);
  await page.mouse.click(...at(60, 815));
  await page.keyboard.type("Relu et approuvé");
  await page.keyboard.press("Escape");

  await mode("INK", [["INK_COLOR", "#0000ff"], ["INK_THICKNESS", 3]]);
  await page.mouse.move(...at(60, 60));
  await page.mouse.down();
  for (let step = 1; step <= 40; step++) {
    await page.mouse.move(...at(60 + 3 * step, 60 + 18 * Math.sin(step / 3)));
  }
  await page.mouse.up();
  await page.keyboard.press("Escape");

  await mode("HIGHLIGHT");
  await page.mouse.move(...at(194, 758));
  await page.mouse.down();
  await page.mouse.move(...at(300, 758), { steps: 8 });
  await page.mouse.move(...at(402, 758), { steps: 8 });
  await page.mouse.up();
  await kept(3);
  // The free highlighter: a stroke that starts beside any text.
  await page.mouse.move(...at(320, 50));
  await page.mouse.down();
  await page.mouse.move(...at(480, 70), { steps: 12 });
  await page.mouse.up();
  await kept(4);

  await mode("STAMP");
  await page.evaluate(async () => {
    const canvas = new OffscreenCanvas(240, 96);
    const context = canvas.getContext("2d");
    context.strokeStyle = "#c00000";
    context.lineWidth = 8;
    context.strokeRect(8, 8, 224, 80);
    context.fillStyle = "#c00000";
    context.font = "bold 56px sans-serif";
    context.fillText("REÇU", 34, 68);
    const url = URL.createObjectURL(await canvas.convertToBlob({ type: "image/png" }));
    eventBus.dispatch("switchannotationeditorparams", {
      source: window, type: pdfjsLib.AnnotationEditorParamsType.CREATE, value: { bitmapUrl: url },
    });
  });
  await kept(5);
  await page.waitForFunction(() => document.querySelector(".stampEditor canvas")?.getBoundingClientRect().width > 0);
  // It is put in the middle of the page: a hand drags it where nothing is written.
  await page.mouse.move(...at(297, 421));
  await page.mouse.down();
  await page.mouse.move(...at(400, 200), { steps: 8 });
  await page.mouse.move(...at(470, 790), { steps: 8 });
  await page.mouse.up();
  await page.waitForTimeout(300);
  await mode("NONE");
  if (process.env.SCREENSHOT) await page.screenshot({ path: process.env.SCREENSHOT });

  const kinds = await page.evaluate(() => [...document.querySelectorAll(".annotationEditorLayer > div")].map((editor) => editor.className));
  if (kinds.length !== 5) {
    throw new Error(`five annotations were drawn and ${kinds.length} are kept: ${kinds.join(", ")}`);
  }
  const saved = await page.evaluate(async () => Array.from(await loaded.saveDocument()));
  await writeFile(target, Buffer.from(saved));
} finally {
  await browser.close();
  server.close();
}
