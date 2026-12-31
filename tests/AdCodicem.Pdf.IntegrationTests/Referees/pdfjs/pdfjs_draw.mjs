// Draws pages as pdf.js does, without their annotations then with them, for annotation_rendering.py to compare with MuPDF's.
//
// node pdfjs_draw.mjs <request>
//
// The request is a JSON array (AnnotationRendering.cs): of each item, `pdfjs` is the document, `page` its page from 0, and `drawing` what the
// names of the two images begin with, `-plain.png` and `-drawn.png` after it. A popup is no part of the page and is not drawn.
import { readFile, writeFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";
import { AnnotationMode, getDocument, VerbosityLevel } from "pdfjs-dist/legacy/build/pdf.mjs";

const DPI = 150;
const packaged = (folder) => fileURLToPath(new URL(`./node_modules/pdfjs-dist/${folder}/`, import.meta.url));

for (const item of JSON.parse(await readFile(process.argv[2], "utf8"))) {
  const task = getDocument({
    data: new Uint8Array(await readFile(item.pdfjs)),
    verbosity: VerbosityLevel.ERRORS,
    isEvalSupported: false,
    disableFontFace: true,
    standardFontDataUrl: packaged("standard_fonts"),
    wasmUrl: packaged("wasm"),
  });

  try {
    const document = await task.promise;
    const page = await document.getPage(item.page + 1);
    const viewport = page.getViewport({ scale: DPI / 72 });

    for (const [name, annotationMode] of [["plain", AnnotationMode.DISABLE], ["drawn", AnnotationMode.ENABLE]]) {
      const { canvas, context } = document.canvasFactory.create(Math.round(viewport.width), Math.round(viewport.height));
      await page.render({ canvas, canvasContext: context, viewport, annotationMode }).promise;
      await writeFile(`${item.drawing}-${name}.png`, canvas.toBuffer("image/png"));
    }
  } finally {
    await task.destroy();
  }
}
