// Writes where Chromium puts the boxes of some lines, for LineBoxTests, which reads them with no browser.
//
//   node tests/corpus/build/chromium_line_boxes.mjs tests/AdCodicem.Pdf.Html.Tests/Fixtures/chromium-line-boxes.txt
//
// and the same with chromium-line-floats.txt, of lines beside floats and of boxes that move.
//
// Needs Playwright with its Chromium, and the Liberation fonts. The file is read and written again: each `-- ` is the body of a document, kept as it is, and after
// it come the boxes of its elements that have an id, one for each line they are on: the id, then the left, the top, the width and the height, in CSS pixels.

import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join } from 'node:path';

const { chromium } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_MODULE ?? join(execFileSync('npm', ['root', '-g'], { encoding: 'utf8' }).trim(), 'playwright'));
const [file] = process.argv.slice(2);
const bodies = readFileSync(file, 'utf8').split('\n').filter(line => line.startsWith('-- '));
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 800, height: 1000 } });
const out = [`# Chromium ${browser.version()}`];

for (const body of bodies) {
  await page.setContent(`<!doctype html><html style="line-height: 1.25; font-family: 'Liberation Serif'"><body style="margin: 0">${body.slice(3).replaceAll('\\n', '\n')}`);
  out.push(body, ...await page.evaluate(() => [...document.querySelectorAll('[id]')].flatMap(
    element => [...element.getClientRects()].map(box => [element.id, ...[box.left, box.top, box.width, box.height].map(number => +number.toFixed(3))].join(' ')))));
}

await browser.close();
writeFileSync(file, `${out.join('\n')}\n`);
